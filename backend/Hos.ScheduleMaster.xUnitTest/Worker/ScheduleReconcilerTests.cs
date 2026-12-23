using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Services.RemoteCaller;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.QuartzHost.Controllers;
using Hos.ScheduleMaster.QuartzHost.DelayedTask;
using Hos.ScheduleMaster.QuartzHost.HosLock;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// The tasks in a real scheduler follow the database
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class ScheduleReconcilerTests : IAsyncLifetime
    {
        private const string Never = "0 0 0 1 1 ? 2099";

        private readonly MasterServices _m = new MasterServices();
        private readonly TestLeases _leases;
        //Not the clock of the lease, which would run out
        private readonly ManualTime _time = new ManualTime();
        private readonly ScheduleReconciler _tasks;

        public ScheduleReconcilerTests()
        {
            _leases = new TestLeases(_m.Database);
            var lease = _leases.ActAs("w1");
            var services = new ServiceCollection();
            services.AddScoped<SmDbContext>(_ => _m.Database.CreateContext());
            services.AddSingleton(lease);
            services.AddScoped<RunTracer>();
            services.AddTransient<IHosLock, DatabaseLock>();
            services.AddSingleton<IHttpClientFactory>(new FakeHttpClientFactory(_m.Http));
            services.AddTransient<ScheduleServiceClient>();
            ConfigurationCache.RootServiceProvider = services.BuildServiceProvider();
            _tasks = new ScheduleReconciler(_m.Database.CreateContext, lease, _time, NullLogger<ScheduleReconciler>.Instance);
        }

        public Task InitializeAsync() => QuartzManager.InitScheduler();

        public async Task DisposeAsync()
        {
            DelayPlanManager.Clear();
            await QuartzManager.Shutdown(true);
            _m.Dispose();
        }

        /// <summary>
        /// A task whose run does nothing
        /// </summary>
        private Guid Add(Action<ScheduleEntity> change = null, string worker = "w1")
        {
            var task = MasterServices.NewSchedule();
            (task.MetaType, task.CronExpression, task.Status, task.Generation) = ((int)ScheduleMetaType.Http, Never, 1, 1);
            change?.Invoke(task);
            _m.Database.Seed(task, new ScheduleLockEntity { ScheduleId = task.Id }, new ScheduleExecutorEntity { ScheduleId = task.Id, WorkerName = worker });
            return task.Id;
        }

        private Guid AddOnce(DateTime? start, DateTime? next) => Add(x => (x.RunLoop, x.StartDate, x.NextRunTime) = (false, start, next));

        private void Change(Guid id, Action<ScheduleEntity> change) => _m.Database.Query(db => { change(db.Schedules.Single(x => x.Id == id)); return db.SaveChanges(); });

        private static async Task<(long Generation, bool Paused)?> Loaded(Guid id) => await QuartzManager.GetLoaded(id) is { } x ? (x.Generation, x.Paused) : null;

        private static async Task Until(Func<Task<bool>> condition)
        {
            for (int i = 0; i < 200; i++)
            {
                if (await condition()) return;
                await Task.Delay(50);
            }
            Assert.Fail("it did not happen within 10 seconds");
        }

        [Fact]
        public async Task Running_IsLoadedOnlyOnItsNodes()
        {
            var mine = Add();
            var other = Add(worker: "w2");
            var stopped = Add(x => x.Status = 0);
            var paused = Add(x => x.Status = 2);

            await _tasks.SyncAll();

            Assert.Equal((1L, false), await Loaded(mine));
            Assert.Null(await Loaded(other));
            Assert.Null(await Loaded(stopped));
            Assert.Null(await Loaded(paused));
            Assert.Equal(2099, _m.GetSchedule(mine).NextRunTime?.Year);
        }

        [Fact]
        public async Task PauseAndResume_AreFollowed()
        {
            var id = Add();
            await _tasks.SyncAll();

            Change(id, x => x.Status = 2);
            await _tasks.SyncAll();
            Assert.Equal((1L, true), await Loaded(id));

            Change(id, x => x.Status = 1);
            await _tasks.SyncAll();
            Assert.Equal((1L, false), await Loaded(id));
        }

        [Fact]
        public async Task StartedAgain_IsLoadedAgain()
        {
            var id = Add();
            await _tasks.SyncAll();

            //The worker missed the stop
            Change(id, x => x.Generation = 2);
            await _tasks.SyncAll();

            Assert.Equal((2L, false), await Loaded(id));
        }

        [Theory]
        [InlineData("stop")]
        [InlineData("delete")]
        [InlineData("move")]
        public async Task NoLongerWanted_IsStopped(string how)
        {
            var id = Add();
            await _tasks.SyncAll();

            _m.Database.Query(db =>
            {
                if (how == "stop") db.Schedules.Single().Status = 0;
                if (how == "delete") db.Schedules.Single().Status = -1;
                if (how == "move") db.ScheduleExecutors.RemoveRange(db.ScheduleExecutors);
                return db.SaveChanges();
            });
            await _tasks.SyncAll();

            Assert.Null(await Loaded(id));
        }

        [Fact]
        public async Task OneTimeTask_RunsOnce()
        {
            var id = AddOnce(null, DateTime.Now);

            await _tasks.SyncAll();
            await Until(async () => await Loaded(id) == null);
            await _tasks.SyncAll();
            await _tasks.Sync(id);

            Assert.Null(await Loaded(id));
            Assert.True(QuartzManager.IsFinished(id, 1));
            var saved = _m.GetSchedule(id);
            Assert.Equal((1, 1), (saved.Status, saved.TotalRunCount));
            Assert.Null(saved.NextRunTime);

            //Started again by the user
            Change(id, x => (x.Generation, x.NextRunTime) = (2, DateTime.Now));
            await _tasks.SyncAll();
            await Until(() => Task.FromResult(_m.GetSchedule(id).TotalRunCount == 2));
        }

        [Fact]
        public async Task Fire_TakenByAnotherNode_IsNotRunAgain()
        {
            var next = DateTime.Now;
            var id = AddOnce(null, next);
            _m.Database.Query(db => { db.ScheduleLocks.Single().LastFire = new DateTimeOffset(next).ToUnixTimeMilliseconds(); return db.SaveChanges(); });

            await _tasks.SyncAll();
            await Until(async () => await Loaded(id) == null);
            await Task.Delay(300);

            Assert.Equal((0, 0), _m.Database.Query(db => (db.Schedules.Single().TotalRunCount, db.ScheduleTraces.Count())));
            Assert.Equal(0, _m.Database.Query(db => db.ScheduleLocks.Single().Status));
        }

        [Fact]
        public async Task FireRecord_LetsEachFireBeTakenOnce()
        {
            var id = Add();
            var now = DateTimeOffset.UtcNow;
            async Task<bool> Take(DateTimeOffset fire)
            {
                using var db = _m.Database.CreateContext();
                return await FireRecord.TryTake(db, id, fire);
            }

            Assert.True(await Take(now));
            Assert.False(await Take(now));
            Assert.False(await Take(now.AddSeconds(-5)));
            Assert.True(await Take(now.AddSeconds(1)));
            //Written by a node whose clock is an hour ahead
            Assert.True(await Take(now.AddHours(1)));
            Assert.True(await Take(now.AddSeconds(2)));
            Assert.False(await Take(now.AddSeconds(2)));
        }

        private async Task RunWithNext(params Guid[] next)
        {
            var id = Add();
            _m.Database.Seed(next.Select(x => new ScheduleReferenceEntity { ScheduleId = id, ChildId = x }).ToArray<object>());
            await _tasks.Sync(id);
            Assert.True(await QuartzManager.RunOnce(id));
            await Until(() => Task.FromResult(_m.GetSchedule(id).TotalRunCount == 1));
        }

        [Fact]
        public async Task NextTask_OnThisNode_RunsHere()
        {
            var next = Add();
            await _tasks.Sync(next);

            await RunWithNext(next);

            await Until(() => Task.FromResult(_m.GetSchedule(next).TotalRunCount == 1));
            Assert.Empty(_m.Http.Requests);
        }

        [Fact]
        public async Task NextTask_OnOtherNodes_RunsOnOneOfThem()
        {
            foreach (var name in new[] { "w2", "w3", "w4" }) _m.AddWorker(name);
            //The one that was heard of last is tried first, but cannot be reached
            _m.Database.Query(db => { db.ServerNodes.Single(x => x.NodeName == "w3").LastUpdateTime = DateTime.Now; return db.SaveChanges(); });
            var next = Add(worker: "w2");
            _m.Database.Seed(new ScheduleExecutorEntity { ScheduleId = next, WorkerName = "w3" });
            _m.Http.Responder = x => x.RequestUri.Host == "w3" ? throw new HttpRequestException(HttpRequestError.ConnectionError) : new HttpResponseMessage();

            await RunWithNext(next);

            await Until(() => Task.FromResult(_m.Http.Requests.Count == 2));
            Assert.Equal(new[] { "w3:30001/api/quartz/runonce", "w2:30001/api/quartz/runonce" }, _m.Http.Calls);
            Assert.Equal($"sid={next}", _m.Http.Requests[1].Body);
        }

        [Fact]
        public async Task NextTask_NodeMayHaveRunIt_OthersAreNotAsked()
        {
            _m.AddWorker("w2");
            _m.AddWorker("w3");
            var next = Add(worker: "w2");
            _m.Database.Seed(new ScheduleExecutorEntity { ScheduleId = next, WorkerName = "w3" });
            _m.Http.Responder = _ => FakeHttpHandler.Status(System.Net.HttpStatusCode.InternalServerError);

            await RunWithNext(next);

            await Until(() => Task.FromResult(_m.Http.Requests.Count > 0));
            await Task.Delay(300);
            Assert.Single(_m.Http.Requests);
        }

        [Fact]
        public async Task NextTask_NotRunning_IsNotTriggered()
        {
            _m.AddWorker("w2");
            var next = Add(x => x.Status = 0, "w2");

            await RunWithNext(next);

            await Task.Delay(500);
            Assert.Empty(_m.Http.Requests);
        }

        [Fact]
        public async Task OneTimeTask_ThatRanOnAnotherNode_IsNotLoaded()
        {
            var id = AddOnce(null, null);

            Assert.Equal(SyncOutcome.Done, (await _tasks.Sync(id)).Outcome);

            Assert.Null(await Loaded(id));
        }

        [Fact]
        public async Task OneTimeTask_TimeIsOver_FailsAndIsNotTriedAgain()
        {
            var past = DateTime.Now.AddHours(-1);
            var id = AddOnce(past, past);

            var result = await _tasks.Sync(id);
            Assert.Equal(SyncOutcome.Failed, result.Outcome);
            Assert.Contains("已经过去", result.Message);
            Assert.Contains("已经过去", (await _tasks.Sync(Add(x => x.EndDate = past))).Message);

            Change(id, x => x.StartDate = DateTime.Now.AddHours(1));
            _time.Advance(3600);
            await _tasks.SyncAll();
            Assert.Null(await Loaded(id));
        }

        [Fact]
        public async Task RunByHand_ChangesNothingInThePlan()
        {
            var next = new DateTime(2099, 1, 1);
            var id = AddOnce(next, next);
            await _tasks.SyncAll();

            Assert.True(await QuartzManager.RunOnce(id));
            await Until(() => Task.FromResult(_m.GetSchedule(id).TotalRunCount == 1));

            Assert.Equal(next, _m.GetSchedule(id).NextRunTime);
            Assert.False(QuartzManager.IsFinished(id, 1));
            Assert.Equal((1L, false), await Loaded(id));
        }

        [Fact]
        public async Task LoadFails_IsTriedAgainLaterAndLater()
        {
            var id = Add(x => x.CronExpression = "bad");
            await _tasks.SyncAll();
            _time.Advance(10);
            //Fails for the second time, so the next wait is 20 seconds
            await _tasks.SyncAll();
            Change(id, x => x.CronExpression = Never);

            _time.Advance(19);
            await _tasks.SyncAll();
            Assert.Null(await Loaded(id));

            _time.Advance(1);
            await _tasks.SyncAll();
            Assert.NotNull(await Loaded(id));
        }

        [Fact]
        public async Task LoadFails_AnotherStartOrARequest_IsTriedAtOnce()
        {
            var started = Add(x => x.CronExpression = "bad");
            var asked = Add(x => x.CronExpression = "bad");
            Assert.Equal(SyncOutcome.Failed, (await _tasks.Sync(started)).Outcome);
            Assert.Equal(SyncOutcome.Failed, (await _tasks.Sync(asked)).Outcome);

            Change(started, x => (x.CronExpression, x.Generation) = (Never, 2));
            Change(asked, x => x.CronExpression = Never);
            await _tasks.SyncAll();
            Assert.Equal((2L, false), await Loaded(started));
            Assert.Null(await Loaded(asked));

            Assert.Equal(SyncOutcome.Done, (await _tasks.Sync(asked)).Outcome);
            Assert.NotNull(await Loaded(asked));
        }

        [Fact]
        public async Task ManyRequestsAtOnce_EndInTheLastState()
        {
            var id = Add();

            var calls = Enumerable.Range(0, 20).Select(i => Task.Run(async () =>
            {
                if (i == 10) Change(id, x => x.Generation = 2);
                return i % 5 == 0 ? await SyncAll() : await _tasks.Sync(id);
            }));
            var results = await Task.WhenAll(calls);
            await _tasks.Sync(id);

            Assert.All(results, x => Assert.Equal(SyncOutcome.Done, x.Outcome));
            Assert.Equal((2L, false), await Loaded(id));

            async Task<SyncResult> SyncAll()
            {
                await _tasks.SyncAll();
                return new SyncResult(SyncOutcome.Done);
            }
        }

        [Fact]
        public async Task WithoutTheLeaseOrTheScheduler_NothingIsDone()
        {
            var id = Add();
            _leases.Time.Advance(20);
            await _tasks.SyncAll();
            Assert.Equal(SyncOutcome.NotReady, (await _tasks.Sync(id)).Outcome);
            Assert.Null(await Loaded(id));

            await _leases.Current.Renew(NodeState.Running);
            await QuartzManager.Shutdown(true);
            Assert.Equal(SyncOutcome.NotReady, (await _tasks.Sync(id)).Outcome);
        }

        [Fact]
        public async Task Api_AnswersWithTheResult()
        {
            var api = new QuartzController(_tasks);

            Assert.Equal(200, ((IStatusCodeActionResult)await api.Sync(Add())).StatusCode);
            var refused = Assert.IsType<ContentResult>(await api.Sync(Add(x => x.CronExpression = "bad")));
            Assert.Equal(400, refused.StatusCode);
            Assert.NotEmpty(refused.Content);
            await QuartzManager.Shutdown(true);
            Assert.Equal(503, ((IStatusCodeActionResult)await api.Sync(Add())).StatusCode);
        }

        private ScheduleDelayedEntity AddDelayed(Action<ScheduleDelayedEntity> change = null)
        {
            var task = new ScheduleDelayedEntity
            {
                SourceApp = "shop", Topic = "order", ContentKey = "1", CreateTime = DateTime.Now, DelayTimeSpan = 40, DelayAbsoluteTime = DateTime.Now,
                Status = (int)ScheduleDelayStatus.Ready, NotifyUrl = "http://shop/notify", NotifyDataType = "application/json", NotifyBody = "{}"
            };
            change?.Invoke(task);
            _m.Database.Seed(task, new ScheduleLockEntity { ScheduleId = task.Id }, new ScheduleExecutorEntity { ScheduleId = task.Id, WorkerName = "w1" });
            return task;
        }

        private ScheduleDelayedEntity Delayed() => _m.Database.Query(db => db.ScheduleDelayeds.Single());

        private static void Read(int times)
        {
            for (int i = 0; i < times; i++) DelayPlanManager.Read();
        }

        public static TheoryData<int?, int, int, int> Restarts => new()
        {
            //Due in, created before, retries, seconds that are left
            { 30, 100, 0, 30 },
            { -500, 600, 0, 1 },
            { 30, 100, 2, 30 },
            //Without a saved time
            { null, 15, 0, 25 },
            { null, 600, 0, 1 },
            { null, 600, 2, 15 }
        };

        [Theory]
        [MemberData(nameof(Restarts))]
        public async Task DelayedTask_AfterARestart_WaitsForTheRest(int? due, int created, int retries, int left)
        {
            var now = DateTime.Now;
            AddDelayed(x =>
            {
                (x.DueTime, x.CreateTime, x.FailedRetrys) = (due.HasValue ? now.AddSeconds(due.Value) : null, now.AddSeconds(-created), retries);
                if (retries > 0) x.ExecuteTime = now.AddSeconds(-5);
            });
            _m.Http.Responder = _ => FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "success");

            DelayPlanManager.Init();
            Assert.Equal(1, DelayPlanManager.Count);
            //Preparing the test may take a moment
            Read(Math.Max(left - 3, 0));
            Assert.Equal(1, DelayPlanManager.Count);
            Read(5);
            Assert.Equal(0, DelayPlanManager.Count);

            await Until(() => Task.FromResult(Delayed().Status == (int)ScheduleDelayStatus.Successed));
            Assert.Single(_m.Http.Requests);
        }

        [Theory]
        [InlineData(System.Net.HttpStatusCode.OK)]
        [InlineData(System.Net.HttpStatusCode.InternalServerError)]
        public async Task DelayedTask_CancelledDuringTheCallback_StaysCancelled(System.Net.HttpStatusCode answer)
        {
            var task = AddDelayed(x => x.DueTime = DateTime.Now.AddHours(1));
            DelayPlanManager.Init();
            DelayPlanManager.Remove(task.Id.ToString());
            _m.Http.Responder = _ =>
            {
                _m.Database.Query(db => { db.ScheduleDelayeds.Single().Status = (int)ScheduleDelayStatus.Deleted; return db.SaveChanges(); });
                return FakeHttpHandler.Status(answer, "success");
            };

            await DelayPlanManager.NotifyExecutedEvent(PlanOf(task));

            Assert.Equal(((int)ScheduleDelayStatus.Deleted, 0), (Delayed().Status, Delayed().FailedRetrys));
            Assert.Equal(0, DelayPlanManager.Count);
        }

        [Fact]
        public async Task DelayedTask_Fails_IsTriedAgainOnlyByTheNodeThatRanIt()
        {
            var task = AddDelayed(x => x.DueTime = DateTime.Now.AddHours(1));
            DelayPlanManager.Init();
            DelayPlanManager.Remove(task.Id.ToString());
            _m.Http.Responder = _ => FakeHttpHandler.Status(System.Net.HttpStatusCode.InternalServerError);

            await DelayPlanManager.NotifyExecutedEvent(PlanOf(task));
            Assert.Equal(1, DelayPlanManager.Count);
            Assert.Equal((1, 2), (Delayed().FailedRetrys, Delayed().Status));
            Assert.InRange((Delayed().DueTime.Value - DateTime.Now).TotalSeconds, 5, 10);

            //The same attempt on another node, which comes a moment later
            await DelayPlanManager.NotifyExecutedEvent(PlanOf(task));
            Assert.Single(_m.Http.Requests);
            Assert.Equal((1, 1), (Delayed().FailedRetrys, DelayPlanManager.Count));

            var last = PlanOf(task);
            last.Attempt = 3;
            _m.Database.Query(db => { db.ScheduleDelayeds.Single().FailedRetrys = 3; return db.SaveChanges(); });
            await DelayPlanManager.NotifyExecutedEvent(last);
            Assert.Equal((int)ScheduleDelayStatus.Failed, Delayed().Status);
            Assert.Contains("3", Delayed().Remark);
        }

        private static NotifyPlan PlanOf(ScheduleDelayedEntity task) => new NotifyPlan { Key = task.Id.ToString(), NotifyUrl = task.NotifyUrl, NotifyDataType = task.NotifyDataType, NotifyBody = task.NotifyBody };

        [Theory]
        [InlineData(ScheduleDelayStatus.Ready, 1)]
        [InlineData(ScheduleDelayStatus.Created, 1)]
        [InlineData(ScheduleDelayStatus.Deleted, 0)]
        [InlineData(ScheduleDelayStatus.Successed, 0)]
        public async Task DelayedTask_VoidedOrDone_IsNotSent(ScheduleDelayStatus status, int calls)
        {
            var task = AddDelayed(x => x.Status = (int)status);
            _m.Http.Responder = _ => FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "success");

            await DelayPlanManager.NotifyExecutedEvent(PlanOf(task));

            Assert.Equal(calls, _m.Http.Requests.Count);
        }
    }
}
