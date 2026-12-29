using System.Runtime.Loader;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Services.RemoteCaller;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.QuartzHost.Controllers;
using Hos.ScheduleMaster.QuartzHost.DelayedTask;
using Hos.ScheduleMaster.QuartzHost.HosLock;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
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
            services.AddSingleton<RunStatistics>();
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
            ConfigurationCache.NodeSetting.MaxDelayedCallbacks = 100;
            await DelayPlanManager.Stop(TimeSpan.Zero);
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

        /// <summary>
        /// A task of the demo package
        /// </summary>
        private Guid AddAssembly(string className, Action<ScheduleEntity> change)
        {
            const string Demo = "Hos.ScheduleMaster.Demo";
            if (!_m.Database.Query(db => db.ServerNodes.Any(x => x.NodeType == "master")))
            {
                _m.Database.Seed(new ServerNodeEntity { NodeName = "m", NodeType = "master", AccessProtocol = "http", Host = "m:30000", MachineName = "m" });
            }
            _m.Http.Responder = _ => new HttpResponseMessage(System.Net.HttpStatusCode.NotModified);
            var id = Add(x =>
            {
                (x.MetaType, x.AssemblyName, x.ClassName) = ((int)ScheduleMetaType.Assembly, Demo, $"{Demo}.{className}");
                change(x);
            });
            string source = $"{ConfigurationCache.PluginPathPrefix}\\3c915575-7171-4d95-b08e-9f082b3f58b0".ToPhysicalPath();
            string target = $"{ConfigurationCache.PluginPathPrefix}\\{id}".ToPhysicalPath();
            Directory.CreateDirectory(target);
            foreach (var file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            return id;
        }

        private static int LoadedPackages()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return AssemblyLoadContext.All.Count(x => x is PluginLoadContext);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task LastRunIsOver_PackageIsReleased_AndItsLogsAreKept(bool once)
        {
            await Until(() => Task.FromResult(LoadedPackages() == 0));
            var id = AddAssembly("Simple", x =>
            {
                if (once) (x.RunLoop, x.StartDate, x.NextRunTime) = (false, null, DateTime.Now);
                else (x.CronExpression, x.EndDate) = ("* * * * * ?", DateTime.Now.AddSeconds(3));
            });

            Assert.Equal(SyncOutcome.Done, (await _tasks.Sync(id)).Outcome);
            await Until(async () => await Loaded(id) == null);
            await Until(() => Task.FromResult(LoadedPackages() == 0));

            int runs = _m.GetSchedule(id).TotalRunCount;
            Assert.True(once ? runs == 1 : runs > 0);
            LogManager.Flush();
            Assert.Equal(runs, _m.Database.Query(db => db.SystemLogs.Count(x => x.ScheduleId == id && x.Message.StartsWith("当前时间"))));
        }

        [Theory]
        [InlineData("NoSuchClass")]
        [InlineData("Simple")]
        public async Task LoadFailsOrIsStopped_PackageIsReleased(string className)
        {
            await Until(() => Task.FromResult(LoadedPackages() == 0));
            var id = AddAssembly(className, _ => { });

            var expected = className == "Simple" ? SyncOutcome.Done : SyncOutcome.Failed;
            Assert.Equal(expected, (await _tasks.Sync(id)).Outcome);
            Change(id, x => x.Status = 0);
            await _tasks.SyncAll();

            await Until(() => Task.FromResult(LoadedPackages() == 0));
        }

        [Fact]
        public async Task PlanIsOver_ARunByHandThatWaits_StillRuns()
        {
            _m.Http.Responder = _ => { Thread.Sleep(500); return FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "ok"); };
            var id = AddOnce(null, DateTime.Now);
            _m.Database.Seed(new ScheduleHttpOptionEntity { ScheduleId = id, RequestUrl = "http://target/run", Method = "POST", ContentType = "application/json", Headers = "[]", Body = "{}" });
            await _tasks.Sync(id);
            await Until(() => Task.FromResult(_m.Http.Requests.Count == 1));

            Assert.True(await QuartzManager.RunOnce(id, ByHand));

            await Until(async () => await Loaded(id) == null);
            Assert.Equal((2, 2), (_m.Http.Requests.Count, _m.GetSchedule(id).TotalRunCount));
        }

        [Fact]
        public async Task StoppedDuringTheRun_ItsEndIsNotReported()
        {
            var gate = new ManualResetEventSlim();
            _m.Http.Responder = _ => { gate.Wait(10_000); return FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "ok"); };
            var next = DateTime.Now;
            var id = AddOnce(null, next);
            _m.Database.Seed(new ScheduleHttpOptionEntity { ScheduleId = id, RequestUrl = "http://target/run", Method = "POST", ContentType = "application/json", Headers = "[]", Body = "{}" });
            await _tasks.Sync(id);
            await Until(() => Task.FromResult(_m.Http.Requests.Count == 1));

            Assert.True(await QuartzManager.Stop(id));
            gate.Set();
            await Until(async () => (await QuartzManager.GetSummary()).Running == 0);
            await Task.Delay(300);

            var saved = _m.GetSchedule(id);
            Assert.Equal((0, next), (saved.TotalRunCount, saved.NextRunTime));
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

        private static readonly RunTrigger ByHand = new RunTrigger(ScheduleTriggerType.Manual, "admin");

        private ScheduleTraceEntity Run(Guid id) => _m.Database.Query(db => db.ScheduleTraces.Single(x => x.ScheduleId == id));

        /// <returns>The task that ran first</returns>
        private async Task<Guid> RunWithNext(params Guid[] next)
        {
            var id = Add(x => x.Title = "first");
            _m.Database.Seed(next.Select(x => new ScheduleReferenceEntity { ScheduleId = id, ChildId = x }).ToArray<object>());
            await _tasks.Sync(id);
            Assert.True(await QuartzManager.RunOnce(id, ByHand));
            await Until(() => Task.FromResult(_m.GetSchedule(id).TotalRunCount == 1));
            return id;
        }

        [Fact]
        public async Task NextTask_OnThisNode_RunsHere()
        {
            var next = Add();
            await _tasks.Sync(next);

            var first = await RunWithNext(next);

            await Until(() => Task.FromResult(_m.GetSchedule(next).TotalRunCount == 1));
            Assert.Empty(_m.Http.Requests);
            Assert.Equal(((int)ScheduleTriggerType.Manual, "admin", null), (Run(first).TriggerType, Run(first).TriggerName, Run(first).TriggerId));
            Assert.Equal(((int)ScheduleTriggerType.Task, "first", (Guid?)first), (Run(next).TriggerType, Run(next).TriggerName, Run(next).TriggerId));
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

            var first = await RunWithNext(next);

            await Until(() => Task.FromResult(_m.Http.Requests.Count == 2));
            Assert.Equal(new[] { "w3:30001/api/quartz/runonce", "w2:30001/api/quartz/runonce" }, _m.Http.Calls);
            Assert.Equal($"sid={next}&triggerType=Task&triggerId={first}&triggerName=first", _m.Http.Requests[1].Body);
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

            Assert.True(await QuartzManager.RunOnce(id, ByHand));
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

        private void SetDelayed(Action<ScheduleDelayedEntity> change) => _m.Database.Query(db => { change(db.ScheduleDelayeds.Single()); return db.SaveChanges(); });

        /// <summary>
        /// One round of this node, with its callbacks
        /// </summary>
        private static async Task Poll() => await Task.WhenAll(await DelayPlanManager.Poll());

        private void Answer(System.Net.HttpStatusCode code) => _m.Http.Responder = _ => FakeHttpHandler.Status(code, "success");

        [Theory]
        [InlineData(-500, 1)]
        [InlineData(0, 1)]
        [InlineData(30, 0)]
        public async Task DelayedTask_RunsOnceWhenItIsDue(int due, int calls)
        {
            AddDelayed(x => x.DueTime = DateTime.Now.AddSeconds(due));
            Answer(System.Net.HttpStatusCode.OK);
            await Poll();
            Assert.Empty(_m.Http.Requests);

            DelayPlanManager.Init();
            await Poll();
            await Poll();

            Assert.Equal(calls, _m.Http.Requests.Count);
            Assert.Equal((int)(calls > 0 ? ScheduleDelayStatus.Successed : ScheduleDelayStatus.Ready), Delayed().Status);
            Assert.Equal(0, DelayPlanManager.Count);
            await DelayPlanManager.CountWaiting();
            Assert.Equal(1 - calls, DelayPlanManager.Count);
        }

        public static TheoryData<int, int, int> OldTasks => new()
        {
            //Created before, retries, due in
            { 15, 0, 25 },
            { 600, 0, -560 },
            { 600, 2, 15 }
        };

        [Theory]
        [MemberData(nameof(OldTasks))]
        public async Task DelayedTask_OfAnOlderVersion_GetsItsTime(int created, int retries, int due)
        {
            var now = DateTime.Now;
            AddDelayed(x =>
            {
                (x.CreateTime, x.FailedRetrys) = (now.AddSeconds(-created), retries);
                if (retries > 0) x.ExecuteTime = now.AddSeconds(-5);
            });
            await Poll();

            DelayPlanManager.Init();

            Assert.Equal(due, (Delayed().DueTime.Value - now).TotalSeconds, 1.0);
        }

        [Fact]
        public async Task DelayedTask_OfAnotherNode_IsLeftAlone()
        {
            var task = AddDelayed(x => x.DueTime = DateTime.Now);
            _m.Database.Query(db => { db.ScheduleExecutors.Single(x => x.ScheduleId == task.Id).WorkerName = "w2"; return db.SaveChanges(); });
            DelayPlanManager.Init();

            Assert.Empty(await DelayPlanManager.Poll());
            await DelayPlanManager.CountWaiting();
            Assert.Equal(0, DelayPlanManager.Count);
        }

        [Fact]
        public async Task DelayedTask_ManyDue_RunsAtMostAHundredAtOnce()
        {
            for (int i = 0; i < 130; i++) AddDelayed(x => x.DueTime = DateTime.Now.AddSeconds(-1));
            var gate = new ManualResetEventSlim();
            _m.Http.Responder = _ => { gate.Wait(20_000); return FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "success"); };
            DelayPlanManager.Init();
            try
            {
                var first = await DelayPlanManager.Poll();
                Assert.Equal(100, first.Length);
                Assert.Empty(await DelayPlanManager.Poll());
                gate.Set();
                await Task.WhenAll(first);
            }
            finally
            {
                gate.Set();
            }
            await Poll();

            Assert.Equal(130, _m.Http.Requests.Count);
            Assert.Equal(130, _m.Database.Query(db => db.ScheduleDelayeds.Count(x => x.Status == (int)ScheduleDelayStatus.Successed)));
        }

        private int DelayedWith(ScheduleDelayStatus status) => _m.Database.Query(db => db.ScheduleDelayeds.Count(x => x.Status == (int)status));

        [Fact]
        public async Task DelayedTasks_MoreThanFit_AreRunWithoutWaitingForTheNextRound()
        {
            ConfigurationCache.NodeSetting.MaxDelayedCallbacks = 5;
            for (int i = 0; i < 40; i++) AddDelayed(x => x.DueTime = DateTime.Now.AddSeconds(-1));
            int running = 0, most = 0;
            _m.Http.Responder = _ =>
            {
                int now = Interlocked.Increment(ref running);
                lock (_time) most = Math.Max(most, now);
                Thread.Sleep(20);
                Interlocked.Decrement(ref running);
                return FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "success");
            };
            DelayPlanManager.Init();

            await DelayPlanManager.Work();
            await DelayPlanManager.Stop(TimeSpan.FromSeconds(10));

            Assert.Equal(40, DelayedWith(ScheduleDelayStatus.Successed));
            Assert.Equal(40, _m.Http.Requests.Count);
            Assert.InRange(most, 2, 5);
        }

        [Fact]
        public async Task DelayedTasks_WhenTheDatabaseFails_WaitForTheNextRound()
        {
            ConfigurationCache.NodeSetting.MaxDelayedCallbacks = 5;
            for (int i = 0; i < 40; i++) AddDelayed(x => x.DueTime = DateTime.Now.AddSeconds(-1));
            _m.Database.Query(db => db.Database.ExecuteSqlRaw("ALTER TABLE scheduletraces RENAME TO gone"));
            DelayPlanManager.Init();

            await DelayPlanManager.Work();
            await DelayPlanManager.Stop(TimeSpan.FromSeconds(10));

            Assert.Empty(_m.Http.Requests);
            var now = DateTime.Now;
            Assert.Equal(35, _m.Database.Query(db => db.ScheduleDelayeds.Count(x => x.DueTime < now)));
        }

        [Fact]
        public async Task DelayedTasks_ThatOtherNodesAlsoTake_AreNotPickedInOrder()
        {
            ConfigurationCache.NodeSetting.MaxDelayedCallbacks = 20;
            var start = ScheduleDelayedEntity.WholeSeconds(DateTime.Now).AddHours(-1);
            Answer(System.Net.HttpStatusCode.OK);
            DelayPlanManager.Init();

            async Task<bool> RunsTheFirst()
            {
                var ids = Enumerable.Range(0, 80).Select(i => AddDelayed(x => x.DueTime = start.AddSeconds(i)).Id).ToList();
                await Poll();
                var left = _m.Database.Query(db => db.ScheduleDelayeds.Where(x => x.Status == (int)ScheduleDelayStatus.Ready).Select(x => x.Id).ToList());
                Assert.Equal(60, left.Count);
                _m.Database.Query(db => db.ScheduleDelayeds.ExecuteDelete());
                return !left.Intersect(ids.Take(20)).Any();
            }

            Assert.True(await RunsTheFirst());

            //Another node takes the rest while this one makes its first callback
            for (int i = 0; i < 20; i++) AddDelayed(x => x.DueTime = start);
            _m.Http.Responder = _ =>
            {
                _m.Database.Query(db => db.ScheduleDelayeds.Where(x => x.DueTime == start).ExecuteUpdate(s => s.SetProperty(x => x.DueTime, start.AddDays(1))));
                return FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "success");
            };
            await Poll();
            Assert.NotEqual(0, DelayedWith(ScheduleDelayStatus.Ready));
            _m.Database.Query(db => db.ScheduleDelayeds.ExecuteDelete());

            Answer(System.Net.HttpStatusCode.OK);
            Assert.False(await RunsTheFirst());
        }

        [Fact]
        public void MaxDelayedCallbacks_MustBePositive()
        {
            Assert.Equal(100, new NodeSetting().MaxDelayedCallbacks);
            Assert.Throws<InvalidOperationException>(() => new NodeSetting { MaxDelayedCallbacks = 0 }.Validate());
        }

        [Theory]
        [InlineData(System.Net.HttpStatusCode.OK)]
        [InlineData(System.Net.HttpStatusCode.InternalServerError)]
        public async Task DelayedTask_CancelledDuringTheCallback_StaysCancelled(System.Net.HttpStatusCode answer)
        {
            AddDelayed(x => x.DueTime = DateTime.Now);
            _m.Http.Responder = _ =>
            {
                SetDelayed(x => x.Status = (int)ScheduleDelayStatus.Deleted);
                return FakeHttpHandler.Status(answer, "success");
            };
            DelayPlanManager.Init();

            await Poll();

            Assert.Equal(((int)ScheduleDelayStatus.Deleted, 0), (Delayed().Status, Delayed().FailedRetrys));
            Assert.Single(_m.Http.Requests);
        }

        [Fact]
        public async Task DelayedTask_WhileANodeRunsIt_IsClaimed_AndTakenOverWhenTheClaimEnds()
        {
            AddDelayed(x => x.DueTime = DateTime.Now);
            ScheduleDelayedEntity during = null;
            int others = -1;
            _m.Http.Responder = _ =>
            {
                during = Delayed();
                //Another node looks at the same time
                others = DelayPlanManager.Poll().GetAwaiter().GetResult().Length;
                //This node stops for so long that another one takes over
                SetDelayed(x => x.DueTime = x.DueTime.Value.AddMinutes(3));
                return FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "success");
            };
            DelayPlanManager.Init();

            await Poll();

            Assert.True(during.IsClaimed());
            Assert.Equal(0, others);
            //So its result does not count
            Assert.Equal((int)ScheduleDelayStatus.Ready, Delayed().Status);

            //The node crashed three minutes ago
            var crashed = ScheduleDelayedEntity.WholeSeconds(DateTime.Now) - ScheduleDelayedEntity.ClaimTime;
            SetDelayed(x => (x.ExecuteTime, x.DueTime) = (crashed, crashed + ScheduleDelayedEntity.ClaimTime));
            Answer(System.Net.HttpStatusCode.OK);
            await Poll();
            Assert.Equal((int)ScheduleDelayStatus.Successed, Delayed().Status);
        }

        [Fact]
        public async Task DelayedTask_Fails_IsDueAgainForEveryNode_UntilTheLastRetry()
        {
            AddDelayed(x => x.DueTime = DateTime.Now);
            Answer(System.Net.HttpStatusCode.InternalServerError);
            DelayPlanManager.Init();

            for (int retry = 1; retry <= 3; retry++)
            {
                await Poll();
                Assert.Equal((retry, 2), (Delayed().FailedRetrys, Delayed().Status));
                Assert.InRange((Delayed().DueTime.Value - DateTime.Now).TotalSeconds, 10 * retry - 5, 10 * retry);
                Assert.False(Delayed().IsClaimed());
                SetDelayed(x => x.DueTime = DateTime.Now);
            }
            await Poll();

            Assert.Equal((3, (int)ScheduleDelayStatus.Failed), (Delayed().FailedRetrys, Delayed().Status));
            Assert.Contains("3", Delayed().Remark);
            Assert.Equal(4, _m.Http.Requests.Count);
        }

        [Fact]
        public async Task DelayedTasks_Stop_WaitsForRunningCallbacks()
        {
            AddDelayed(x => x.DueTime = DateTime.Now);
            _m.Http.Responder = _ => { Thread.Sleep(500); return FakeHttpHandler.Status(System.Net.HttpStatusCode.OK, "success"); };
            DelayPlanManager.Init();
            await DelayPlanManager.Poll();
            await Until(() => Task.FromResult(_m.Http.Requests.Count == 1));

            await DelayPlanManager.Stop(TimeSpan.FromSeconds(10));

            Assert.Equal((int)ScheduleDelayStatus.Successed, Delayed().Status);
            Assert.False(DelayPlanManager.IsEnabled);
        }

        [Theory]
        [InlineData(ScheduleDelayStatus.Created)]
        [InlineData(ScheduleDelayStatus.Deleted)]
        [InlineData(ScheduleDelayStatus.Successed)]
        [InlineData(ScheduleDelayStatus.Failed)]
        public async Task DelayedTask_NotReady_IsNotSent(ScheduleDelayStatus status)
        {
            AddDelayed(x => (x.Status, x.DueTime) = ((int)status, DateTime.Now));
            DelayPlanManager.Init();

            await Poll();

            Assert.Empty(_m.Http.Requests);
        }
    }
}
