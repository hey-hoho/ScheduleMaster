using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.QuartzHost.DelayedTask;
using Microsoft.Extensions.DependencyInjection;

namespace Hos.ScheduleMaster.QuartzHost.Lease
{
    /// <summary>
    /// Takes the worker from joining to leaving: it gets the lease, keeps it, starts and stops scheduling as the administrator wants,
    /// and stops running tasks while it cannot be sure that it still holds the node.
    /// </summary>
    public class NodeLifecycle
    {
        private static readonly TimeSpan JoinInterval = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ReconcileInterval = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan DelayedCallbackWait = TimeSpan.FromSeconds(10);

        private readonly NodeLease _lease;
        private readonly ScheduleReconciler _tasks;
        private readonly LeaseSetting _setting;
        private readonly Func<SmDbContext> _createContext;
        private readonly IHostApplicationLifetime _host;
        private readonly ILogger<NodeLifecycle> _logger;

        private readonly CancellationTokenSource _leaving = new CancellationTokenSource();
        private readonly CancellationTokenSource _left = new CancellationTokenSource();
        private readonly SemaphoreSlim _wake = new SemaphoreSlim(0, 1);
        private readonly object _sync = new object();
        private readonly object _fenceSync = new object();
        private TaskCompletionSource _reconciled = NewSignal();

        private Task _main;
        private Task _heartbeat;
        private Timer _fence;
        private bool _fenced;
        private volatile NodeState _state = NodeState.Offline;

        public NodeLifecycle(NodeLease lease, ScheduleReconciler tasks, LeaseSetting setting, Func<SmDbContext> createContext, IHostApplicationLifetime host, ILogger<NodeLifecycle> logger)
        {
            _lease = lease;
            _tasks = tasks;
            _setting = setting;
            _createContext = createContext;
            _host = host;
            _logger = logger;
        }

        /// <summary>
        /// For the home page: joining, fenced (cut off from the database), idle, running or stopping
        /// </summary>
        public string State
        {
            get
            {
                if (_leaving.IsCancellationRequested) return "stopping";
                if (!_lease.IsHeld) return "joining";
                if (!_lease.IsValid) return "fenced";
                return _state == NodeState.Running ? "running" : "idle";
            }
        }

        public void Start()
        {
            _main = Task.Run(Run);
        }

        /// <summary>
        /// Do now what the node's row says, instead of at the next round
        /// </summary>
        /// <returns>A task that ends when it is done</returns>
        public Task Sync()
        {
            Task done;
            lock (_sync)
            {
                done = _reconciled.Task;
                if (_wake.CurrentCount == 0) _wake.Release();
            }
            return done;
        }

        private static TaskCompletionSource NewSignal() => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        private async Task Run()
        {
            var token = _leaving.Token;
            try
            {
                if (!await Prepare(token)) return;
                _heartbeat = Task.Run(Heartbeat);
                _fence = new Timer(_ => CheckFence(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
                while (true)
                {
                    await Join(token);
                    while (_lease.IsHeld)
                    {
                        await Reconcile(token);
                        //Loading tasks may take long, so it must not hold up this loop
                        if (_state == NodeState.Running) _ = Task.Run(() => _tasks.SyncAll(token));
                        await _wake.WaitAsync(ReconcileInterval, token);
                    }
                    _logger.LogWarning("lost the lease of node {Name}, joining again", ConfigurationCache.NodeSetting.IdentityName);
                    LogHelper.Warn("本节点已被另一个进程接管或已被删除，停止调度并重新加入。");
                    try
                    {
                        await StopScheduling(false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "cannot stop the scheduler");
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }

        /// <summary>
        /// Wait for the database and create the tables if there are none
        /// </summary>
        private async Task<bool> Prepare(CancellationToken token)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (var db = _createContext()) db.CreateDatabase();
                    ConfigurationCache.Reload();
                    return true;
                }
                catch (SchemaOutOfDateException ex)
                {
                    //Waiting does not help, someone has to run the script
                    _logger.LogCritical(ex, "{Message}", ex.Message);
                    Environment.ExitCode = 1;
                    //Stopping waits for this loop, so it must not run on it
                    _ = Task.Run(_host.StopApplication);
                    return false;
                }
                catch (Exception ex)
                {
                    await Retry(ex, "the database is not ready", attempt, token);
                }
            }
        }

        private async Task Join(CancellationToken token)
        {
            for (int attempt = 0; ;)
            {
                try
                {
                    if (await _lease.TryAcquire(token)) break;
                    attempt = 0;
                    await Task.Delay(JoinInterval, token);
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    await Retry(ex, "cannot register the node", attempt++, token);
                }
            }
            _state = NodeState.Idle;
            _logger.LogInformation("node {Name} joined as {Instance}", ConfigurationCache.NodeSetting.IdentityName, _lease.InstanceId);
            LogHelper.Info("节点已加入。");
        }

        private async Task Retry(Exception ex, string what, int attempt, CancellationToken token)
        {
            var delay = TimeSpan.FromSeconds(Math.Min(Math.Pow(2, Math.Min(attempt, 10)), MaxRetryDelay.TotalSeconds));
            _logger.LogError("{What}, trying again in {Seconds} seconds: {Message}", what, delay.TotalSeconds, (ex.InnerException ?? ex).Message);
            await Task.Delay(delay, token);
        }

        /// <summary>
        /// Start or stop scheduling so that it is as the administrator wants
        /// </summary>
        private async Task Reconcile(CancellationToken token)
        {
            TaskCompletionSource reconciled;
            lock (_sync)
            {
                reconciled = _reconciled;
                _reconciled = NewSignal();
            }
            try
            {
                //Cut off from the database; the heartbeat finds out when it is back
                if (!_lease.IsValid) return;
                var desired = await _lease.ReadDesiredState(token);
                if (desired == _state) return;
                if (desired == NodeState.Running)
                {
                    await QuartzManager.InitScheduler();
                    DelayPlanManager.Init();
                }
                else
                {
                    await StopScheduling(true);
                }
                _state = desired;
                await _lease.Renew(_state, token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                //The next round tries again
                _logger.LogError(ex, "cannot bring the node to the wanted state");
                LogHelper.Error("节点状态切换失败，稍后重试", ex);
            }
            finally
            {
                reconciled.TrySetResult();
            }
        }

        private async Task StopScheduling(bool waitForTasks)
        {
            await DelayPlanManager.Stop(waitForTasks ? DelayedCallbackWait : TimeSpan.Zero);
            await QuartzManager.Shutdown(waitForTasks);
            _state = NodeState.Idle;
        }

        /// <summary>
        /// Renew the lease until the node has left. This runs apart from everything that may take long, such as loading or stopping tasks.
        /// </summary>
        private async Task Heartbeat()
        {
            var token = _left.Token;
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_setting.RenewInterval, token);
                    if (!_lease.IsHeld) continue;
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(_setting.RenewInterval);
                    //When the node is lost, the main loop has to know now
                    if (!await _lease.Renew(Reported, timeout.Token)) _ = Sync();
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    _logger.LogWarning("heartbeat failed: {Message}", (ex.InnerException ?? ex).Message);
                }
                catch (Exception)
                {
                    return;
                }
            }
        }

        private NodeState Reported => _leaving.IsCancellationRequested ? NodeState.Stopping : _state;

        /// <summary>
        /// Runs every second and does not depend on a database call returning, so it also works when the connection hangs
        /// </summary>
        private void CheckFence()
        {
            if (!Monitor.TryEnter(_fenceSync)) return;
            try
            {
                bool held = _lease.IsHeld, valid = _lease.IsValid;
                QuartzManager.SetStandby(!valid).Wait();
                if (held && !valid && !_fenced)
                {
                    _logger.LogWarning("no heartbeat for {Seconds} seconds, tasks are held back", _setting.FenceAfter.TotalSeconds);
                    LogHelper.Warn($"超过{_setting.FenceAfter.TotalSeconds:0}秒没有续约成功，已暂停触发任务。");
                }
                else if (valid && _fenced)
                {
                    _logger.LogInformation("the heartbeat is back, tasks run again");
                    LogHelper.Info("续约恢复，继续触发任务。");
                }
                _fenced = held && !valid;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "cannot hold back or resume the tasks");
            }
            finally
            {
                Monitor.Exit(_fenceSync);
            }
        }

        /// <summary>
        /// Finish the running tasks, still sending heartbeats, and give the node back
        /// </summary>
        public async Task Stop()
        {
            _leaving.Cancel();
            try
            {
                if (_main != null) await _main;
                if (_lease.IsHeld) await _lease.Renew(NodeState.Stopping);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("cannot tell the master that the node stops: {Message}", ex.Message);
            }
            try
            {
                await StopScheduling(true);
                await _left.CancelAsync();
                if (_heartbeat != null) await _heartbeat;
                await _lease.Release();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "the node did not leave cleanly, its name is free again when the lease ends");
            }
            _fence?.Dispose();
        }
    }
}
