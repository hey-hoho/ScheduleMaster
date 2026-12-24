using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// Run traces and the daily statistics shown on the home page
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class RunTracerTests : IDisposable
    {
        private readonly TestDatabase _database = new TestDatabase();
        private readonly int _today = Convert.ToInt32(DateTime.Today.ToString("yyyyMMdd"));

        public RunTracerTests()
        {
            ConfigurationCache.SetNode(new ServerNodeEntity { NodeName = "worker-a", NodeType = "worker", AccessProtocol = "http", Host = "worker-a:30001" });
        }

        public void Dispose() => _database.Dispose();

        private TraceStatisticsEntity Today() => _database.Query(db => db.TraceStatisticss.SingleOrDefault(x => x.DateNum == _today));

        private ScheduleTraceEntity Trace(Guid id) => _database.Query(db => db.ScheduleTraces.Single(x => x.TraceId == id));

        private async Task<Guid> Begin(RunTracer tracer)
        {
            var traceId = Guid.NewGuid();
            await tracer.Begin(traceId, Guid.NewGuid().ToString(), new RunTrigger(ScheduleTriggerType.Plan));
            return traceId;
        }

        [Fact]
        public async Task Begin_RecordsARunningTraceAndCreatesTodaysStatistics()
        {
            using var db = _database.CreateContext();

            var traceId = await Begin(new RunTracer(db));

            var trace = Trace(traceId);
            Assert.Equal("worker-a", trace.Node);
            Assert.Equal((int)ScheduleRunResult.Null, trace.Result);
            var stat = Today();
            Assert.Equal(1, stat.Other);
            Assert.Equal(0, stat.Success + stat.Fail);
            Assert.Equal(DateTime.Today.ToTimeStamp(), stat.DateStamp);
        }

        [Fact]
        public async Task Begin_RecordsWhatStartedTheRun()
        {
            using var db = _database.CreateContext();
            var (byTask, byUser, from) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

            await new RunTracer(db).Begin(byTask, Guid.NewGuid().ToString(), new RunTrigger(ScheduleTriggerType.Task, new string('a', 120), from));
            await new RunTracer(db).Begin(byUser, Guid.NewGuid().ToString(), new RunTrigger(ScheduleTriggerType.Manual, "admin"));

            var trace = Trace(byTask);
            Assert.Equal(((int)ScheduleTriggerType.Task, new string('a', 100), from), (trace.TriggerType, trace.TriggerName, trace.TriggerId.Value));
            trace = Trace(byUser);
            Assert.Equal(((int)ScheduleTriggerType.Manual, "admin", null), (trace.TriggerType, trace.TriggerName, trace.TriggerId));
        }

        [Fact]
        public async Task Begin_WhenTodaysStatisticsExist_IncrementsThem()
        {
            _database.Seed(new TraceStatisticsEntity { DateNum = _today, DateStamp = DateTime.Today.ToTimeStamp(), Success = 4, Fail = 1, Other = 0, LastUpdateTime = DateTime.Now });
            using var db = _database.CreateContext();

            await Begin(new RunTracer(db));
            await Begin(new RunTracer(db));

            var stat = Today();
            Assert.Equal(2, stat.Other);
            Assert.Equal(4, stat.Success);
        }

        [Theory]
        [InlineData(ScheduleRunResult.Success, 1, 0, 0)]
        [InlineData(ScheduleRunResult.Failed, 0, 1, 0)]
        [InlineData(ScheduleRunResult.Conflict, 0, 0, 1)]
        public async Task Complete_UpdatesTheTraceAndMovesTheCount(ScheduleRunResult result, int success, int fail, int other)
        {
            using var db = _database.CreateContext();
            var tracer = new RunTracer(db);
            var traceId = await Begin(tracer);

            double elapsed = await tracer.Complete(result);

            Assert.True(elapsed >= 0);
            var trace = Trace(traceId);
            Assert.Equal((int)result, trace.Result);
            Assert.True(trace.EndTime >= trace.StartTime);
            var stat = Today();
            Assert.Equal((success, fail, other), (stat.Success, stat.Fail, stat.Other));
        }

        [Fact]
        public async Task Complete_WithoutBegin_DoesNothing()
        {
            using var db = _database.CreateContext();

            Assert.Equal(0, await new RunTracer(db).Complete(ScheduleRunResult.Success));

            Assert.Null(Today());
        }

        [Fact]
        public async Task SeveralRuns_AddUp()
        {
            using var db = _database.CreateContext();
            var results = new[] { ScheduleRunResult.Success, ScheduleRunResult.Success, ScheduleRunResult.Failed };

            foreach (var result in results)
            {
                var tracer = new RunTracer(db);
                await Begin(tracer);
                await tracer.Complete(result);
            }
            await Begin(new RunTracer(db));

            var stat = Today();
            Assert.Equal((2, 1, 1), (stat.Success, stat.Fail, stat.Other));
            Assert.Equal(4, _database.Query(x => x.ScheduleTraces.Count()));
        }
    }
}
