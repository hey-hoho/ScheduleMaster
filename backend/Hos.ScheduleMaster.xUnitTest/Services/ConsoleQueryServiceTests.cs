using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Services
{
    public class ConsoleQueryServiceTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices();

        public void Dispose() => _m.Dispose();

        private Guid AddTrace(Guid scheduleId, DateTime start, ScheduleRunResult result, string node = "w1")
        {
            var trace = new ScheduleTraceEntity { TraceId = Guid.NewGuid(), ScheduleId = scheduleId, Node = node, StartTime = start, EndTime = start, Result = (int)result };
            _m.Database.Seed(trace);
            return trace.TraceId;
        }

        private ScheduleEntity AddTask(string title, ScheduleStatus status, DateTime? lastSuccess = null, int createdMinutesAgo = 0, params string[] executors)
        {
            var task = MasterServices.NewSchedule(title);
            task.Status = (int)status;
            task.LastRunTime = lastSuccess;
            task.CreateTime = DateTime.Now.AddMinutes(-createdMinutesAgo);
            _m.Database.Seed(new object[] { task }.Concat(executors.Select(x => new ScheduleExecutorEntity { ScheduleId = task.Id, WorkerName = x })).ToArray());
            return task;
        }

        [Fact]
        public void QueryFailures_ListsTasksWhoseLastRunFailed()
        {
            var now = DateTime.Now;
            var recovered = AddTask("recovered", ScheduleStatus.Running, now.AddMinutes(-1));
            var broken = AddTask("broken", ScheduleStatus.Running, now.AddHours(-1));
            var never = AddTask("never ok", ScheduleStatus.Stop);
            var deleted = AddTask("deleted", ScheduleStatus.Deleted);
            AddTrace(recovered.Id, now.AddMinutes(-5), ScheduleRunResult.Failed);
            AddTrace(broken.Id, now.AddMinutes(-20), ScheduleRunResult.Failed);
            AddTrace(broken.Id, now.AddMinutes(-10), ScheduleRunResult.Failed);
            AddTrace(broken.Id, now.AddMinutes(-90), ScheduleRunResult.Failed);
            AddTrace(broken.Id, now.AddMinutes(-2), ScheduleRunResult.Conflict);
            AddTrace(never.Id, now.AddDays(-3), ScheduleRunResult.Failed);
            AddTrace(deleted.Id, now, ScheduleRunResult.Failed);

            var failures = _m.Queries.QueryFailures();

            Assert.Equal(new[] { broken.Id, never.Id }.Order(), failures.Keys.Order());
            Assert.Equal(2, failures[broken.Id].Count);
            Assert.Equal(now.AddMinutes(-10), failures[broken.Id].LastTime);
            Assert.Equal(new[] { never.Id }, _m.Queries.QueryFailures(never.Id).Keys);
            Assert.Empty(_m.Queries.QueryFailures(recovered.Id));
        }

        [Fact]
        public void QueryTasks_OrdersFailedThenRunningPausedStopped_AndCountsTheTabs()
        {
            AddTask("stopped", ScheduleStatus.Stop);
            AddTask("paused", ScheduleStatus.Paused);
            AddTask("running old", ScheduleStatus.Running, DateTime.Now, 10);
            AddTask("running new", ScheduleStatus.Running, DateTime.Now, 5);
            AddTask("deleted", ScheduleStatus.Deleted);
            var broken = AddTask("broken", ScheduleStatus.Stop, createdMinutesAgo: 60);
            AddTrace(broken.Id, DateTime.Now, ScheduleRunResult.Failed);

            var page = _m.Queries.QueryTasks(new TaskListQuery());

            Assert.Equal(new[] { "broken", "running new", "running old", "paused", "stopped" }, page.Rows.Select(x => x.Title));
            Assert.Equal((5, 1, 2, 1, 2), (page.Counts.All, page.Counts.Failed, page.Counts.Running, page.Counts.Paused, page.Counts.Stopped));
            Assert.Equal(new[] { broken.Id }, page.Failures.Keys);

            var second = _m.Queries.QueryTasks(new TaskListQuery { Page = 2, Size = 2 });
            Assert.Equal(new[] { "running old", "paused" }, second.Rows.Select(x => x.Title));
            Assert.Equal(5, second.Total);
        }

        [Theory]
        [InlineData("failed", new[] { "a" })]
        [InlineData("running", new[] { "a", "b" })]
        [InlineData("paused", new string[0])]
        [InlineData("stopped", new[] { "c" })]
        public void QueryTasks_FiltersByTab(string tab, string[] expected)
        {
            var a = AddTask("a", ScheduleStatus.Running, createdMinutesAgo: 1);
            AddTask("b", ScheduleStatus.Running, createdMinutesAgo: 2);
            AddTask("c", ScheduleStatus.Stop);
            AddTrace(a.Id, DateTime.Now, ScheduleRunResult.Failed);

            var page = _m.Queries.QueryTasks(new TaskListQuery { Tab = tab });

            Assert.Equal(expected, page.Rows.Select(x => x.Title));
            Assert.Equal(expected.Length, page.Total);
            //The tabs keep their numbers whichever one is open
            Assert.Equal(3, page.Counts.All);
        }

        [Fact]
        public void QueryTasks_FiltersByTitleWorkerAndKeeperTogether()
        {
            var a = AddTask("order close", ScheduleStatus.Stop, executors: new[] { "w2", "w1" });
            var b = AddTask("order sync", ScheduleStatus.Stop, executors: new[] { "w2" });
            var c = AddTask("stock", ScheduleStatus.Stop, executors: new[] { "w1" });
            _m.Database.Seed(new[] { a, b, c }.Select(x => (object)new ScheduleKeeperEntity { ScheduleId = x.Id, UserId = 7 }).ToArray());

            var page = _m.Queries.QueryTasks(new TaskListQuery { Title = " order ", Worker = "w1", KeeperId = 7 });

            Assert.Equal("order close", Assert.Single(page.Rows).Title);
            Assert.Equal(new[] { "w1", "w2" }, page.Rows[0].Executors);
            Assert.Equal(1, page.Counts.All);
            Assert.Empty(_m.Queries.QueryTasks(new TaskListQuery { KeeperId = 8 }).Rows);
        }

        [Fact]
        public void QueryRunsToday_GroupsByMinuteAndResult()
        {
            var id = Guid.NewGuid();
            var today = DateTime.Today;
            AddTrace(id, today.AddHours(1).AddSeconds(5), ScheduleRunResult.Success);
            AddTrace(id, today.AddHours(1).AddSeconds(50), ScheduleRunResult.Success);
            AddTrace(id, today.AddHours(1).AddSeconds(55), ScheduleRunResult.Failed);
            AddTrace(id, today.AddMinutes(-1), ScheduleRunResult.Success);
            AddTrace(Guid.NewGuid(), today.AddHours(1), ScheduleRunResult.Success);

            var runs = _m.Queries.QueryRunsToday(new[] { id }).OrderBy(x => x.Result).ToList();

            Assert.Equal(new[] { (1, 0, 1, 2), (1, 0, 2, 1) }, runs.Select(x => (x.Hour, x.Minute, x.Result, x.Count)));
            Assert.Equal(today.AddHours(1).AddSeconds(50), runs[0].LastTime);
            Assert.Empty(_m.Queries.QueryRunsToday(new List<Guid>()));
        }

        [Fact]
        public void QueryBusyCounts_LeavesOutRunsThatANodeNeverFinished()
        {
            var now = DateTime.Now;
            Guid running = Guid.NewGuid(), other = Guid.NewGuid(), crashed = Guid.NewGuid();
            AddTrace(running, now.AddMinutes(-9), ScheduleRunResult.Success);
            AddTrace(running, now.AddMinutes(-1), ScheduleRunResult.Null);
            AddTrace(other, now.AddMinutes(-2), ScheduleRunResult.Null);
            AddTrace(other, now.AddMinutes(-1), ScheduleRunResult.Missed, "w2");
            //This run was cut off by a crash; the task has run again since then
            AddTrace(crashed, now.AddMinutes(-30), ScheduleRunResult.Null);
            AddTrace(crashed, now.AddMinutes(-3), ScheduleRunResult.Success, "w2");
            AddTrace(Guid.NewGuid(), now.AddDays(-2), ScheduleRunResult.Null);

            Assert.Equal(new Dictionary<string, int> { ["w1"] = 2 }, _m.Queries.QueryBusyCounts());
        }

        [Fact]
        public void QueryTaskCounts_CountsStartedTasksOfEachNode()
        {
            AddTask("both", ScheduleStatus.Running, null, 0, "w1", "w2");
            AddTask("paused", ScheduleStatus.Paused, null, 0, "w1");
            AddTask("stopped", ScheduleStatus.Stop, null, 0, "w1");
            AddTask("deleted", ScheduleStatus.Deleted, null, 0, "w3");
            //Delayed tasks use the same table
            _m.Database.Seed(new ScheduleExecutorEntity { ScheduleId = Guid.NewGuid(), WorkerName = "w1" });

            Assert.Equal(new Dictionary<string, int> { ["w1"] = 2, ["w2"] = 1 }, _m.Queries.QueryTaskCounts().OrderBy(x => x.Key).ToDictionary());
        }

        [Fact]
        public void QueryMissed_HasTheLastTimeOfEachTask()
        {
            var now = DateTime.Now;
            Guid task = Guid.NewGuid(), old = Guid.NewGuid();
            AddTrace(task, now.AddHours(-3), ScheduleRunResult.Missed);
            AddTrace(task, now.AddHours(-2), ScheduleRunResult.Missed);
            AddTrace(task, now.AddHours(-1), ScheduleRunResult.Failed);
            AddTrace(old, now.AddDays(-2), ScheduleRunResult.Missed);

            Assert.Equal(new Dictionary<Guid, DateTime> { [task] = now.AddHours(-2) }, _m.Queries.QueryMissed(now.AddDays(-1)));
        }

        [Fact]
        public void QueryTraces_FiltersAndPagesNewestFirst()
        {
            var id = Guid.NewGuid();
            var start = DateTime.Today.AddDays(-1);
            var traces = Enumerable.Range(0, 5).Select(i => AddTrace(id, start.AddHours(i), i == 2 ? ScheduleRunResult.Failed : ScheduleRunResult.Success)).ToList();

            var page = _m.Queries.QueryTraces(id, null, null, null, 2, 2);
            var failed = _m.Queries.QueryTraces(id, 2, null, null, 1, 10);
            var range = _m.Queries.QueryTraces(id, null, start.AddHours(1), start.AddHours(3), 1, 10);

            Assert.Equal((5, false), (page.Total, page.More));
            Assert.Equal(new[] { traces[2], traces[1] }, page.Rows.Select(x => x.TraceId));
            Assert.Equal(new[] { traces[2] }, failed.Rows.Select(x => x.TraceId));
            Assert.Equal(new[] { traces[2], traces[1] }, range.Rows.Select(x => x.TraceId));
        }

        [Fact]
        public void QueryDelayed_CountsEveryStatus_AndFilters()
        {
            var now = DateTime.Now;
            Delayed("pay", "SO1", ScheduleDelayStatus.Ready, now.AddMinutes(-3), 60, "w1");
            Delayed("pay", "SO2", ScheduleDelayStatus.Failed, now.AddMinutes(-2), 60, "w2");
            Delayed("cancel", "SO3", ScheduleDelayStatus.Failed, now.AddMinutes(-1), 60, "w1");
            Delayed("pay", "old", ScheduleDelayStatus.Ready, now.AddDays(-9), 60, "w1");

            var page = _m.Queries.QueryDelayed(new DelayedListQuery { From = now.AddDays(-7), Status = (int)ScheduleDelayStatus.Failed });
            var filtered = _m.Queries.QueryDelayed(new DelayedListQuery { Topic = "pay", ContentKey = "SO", Worker = "w1" });

            Assert.Equal(new[] { "SO3", "SO2" }, page.Rows.Select(x => x.ContentKey));
            Assert.Equal(2, page.Total);
            Assert.Equal(new Dictionary<int, int> { [2] = 1, [4] = 2 }, page.Counts);
            Assert.Equal(new[] { "w1" }, page.Rows[0].Executors);
            Assert.Equal("SO1", Assert.Single(filtered.Rows).ContentKey);
        }

        [Fact]
        public void QueryDelayedDue_UsesTheConfiguredTime()
        {
            var now = DateTime.Now;
            Delayed("t", "soon", ScheduleDelayStatus.Ready, now.AddMinutes(-10), 1200, "w1", absolute: now.AddDays(1));
            Delayed("t", "later", ScheduleDelayStatus.Ready, now, 7200, "w1", absolute: now.AddMinutes(5));
            Delayed("t", "done", ScheduleDelayStatus.Successed, now.AddMinutes(-10), 1200, "w1", absolute: now.AddMinutes(5));

            Assert.Equal(new[] { "soon" }, _m.Queries.QueryDelayedDue(now, now.AddHours(1), false, 10).Select(x => x.ContentKey));
            Assert.Equal(new[] { "later" }, _m.Queries.QueryDelayedDue(now, now.AddHours(1), true, 10).Select(x => x.ContentKey));

            //After a reset the saved time counts
            _m.Database.Query(db => { db.ScheduleDelayeds.Single(x => x.ContentKey == "later").DueTime = now.AddMinutes(1); return db.SaveChanges(); });
            Assert.Equal(new[] { "later", "soon" }, _m.Queries.QueryDelayedDue(now, now.AddHours(1), false, 10).Select(x => x.ContentKey));
        }

        private void Delayed(string topic, string key, ScheduleDelayStatus status, DateTime created, int seconds, string worker, DateTime? absolute = null)
        {
            var task = new ScheduleDelayedEntity
            {
                SourceApp = "test",
                Topic = topic,
                ContentKey = key,
                Status = (int)status,
                CreateTime = created,
                DelayTimeSpan = seconds,
                DelayAbsoluteTime = absolute ?? created.AddSeconds(seconds),
                ExecuteTime = status == ScheduleDelayStatus.Failed ? created : null,
                NotifyUrl = "http://localhost",
                NotifyDataType = "application/json",
                NotifyBody = "{}"
            };
            _m.Database.Seed(task, new ScheduleExecutorEntity { ScheduleId = task.Id, WorkerName = worker });
        }

        [Fact]
        public void CountDelayedFailed_CountsRecentFailuresOnly()
        {
            Delayed("t", "new", ScheduleDelayStatus.Failed, DateTime.Now.AddHours(-1), 1, "w1");
            Delayed("t", "old", ScheduleDelayStatus.Failed, DateTime.Now.AddDays(-2), 1, "w1");

            Assert.Equal(1, _m.Queries.CountDelayedFailed(DateTime.Now.AddDays(-1)));
        }

        [Fact]
        public void QueryTasksWithoutWorker_ListsRunningTasksThatNoNodeCanRun()
        {
            AddTask("ok", ScheduleStatus.Running, executors: new[] { "w1", "w2" });
            AddTask("stuck", ScheduleStatus.Running, executors: new[] { "w2" });
            AddTask("stopped", ScheduleStatus.Stop, executors: new[] { "w2" });

            Assert.Equal(new[] { "stuck" }, _m.Queries.QueryTasksWithoutWorker(new[] { "w1" }).Select(x => x.Title));
        }
    }
}
