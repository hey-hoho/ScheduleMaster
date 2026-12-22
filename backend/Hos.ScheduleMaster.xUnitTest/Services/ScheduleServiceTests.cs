using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using System.Net;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Services
{
    public class ScheduleServiceTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices();

        public void Dispose() => _m.Dispose();

        private void FailPath(string path, HttpStatusCode code = HttpStatusCode.InternalServerError)
        {
            _m.Http.Responder = req => req.RequestUri.AbsolutePath == path
                ? FakeHttpHandler.Status(code, "error")
                : new HttpResponseMessage(HttpStatusCode.OK);
        }

        #region Add

        [Fact]
        public void Add_WithExecutors_SavesTaskAndAllRelatedData()
        {
            var child = _m.AddSchedule(title: "child");
            var model = MasterServices.NewSchedule("parent");
            model.MetaType = (int)ScheduleMetaType.Http;
            var http = new ScheduleHttpOptionEntity { RequestUrl = "http://localhost/api", Method = "POST", ContentType = "application/json", Body = "{}" };

            var result = _m.Schedules.Add(model, http, new List<int> { 1 }, new List<Guid> { child.Id }, new List<string> { "w1", "w2" });

            Assert.True(result.Success);
            Assert.Equal(model.Id, result.Data);
            _m.Database.Query(db =>
            {
                var saved = db.Schedules.Single(x => x.Id == model.Id);
                Assert.Equal(1, saved.CreateUserId);
                Assert.Equal((int)ScheduleStatus.Stop, saved.Status);
                Assert.Equal(0, db.ScheduleLocks.Single(x => x.ScheduleId == model.Id).Status);
                Assert.Equal(new[] { "w1", "w2" }, db.ScheduleExecutors.Where(x => x.ScheduleId == model.Id).Select(x => x.WorkerName).OrderBy(x => x).ToArray());
                Assert.Equal(1, db.ScheduleKeepers.Single(x => x.ScheduleId == model.Id).UserId);
                Assert.Equal(child.Id, db.ScheduleReferences.Single(x => x.ScheduleId == model.Id).ChildId);
                Assert.Equal("http://localhost/api", db.ScheduleHttpOptions.Single(x => x.ScheduleId == model.Id).RequestUrl);
                return 0;
            });
        }

        [Fact]
        public void Add_WithoutExecutors_PicksTwoRunningWorkers()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2");
            _m.AddWorker("w3");
            _m.AddWorker("idle", status: 1);
            _m.AddWorker("offline", status: 0);
            var model = MasterServices.NewSchedule();

            var result = _m.Schedules.Add(model, null, null, null);

            Assert.True(result.Success);
            var executors = _m.Database.Query(db => db.ScheduleExecutors.Where(x => x.ScheduleId == model.Id).Select(x => x.WorkerName).ToList());
            Assert.Equal(2, executors.Count);
            Assert.Equal(2, executors.Distinct().Count());
            Assert.All(executors, x => Assert.StartsWith("w", x));
        }

        [Fact]
        public void Add_WithoutExecutors_AndNoRunningWorker_Fails()
        {
            _m.AddWorker("idle", status: 1);
            var model = MasterServices.NewSchedule();

            var result = _m.Schedules.Add(model, null, null, null, new List<string>());

            Assert.False(result.Success);
            Assert.Equal("没有可用节点!", result.Message);
            Assert.Equal(0, _m.Database.Query(db => db.Schedules.Count()));
        }

        #endregion

        #region Edit

        private ScheduleInfo EditInfo(Guid id, params string[] executors)
        {
            return new ScheduleInfo
            {
                Id = id,
                Title = "edited",
                MetaType = (int)ScheduleMetaType.Assembly,
                RunLoop = false,
                CronExpression = "0 0 12 * * ?",
                AssemblyName = "New",
                ClassName = "New.Task",
                Remark = "remark",
                Keepers = new List<int> { 1 },
                Nexts = new List<Guid>(),
                Executors = executors.ToList()
            };
        }

        [Fact]
        public void Edit_StoppedTask_UpdatesFieldsAndReplacesRelations()
        {
            var task = _m.AddSchedule(ScheduleStatus.Stop, "old", "w1", "w2");
            _m.Database.Seed(new ScheduleKeeperEntity { ScheduleId = task.Id, UserId = 99 });

            var result = _m.Schedules.Edit(EditInfo(task.Id, "w3"));

            Assert.True(result.Success);
            var saved = _m.GetSchedule(task.Id);
            Assert.Equal("edited", saved.Title);
            Assert.False(saved.RunLoop);
            Assert.Equal("New.Task", saved.ClassName);
            Assert.Equal(new[] { "w3" }, _m.Database.Query(db => db.ScheduleExecutors.Where(x => x.ScheduleId == task.Id).Select(x => x.WorkerName).ToArray()));
            Assert.Equal(new[] { 1 }, _m.Database.Query(db => db.ScheduleKeepers.Where(x => x.ScheduleId == task.Id).Select(x => x.UserId).ToArray()));
        }

        [Fact]
        public void Edit_HttpTask_ReplacesHttpOption()
        {
            var task = _m.AddSchedule(ScheduleStatus.Stop, "http", "w1");
            _m.Database.Seed(new ScheduleHttpOptionEntity { ScheduleId = task.Id, RequestUrl = "http://old", Method = "GET", ContentType = "text/plain" });
            var info = EditInfo(task.Id, "w1");
            info.MetaType = (int)ScheduleMetaType.Http;
            info.HttpRequestUrl = "http://new";
            info.HttpMethod = "POST";
            info.HttpContentType = "application/json";

            Assert.True(_m.Schedules.Edit(info).Success);

            var option = _m.Database.Query(db => db.ScheduleHttpOptions.Single(x => x.ScheduleId == task.Id));
            Assert.Equal("http://new", option.RequestUrl);
            Assert.Equal("POST", option.Method);
        }

        [Theory]
        [InlineData(ScheduleStatus.Running)]
        [InlineData(ScheduleStatus.Paused)]
        public void Edit_TaskNotStopped_IsRejected(ScheduleStatus status)
        {
            var task = _m.AddSchedule(status, "old", "w1");

            var result = _m.Schedules.Edit(EditInfo(task.Id, "w2"));

            Assert.False(result.Success);
            Assert.Equal("在停止状态下才能编辑任务信息!", result.Message);
            Assert.Equal("old", _m.GetSchedule(task.Id).Title);
        }

        [Fact]
        public void Edit_MissingTask_IsRejected()
        {
            var result = _m.Schedules.Edit(EditInfo(Guid.NewGuid()));

            Assert.False(result.Success);
            Assert.Equal("任务不存在!", result.Message);
        }

        #endregion

        #region Start

        [Fact]
        public async Task Start_StoppedTask_StartsOnEveryExecutorAndMarksRunning()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2");
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1", "w2");

            var result = await _m.Schedules.Start(_m.Schedules.QueryById(task.Id));

            Assert.True(result.Success, result.Message);
            Assert.Equal((int)ScheduleStatus.Running, _m.GetSchedule(task.Id).Status);
            //Stale instances are stopped first, then the task is started on every executor
            var calls = _m.Http.Calls;
            Assert.Equal(new[] { "/api/quartz/stop", "/api/quartz/stop", "/api/quartz/start", "/api/quartz/start" },
                _m.Http.Requests.Select(x => x.Path).ToArray());
            Assert.Contains("w1:30001/api/quartz/start", calls);
            Assert.Contains("w2:30001/api/quartz/start", calls);
            Assert.All(_m.Http.Requests, r => Assert.Equal($"sid={task.Id}", r.Body));
            Assert.All(_m.Http.Requests, r => Assert.Equal("secret", r.Secret));
        }

        [Fact]
        public async Task Start_OnlyCallsRunningExecutors()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2", status: 1);
            _m.AddWorker("w3");
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1", "w2");

            await _m.Schedules.Start(_m.Schedules.QueryById(task.Id));

            Assert.All(_m.Http.Requests, r => Assert.Equal("w1:30001", r.Host));
        }

        [Fact]
        public async Task Start_ResetsLockLeftByAnotherNode()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1");
            _m.Database.Query(db =>
            {
                var l = db.ScheduleLocks.Single(x => x.ScheduleId == task.Id);
                l.Status = 1;
                l.LockedNode = "ghost-node";
                l.LockedTime = DateTime.Now.AddHours(-1);
                return db.SaveChanges();
            });

            await _m.Schedules.Start(_m.Schedules.QueryById(task.Id));

            var lockEntity = _m.Database.Query(db => db.ScheduleLocks.Single(x => x.ScheduleId == task.Id));
            Assert.Equal(0, lockEntity.Status);
            Assert.Null(lockEntity.LockedNode);
            Assert.Null(lockEntity.LockedTime);
        }

        [Fact]
        public async Task Start_WorkerRefuses_StopsAgainAndKeepsTaskStopped()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1");
            FailPath("/api/quartz/start");

            var result = await _m.Schedules.Start(_m.Schedules.QueryById(task.Id));

            Assert.False(result.Success);
            Assert.Equal("任务启动失败!", result.Message);
            var saved = _m.GetSchedule(task.Id);
            Assert.Equal((int)ScheduleStatus.Stop, saved.Status);
            Assert.Null(saved.NextRunTime);
            Assert.Equal("/api/quartz/stop", _m.Http.Requests.Last().Path);
        }

        [Fact]
        public async Task Start_FirstStopFails_StillStarts()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1");
            FailPath("/api/quartz/stop");

            var result = await _m.Schedules.Start(_m.Schedules.QueryById(task.Id));

            Assert.True(result.Success, result.Message);
            Assert.Equal((int)ScheduleStatus.Running, _m.GetSchedule(task.Id).Status);
        }

        [Fact]
        public async Task Start_NoRunningExecutor_Throws()
        {
            _m.AddWorker("w1", status: 0);
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1");

            //The controller lets the global exception filter answer this case
            await Assert.ThrowsAsync<InvalidOperationException>(() => _m.Schedules.Start(_m.Schedules.QueryById(task.Id)));
        }

        [Fact]
        public async Task Start_Rejects_NullRunningAndExpiredTasks()
        {
            var running = _m.AddSchedule(ScheduleStatus.Running);
            var expired = MasterServices.NewSchedule("expired");
            expired.EndDate = DateTime.Now.AddMinutes(-1);
            _m.Database.Seed(expired);

            Assert.Equal("任务信息不能为空！", (await _m.Schedules.Start(null)).Message);
            Assert.Equal("任务在停止状态下才能启动！", (await _m.Schedules.Start(_m.Schedules.QueryById(running.Id))).Message);
            Assert.Equal("任务结束时间不能小于当前时间！", (await _m.Schedules.Start(_m.Schedules.QueryById(expired.Id))).Message);
            Assert.Empty(_m.Http.Requests);
        }

        #endregion

        #region Pause / Resume / RunOnce

        [Fact]
        public async Task Pause_RunningTask_MarksPaused()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1");

            var result = await _m.Schedules.Pause(task.Id);

            Assert.True(result.Success, result.Message);
            Assert.Equal((int)ScheduleStatus.Paused, _m.GetSchedule(task.Id).Status);
            Assert.Equal(new[] { "/api/quartz/pause" }, _m.Http.Requests.Select(x => x.Path).ToArray());
        }

        [Fact]
        public async Task Pause_WorkerRefuses_ResumesAndKeepsRunning()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1");
            FailPath("/api/quartz/pause");

            var result = await _m.Schedules.Pause(task.Id);

            Assert.False(result.Success);
            Assert.Equal((int)ScheduleStatus.Running, _m.GetSchedule(task.Id).Status);
            Assert.Equal("/api/quartz/resume", _m.Http.Requests.Last().Path);
        }

        [Theory]
        [InlineData(ScheduleStatus.Stop)]
        [InlineData(ScheduleStatus.Paused)]
        public async Task Pause_TaskNotRunning_IsRejected(ScheduleStatus status)
        {
            var task = _m.AddSchedule(status, "t", "w1");

            var result = await _m.Schedules.Pause(task.Id);

            Assert.Equal("当前任务状态下不能暂停!", result.Message);
            Assert.Empty(_m.Http.Requests);
        }

        [Fact]
        public async Task Resume_PausedTask_MarksRunning()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Paused, "t", "w1");

            var result = await _m.Schedules.Resume(task.Id);

            Assert.True(result.Success, result.Message);
            Assert.Equal((int)ScheduleStatus.Running, _m.GetSchedule(task.Id).Status);
        }

        [Fact]
        public async Task Resume_WorkerRefuses_PausesAgainAndKeepsPaused()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Paused, "t", "w1");
            FailPath("/api/quartz/resume");

            var result = await _m.Schedules.Resume(task.Id);

            Assert.False(result.Success);
            Assert.Equal((int)ScheduleStatus.Paused, _m.GetSchedule(task.Id).Status);
            Assert.Equal("/api/quartz/pause", _m.Http.Requests.Last().Path);
        }

        [Fact]
        public async Task Resume_TaskNotPaused_IsRejected()
        {
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1");

            Assert.Equal("当前任务状态下不能恢复运行!", (await _m.Schedules.Resume(task.Id)).Message);
        }

        [Fact]
        public async Task RunOnce_RunningTask_RunsOnExactlyOneWorker()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2");
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1", "w2");

            var result = await _m.Schedules.RunOnce(task.Id);

            Assert.True(result.Success);
            Assert.Single(_m.Http.Requests);
            Assert.Equal("/api/quartz/runonce", _m.Http.Requests[0].Path);
        }

        [Fact]
        public async Task RunOnce_WorkerRefuses_Fails()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1");
            FailPath("/api/quartz/runonce");

            Assert.Equal("任务运行失败!", (await _m.Schedules.RunOnce(task.Id)).Message);
        }

        [Fact]
        public async Task RunOnce_TaskNotRunning_IsRejected()
        {
            var task = _m.AddSchedule(ScheduleStatus.Paused, "t", "w1");

            Assert.Equal("任务不在运行状态下!", (await _m.Schedules.RunOnce(task.Id)).Message);
        }

        #endregion

        #region Stop / Delete

        [Theory]
        [InlineData(ScheduleStatus.Running)]
        [InlineData(ScheduleStatus.Paused)]
        public async Task Stop_StopsOnWorkersAndMarksStopped(ScheduleStatus status)
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(status, "t", "w1");

            var result = await _m.Schedules.Stop(task.Id);

            Assert.True(result.Success, result.Message);
            var saved = _m.GetSchedule(task.Id);
            Assert.Equal((int)ScheduleStatus.Stop, saved.Status);
            Assert.Null(saved.NextRunTime);
            Assert.Equal(new[] { "/api/quartz/stop" }, _m.Http.Requests.Select(x => x.Path).ToArray());
        }

        [Fact]
        public async Task Stop_NoAvailableWorker_StillMarksStopped()
        {
            _m.AddWorker("w1", status: 0);
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1");

            var result = await _m.Schedules.Stop(task.Id);

            Assert.True(result.Success, result.Message);
            Assert.Equal((int)ScheduleStatus.Stop, _m.GetSchedule(task.Id).Status);
            Assert.Empty(_m.Http.Requests);
        }

        [Fact]
        public async Task Stop_WorkerRefuses_KeepsStatus()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1");
            FailPath("/api/quartz/stop");

            var result = await _m.Schedules.Stop(task.Id);

            Assert.Equal("任务停止失败!", result.Message);
            Assert.Equal((int)ScheduleStatus.Running, _m.GetSchedule(task.Id).Status);
        }

        [Fact]
        public async Task Stop_StoppedOrMissingTask_IsRejected()
        {
            var task = _m.AddSchedule(ScheduleStatus.Stop);

            Assert.Equal("当前任务状态下不能停止!", (await _m.Schedules.Stop(task.Id)).Message);
            Assert.Equal("当前任务状态下不能停止!", (await _m.Schedules.Stop(Guid.NewGuid())).Message);
        }

        [Fact]
        public void Delete_StoppedTask_MarksDeletedAndRemovesRelations()
        {
            var parent = _m.AddSchedule(ScheduleStatus.Stop, "parent", "w1");
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1");
            _m.Database.Seed(
                new ScheduleKeeperEntity { ScheduleId = task.Id, UserId = 1 },
                new ScheduleHttpOptionEntity { ScheduleId = task.Id, RequestUrl = "http://x", Method = "GET", ContentType = "text/plain" },
                new ScheduleReferenceEntity { ScheduleId = task.Id, ChildId = Guid.NewGuid() },
                new ScheduleReferenceEntity { ScheduleId = parent.Id, ChildId = task.Id });

            var result = _m.Schedules.Delete(task.Id);

            Assert.True(result.Success, result.Message);
            Assert.Equal((int)ScheduleStatus.Deleted, _m.GetSchedule(task.Id).Status);
            _m.Database.Query(db =>
            {
                Assert.False(db.ScheduleExecutors.Any(x => x.ScheduleId == task.Id));
                Assert.False(db.ScheduleKeepers.Any(x => x.ScheduleId == task.Id));
                Assert.False(db.ScheduleLocks.Any(x => x.ScheduleId == task.Id));
                Assert.False(db.ScheduleHttpOptions.Any(x => x.ScheduleId == task.Id));
                //References in both directions are removed
                Assert.False(db.ScheduleReferences.Any(x => x.ScheduleId == task.Id || x.ChildId == task.Id));
                //Other tasks keep their data
                Assert.True(db.ScheduleExecutors.Any(x => x.ScheduleId == parent.Id));
                return 0;
            });
        }

        [Theory]
        [InlineData(ScheduleStatus.Running)]
        [InlineData(ScheduleStatus.Paused)]
        [InlineData(ScheduleStatus.Deleted)]
        public void Delete_TaskNotStopped_IsRejected(ScheduleStatus status)
        {
            var task = _m.AddSchedule(status, "t", "w1");

            Assert.Equal("当前任务状态下不能删除!", _m.Schedules.Delete(task.Id).Message);
            Assert.Equal((int)status, _m.GetSchedule(task.Id).Status);
        }

        #endregion

        #region RunningRecovery

        private async Task WaitFor(Func<bool> condition)
        {
            for (int i = 0; i < 100 && !condition(); i++) await Task.Delay(20);
        }

        [Fact]
        public async Task RunningRecovery_StartsEveryRunningTaskAgain()
        {
            _m.AddWorker("w1");
            var running = Enumerable.Range(0, 3).Select(i => _m.AddSchedule(ScheduleStatus.Running, $"r{i}", "w1")).ToList();
            _m.AddSchedule(ScheduleStatus.Stop, "stopped", "w1");
            _m.AddSchedule(ScheduleStatus.Paused, "paused", "w1");

            _m.Schedules.RunningRecovery();
            await WaitFor(() => _m.Http.Requests.Count(x => x.Path == "/api/quartz/start") >= running.Count);
            await Task.Delay(100);

            var started = _m.Http.Requests.Where(x => x.Path == "/api/quartz/start").Select(x => x.Body).OrderBy(x => x).ToArray();
            Assert.Equal(running.Select(x => $"sid={x.Id}").OrderBy(x => x).ToArray(), started);
            Assert.All(running, x => Assert.Equal((int)ScheduleStatus.Running, _m.GetSchedule(x.Id).Status));
        }

        [Fact]
        public async Task RunningRecovery_WorkerRefuses_MarksTaskStopped()
        {
            _m.AddWorker("w1");
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1");
            _m.Http.Responder = req => req.RequestUri.AbsolutePath == "/api/quartz/start"
                ? FakeHttpHandler.Status(HttpStatusCode.InternalServerError)
                : new HttpResponseMessage(HttpStatusCode.OK);

            _m.Schedules.RunningRecovery();
            await WaitFor(() => _m.GetSchedule(task.Id).Status == (int)ScheduleStatus.Stop);

            Assert.Equal((int)ScheduleStatus.Stop, _m.GetSchedule(task.Id).Status);
        }

        #endregion

        #region Queries

        [Fact]
        public void QueryTracePager_ListsNewestRunsFirst()
        {
            var sid = Guid.NewGuid();
            _m.Database.Seed(Enumerable.Range(0, 5)
                .Select(i => (object)new ScheduleTraceEntity { TraceId = Guid.NewGuid(), ScheduleId = sid, Node = $"n{i}", StartTime = DateTime.Now.AddMinutes(i), EndTime = DateTime.Now, Result = 1 })
                .ToArray());
            var pager = new ListPager<ScheduleTraceEntity>(1, 3);
            pager.AddFilter(x => x.ScheduleId == sid);

            var page = _m.Schedules.QueryTracePager(pager);

            Assert.Equal(new[] { "n4", "n3", "n2" }, page.Rows.Select(x => x.Node).ToArray());
        }

        [Fact]
        public void QueryTraceDetail_PagesTheRunsLogsNewestFirst()
        {
            var traceId = Guid.NewGuid();
            _m.Database.Seed(
                new SystemLogEntity { Category = 1, Message = "start", TraceId = traceId, CreateTime = DateTime.Now.AddSeconds(-2) },
                new SystemLogEntity { Category = 1, Message = "end", TraceId = traceId, CreateTime = DateTime.Now },
                new SystemLogEntity { Category = 1, Message = "other", TraceId = Guid.NewGuid(), CreateTime = DateTime.Now });
            var pager = new ListPager<SystemLogEntity>(1, 10);
            pager.AddFilter(x => x.TraceId == traceId);

            var page = _m.Schedules.QueryTraceDetail(pager);

            Assert.Equal(2, page.Total);
            Assert.Equal(new[] { "end", "start" }, page.Rows.Select(x => x.Message).ToArray());
        }

        [Fact]
        public void QueryPager_ExcludesDeletedTasks_AndPagesNewestFirst()
        {
            for (int i = 0; i < 5; i++)
            {
                var s = MasterServices.NewSchedule($"t{i}");
                s.CreateTime = DateTime.Now.AddMinutes(i);
                _m.Database.Seed(s);
            }
            _m.AddSchedule(ScheduleStatus.Deleted, "deleted");

            var page = _m.Schedules.QueryPager(new ListPager<ScheduleInfo>(1, 2), null);

            Assert.Equal(5, page.Total);
            Assert.Equal(new[] { "t4", "t3" }, page.Rows.Select(x => x.Title).ToArray());
            var last = _m.Schedules.QueryPager(new ListPager<ScheduleInfo>(3, 2), null);
            Assert.Equal(new[] { "t0" }, last.Rows.Select(x => x.Title).ToArray());
        }

        [Fact]
        public void QueryPager_FiltersByWorkerAndKeeper()
        {
            var a = _m.AddSchedule(ScheduleStatus.Stop, "a", "w1");
            var b = _m.AddSchedule(ScheduleStatus.Stop, "b", "w2");
            _m.AddSchedule(ScheduleStatus.Stop, "c", "w1");
            _m.Database.Seed(new ScheduleKeeperEntity { ScheduleId = a.Id, UserId = 7 }, new ScheduleKeeperEntity { ScheduleId = b.Id, UserId = 7 });

            var byWorker = _m.Schedules.QueryPager(new ListPager<ScheduleInfo>(1, 10), null, "w1");
            var byKeeper = _m.Schedules.QueryPager(new ListPager<ScheduleInfo>(1, 10), 7);

            Assert.Equal(new[] { "a", "c" }, byWorker.Rows.Select(x => x.Title).OrderBy(x => x).ToArray());
            Assert.Equal(new[] { "w1" }, byWorker.Rows.First().Executors);
            Assert.Equal(new[] { "a", "b" }, byKeeper.Rows.Select(x => x.Title).OrderBy(x => x).ToArray());
        }

        [Fact]
        public void QueryPager_ByKeeperAndWorker_AppliesBothFilters()
        {
            var a = _m.AddSchedule(ScheduleStatus.Stop, "a", "w1");
            var b = _m.AddSchedule(ScheduleStatus.Stop, "b", "w2");
            _m.Database.Seed(new ScheduleKeeperEntity { ScheduleId = a.Id, UserId = 7 }, new ScheduleKeeperEntity { ScheduleId = b.Id, UserId = 7 });

            var page = _m.Schedules.QueryPager(new ListPager<ScheduleInfo>(1, 10), 7, "w1");

            Assert.Equal(new[] { "a" }, page.Rows.Select(x => x.Title).ToArray());
        }

        [Fact]
        public void QueryScheduleContext_ReturnsKeepersChildrenAndExecutors()
        {
            var child = _m.AddSchedule(title: "child");
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1");
            _m.Database.Seed(
                new ScheduleKeeperEntity { ScheduleId = task.Id, UserId = 1 },
                new ScheduleReferenceEntity { ScheduleId = task.Id, ChildId = child.Id },
                new ScheduleReferenceEntity { ScheduleId = task.Id, ChildId = task.Id });

            var context = _m.Schedules.QueryScheduleContext(task.Id);

            Assert.Equal(task.Id, context.Schedule.Id);
            Assert.Equal("admin", context.Keepers.Single().Key);
            //A reference to itself is not a child
            Assert.Equal("child", context.Children.Single().Value);
            Assert.Equal(new[] { "w1" }, context.Executors);
        }

        [Fact]
        public void QueryScheduleContext_MissingTask_HasNoRelations()
        {
            var context = _m.Schedules.QueryScheduleContext(Guid.NewGuid());

            Assert.Null(context.Schedule);
            Assert.Null(context.Keepers);
        }

        [Fact]
        public void QueryScheduleCount_CountsNotDeletedTasksByStatus()
        {
            _m.AddSchedule(ScheduleStatus.Stop);
            _m.AddSchedule(ScheduleStatus.Running);
            _m.AddSchedule(ScheduleStatus.Running);
            _m.AddSchedule(ScheduleStatus.Deleted);

            Assert.Equal(3, _m.Schedules.QueryScheduleCount(null));
            Assert.Equal(2, _m.Schedules.QueryScheduleCount((int)ScheduleStatus.Running));
            Assert.Equal(0, _m.Schedules.QueryScheduleCount((int)ScheduleStatus.Deleted));
        }

        [Fact]
        public void TraceStatistics_CountsAndWeeklyReport()
        {
            long today = DateTime.Today.ToTimeStamp();
            long threeDaysAgo = DateTime.Today.AddDays(-3).ToTimeStamp();
            long longAgo = DateTime.Today.AddDays(-30).ToTimeStamp();
            _m.Database.Seed(
                new TraceStatisticsEntity { DateNum = 1, DateStamp = today, Success = 5, Fail = 2, Other = 1, LastUpdateTime = DateTime.Now },
                new TraceStatisticsEntity { DateNum = 2, DateStamp = threeDaysAgo, Success = 3, Fail = 0, Other = 0, LastUpdateTime = DateTime.Now },
                new TraceStatisticsEntity { DateNum = 3, DateStamp = longAgo, Success = 100, Fail = 100, Other = 0, LastUpdateTime = DateTime.Now });

            Assert.Equal(211, _m.Schedules.QueryTraceCount(null));
            Assert.Equal(108, _m.Schedules.QueryTraceCount(1));
            Assert.Equal(102, _m.Schedules.QueryTraceCount(2));
            Assert.Equal(0, _m.Schedules.QueryTraceCount(3));

            var weekly = _m.Schedules.QueryTraceWeeklyReport(1).ToList();
            //The last 10 days, oldest first, missing days count as 0
            Assert.Equal(10, weekly.Count);
            Assert.Equal(DateTime.Today.AddDays(-9).ToTimeStamp(), weekly.First().Key);
            Assert.Equal(new KeyValuePair<long, int>(today, 5), weekly.Last());
            Assert.Equal(3, weekly.Single(x => x.Key == threeDaysAgo).Value);
            Assert.Equal(8, weekly.Sum(x => x.Value));
            Assert.Equal(8, _m.Schedules.QueryTraceWeeklyReport(null).Single(x => x.Key == today).Value);
            Assert.Equal(2, _m.Schedules.QueryTraceWeeklyReport(2).Single(x => x.Key == today).Value);
        }

        [Fact]
        public void RunTrace_AddThenUpdate()
        {
            var task = _m.AddSchedule();

            var traceId = _m.Schedules.AddRunTrace(task.Id);
            Assert.True(_m.Schedules.UpdateRunTrace(traceId, 12.5, ScheduleRunResult.Success));

            var trace = _m.Database.Query(db => db.ScheduleTraces.Single(x => x.TraceId == traceId));
            Assert.Equal(task.Id, trace.ScheduleId);
            Assert.Equal((int)ScheduleRunResult.Success, trace.Result);
            Assert.Equal(12.5, trace.ElapsedTime);
            Assert.False(_m.Schedules.UpdateRunTrace(Guid.Empty, 1, ScheduleRunResult.Failed));
        }

        #endregion
    }
}
