using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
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
            ConfigurationCache.RootServiceProvider = services.BuildServiceProvider();
            _tasks = new ScheduleReconciler(_m.Database.CreateContext, lease, _time, NullLogger<ScheduleReconciler>.Instance);
        }

        public Task InitializeAsync() => QuartzManager.InitScheduler();

        public async Task DisposeAsync()
        {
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

        [Theory]
        [InlineData(ScheduleDelayStatus.Ready, 1)]
        [InlineData(ScheduleDelayStatus.Created, 1)]
        [InlineData(ScheduleDelayStatus.Deleted, 0)]
        [InlineData(ScheduleDelayStatus.Successed, 0)]
        public async Task DelayedTask_VoidedOrDone_IsNotSent(ScheduleDelayStatus status, int calls)
        {
            var task = new ScheduleDelayedEntity
            {
                Id = Guid.NewGuid(), SourceApp = "shop", Topic = "order", ContentKey = "1", CreateTime = DateTime.Now, DelayAbsoluteTime = DateTime.Now,
                Status = (int)status, NotifyUrl = "http://shop/notify", NotifyDataType = "application/json", NotifyBody = "{}"
            };
            _m.Database.Seed(task, new ScheduleLockEntity { ScheduleId = task.Id });
            _m.Http.Responder = _ => FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "success");

            await DelayPlanManager.NotifyExecutedEvent(new NotifyPlan { Key = task.Id.ToString(), NotifyUrl = task.NotifyUrl, NotifyDataType = task.NotifyDataType, NotifyBody = task.NotifyBody });

            Assert.Equal(calls, _m.Http.Requests.Count);
        }
    }
}
