using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Web.ConsoleApi;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.ConsoleApi
{
    public class TaskViewsTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 22, 14, 32, 0);

        private static TaskListItem Task(string cron = "0 0 * * * ?", ScheduleStatus status = ScheduleStatus.Running) => new TaskListItem
        {
            Id = Guid.NewGuid(),
            RunLoop = cron != null,
            CronExpression = cron,
            Status = (int)status,
            StartDate = Now.AddDays(-10)
        };

        private static RunMinute Run(int hour, int minute, ScheduleRunResult result, int count = 1) => new RunMinute
        {
            Hour = hour,
            Minute = minute,
            Result = (int)result,
            Count = count,
            LastTime = Now.Date.AddHours(hour).AddMinutes(minute)
        };

        [Fact]
        public void Create_SplitsTheDayIntoDoneFailedAndPending()
        {
            var view = TaskViews.Create(Task(), null, new[] { Run(13, 0, ScheduleRunResult.Success), Run(14, 0, ScheduleRunResult.Failed, 2) }, Now);

            Assert.Equal(new[] { 13 * 12 }, view.Today.Done);
            Assert.Equal(new[] { 14 * 12 }, view.Today.Failed);
            Assert.Equal(2, view.Today.FailedCount);
            Assert.Equal(Enumerable.Range(15, 9).Select(x => x * 12), view.Today.Pending);
            Assert.Equal(Now.Date.AddHours(14), view.LastRun);
            Assert.Equal((int)ScheduleRunResult.Failed, view.LastResult);
            Assert.Equal(Now.Date.AddHours(15), view.NextRun);
        }

        [Fact]
        public void Create_RunInProgress_IsNotTheLastRun()
        {
            var view = TaskViews.Create(Task(), null, new[] { Run(13, 0, ScheduleRunResult.Success), Run(14, 30, ScheduleRunResult.Null) }, Now);

            Assert.Equal(Now.Date.AddHours(13), view.LastRun);
        }

        [Fact]
        public void Create_MissedRun_IsShownButIsNotTheLastRun()
        {
            var view = TaskViews.Create(Task(), null, new[] { Run(13, 0, ScheduleRunResult.Failed), Run(14, 0, ScheduleRunResult.Missed) }, Now);

            Assert.Equal(new[] { 14 * 12 }, view.Today.Missed);
            Assert.Empty(view.Today.Done);
            Assert.Equal((Now.Date.AddHours(13), (int)ScheduleRunResult.Failed), (view.LastRun, view.LastResult));
        }

        [Fact]
        public void Create_NothingToday_FallsBackToTheFailureAndThenToTheLastSuccess()
        {
            var task = Task();
            task.LastRunTime = Now.AddDays(-3);

            var ok = TaskViews.Create(task, null, Array.Empty<RunMinute>(), Now);
            var broken = TaskViews.Create(task, new TaskFailure { LastTime = Now.AddDays(-2), Count = 1 }, Array.Empty<RunMinute>(), Now);

            Assert.Equal((Now.AddDays(-3), (int)ScheduleRunResult.Success), (ok.LastRun.Value, ok.LastResult.Value));
            Assert.Equal((Now.AddDays(-2), (int)ScheduleRunResult.Failed), (broken.LastRun.Value, broken.LastResult.Value));
        }

        [Fact]
        public void NextRun_IgnoresTheSavedTime_WhichIsOutOfDateAfterAFailure()
        {
            var task = Task();
            task.NextRunTime = Now.AddHours(-5);

            Assert.Equal(Now.Date.AddHours(15), TaskViews.NextRun(task, Now));
        }

        [Theory]
        [InlineData(ScheduleStatus.Paused)]
        [InlineData(ScheduleStatus.Stop)]
        public void NextRun_TaskDoesNotRun_IsNull(ScheduleStatus status)
        {
            var task = Task(status: status);

            Assert.Null(TaskViews.NextRun(task, Now));
            Assert.Equal(0, TaskViews.PendingToday(task, Now));
            Assert.Empty(TaskViews.Create(task, null, Array.Empty<RunMinute>(), Now).Today.Pending);
        }

        [Fact]
        public void NextRun_StaysWithinTheStartAndStopTimes()
        {
            var later = Task();
            later.StartDate = Now.Date.AddHours(20);
            var ending = Task();
            ending.EndDate = Now.Date.AddHours(14).AddMinutes(50);

            Assert.Equal(Now.Date.AddHours(20), TaskViews.NextRun(later, Now));
            Assert.Equal(4, TaskViews.PendingToday(later, Now));
            Assert.Null(TaskViews.NextRun(ending, Now));
            Assert.Equal(0, TaskViews.PendingToday(ending, Now));
        }

        [Fact]
        public void NextRun_TaskThatRunsOnce_IsItsStartTimeUntilItHasRun()
        {
            var task = Task(cron: null);
            task.StartDate = Now.Date.AddHours(23);

            Assert.Equal(task.StartDate, TaskViews.NextRun(task, Now));
            Assert.Equal(1, TaskViews.PendingToday(task, Now));
            Assert.Equal(new[] { 23 * 12 }, TaskViews.Create(task, null, Array.Empty<RunMinute>(), Now).Today.Pending);

            task.StartDate = Now.AddHours(-1);
            Assert.Null(TaskViews.NextRun(task, Now));
            Assert.Equal(0, TaskViews.PendingToday(task, Now));
        }
    }
}
