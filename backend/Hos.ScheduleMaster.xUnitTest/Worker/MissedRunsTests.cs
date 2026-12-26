using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Services.RemoteCaller;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.QuartzHost.HosLock;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Quartz;
using Quartz.Impl.Triggers;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// Planned runs that could not start in time leave a record
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class MissedRunsTests : IAsyncLifetime
    {
        private const string EverySecond = "* * * * * ?";
        private const string Never = "0 0 0 1 1 ? 2099";
        private static readonly RunTrigger ByHand = new RunTrigger(ScheduleTriggerType.Manual, "admin");

        private readonly MasterServices _m = new MasterServices();
        private readonly ScheduleReconciler _tasks;
        private volatile int _slowSeconds = 3;

        public MissedRunsTests()
        {
            LogManager.Flush();
            var lease = new TestLeases(_m.Database).ActAs("w1");
            var services = new ServiceCollection();
            services.AddScoped<SmDbContext>(_ => _m.Database.CreateContext());
            services.AddSingleton(lease);
            services.AddSingleton<RunStatistics>();
            services.AddScoped<RunTracer>();
            services.AddTransient<IHosLock, DatabaseLock>();
            services.AddSingleton<IHttpClientFactory>(new FakeHttpClientFactory(_m.Http));
            services.AddTransient<ScheduleServiceClient>();
            ConfigurationCache.RootServiceProvider = services.BuildServiceProvider();
            _tasks = new ScheduleReconciler(_m.Database.CreateContext, lease, new ManualTime(), NullLogger<ScheduleReconciler>.Instance);
            _m.Http.Responder = _ =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(_slowSeconds));
                return new HttpResponseMessage();
            };
        }

        public Task InitializeAsync() => Task.CompletedTask;

        public async Task DisposeAsync()
        {
            await QuartzManager.Shutdown(true);
            _m.Dispose();
        }

        private static Task Start(int threads, int maxLate = 1)
        {
            (ConfigurationCache.NodeSetting.MaxConcurrency, ConfigurationCache.NodeSetting.MaxLateSeconds) = (threads, maxLate);
            return QuartzManager.InitScheduler();
        }

        private Guid Add(string cron, bool slow = false, params string[] workers)
        {
            var task = MasterServices.NewSchedule();
            (task.MetaType, task.CronExpression, task.Status, task.Generation, task.RunLoop) = ((int)ScheduleMetaType.Http, cron, 1, 1, cron != null);
            _m.Database.Seed(task, new ScheduleLockEntity { ScheduleId = task.Id });
            foreach (var name in workers.DefaultIfEmpty("w1")) _m.Database.Seed(new ScheduleExecutorEntity { ScheduleId = task.Id, WorkerName = name });
            if (slow) _m.Database.Seed(new ScheduleHttpOptionEntity { ScheduleId = task.Id, RequestUrl = "http://slow/", Method = "GET", ContentType = "text/plain" });
            return task.Id;
        }

        private List<ScheduleTraceEntity> Traces(Guid id) => _m.Database.Query(db => db.ScheduleTraces.Where(x => x.ScheduleId == id).OrderBy(x => x.StartTime).ToList());

        private List<ScheduleTraceEntity> Missed(Guid id) => Traces(id).Where(x => x.Result == (int)ScheduleRunResult.Missed).ToList();

        private string LogOf(ScheduleTraceEntity trace)
        {
            LogManager.Flush();
            return _m.Database.Query(db => db.SystemLogs.Single(x => x.TraceId == trace.TraceId && x.ScheduleId == trace.ScheduleId && x.Category == (int)LogCategory.Warn).Message);
        }

        private static async Task Until(Func<bool> condition)
        {
            for (int i = 0; i < 200; i++)
            {
                if (condition()) return;
                await Task.Delay(50);
            }
            Assert.Fail("it did not happen within 10 seconds");
        }

        [Fact]
        public async Task NoFreeThread_IsRecordedOnce_ForAllSkippedRuns()
        {
            await Start(threads: 1);
            Guid slow = Add(Never, slow: true), task = Add(EverySecond);
            await _tasks.Sync(slow);
            await QuartzManager.RunOnce(slow, ByHand);
            await Until(() => _m.Http.Requests.Count == 1);
            await _tasks.Sync(task);

            await Until(() => Missed(task).Count > 0);

            var record = Missed(task).First();
            Assert.Equal(((int)ScheduleTriggerType.Plan, "w1", 0d, record.StartTime), (record.TriggerType, record.Node, record.ElapsedTime, record.EndTime));
            Assert.Matches("^计划在.*之间的\\d+次运行被错过：没能在1秒内开始运行", LogOf(record));
            //It goes on as soon as there is a thread
            await Until(() => Traces(task).Any(x => x.Result == (int)ScheduleRunResult.Success && x.StartTime > record.StartTime));
            Assert.Empty(Missed(slow));
        }

        [Fact]
        public async Task WithinTheTime_StartsLate()
        {
            await Start(threads: 1, maxLate: 30);
            Guid slow = Add(Never, slow: true), task = Add(EverySecond);
            await _tasks.Sync(slow);
            await QuartzManager.RunOnce(slow, ByHand);
            await Until(() => _m.Http.Requests.Count == 1);
            await _tasks.Sync(task);

            await Until(() => Traces(task).Count(x => x.Result == (int)ScheduleRunResult.Success) >= 5);

            Assert.Empty(Missed(task));
        }

        [Fact]
        public async Task PreviousRunStillGoing_IsTheReason()
        {
            await Start(threads: 5);
            var task = Add(EverySecond, slow: true);
            await _tasks.Sync(task);

            await Until(() => Missed(task).Count > 0);

            Assert.Contains("上一次运行从", LogOf(Missed(task).First()));
        }

        [Fact]
        public async Task HeldBack_IsTheReason()
        {
            await Start(threads: 5);
            var task = Add(EverySecond);
            await _tasks.Sync(task);
            await QuartzManager.SetStandby(true);
            await Task.Delay(3000);
            Assert.Empty(Missed(task));

            await QuartzManager.SetStandby(false);
            await Until(() => Missed(task).Count > 0);

            Assert.Contains("失去了联系", LogOf(Assert.Single(Missed(task))));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(60)]
        public async Task Paused_IsNeitherMissedNorMadeUpFor(int maxLate)
        {
            await Start(threads: 5, maxLate);
            var task = Add(EverySecond);
            await _tasks.Sync(task);
            await Until(() => Traces(task).Count > 0);
            await QuartzManager.Pause(task);
            await Task.Delay(300);
            var pause = DateTime.Now;
            int before = Traces(task).Count;
            await Task.Delay(4000);

            Assert.True(await QuartzManager.Resume(task));
            var resume = DateTime.Now;
            await Until(() => Traces(task).Count > before);

            Assert.False((await QuartzManager.GetLoaded(task)).Paused);
            Assert.Empty(Missed(task));
            Assert.True(Traces(task).Count - before <= (DateTime.Now - resume).TotalSeconds + 2, "it made up for the pause");
        }

        [Fact]
        public async Task Resumed_AfterItsEnd_IsUnloaded()
        {
            await Start(threads: 5);
            var task = Add(EverySecond);
            _m.Database.Query(db => { db.Schedules.Single(x => x.Id == task).EndDate = DateTime.Now.AddSeconds(2); return db.SaveChanges(); });
            await _tasks.Sync(task);
            await QuartzManager.Pause(task);
            await Task.Delay(2500);

            Assert.True(await QuartzManager.Resume(task));

            Assert.Null(await QuartzManager.GetLoaded(task));
            Assert.Empty(Missed(task));
        }

        [Fact]
        public async Task OneTimeTask_StartsLateInsteadOfBeingSkipped()
        {
            await Start(threads: 1);
            Guid slow = Add(Never, slow: true), once = Add(null);
            var time = DateTime.Now.AddMilliseconds(500);
            _m.Database.Query(db => { var x = db.Schedules.Single(t => t.Id == once); (x.StartDate, x.NextRunTime) = (time, time); return db.SaveChanges(); });
            await _tasks.Sync(slow);
            await _tasks.Sync(once);
            await QuartzManager.RunOnce(slow, ByHand);

            await Until(() => _m.GetSchedule(once).TotalRunCount == 1);

            var run = Assert.Single(Traces(once));
            Assert.Equal((int)ScheduleRunResult.Success, run.Result);
            Assert.True(run.StartTime > time.AddSeconds(1));
        }

        /// <summary>
        /// Skip all runs of a task since a time, as Quartz reports it
        /// </summary>
        private static Task Skip(MissedRuns missed, Guid id, DateTimeOffset first)
        {
            var trigger = new CronTriggerImpl { CronExpressionString = EverySecond, Key = new TriggerKey(id.ToString()), JobKey = new JobKey(id.ToString()), StartTimeUtc = first.AddSeconds(-1) };
            trigger.SetNextFireTimeUtc(first);
            return missed.TriggerMisfired(trigger);
        }

        private static DateTimeOffset SecondsAgo(int seconds)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return DateTimeOffset.FromUnixTimeSeconds(now - seconds);
        }

        private void Take(Guid id, DateTimeOffset fire) => _m.Database.Query(db => { db.ScheduleLocks.Single(x => x.ScheduleId == id).LastFire = fire.ToUnixTimeMilliseconds(); return db.SaveChanges(); });

        [Fact]
        public async Task RunByAnotherNode_IsNotMissed()
        {
            var task = Add(EverySecond, false, "w1", "w2");
            Take(task, SecondsAgo(5));
            var missed = new MissedRuns(TimeSpan.FromSeconds(10));

            await Skip(missed, task, SecondsAgo(20));
            await missed.Close(TimeSpan.FromSeconds(5));

            Assert.Empty(Traces(task));
        }

        [Fact]
        public async Task SkippedByAllNodes_IsRecordedByOne()
        {
            var task = Add(EverySecond, false, "w1", "w2");
            var first = SecondsAgo(20);
            MissedRuns one = new MissedRuns(TimeSpan.FromSeconds(10)), two = new MissedRuns(TimeSpan.FromSeconds(10));

            await Skip(one, task, first);
            await one.Close(TimeSpan.FromSeconds(5));
            await Skip(two, task, first);
            await two.Close(TimeSpan.FromSeconds(5));

            //The second node may see one more, because a second has passed in the meantime
            var record = Traces(task).First();
            Assert.Equal(first.LocalDateTime, record.StartTime);
            Assert.All(Traces(task).Skip(1), x => Assert.True(x.StartTime > first.LocalDateTime.AddSeconds(9)));
            //The other node still had time for the later ones
            Assert.Matches("之间的1[01]次运行被错过", LogOf(record));
        }

        [Fact]
        public async Task LaterRuns_AreRecordedWhenNoOtherNodeRanThemEither()
        {
            var task = Add(EverySecond, false, "w1", "w2");
            var missed = new MissedRuns(TimeSpan.FromSeconds(2));

            await Skip(missed, task, SecondsAgo(4));
            await Until(() => Missed(task).Count == 2);
            await missed.Close(TimeSpan.FromSeconds(5));

            Assert.Equal(2, Missed(task).Count);
        }

        [Fact]
        public async Task ManualRunsAndDeletedTasks_LeaveNothing()
        {
            var task = Add(EverySecond);
            var missed = new MissedRuns(TimeSpan.FromSeconds(1));
            var byHand = new CronTriggerImpl { CronExpressionString = EverySecond, Key = new TriggerKey("MT_1"), JobKey = new JobKey(task.ToString()) };
            byHand.SetNextFireTimeUtc(SecondsAgo(5));

            await missed.TriggerMisfired(byHand);
            await Skip(missed, Guid.NewGuid(), SecondsAgo(5));
            await missed.Close(TimeSpan.FromSeconds(5));

            Assert.Equal(0, _m.Database.Query(db => db.ScheduleTraces.Count()));
        }

        [Fact]
        public void MaxLateSeconds_MustBePositive()
        {
            new NodeSetting().Validate();
            Assert.Equal(60, new NodeSetting().MaxLateSeconds);
            Assert.Throws<InvalidOperationException>(() => new NodeSetting { MaxLateSeconds = 0 }.Validate());
        }
    }
}
