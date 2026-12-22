using System;
using System.Collections.Generic;

namespace Hos.ScheduleMaster.Core.Dto
{
    /// <summary>
    /// Filters of the task list in the console
    /// </summary>
    public class TaskListQuery
    {
        /// <summary>
        /// all, failed, running, paused or stopped
        /// </summary>
        public string Tab { get; set; }

        public string Title { get; set; }

        public string Worker { get; set; }

        /// <summary>
        /// Only tasks guarded by this user
        /// </summary>
        public int? KeeperId { get; set; }

        public int Page { get; set; } = 1;

        public int Size { get; set; } = 10;
    }

    /// <summary>
    /// A row of the task list in the console
    /// </summary>
    public class TaskListItem
    {
        public Guid Id { get; set; }

        public string Title { get; set; }

        public int MetaType { get; set; }

        public bool RunLoop { get; set; }

        public string CronExpression { get; set; }

        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        /// <summary>
        /// End of the last successful run (the worker writes it only after a success)
        /// </summary>
        public DateTime? LastRunTime { get; set; }

        public DateTime? NextRunTime { get; set; }

        public int TotalRunCount { get; set; }

        public int Status { get; set; }

        public DateTime CreateTime { get; set; }

        public List<string> Executors { get; set; } = new List<string>();
    }

    /// <summary>
    /// Number of tasks behind each tab of the task list
    /// </summary>
    public class TaskTabCounts
    {
        public int All { get; set; }

        public int Failed { get; set; }

        public int Running { get; set; }

        public int Paused { get; set; }

        public int Stopped { get; set; }
    }

    public class TaskListPage
    {
        public int Total { get; set; }

        public List<TaskListItem> Rows { get; set; } = new List<TaskListItem>();

        public TaskTabCounts Counts { get; set; } = new TaskTabCounts();

        /// <summary>
        /// Failures since the last success, for the tasks on this page
        /// </summary>
        public Dictionary<Guid, TaskFailure> Failures { get; set; } = new Dictionary<Guid, TaskFailure>();
    }

    /// <summary>
    /// Failed runs of a task since its last success
    /// </summary>
    public class TaskFailure
    {
        public Guid ScheduleId { get; set; }

        public DateTime LastTime { get; set; }

        public int Count { get; set; }
    }

    /// <summary>
    /// Runs of a task that started within the same minute and ended with the same result
    /// </summary>
    public class RunMinute
    {
        public Guid ScheduleId { get; set; }

        public int Hour { get; set; }

        public int Minute { get; set; }

        public int Result { get; set; }

        public int Count { get; set; }

        public DateTime LastTime { get; set; }
    }

    /// <summary>
    /// Filters of the delayed task list in the console
    /// </summary>
    public class DelayedListQuery
    {
        public int? Status { get; set; }

        public string Topic { get; set; }

        public string ContentKey { get; set; }

        public string Worker { get; set; }

        public DateTime? From { get; set; }

        public DateTime? To { get; set; }

        public int Page { get; set; } = 1;

        public int Size { get; set; } = 10;
    }

    public class DelayedListPage
    {
        public int Total { get; set; }

        public List<ScheduleDelayedInfo> Rows { get; set; } = new List<ScheduleDelayedInfo>();

        /// <summary>
        /// Number of tasks by status, ignoring the status filter
        /// </summary>
        public Dictionary<int, int> Counts { get; set; } = new Dictionary<int, int>();
    }

    /// <summary>
    /// A page of a table that is too large to count in full
    /// </summary>
    public class BoundedPage<T>
    {
        public List<T> Rows { get; set; } = new List<T>();

        /// <summary>
        /// Number of matching rows, at most the count limit
        /// </summary>
        public int Total { get; set; }

        /// <summary>
        /// There are more matching rows than Total
        /// </summary>
        public bool More { get; set; }
    }
}
