using System.Collections.Concurrent;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Lease;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.QuartzHost.Common
{
    public enum SyncOutcome
    {
        /// <summary>
        /// The task is as the database says
        /// </summary>
        Done,

        /// <summary>
        /// The task cannot be loaded
        /// </summary>
        Failed,

        /// <summary>
        /// The node does not run tasks at the moment
        /// </summary>
        NotReady
    }

    public record SyncResult(SyncOutcome Outcome, string Message = null);

    /// <summary>
    /// Brings the tasks in Quartz to what the database says. The master only writes the database and then asks for this;
    /// a request that got lost is made up for by the next round.
    /// </summary>
    public class ScheduleReconciler
    {
        private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan MaxRetry = TimeSpan.FromMinutes(5);

        private readonly Func<SmDbContext> _createContext;
        private readonly NodeLease _lease;
        private readonly TimeProvider _time;
        private readonly ILogger<ScheduleReconciler> _logger;
        private readonly ConcurrentDictionary<Guid, TaskState> _states = new ConcurrentDictionary<Guid, TaskState>();
        private int _syncing;

        public ScheduleReconciler(Func<SmDbContext> createContext, NodeLease lease, TimeProvider time, ILogger<ScheduleReconciler> logger)
        {
            _createContext = createContext;
            _lease = lease;
            _time = time;
            _logger = logger;
        }

        private class TaskState
        {
            /// <summary>
            /// One change at a time, so that a request of the master and the regular round do not mix
            /// </summary>
            public SemaphoreSlim Gate { get; } = new SemaphoreSlim(1, 1);

            /// <summary>
            /// The last load that failed, null after a success
            /// </summary>
            public Failure Failure { get; set; }
        }

        /// <param name="Generation">The start of the task that could not be loaded; another start is tried at once</param>
        /// <param name="Count">Failed attempts in a row</param>
        /// <param name="FailedAt">Timestamp of the last one</param>
        /// <param name="Final">Trying again does not help</param>
        private record Failure(long Generation, int Count, long FailedAt, bool Final);

        /// <summary>
        /// What the database says about a task of this node
        /// </summary>
        private record Wanted(Guid Id, int Status, long Generation, bool RunLoop, DateTime? NextRunTime);

        private enum Step { None, Load, Reload, Pause, Resume, Stop }

        private bool Ready => _lease.IsValid && QuartzManager.IsReady;

        /// <summary>
        /// Check all tasks of this node. Returns at once while an earlier round is still loading tasks.
        /// </summary>
        public async Task SyncAll(CancellationToken token = default)
        {
            if (!Ready || Interlocked.Exchange(ref _syncing, 1) == 1) return;
            try
            {
                //Read Quartz first: a task that is started or stopped after that shows up as a difference, which is checked again
                var loaded = await QuartzManager.GetLoaded();
                Dictionary<Guid, Wanted> wanted;
                using (var db = _createContext())
                {
                    wanted = (await Query(db).ToListAsync(token)).DistinctBy(x => x.Id).ToDictionary(x => x.Id);
                }
                var changed = wanted.Keys.Union(loaded.Keys)
                    .Where(id => Decide(wanted.GetValueOrDefault(id), loaded.GetValueOrDefault(id), false) != Step.None)
                    .ToList();
                await Parallel.ForEachAsync(changed, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token }, async (id, _) =>
                {
                    try
                    {
                        await Sync(id, false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning("cannot check task {Id}, trying again in the next round: {Message}", id, (ex.InnerException ?? ex).Message);
                    }
                });
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                _logger.LogWarning("cannot check the tasks, trying again in the next round: {Message}", (ex.InnerException ?? ex).Message);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                Volatile.Write(ref _syncing, 0);
            }
        }

        /// <summary>
        /// Check one task now
        /// </summary>
        public Task<SyncResult> Sync(Guid sid) => Sync(sid, true);

        /// <param name="sid"></param>
        /// <param name="retryNow">Load a task that failed before without waiting</param>
        private async Task<SyncResult> Sync(Guid sid, bool retryNow)
        {
            var state = _states.GetOrAdd(sid, _ => new TaskState());
            await state.Gate.WaitAsync();
            try
            {
                if (!Ready) return new SyncResult(SyncOutcome.NotReady);
                //Read only now that it is this call's turn, so that the last state wins
                Wanted wanted;
                using (var db = _createContext())
                {
                    wanted = await Query(db, sid).FirstOrDefaultAsync();
                }
                var loaded = await QuartzManager.GetLoaded(sid);
                switch (Decide(wanted, loaded, retryNow))
                {
                    case Step.Load:
                        return await Load(state, wanted);
                    case Step.Reload:
                        await QuartzManager.Stop(sid);
                        return await Load(state, wanted);
                    case Step.Pause:
                        await QuartzManager.Pause(sid);
                        break;
                    case Step.Resume:
                        await QuartzManager.Resume(sid);
                        break;
                    case Step.Stop:
                        await QuartzManager.Stop(sid);
                        break;
                }
                return new SyncResult(SyncOutcome.Done);
            }
            finally
            {
                state.Gate.Release();
            }
        }

        private static IQueryable<Wanted> Query(SmDbContext db, Guid? sid = null)
        {
            string name = ConfigurationCache.NodeSetting.IdentityName;
            return from t in db.Schedules.Where(x => sid == null || x.Id == sid)
                   where (t.Status == (int)ScheduleStatus.Running || t.Status == (int)ScheduleStatus.Paused)
                       && db.ScheduleExecutors.Any(e => e.ScheduleId == t.Id && e.WorkerName == name)
                   select new Wanted(t.Id, t.Status, t.Generation, t.RunLoop, t.NextRunTime);
        }

        private Step Decide(Wanted wanted, LoadedTask loaded, bool retryNow)
        {
            //Stopped, deleted or given to other nodes
            if (wanted == null) return loaded == null ? Step.None : Step.Stop;
            if (wanted.Status == (int)ScheduleStatus.Paused) return loaded == null || loaded.Paused ? Step.None : Step.Pause;
            if (loaded != null)
            {
                if (loaded.Generation != wanted.Generation) return Step.Reload;
                return loaded.Paused ? Step.Resume : Step.None;
            }
            //Quartz drops a task after its last run, while it is still running in the database
            if (QuartzManager.IsFinished(wanted.Id, wanted.Generation)) return Step.None;
            //The master sets the time of a one-time task when it starts it, and the run clears it, maybe on another node
            if (!wanted.RunLoop && wanted.NextRunTime == null) return Step.None;
            var failure = _states.GetValueOrDefault(wanted.Id)?.Failure;
            if (failure == null || retryNow || failure.Generation != wanted.Generation) return Step.Load;
            return !failure.Final && _time.GetElapsedTime(failure.FailedAt) >= Delay(failure.Count) ? Step.Load : Step.None;
        }

        private static TimeSpan Delay(int failures)
        {
            var delay = FirstRetry * Math.Pow(2, Math.Min(failures, 10) - 1);
            return delay < MaxRetry ? delay : MaxRetry;
        }

        private async Task<SyncResult> Load(TaskState state, Wanted wanted)
        {
            try
            {
                await QuartzManager.Load(wanted.Id);
                state.Failure = null;
                return new SyncResult(SyncOutcome.Done);
            }
            catch (OperationCanceledException)
            {
                //The node stopped running tasks in the meantime
                return new SyncResult(SyncOutcome.NotReady);
            }
            catch (Exception ex)
            {
                bool final = ex is NeverRunsException;
                int count = state.Failure?.Generation == wanted.Generation ? state.Failure.Count + 1 : 1;
                state.Failure = new Failure(wanted.Generation, count, _time.GetTimestamp(), final);
                if (final) LogHelper.Warn(ex.Message, wanted.Id);
                else LogHelper.Error($"任务启动失败！如果没有停止它，将在{Delay(count).TotalSeconds:0}秒后重试。", ex, wanted.Id);
                return new SyncResult(SyncOutcome.Failed, (ex.InnerException ?? ex).Message);
            }
        }
    }
}
