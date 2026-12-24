
using Hos.ScheduleMaster.Base;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.HosSchedule;
using Quartz;

namespace Hos.ScheduleMaster.QuartzHost.Common
{
    /// <summary>
    /// The common job that Quartz calls directly
    /// by hoho
    /// </summary>
    //Do not allow concurrent execution of multiple instances
    [DisallowConcurrentExecution]
    public abstract class RootJob : IJob
    {
        Guid _sid;
        RunTracer _tracer;
        string node = ConfigurationCache.NodeSetting.IdentityName;

        public async Task Execute(IJobExecutionContext context)
        {
            _sid = Guid.Parse(context.JobDetail.Key.Name);

            using (var scope = new ScopeDbContext())
            {
                _tracer = scope.GetService<RunTracer>();
                //Another process may have taken over this node, and it runs this fire then
                if (!scope.GetService<Lease.NodeLease>().IsValid) throw new JobExecutionException("lease_expired");
                var locker = scope.GetService<HosLock.IHosLock>();
                if (locker.TryGetLock(context.JobDetail.Key.Name))
                {
                    if (PlannedTime(context) is { } fire && !await HosLock.FireRecord.TryTake(scope.GetDbContext(), _sid, fire))
                    {
                        throw new JobExecutionException("already_fired");
                    }
                    await InnerRun(context);
                }
                else
                {
                    throw new JobExecutionException("lock_failed");
                }
            }
        }

        /// <summary>
        /// The time that this fire was planned for, null for a run asked for by hand or by another task
        /// </summary>
        private static DateTimeOffset? PlannedTime(IJobExecutionContext context)
        {
            if (context.Trigger.Key.Name != context.JobDetail.Key.Name) return null;
            //A one-time task without a start time starts at a different moment on each node, but the time the master has written is the same
            if (context.JobDetail.JobDataMap["instance"] is IHosSchedule { Main: { RunLoop: false, NextRunTime: { } once } }) return new DateTimeOffset(once);
            return context.ScheduledFireTimeUtc;
        }

        private async Task InnerRun(IJobExecutionContext context)
        {
            IJobDetail job = context.JobDetail;
            if (job.JobDataMap["instance"] is IHosSchedule instance)
            {
                Guid traceId = Guid.NewGuid();

                var tctx = new TaskContext(instance.RunnableInstance);
                tctx.Node = node;
                tctx.TraceId = traceId;
                tctx.ParamsDict = instance.CustomParams;
                if (context.MergedJobDataMap["PreviousResult"] is object prev)
                {
                    tctx.PreviousResult = prev;
                }
                try
                {
                    await _tracer.Begin(traceId, context.JobDetail.Key.Name, context.MergedJobDataMap[QuartzManager.TriggerKey] as RunTrigger ?? new RunTrigger(ScheduleTriggerType.Plan));

                    //Run
                    OnExecuting(tctx);

                    double elapsed = await SaveResult(ScheduleRunResult.Success, traceId);

                    LogHelper.Info($"任务[{instance.Main.Title}]运行成功！用时{elapsed.ToString()}ms", _sid, traceId);
                    //Save the run result for triggering child tasks
                    context.Result = tctx.Result;
                }
                catch (RunConflictException conflict)
                {
                    await SaveResult(ScheduleRunResult.Conflict, traceId);
                    LogHelper.Warn($"任务[{instance.Main.Title}]{conflict.Message}。", _sid);
                    //Leave it to JobListener; it must not count as a successful run
                    throw new JobExecutionException(conflict, false);
                }
                catch (Exception e)
                {
                    await SaveResult(ScheduleRunResult.Failed, traceId);

                    LogHelper.Error($"任务\"{instance.Main.Title}\"运行失败！", e, _sid, traceId);
                    //Exceptions thrown here are caught in JobListener's JobWasExecuted event
                    //Swallowing the exception would make the program think this run succeeded
                    throw new BusinessRunException(e);
                }
                finally
                {
                    OnExecuted(tctx);
                }
            }
        }

        /// <summary>
        /// Without the database the record stays open, but that does not change how the run itself ended
        /// </summary>
        private async Task<double> SaveResult(ScheduleRunResult result, Guid traceId)
        {
            try
            {
                return await _tracer.Complete(result);
            }
            catch (Exception ex)
            {
                LogHelper.Error("任务的运行记录没有保存。", ex, _sid, traceId);
                return _tracer.Elapsed;
            }
        }

        public abstract void OnExecuting(TaskContext context);

        public abstract void OnExecuted(TaskContext context);

    }
}