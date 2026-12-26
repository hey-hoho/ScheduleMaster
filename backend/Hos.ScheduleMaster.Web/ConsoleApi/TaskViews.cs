using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    /// <summary>
    /// When a task ran and will run today, in slots of <see cref="TaskViews.SlotMinutes"/> minutes counted from midnight
    /// </summary>
    public class TaskToday
    {
        public List<int> Done { get; set; } = new List<int>();

        public List<int> Failed { get; set; } = new List<int>();

        public List<int> Missed { get; set; } = new List<int>();

        public List<int> Pending { get; set; } = new List<int>();

        public int FailedCount { get; set; }
    }

    public class TaskView
    {
        public Guid Id { get; set; }

        public string Title { get; set; }

        public int MetaType { get; set; }

        public bool RunLoop { get; set; }

        public string Cron { get; set; }

        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        public int Status { get; set; }

        public int RunCount { get; set; }

        public List<string> Workers { get; set; }

        /// <summary>
        /// The last run that has ended: its start time, or its end time when it is older than today and succeeded
        /// </summary>
        public DateTime? LastRun { get; set; }

        /// <summary>
        /// Result of the last run, see ScheduleRunResult
        /// </summary>
        public int? LastResult { get; set; }

        public DateTime? NextRun { get; set; }

        public TaskToday Today { get; set; }
    }

    public static class TaskViews
    {
        public const int SlotMinutes = 5;

        public static TaskView Create(TaskListItem task, TaskFailure failure, IEnumerable<RunMinute> runs, DateTime now)
        {
            var view = new TaskView
            {
                Id = task.Id,
                Title = task.Title,
                MetaType = task.MetaType,
                RunLoop = task.RunLoop,
                Cron = task.CronExpression,
                StartDate = task.StartDate,
                EndDate = task.EndDate,
                Status = task.Status,
                RunCount = task.TotalRunCount,
                Workers = task.Executors,
                NextRun = NextRun(task, now),
                Today = Today(task, runs, now)
            };

            //A missed run did not take place, so it says nothing about how the task last went
            var last = runs.Where(x => x.Result != (int)ScheduleRunResult.Null && x.Result != (int)ScheduleRunResult.Missed).MaxBy(x => x.LastTime);
            if (last != null)
            {
                view.LastRun = last.LastTime;
                view.LastResult = last.Result;
            }
            else if (failure != null)
            {
                view.LastRun = failure.LastTime;
                view.LastResult = (int)ScheduleRunResult.Failed;
            }
            else if (task.LastRunTime.HasValue)
            {
                view.LastRun = task.LastRunTime;
                view.LastResult = (int)ScheduleRunResult.Success;
            }
            return view;
        }

        /// <summary>
        /// The worker saves the next run time only after a success, so work it out from the cron expression
        /// </summary>
        public static DateTime? NextRun(TaskListItem task, DateTime now)
        {
            if (task.Status != (int)ScheduleStatus.Running) return null;
            if (!task.RunLoop)
            {
                return task.StartDate > now ? task.StartDate : task.NextRunTime > now ? task.NextRunTime : null;
            }
            var next = CronPlan.Parse(task.CronExpression)?.Next(From(task, now));
            return next.HasValue && task.EndDate.HasValue && next > task.EndDate ? null : next;
        }

        private static TaskToday Today(TaskListItem task, IEnumerable<RunMinute> runs, DateTime now)
        {
            static List<int> Slots(IEnumerable<RunMinute> source) => source.Select(x => (x.Hour * 60 + x.Minute) / SlotMinutes).Distinct().OrderBy(x => x).ToList();
            var failed = runs.Where(x => x.Result == (int)ScheduleRunResult.Failed).ToList();
            var today = new TaskToday
            {
                Failed = Slots(failed),
                FailedCount = failed.Sum(x => x.Count),
                Missed = Slots(runs.Where(x => x.Result == (int)ScheduleRunResult.Missed)),
                Done = Slots(runs.Where(x => x.Result != (int)ScheduleRunResult.Failed && x.Result != (int)ScheduleRunResult.Missed))
            };
            if (task.Status == (int)ScheduleStatus.Running)
            {
                var (from, to) = Window(task, now);
                if (task.RunLoop)
                {
                    today.Pending = CronPlan.Parse(task.CronExpression)?.Slots(from, to, SlotMinutes) ?? new List<int>();
                }
                else if (NextRun(task, now) is DateTime once && once < to)
                {
                    today.Pending.Add((int)once.TimeOfDay.TotalMinutes / SlotMinutes);
                }
            }
            return today;
        }

        /// <summary>
        /// Number of runs left until midnight
        /// </summary>
        public static int PendingToday(TaskListItem task, DateTime now)
        {
            if (task.Status != (int)ScheduleStatus.Running) return 0;
            var (from, to) = Window(task, now);
            if (!task.RunLoop)
            {
                return NextRun(task, now) < to ? 1 : 0;
            }
            return CronPlan.Parse(task.CronExpression)?.CountInDay(from, to) ?? 0;
        }

        private static (DateTime from, DateTime to) Window(TaskListItem task, DateTime now)
        {
            var midnight = now.Date.AddDays(1);
            return (From(task, now), task.EndDate.HasValue && task.EndDate < midnight ? task.EndDate.Value : midnight);
        }

        /// <summary>
        /// Runs are looked up strictly after this time; a run at the start time itself counts
        /// </summary>
        private static DateTime From(TaskListItem task, DateTime now)
        {
            return task.StartDate > now ? task.StartDate.Value.AddSeconds(-1) : now;
        }
    }
}
