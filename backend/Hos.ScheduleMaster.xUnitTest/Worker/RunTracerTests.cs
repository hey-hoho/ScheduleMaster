using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.EntityFrameworkCore;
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

        private readonly RunStatistics _statistics = new RunStatistics();

        public RunTracerTests()
        {
            ConfigurationCache.RootServiceProvider = _database.CreateServiceProvider();
            ConfigurationCache.SetNode(new ServerNodeEntity { NodeName = "worker-a", NodeType = "worker", AccessProtocol = "http", Host = "worker-a:30001" });
        }

        public void Dispose() => _database.Dispose();

        private TraceStatisticsEntity Saved() => _database.Query(db => db.TraceStatisticss.SingleOrDefault(x => x.DateNum == _today));

        private TraceStatisticsEntity Today()
        {
            _statistics.Flush().Wait();
            return Saved();
        }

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

            var traceId = await Begin(new RunTracer(db, _statistics));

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

            await new RunTracer(db, _statistics).Begin(byTask, Guid.NewGuid().ToString(), new RunTrigger(ScheduleTriggerType.Task, new string('a', 120), from));
            await new RunTracer(db, _statistics).Begin(byUser, Guid.NewGuid().ToString(), new RunTrigger(ScheduleTriggerType.Manual, "admin"));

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

            await Begin(new RunTracer(db, _statistics));
            await Begin(new RunTracer(db, _statistics));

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
            var tracer = new RunTracer(db, _statistics);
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

            Assert.Equal(0, await new RunTracer(db, _statistics).Complete(ScheduleRunResult.Success));

            Assert.Null(Today());
        }

        [Fact]
        public async Task SeveralRuns_AddUp()
        {
            using var db = _database.CreateContext();
            var results = new[] { ScheduleRunResult.Success, ScheduleRunResult.Success, ScheduleRunResult.Failed };

            foreach (var result in results)
            {
                var tracer = new RunTracer(db, _statistics);
                await Begin(tracer);
                await tracer.Complete(result);
            }
            await Begin(new RunTracer(db, _statistics));

            var stat = Today();
            Assert.Equal((2, 1, 1), (stat.Success, stat.Fail, stat.Other));
            Assert.Equal(4, _database.Query(x => x.ScheduleTraces.Count()));
        }

        [Fact]
        public async Task Runs_AreWrittenTogether_NotOneByOne()
        {
            using var db = _database.CreateContext();
            await Begin(new RunTracer(db, _statistics));
            Assert.Null(Saved());

            await _statistics.Flush();
            var written = Saved().LastUpdateTime;
            await _statistics.Flush();

            Assert.Equal(1, Saved().Other);
            Assert.Equal(written, Saved().LastUpdateTime);
        }

        [Fact]
        public async Task Flush_DatabaseDown_KeepsTheCountsForTheNextTime()
        {
            var day = DateTime.Today;
            _statistics.Begin(day);
            _statistics.Complete(day, ScheduleRunResult.Success);
            using var gone = new TestDatabase();
            gone.Query(db => db.Database.ExecuteSqlRaw("DROP TABLE tracestatistics"));
            ConfigurationCache.RootServiceProvider = gone.CreateServiceProvider();
            await Assert.ThrowsAnyAsync<Exception>(() => _statistics.Flush());
            _statistics.Begin(day);

            ConfigurationCache.RootServiceProvider = _database.CreateServiceProvider();

            var stat = Today();
            Assert.Equal((1, 0, 1), (stat.Success, stat.Fail, stat.Other));
        }

        [Fact]
        public async Task SeveralNodes_CountInTheSameRow()
        {
            var nodes = Enumerable.Range(0, 4).Select(_ => new RunStatistics()).ToList();
            await Task.WhenAll(nodes.Select(node => Task.Run(async () =>
            {
                for (int i = 0; i < 250; i++)
                {
                    node.Begin(DateTime.Today);
                    node.Complete(DateTime.Today, i % 5 == 0 ? ScheduleRunResult.Failed : ScheduleRunResult.Success);
                }
                await Task.Yield();
            })));
            foreach (var node in nodes) await node.Flush();

            Assert.Equal((800, 200, 0), (Saved().Success, Saved().Fail, Saved().Other));
        }

        [Fact]
        public async Task RunOverMidnight_CountsForTheDayItBegan()
        {
            var yesterday = DateTime.Today.AddDays(-1);
            _statistics.Begin(yesterday);
            await _statistics.Flush();
            _statistics.Complete(yesterday, ScheduleRunResult.Success);
            _statistics.Begin(DateTime.Today);

            Assert.Equal((0, 0, 1), (Today().Success, Today().Fail, Today().Other));
            Assert.Equal((1, 0), _database.Query(db => db.TraceStatisticss.Where(x => x.DateNum != _today).Select(x => new { x.Success, x.Other }).AsEnumerable().Select(x => (x.Success, x.Other)).Single()));
        }
    }
}
