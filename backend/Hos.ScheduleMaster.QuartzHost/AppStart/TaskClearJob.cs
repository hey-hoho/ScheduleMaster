using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Common;
using Quartz;

namespace Hos.ScheduleMaster.QuartzHost.AppStart
{
    /// <summary>
    /// Clean up tasks that are stopped but still running in Quartz
    /// </summary>
    [DisallowConcurrentExecution]
    public class TaskClearJob : IJob
    {
        /// <summary>
        /// Tasks that looked stopped in the last round
        /// </summary>
        private static HashSet<Guid> _suspects = new HashSet<Guid>();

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
                //Master marks a task as running only after every worker has started it, so a task that is just being started looks the same.
                //Stop only the tasks that still look stopped one round later.
                var suspects = new HashSet<Guid>();
                foreach (var sid in stoppedList.Distinct())
                {
                    JobKey jk = new JobKey(sid.ToString().ToLower());
                    if (!await context.Scheduler.CheckExists(jk)) continue;
                    if (_suspects.Contains(sid)) await QuartzManager.Stop(sid);
                    else suspects.Add(sid);
                }
                _suspects = suspects;
            }
        }
    }
}
