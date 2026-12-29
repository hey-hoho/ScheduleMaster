
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.HosSchedule;
using Microsoft.EntityFrameworkCore;
using Quartz;
using Quartz.Impl;
using Quartz.Impl.Matchers;
using Quartz.Impl.Triggers;
using Quartz.Listener;
using Quartz.Spi;
using System.Collections.Concurrent;
using System.Collections.Specialized;

namespace Hos.ScheduleMaster.QuartzHost.Common
{
    public class QuartzManager
    {
        private QuartzManager() { }

        /// <summary>
        /// Scheduler instance
        /// </summary>
        private static IScheduler _scheduler = null;

        /// <summary>
        /// Shutdown has begun; the scheduler cannot be started again from then on
        /// </summary>
        private static volatile bool _closing;

        /// <summary>
        /// Tasks that ran for the last time, with the start they belong to. The database does not know about it, so they must not be loaded again.
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, long> _finished = new ConcurrentDictionary<Guid, long>();

        private static MissedRuns _missed;

        private static readonly TimeSpan MissedRunsWait = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Since when the triggers are held back
        /// </summary>
        private static DateTimeOffset _standbyFrom;

        private const string InstanceKey = "instance";

        /// <summary>
        /// Whether tasks can be loaded
        /// </summary>
        public static bool IsReady => _scheduler is { IsShutdown: false } && !_closing;

        public static bool IsFinished(Guid sid, long generation) => _finished.TryGetValue(sid, out long value) && value == generation;

        /// <summary>
        /// Whether the scheduler is running, and how many tasks it is running and holds
        /// </summary>
        public static async Task<(bool Started, int Running, int Tasks)> GetSummary()
        {
            var scheduler = _scheduler;
            if (scheduler == null || !scheduler.IsStarted || scheduler.IsShutdown) return (false, 0, 0);
            var running = await scheduler.GetCurrentlyExecutingJobs();
            var tasks = await scheduler.GetJobKeys(GroupMatcher<JobKey>.AnyGroup());
            return (true, running.Count, tasks.Count);
        }

        /// <summary>
        /// Initialize the scheduler. It has no tasks until the reconciler loads them.
        /// </summary>
        public static async Task InitScheduler()
        {
            if (_scheduler == null || _scheduler.IsShutdown)
            {
                NameValueCollection properties = new NameValueCollection();
                properties["quartz.scheduler.instanceName"] = "Hos.ScheduleMaster";
                int maxConcurrency = ConfigurationCache.NodeSetting.MaxConcurrency;
                if (maxConcurrency > 0)
                {
                    properties["quartz.threadPool.maxConcurrency"] = maxConcurrency.ToString();
                }
                //A task may hold one thread for itself and another one for its database calls
                ThreadPoolReserve.Set(Math.Max(maxConcurrency, 0) * 2 + ThreadPoolReserve.Calls);
                var maxLate = TimeSpan.FromSeconds(ConfigurationCache.NodeSetting.MaxLateSeconds);
                properties["quartz.jobStore.misfireThreshold"] = maxLate.TotalMilliseconds.ToString("0");

                ISchedulerFactory factory = new StdSchedulerFactory(properties);
                _scheduler = await factory.GetScheduler();
                _scheduler.ListenerManager.AddSchedulerListener(new FinishedListener());
                var runs = new JobRunListener();
                runs.OnSuccess += StartedEvent;
                runs.OnOnceFailed += OnceFailedEvent;
                _scheduler.ListenerManager.AddJobListener(runs);
                _missed = new MissedRuns(maxLate);
                _scheduler.ListenerManager.AddTriggerListener(_missed);
            }
            _closing = false;
            await _scheduler.Start();
            await _scheduler.Clear();
            LogHelper.Info("任务调度平台初始化成功！");
        }

        /// <summary>
        /// Hold back all triggers, or let them fire again. Tasks that are already running are not interrupted.
        /// </summary>
        public static async Task SetStandby(bool standby)
        {
            var scheduler = _scheduler;
            if (scheduler == null || _closing || scheduler.InStandbyMode == standby) return;
            if (standby)
            {
                _standbyFrom = DateTimeOffset.UtcNow;
                await scheduler.Standby();
            }
            else
            {
                _missed?.AddStandby(_standbyFrom, DateTimeOffset.UtcNow);
                await scheduler.Start();
            }
        }

        /// <summary>
        /// Shut down the scheduler
        /// </summary>
        /// <param name="waitForTasks">Whether to wait for running tasks to finish</param>
        public static async Task Shutdown(bool waitForTasks)
        {
            var scheduler = _scheduler;
            if (scheduler == null) return;
            _closing = true;
            if (!scheduler.IsShutdown)
            {
                var schedules = await GetSchedules(scheduler);
                await scheduler.Clear();
                await scheduler.Shutdown(waitForTasks);
                if (_missed != null) await _missed.Close(MissedRunsWait);
                var busy = waitForTasks ? new HashSet<string>() : (await scheduler.GetCurrentlyExecutingJobs()).Select(x => x.JobDetail.Key.Name).ToHashSet();
                //Unload the packages, because this process may load them again
                foreach (var item in schedules.Where(x => !busy.Contains(x.Key))) Release(item.Value);
            }
            _scheduler = null;
            LogHelper.Info("任务调度平台已经停止！");
        }

        private static async Task<Dictionary<string, IHosSchedule>> GetSchedules(IScheduler scheduler)
        {
            var result = new Dictionary<string, IHosSchedule>();
            foreach (var key in await scheduler.GetJobKeys(GroupMatcher<JobKey>.AnyGroup()))
            {
                var job = await scheduler.GetJobDetail(key);
                if (job?.JobDataMap[InstanceKey] is IHosSchedule schedule) result[key.Name] = schedule;
            }
            return result;
        }

        /// <summary>
        /// Free what a task holds, above all its package. Does nothing the second time.
        /// </summary>
        internal static void Release(IHosSchedule schedule)
        {
            lock (schedule)
            {
                try
                {
                    if (schedule.RunnableInstance != null) MoveLogs(schedule);
                    schedule.RunnableInstance?.Dispose();
                }
                catch (Exception ex)
                {
                    LogHelper.Error("释放任务实例失败！", ex, schedule.Main.Id);
                }
                finally
                {
                    schedule.Dispose();
                }
            }
        }

        /// <summary>
        /// The tasks Quartz holds
        /// </summary>
        public static async Task<Dictionary<Guid, LoadedTask>> GetLoaded()
        {
            var result = new Dictionary<Guid, LoadedTask>();
            var scheduler = _scheduler;
            if (scheduler == null || scheduler.IsShutdown) return result;
            foreach (var key in await scheduler.GetJobKeys(GroupMatcher<JobKey>.AnyGroup()))
            {
                if (Guid.TryParse(key.Name, out var sid) && await GetLoaded(sid) is { } task) result[sid] = task;
            }
            return result;
        }

        /// <summary>
        /// A task as Quartz holds it, or null
        /// </summary>
        public static async Task<LoadedTask> GetLoaded(Guid sid)
        {
            var scheduler = _scheduler;
            if (scheduler == null || scheduler.IsShutdown) return null;
            var job = await scheduler.GetJobDetail(new JobKey(sid.ToString()));
            if (job == null) return null;
            long generation = (job.JobDataMap[InstanceKey] as IHosSchedule)?.Main.Generation ?? -1;
            return new LoadedTask(generation, await scheduler.GetTriggerState(new TriggerKey(sid.ToString())) == TriggerState.Paused);
        }

        /// <summary>
        /// Load a task as it is in the database and start it
        /// </summary>
        /// <exception cref="NeverRunsException">Its time is over</exception>
        /// <exception cref="OperationCanceledException">The scheduler was shut down</exception>
        public static async Task Load(Guid sid)
        {
            var scheduler = _scheduler;
            if (scheduler == null || _closing) throw new OperationCanceledException();
            ScheduleContext context = GetScheduleContext(sid);
            //Find out before downloading a package
            if (GetEnd(context.Schedule) <= DateTime.Now || GetTrigger(context.Schedule).ComputeFirstFireTimeUtc(null) == null) throw new NeverRunsException();
            IHosSchedule schedule = await HosScheduleFactory.GetHosSchedule(context);
            try
            {
                //That may have taken a while
                if (_closing || scheduler != _scheduler) throw new OperationCanceledException();
                await Start(scheduler, schedule);
            }
            catch
            {
                Release(schedule);
                throw;
            }
        }

        /// <summary>
        /// Pause a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public static async Task<bool> Pause(Guid sid)
        {
            try
            {
                JobKey jk = new JobKey(sid.ToString().ToLower());
                if (await _scheduler.CheckExists(jk))
                {
                    var jobDetail = await _scheduler.GetJobDetail(jk);

                    var instance = jobDetail.JobDataMap[InstanceKey] as IHosSchedule;
                    CancellationToken token = instance == null ? default : instance.CancellationTokenSource.Token;

                    //Pause the task if it exists
                    await _scheduler.PauseJob(jk, token);
                    if (jobDetail.JobType.GetInterface("IInterruptableJob") != null)
                    {
                        await _scheduler.Interrupt(jk, token);
                    }
                    //Send the cancellation signal
                    instance?.CancellationTokenSource.Cancel();
                    LogHelper.Warn($"任务已经暂停运行！", sid);
                    return true;
                }
                return false;
            }
            catch (Exception exp)
            {
                LogHelper.Error($"任务暂停运行失败！", exp, sid);
                return false;
            }
        }

        /// <summary>
        /// Resume a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public static async Task<bool> Resume(Guid sid)
        {
            try
            {
                JobKey jk = new JobKey(sid.ToString().ToLower());
                if (await _scheduler.CheckExists(jk))
                {
                    var jobDetail = await _scheduler.GetJobDetail(jk);
                    var instance = jobDetail.JobDataMap[InstanceKey] as IHosSchedule;

                    //Reset the token
                    instance.CancellationTokenSource = new CancellationTokenSource();
                    CancellationToken token = instance.CancellationTokenSource.Token;
                    instance.RunnableInstance.CancellationToken = token;

                    if (instance.Main.RunLoop)
                    {
                        //The runs planned during the pause are not made up for, so go on with a new trigger that starts now
                        var trigger = GetTrigger(instance.Main);
                        if (trigger.ComputeFirstFireTimeUtc(null) == null)
                        {
                            LogHelper.Warn(new NeverRunsException().Message, sid);
                            return await Stop(sid);
                        }
                        trigger = GetTrigger(instance.Main);
                        trigger.JobDataMap.Put(InstanceKey, instance);
                        await _scheduler.RescheduleJob(trigger.Key, trigger, token);
                    }

                    //Resume running the task
                    await _scheduler.ResumeJob(jk, token);
                    LogHelper.Info($"任务已经恢复运行！", sid);
                    return true;
                }
                return false;
            }
            catch (Exception exp)
            {
                LogHelper.Error($"任务恢复运行失败！", exp, sid);
                return false;
            }
        }

        /// <summary>
        /// Stop a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public static async Task<bool> Stop(Guid sid)
        {
            try
            {
                JobKey jk = new JobKey(sid.ToString().ToLower());
                var job = await _scheduler.GetJobDetail(jk);
                if (job != null)
                {
                    CancellationToken token = default;
                    var instance = job.JobDataMap[InstanceKey] as IHosSchedule;
                    //Release resources
                    if (instance != null)
                    {
                        Release(instance);
                        token = instance.CancellationTokenSource.Token;
                    }
                    //Delete the task's Quartz settings
                    var trigger = new TriggerKey(sid.ToString());
                    await _scheduler.PauseTrigger(trigger, token);
                    await _scheduler.UnscheduleJob(trigger, token);
                    await _scheduler.DeleteJob(jk, token);
                    //Send the cancellation signal
                    instance?.CancellationTokenSource.Cancel();
                    LogHelper.Info($"任务已经停止运行！", sid);
                }
                return true;
            }
            catch (Exception exp)
            {
                LogHelper.Error($"任务停止失败！", exp, sid);
                return false;
            }
        }

        /// <summary>
        ///Run the task once now
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="trigger">Who or what asks for it</param>
        /// <param name="previousResult">Result of the task that triggers it</param>
        public static async Task<bool> RunOnce(Guid sid, RunTrigger trigger, object previousResult = null)
        {
            JobKey jk = new JobKey(sid.ToString().ToLower());
            var scheduler = _scheduler;
            //While the tasks are held back it would run at some later time
            if (scheduler == null || _closing || scheduler.InStandbyMode || !await scheduler.CheckExists(jk)) return false;
            await scheduler.TriggerJob(jk, RunData(trigger, previousResult));
            return true;
        }

        internal const string TriggerKey = "Trigger";

        /// <summary>
        /// What a run outside the plan of the task needs to know
        /// </summary>
        internal static JobDataMap RunData(RunTrigger trigger, object previousResult)
        {
            return new JobDataMap
            {
                new KeyValuePair<string, object>(TriggerKey, trigger),
                new KeyValuePair<string, object>("PreviousResult", previousResult)
            };
        }

        #region Private methods

        private static async Task Start(IScheduler scheduler, IHosSchedule schedule)
        {
            JobDataMap map = new JobDataMap
            {
                new KeyValuePair<string, object> (InstanceKey,schedule),
            };
            string jobKey = schedule.Main.Id.ToString();
            IJobDetail job = JobBuilder.Create().OfType(schedule.GetQuartzJobType()).WithIdentity(jobKey).UsingJobData(map).Build();

            ITrigger trigger = GetTrigger(schedule.Main);
            trigger.JobDataMap.Put(InstanceKey, schedule);
            await scheduler.ScheduleJob(job, trigger, schedule.CancellationTokenSource.Token);
            if (schedule.Main.RunLoop) SaveNextRunTime(schedule.Main, trigger);
            LogHelper.Info($"任务[{schedule.Main.Title}]启动成功！", schedule.Main.Id);

            _ = Task.Run(async () =>
              {
                  //Move logs from the task instance to the system log queue; this loop must not exit on an exception, or task logs will keep piling up (#57)
                  while (MoveLogs(schedule)) await Task.Delay(3000);
              });
        }

        /// <summary>
        /// Move the logs that a task has written so far to the system log queue
        /// </summary>
        /// <returns>False once the task is released</returns>
        private static bool MoveLogs(IHosSchedule schedule)
        {
            //Keep the instance out of the caller's loop, where it would hold the package while the loop waits
            var instance = schedule.RunnableInstance;
            if (instance == null) return false;
            //A task that never stops writing must not hold up its release
            var until = DateTime.Now;
            try
            {
                while (instance.ReadLog() is { } log)
                {
                    LogManager.Queue.Write(new SystemLogEntity
                    {
                        Category = log.Category,
                        Message = log.Message,
                        ScheduleId = log.ScheduleId,
                        Node = log.Node,
                        StackTrace = log.StackTrace,
                        TraceId = log.TraceId,
                        CreateTime = log.CreateTime
                    });
                    if (log.CreateTime > until) break;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ScheduleMaster] failed to read logs of task {schedule.Main.Id}: {ex.Message}");
            }
            return true;
        }

        /// <summary>
        /// Only for display, so a failure must not undo the start. The time of a one-time task is written by the master.
        /// </summary>
        private static void SaveNextRunTime(ScheduleEntity model, ITrigger trigger)
        {
            try
            {
                var next = trigger.GetNextFireTimeUtc()?.LocalDateTime;
                using var scope = new Core.ScopeDbContext();
                scope.GetDbContext().Schedules
                    .Where(x => x.Id == model.Id && x.Status == (int)ScheduleStatus.Running && x.Generation == model.Generation)
                    .ExecuteUpdate(s => s.SetProperty(x => x.NextRunTime, next));
            }
            catch (Exception ex)
            {
                LogHelper.Error("更新下次运行时间失败！", ex, model.Id);
            }
        }

        /// <summary>
        /// The time after which the task does not run. A one-time task may start up to a minute late.
        /// </summary>
        private static DateTime? GetEnd(ScheduleEntity model) => model.EndDate ?? (model.RunLoop ? null : model.StartDate?.AddMinutes(1));

        private static IOperableTrigger GetTrigger(ScheduleEntity model)
        {
            string jobKey = model.Id.ToString();
            if (model.RunLoop)
            {
                if (!CronExpression.IsValidExpression(model.CronExpression))
                {
                    throw new Exception("Cron expression validation failed");
                }
                CronTriggerImpl trigger = new CronTriggerImpl
                {
                    CronExpressionString = model.CronExpression,
                    Name = model.Title,
                    Key = new TriggerKey(jobKey),
                    Description = model.Remark,
                    MisfireInstruction = MisfireInstruction.CronTrigger.DoNothing
                };
                if (model.StartDate.HasValue)
                {
                    if (model.StartDate.Value < DateTime.Now) model.StartDate = DateTime.Now;
                    trigger.StartTimeUtc = TimeZoneInfo.ConvertTimeToUtc(model.StartDate.Value);
                }
                if (model.EndDate.HasValue)
                {
                    trigger.EndTimeUtc = TimeZoneInfo.ConvertTimeToUtc(model.EndDate.Value);
                }
                return trigger;
            }
            else
            {
                DateTimeOffset start = TimeZoneInfo.ConvertTimeToUtc(DateTime.Now);
                if (model.StartDate.HasValue)
                {
                    start = TimeZoneInfo.ConvertTimeToUtc(model.StartDate.Value);
                }
                DateTimeOffset end = start.AddMinutes(1);
                if (model.EndDate.HasValue)
                {
                    end = TimeZoneInfo.ConvertTimeToUtc(model.EndDate.Value);
                }
                return (IOperableTrigger)TriggerBuilder.Create()
                    .WithIdentity(jobKey)
                    .StartAt(start)
                    .EndAt(end)
                    .Build();
            }
        }

        private static ScheduleContext GetScheduleContext(Guid sid)
        {
            using (var scope = new Core.ScopeDbContext())
            {
                var db = scope.GetDbContext();
                var model = db.Schedules.FirstOrDefault(x => x.Id == sid && x.Status != (int)ScheduleStatus.Deleted);
                if (model != null)
                {
                    ScheduleContext context = new ScheduleContext() { Schedule = model };
                    if (model.MetaType == (int)ScheduleMetaType.Http)
                    {
                        context.HttpOption = db.ScheduleHttpOptions.FirstOrDefault(x => x.ScheduleId == sid);
                    }
                    context.Keepers = (from t in db.ScheduleKeepers
                                       join u in db.SystemUsers on t.UserId equals u.Id
                                       where t.ScheduleId == model.Id && !string.IsNullOrEmpty(u.Email) && u.Status != (int)SystemUserStatus.Deleted
                                       select new KeyValuePair<string, string>(u.RealName, u.Email)
                            ).ToList();
                    context.Children = (from c in db.ScheduleReferences
                                        join t in db.Schedules on c.ChildId equals t.Id
                                        where c.ScheduleId == model.Id && c.ChildId != model.Id
                                        select new { t.Id, t.Title }
                                    ).ToDictionary(x => x.Id, x => x.Title);
                    return context;
                }
                throw new InvalidOperationException($"Task id does not exist: {sid}");
            }
        }


        private static void StartedEvent(Guid sid, bool planned, DateTime? nextRunTime)
        {
            using (var scope = new Core.ScopeDbContext())
            {
                var db = scope.GetDbContext();
                //Update the task's run stats after each successful run
                var task = db.Schedules.FirstOrDefault(x => x.Id == sid);
                if (task == null) return;
                task.LastRunTime = DateTime.Now;
                //A run asked for by hand or by another task does not change the plan
                if (planned && task.Status == (int)ScheduleStatus.Running) task.NextRunTime = nextRunTime;
                task.TotalRunCount += 1;
                db.SaveChanges();
            }
        }

        /// <summary>
        /// A one-time task had its run, so no node may run it again
        /// </summary>
        private static void OnceFailedEvent(Guid sid)
        {
            using var scope = new Core.ScopeDbContext();
            scope.GetDbContext().Schedules.Where(x => x.Id == sid).ExecuteUpdate(s => s.SetProperty(x => x.NextRunTime, (DateTime?)null));
        }

        /// <summary>
        /// Remembers the tasks that will not fire any more, and releases them.
        /// Quartz may hold its lock during these calls, so they must not take long.
        /// </summary>
        private class FinishedListener : SchedulerListenerSupport
        {
            /// <summary>
            /// Tasks whose plan is over. A run asked for by hand may still be waiting or running.
            /// </summary>
            private readonly ConcurrentDictionary<string, IHosSchedule> _ending = new ConcurrentDictionary<string, IHosSchedule>();

            public override Task TriggerFinalized(ITrigger trigger, CancellationToken cancellationToken = default)
            {
                //A run asked for by hand has a trigger of its own, without the instance
                if (trigger.Key.Name == trigger.JobKey.Name && trigger.JobDataMap[InstanceKey] is IHosSchedule schedule)
                {
                    _finished[schedule.Main.Id] = schedule.Main.Generation;
                    _ending[trigger.JobKey.Name] = schedule;
                }
                return Task.CompletedTask;
            }

            /// <summary>
            /// Quartz drops a task after its last run, and then nobody else can find the instance any more
            /// </summary>
            public override Task JobDeleted(JobKey jobKey, CancellationToken cancellationToken = default)
            {
                if (_ending.TryRemove(jobKey.Name, out var schedule)) _ = Task.Run(() => Release(schedule), CancellationToken.None);
                return Task.CompletedTask;
            }
        }

        #endregion

        #region Email templates

        public static string GetErrorEmailContent(string sname, Exception ex)
        {
            string EmailTemplate = "<div style=\"background-color:#d0d0d0;text-align:center;padding:40px;font-family:'微软雅黑','黑体', 'Lucida Grande', Verdana, sans-serif;\"><div style=\"width:700px;margin:0 auto;padding:10px;color:#333;background-color:#fff;border:0px solid #aaa;border-radius:5px;-webkit-box-shadow:3px 3px 10px #999;-moz-box-shadow:3px 3px 10px #999;box-shadow:3px 3px 10px #999;font-family:Verdana, sans-serif; \"><style> .mmsgLetterContent p { margin:20px 0; padding:0; } 	.mmsgLetterContent 	{background: url(https://imgkr.cn-bj.ufileos.com/15e4202a-3221-4af7-a315-b55220a7e119.png) no-repeat top right; }</style><div class=\"mmsgLetterContent\" style=\"text-align:left;padding:30px;font-size:14px;line-height:1.5;\"><p>你好!</p><p>感谢你使用ScheduleMaster平台。 <br />你参与的任务<strong>$NAME$</strong>在[$TIME$] 运行发生异常，请及时查看处理。</p><p><span style = \"border-radius: 2px;background: linear-gradient(to right,#57b5e3,#c4e6f6) ;padding: 4px 6px 4px 6px;display: inline-block;line-height: 1;color: #fff;text-align: center;white-space: nowrap;vertical-align: baseline;\" > 错误信息 </span ><br /> <strong> $MESSAGE$ </strong></p><p><span style= \"border-radius: 2px ;background: linear-gradient(to right,#d73d32,#f7b5b0) ;padding: 4px 6px 4px 6px;display: inline-block;line-height: 1;color: #fff;text-align: center;white-space: nowrap;vertical-align: baseline;\" > 程序堆栈 </span><br /><span style= \"font-family: Consolas,'Courier New',Courier,FreeMono,monospace;\" >$STACKREACE$</span></p></div></div></div> ";
            return EmailTemplate.Replace("$NAME$", sname).Replace("$TIME$", DateTime.Now.ToString()).Replace("$MESSAGE$", ex.Message).Replace("$STACKREACE$", ex.StackTrace);
        }

        #endregion
    }

    /// <param name="Generation">The start of the task it was loaded for</param>
    /// <param name="Paused"></param>
    public record LoadedTask(long Generation, bool Paused);

    /// <summary>
    /// The task has no run left, for example because the time of a one-time task is over
    /// </summary>
    public class NeverRunsException : Exception
    {
        public NeverRunsException() : base("任务的运行时间已经过去，不会再运行") { }
    }

    /// <summary>
    /// Listener for task run status
    /// </summary>
    internal class JobRunListener : IJobListener
    {
        public delegate void SuccessEventHandler(Guid sid, bool planned, DateTime? nextTime);

        public string Name => nameof(JobRunListener);
        public event SuccessEventHandler OnSuccess;
        public event Action<Guid> OnOnceFailed;

        public Task JobExecutionVetoed(IJobExecutionContext context, CancellationToken cancellationToken)
        {
            return Task.FromResult(0);
        }

        public Task JobToBeExecuted(IJobExecutionContext context, CancellationToken cancellationToken)
        {
            return Task.FromResult(0);
        }

        public Task JobWasExecuted(IJobExecutionContext context, JobExecutionException jobException, CancellationToken cancellationToken)
        {
            IJobDetail job = context.JobDetail;
            var instance = job.JobDataMap["instance"] as IHosSchedule;
            bool planned = context.Trigger.Key.Name == job.Key.Name;
            //It was stopped during the run
            if (instance?.RunnableInstance == null) return Task.CompletedTask;

            if (jobException == null)
            {
                var utcDate = context.Trigger.GetNextFireTimeUtc();
                DateTime? nextTime = utcDate.HasValue ? TimeZoneInfo.ConvertTimeFromUtc(utcDate.Value.DateTime, TimeZoneInfo.Local) : new DateTime?();
                OnSuccess(Guid.Parse(job.Key.Name), planned, nextTime);

                //Trigger child tasks
                Task.Run(() => NextTasks.Trigger(context.Scheduler, instance, context.Result));
            }
            else if (jobException is BusinessRunException)
            {
                if (planned && !instance.Main.RunLoop) OnOnceFailed?.Invoke(instance.Main.Id);
                Task.Run(() =>
                 {
                     if (instance.Keepers != null && instance.Keepers.Any())
                     {
                         MailKitHelper.SendMail(
                             instance.Keepers,
                             $"任务运行异常 — {instance.Main.Title}",
                             QuartzManager.GetErrorEmailContent(instance.Main.Title, (jobException as BusinessRunException).Detail)
                          );
                     }
                 });
            }
            return Task.FromResult(0);
        }
    }

    public class BusinessRunException : JobExecutionException
    {
        public Exception Detail;
        public BusinessRunException(Exception exp)
        {
            Detail = exp;
        }
    }
}