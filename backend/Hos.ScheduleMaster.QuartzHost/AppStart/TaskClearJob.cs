using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Common;
using Quartz;

namespace Hos.ScheduleMaster.QuartzHost.AppStart
{
    /// <summary>
    /// Clean up tasks that are stopped but still running in Quartz
    /// </summary>
    public class TaskClearJob : IJob
    {
        public async Task Execute(IJobExecutionContext context)
        {
            using (var scope = new ScopeDbContext())
            {
                var _db = scope.GetDbContext();
                var stoppedList = (from s in _db.Schedules
                                   join n in _db.ScheduleExecutors on s.Id equals n.ScheduleId
                                   where s.Status == (int)ScheduleStatus.Stop && n.WorkerName == ConfigurationCache.NodeSetting.IdentityName
                                   select n.ScheduleId
                                   ).ToList();
                foreach (var sid in stoppedList)
                {
                    JobKey jk = new JobKey(sid.ToString().ToLower());
                    if (await context.Scheduler.CheckExists(jk))
                    {
                        await QuartzManager.Stop(sid);
                    }
                }
            }
        }
    }
}
