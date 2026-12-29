using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;

namespace Hos.ScheduleMaster.Core.Interface
{
    /// <summary>
    /// Read-only queries behind the pages of the console
    /// </summary>
    public interface IConsoleQueryService
    {
        /// <summary>
        /// Get a page of tasks: tasks whose last run failed come first, then running, paused and stopped ones
        /// </summary>
        TaskListPage QueryTasks(TaskListQuery query);

        /// <summary>
        /// Get the failed runs since the last success, for every task whose last run failed
        /// </summary>
        /// <param name="scheduleId">Only this task when given</param>
        Dictionary<Guid, TaskFailure> QueryFailures(Guid? scheduleId = null);

        /// <summary>
        /// Get today's runs of the given tasks, grouped by start minute and result
        /// </summary>
        List<RunMinute> QueryRunsToday(ICollection<Guid> scheduleIds);

        /// <summary>
        /// Get the tasks that failed today with the number of failures
        /// </summary>
        Dictionary<Guid, int> QueryFailedToday();

        /// <summary>
        /// Get the tasks that missed a planned run since a time, with the last one missed
        /// </summary>
        Dictionary<Guid, DateTime> QueryMissed(DateTime since);

        /// <summary>
        /// Get the message of the last error log of a task
        /// </summary>
        SystemLogEntity QueryLastError(Guid scheduleId, DateTime since);

        /// <summary>
        /// Count the runs in progress on each node
        /// </summary>
        Dictionary<string, int> QueryBusyCounts();

        /// <summary>
        /// Count the started tasks that each node has to run, paused ones included
        /// </summary>
        Dictionary<string, int> QueryTaskCounts();

        /// <summary>
        /// Get the running tasks that none of the given workers can run
        /// </summary>
        List<TaskListItem> QueryTasksWithoutWorker(ICollection<string> workers);

        /// <summary>
        /// Get a page of run records, newest first
        /// </summary>
        BoundedPage<ScheduleTraceEntity> QueryTraces(Guid scheduleId, int? result, DateTime? from, DateTime? to, int page, int size);

        /// <summary>
        /// Get those of the given tasks that have not been deleted
        /// </summary>
        HashSet<Guid> QueryExistingTasks(ICollection<Guid> ids);

        /// <summary>
        /// Get the logs of a run in the order they were written
        /// </summary>
        List<SystemLogEntity> QueryTraceLogs(Guid scheduleId, Guid traceId, int limit);

        /// <summary>
        /// Get a page of logs, newest first
        /// </summary>
        BoundedPage<SystemLogEntity> QueryLogs(Guid? scheduleId, int? category, DateTime? from, DateTime? to, int page, int size);

        /// <summary>
        /// Get a page of delayed tasks, newest first
        /// </summary>
        DelayedListPage QueryDelayed(DelayedListQuery query);

        /// <summary>
        /// Get the ready delayed tasks that are due between two times
        /// </summary>
        /// <param name="absolute">Due at the absolute time instead of the creation time plus the delay</param>
        List<ScheduleDelayedEntity> QueryDelayedDue(DateTime from, DateTime to, bool absolute, int limit);

        /// <summary>
        /// Count the delayed tasks that gave up since the given time
        /// </summary>
        int CountDelayedFailed(DateTime since);

        /// <summary>
        /// Get the logs of a delayed task in the order they were written
        /// </summary>
        List<SystemLogEntity> QueryDelayedLogs(Guid id, int limit);
    }
}
