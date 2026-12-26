using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    [Route(Prefix + "/dashboard")]
    public class DashboardController : ConsoleApiController
    {
        private const int TimelineRows = 5;

        private const int UpcomingRows = 6;

        private const int AttentionTasks = 5;

        [Autowired]
        public IScheduleService _scheduleService { get; set; }

        [Autowired]
        public IConsoleQueryService _queryService { get; set; }

        [Autowired]
        public INodeService _nodeService { get; set; }

        [HttpGet]
        public ActionResult Get()
        {
            var now = DateTime.Now;
            var tasks = _scheduleService.QueryAll().Select(x => new TaskListItem
            {
                Id = x.Id,
                Title = x.Title,
                MetaType = x.MetaType,
                RunLoop = x.RunLoop,
                CronExpression = x.CronExpression,
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                LastRunTime = x.LastRunTime,
                NextRunTime = x.NextRunTime,
                TotalRunCount = x.TotalRunCount,
                Status = x.Status
            }).ToList();
            var running = tasks.Where(x => x.Status == (int)ScheduleStatus.Running).ToList();
            var next = running.Select(x => new { Task = x, Time = TaskViews.NextRun(x, now) }).Where(x => x.Time.HasValue).OrderBy(x => x.Time).ToList();
            var failures = _queryService.QueryFailures();
            var failedToday = _queryService.QueryFailedToday();
            var workers = _nodeService.QueryWorkerList().OrderBy(x => x.NodeName).ToList();
            var busy = _queryService.QueryBusyCounts();

            //The timeline shows the tasks that failed today and then the ones that run next
            var shown = tasks.Where(x => failedToday.ContainsKey(x.Id)).OrderByDescending(x => failedToday[x.Id])
                .Concat(next.Select(x => x.Task)).DistinctBy(x => x.Id).Take(TimelineRows).ToList();
            var runs = _queryService.QueryRunsToday(shown.Select(x => x.Id).ToList()).ToLookup(x => x.ScheduleId);

            var upcoming = next.Take(UpcomingRows).SelectMany(x => Upcoming(x.Task, now)).OrderBy(x => x.Time).ThenBy(x => x.Task.Title).Take(UpcomingRows).ToList();
            var executors = upcoming.Select(x => x.Task.Id).Distinct()
                .ToDictionary(x => x, x => _scheduleService.QueryScheduleExecutors(x).Select(e => e.WorkerName).OrderBy(e => e).ToList());

            var success = _scheduleService.QueryTraceWeeklyReport(1).ToList();
            var failed = _scheduleService.QueryTraceWeeklyReport(2).ToList();
            var other = _scheduleService.QueryTraceWeeklyReport(null).Last();
            return Done(new
            {
                Tasks = tasks.Count,
                Today = new
                {
                    Total = other.Value,
                    Failed = failed.Last().Value,
                    Pending = running.Sum(x => TaskViews.PendingToday(x, now))
                },
                Total = new
                {
                    Success = _scheduleService.QueryTraceCount(1),
                    Failed = _scheduleService.QueryTraceCount(2)
                },
                Attention = Attention(running, failures, failedToday, workers, now),
                Timeline = shown.Select(x => TaskViews.Create(x, failures.GetValueOrDefault(x.Id), runs[x.Id], now)),
                Upcoming = upcoming.Select(x => new { x.Task.Id, x.Task.Title, x.Time, Workers = executors[x.Task.Id] }),
                Nodes = workers.Select(x => NodesController.View(x, _nodeService.GetState(x), busy)),
                Days = success.Zip(failed, (s, f) => new { Date = new DateTime(1970, 1, 1).AddMilliseconds(s.Key), Success = s.Value, Failed = f.Value })
            });
        }

        private static IEnumerable<(TaskListItem Task, DateTime Time)> Upcoming(TaskListItem task, DateTime now)
        {
            var first = TaskViews.NextRun(task, now);
            if (first == null) return Array.Empty<(TaskListItem, DateTime)>();
            if (!task.RunLoop) return new[] { (task, first.Value) };
            return CronPlan.Parse(task.CronExpression).Take(UpcomingRows, first.Value.AddSeconds(-1), task.EndDate?.AddSeconds(1)).Select(x => (task, x));
        }

        /// <summary>
        /// What someone should look at now, the most urgent first
        /// </summary>
        private List<object> Attention(List<TaskListItem> running, Dictionary<Guid, TaskFailure> failures, Dictionary<Guid, int> failedToday, List<ServerNodeEntity> workers, DateTime now)
        {
            var items = new List<object>();
            foreach (var worker in workers.Where(x => _nodeService.GetState(x) == NodeState.Offline))
            {
                items.Add(new { Kind = "node-offline", Name = worker.NodeName, Time = worker.LastUpdateTime });
            }
            if (running.Count > 0 && !workers.Any(x => _nodeService.GetState(x) == NodeState.Running))
            {
                items.Insert(0, new { Kind = "no-worker", Count = running.Count });
            }
            else if (running.Count > 0)
            {
                //Tasks that will not run because none of their nodes works
                var working = workers.Where(x => _nodeService.GetState(x) == NodeState.Running).Select(x => x.NodeName).ToHashSet();
                var idle = _queryService.QueryTasksWithoutWorker(working).ToList();
                if (idle.Count > 0) items.Insert(0, new { Kind = "task-no-worker", Count = idle.Count, idle[0].Id, idle[0].Title });
            }

            var broken = running.Where(x => failures.TryGetValue(x.Id, out var f) && f.LastTime >= now.Date.AddDays(-1))
                .OrderByDescending(x => failures[x.Id].LastTime).ToList();
            var first = broken.Take(AttentionTasks).Select(x => (object)new
            {
                Kind = "task-failed",
                x.Id,
                x.Title,
                Time = failures[x.Id].LastTime,
                Today = failedToday.GetValueOrDefault(x.Id),
                NextRun = TaskViews.NextRun(x, now),
                Error = _queryService.QueryLastError(x.Id, failures[x.Id].LastTime)?.Message
            }).ToList();
            items.InsertRange(0, first);
            if (broken.Count > AttentionTasks) items.Add(new { Kind = "more-failed", Count = broken.Count - AttentionTasks });

            var missed = _queryService.QueryMissed(now.AddDays(-1));
            var late = running.Where(x => missed.ContainsKey(x.Id)).OrderByDescending(x => missed[x.Id]).ToList();
            if (late.Count > 0) items.Add(new { Kind = "task-missed", Count = late.Count, late[0].Id, late[0].Title, Time = missed[late[0].Id] });

            int delayed = _queryService.CountDelayedFailed(now.AddDays(-1));
            if (delayed > 0) items.Add(new { Kind = "delayed-failed", Count = delayed });
            return items;
        }
    }
}
