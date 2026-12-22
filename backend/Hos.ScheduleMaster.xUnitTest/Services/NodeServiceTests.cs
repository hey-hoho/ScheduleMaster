using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using System.Net;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Services
{
    public class NodeServiceTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices();

        public void Dispose() => _m.Dispose();

        [Fact]
        public void AddNode_StartsOffline()
        {
            var node = new ServerNodeEntity { NodeName = "w1", NodeType = "worker", AccessProtocol = "http", Host = "h:1", Status = 2, Priority = 1 };

            Assert.True(_m.Nodes.AddNode(node));

            Assert.Equal(0, _m.Database.Query(db => db.ServerNodes.Single(x => x.NodeName == "w1").Status));
        }

        [Fact]
        public void EditNode_UpdatesConnectionFieldsOnly()
        {
            _m.AddWorker("w1", status: 2, secret: "keep");

            var ok = _m.Nodes.EditNode(new ServerNodeEntity { NodeName = "w1", NodeType = "master", AccessProtocol = "https", Host = "new:2", MachineName = "m2", Priority = 5, MaxConcurrency = 8, Status = 0, AccessSecret = "x" });

            Assert.True(ok);
            var saved = _m.Database.Query(db => db.ServerNodes.Single(x => x.NodeName == "w1"));
            Assert.Equal("https", saved.AccessProtocol);
            Assert.Equal("new:2", saved.Host);
            Assert.Equal(5, saved.Priority);
            Assert.Equal(8, saved.MaxConcurrency);
            Assert.Equal("worker", saved.NodeType);
            Assert.Equal(2, saved.Status);
            Assert.Equal("keep", saved.AccessSecret);
        }

        [Fact]
        public void DeleteNode_RemovesNodeAndItsExecutors()
        {
            _m.AddWorker("w1", status: 1);
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1", "w2");

            Assert.True(_m.Nodes.DeleteNode("w1"));

            Assert.Null(_m.Database.Query(db => db.ServerNodes.FirstOrDefault(x => x.NodeName == "w1")));
            Assert.Equal(new[] { "w2" }, _m.Database.Query(db => db.ScheduleExecutors.Where(x => x.ScheduleId == task.Id).Select(x => x.WorkerName).ToArray()));
        }

        [Fact]
        public void DeleteNode_RunningOrMissingNode_IsRejected()
        {
            _m.AddWorker("w1", status: 2);

            Assert.False(_m.Nodes.DeleteNode("w1"));
            Assert.False(_m.Nodes.DeleteNode("missing"));
            Assert.NotNull(_m.Database.Query(db => db.ServerNodes.FirstOrDefault(x => x.NodeName == "w1")));
        }

        [Fact]
        public void WorkerQueries_IgnoreMasterNodes()
        {
            _m.AddWorker("w1", status: 2);
            _m.AddWorker("w2", status: 0);
            _m.Database.Seed(new ServerNodeEntity { NodeName = "master-node", NodeType = "master", AccessProtocol = "http", Host = "m:30000", Status = 2 });

            Assert.Equal(2, _m.Nodes.QueryWorkerCount(null));
            Assert.Equal(1, _m.Nodes.QueryWorkerCount(2));
            Assert.Equal(new[] { "w1", "w2" }, _m.Nodes.QueryWorkerList().Select(x => x.NodeName).OrderBy(x => x).ToArray());
            Assert.Equal(new[] { "w1" }, _m.Nodes.GetAllAvaliableWorker().Select(x => x.NodeName).ToArray());
            Assert.Equal(3, _m.Nodes.QueryNodePager(new ListPager<ServerNodeEntity>(1, 10)).Total);
        }

        [Fact]
        public void GetAvaliableWorkerForSchedule_OnlyRunningExecutorsOfThatTask()
        {
            _m.AddWorker("w1", status: 2);
            _m.AddWorker("w2", status: 1);
            _m.AddWorker("w3", status: 2);
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1", "w2");

            var workers = _m.Nodes.GetAvaliableWorkerForSchedule(task.Id);

            Assert.Equal(new[] { "w1" }, workers.Select(x => x.NodeName).ToArray());
        }

        [Fact]
        public void GetAvaliableWorkerByPriority_ReturnsDistinctWorkersUpToSize()
        {
            _m.AddWorker("w1", priority: 1);
            _m.AddWorker("w2", priority: 2);
            _m.AddWorker("w3", priority: 3);

            for (int i = 0; i < 20; i++)
            {
                var two = _m.Nodes.GetAvaliableWorkerByPriority(null, 2);
                Assert.Equal(2, two.Select(x => x.NodeName).Distinct().Count());
            }
            Assert.Equal(3, _m.Nodes.GetAvaliableWorkerByPriority(null, 10).Count);
        }

        [Fact]
        public void GetAvaliableWorkerByPriority_ForTask_UsesItsExecutors()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2");
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w2");

            Assert.Equal("w2", _m.Nodes.GetAvaliableWorkerByPriority(task.Id).Single().NodeName);
            Assert.Empty(_m.Nodes.GetAvaliableWorkerByPriority(Guid.NewGuid()));
        }

        [Fact]
        public void WorkerSelect_PicksInProportionToPriority()
        {
            var list = new List<ServerNodeEntity>
            {
                new ServerNodeEntity { NodeName = "light", Priority = 1 },
                new ServerNodeEntity { NodeName = "heavy", Priority = 3 },
                new ServerNodeEntity { NodeName = "never", Priority = 0 }
            };

            var picks = Enumerable.Range(0, 8000).Select(_ => _m.Nodes.WorkerSelect(list).NodeName).ToList();

            double heavyShare = picks.Count(x => x == "heavy") / (double)picks.Count;
            Assert.InRange(heavyShare, 0.70, 0.80);
            Assert.DoesNotContain("never", picks);
        }

        [Fact]
        public void GetAvaliableWorkerByPriority_AllPrioritiesZero_DoesNotHang()
        {
            _m.AddWorker("w1", priority: 0);
            _m.AddWorker("w2", priority: 0);

            var call = Task.Run(() => _m.Nodes.GetAvaliableWorkerByPriority(null, 2));

            Assert.True(call.Wait(TimeSpan.FromSeconds(5)), "selecting workers whose priority is 0 never returns");
            Assert.Equal(2, call.Result.Count(x => x != null));
        }

        [Fact]
        public void GetAvaliableWorkerByPriority_SomePrioritiesZero_StillFillsTheSize()
        {
            _m.AddWorker("weighted", priority: 5);
            _m.AddWorker("zero", priority: 0);

            var call = Task.Run(() => _m.Nodes.GetAvaliableWorkerByPriority(null, 2));

            Assert.True(call.Wait(TimeSpan.FromSeconds(5)), "selecting a worker whose priority is 0 never returns");
            Assert.Equal(new[] { "weighted", "zero" }, call.Result.Select(x => x.NodeName).OrderBy(x => x).ToArray());
        }

        [Fact]
        public void GetAvaliableWorkerByPriority_PrefersWeightedWorkers()
        {
            _m.AddWorker("a", priority: 1);
            _m.AddWorker("b", priority: 1);
            _m.AddWorker("zero", priority: 0);

            for (int i = 0; i < 50; i++)
            {
                var picked = _m.Nodes.GetAvaliableWorkerByPriority(null, 2).Select(x => x.NodeName).OrderBy(x => x).ToArray();
                Assert.Equal(new[] { "a", "b" }, picked);
            }
        }

        [Fact]
        public void WorkerSelect_EmptyList_ReturnsNull()
        {
            Assert.Null(_m.Nodes.WorkerSelect(new List<ServerNodeEntity>()));
        }
    }

    /// <summary>
    /// Connecting nodes and the health check use the master's node setting, the config cache and ScopeDbContext
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class NodeServiceConnectionTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices().UseAsRootProvider();

        public NodeServiceConnectionTests()
        {
            ConfigurationCache.SetNode(new ServerNodeEntity { NodeName = "master-node", NodeType = "master", AccessProtocol = "http", Host = "localhost:30000" });
            ConfigurationCache.WorkerUnHealthCounter.Clear();
            ConfigurationCache.Reload();
        }

        public void Dispose() => _m.Dispose();

        private ServerNodeEntity Node(string name) => _m.Database.Query(db => db.ServerNodes.Single(x => x.NodeName == name));

        #region NodeSwich

        [Fact]
        public async Task Connect_OfflineWorker_SavesSecretAndMarksIdle()
        {
            _m.AddWorker("w1", status: 0, secret: null);
            _m.Http.Responder = _ => FakeHttpHandler.Status(HttpStatusCode.OK, "new-secret");

            Assert.True(await _m.Nodes.NodeSwich("w1", 1));

            var request = _m.Http.Requests.Single();
            Assert.Equal("/api/server/connect", request.Path);
            var node = Node("w1");
            Assert.Equal(1, node.Status);
            Assert.Equal("new-secret", node.AccessSecret);
        }

        [Fact]
        public async Task Connect_SendsMasterIdentityAndTargetName()
        {
            _m.AddWorker("w1", status: 0, secret: null);
            HttpRequestMessage seen = null;
            _m.Http.Responder = req => { seen = req; return FakeHttpHandler.Status(HttpStatusCode.OK, "s"); };

            await _m.Nodes.NodeSwich("w1", 1);

            Assert.Equal(SecurityHelper.MD5("master-node"), seen.Headers.GetValues("sm_connection").Single());
            Assert.Equal("w1", seen.Headers.GetValues("sm_nameto").Single());
        }

        [Fact]
        public async Task Connect_Refused_KeepsNodeOffline()
        {
            _m.AddWorker("w1", status: 0, secret: null);
            _m.Http.Responder = _ => FakeHttpHandler.Status(HttpStatusCode.Unauthorized, "bad master");

            Assert.False(await _m.Nodes.NodeSwich("w1", 1));

            Assert.Equal(0, Node("w1").Status);
            Assert.Null(Node("w1").AccessSecret);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(1, 2)]
        [InlineData(2, 0)]
        [InlineData(2, 1)]
        [InlineData(3, 0)]
        [InlineData(3, 2)]
        [InlineData(4, 1)]
        public async Task NodeSwich_InWrongStatus_DoesNothing(int action, int nodeStatus)
        {
            _m.AddWorker("w1", status: nodeStatus);

            Assert.False(await _m.Nodes.NodeSwich("w1", action));

            Assert.Empty(_m.Http.Requests);
            Assert.Equal(nodeStatus, Node("w1").Status);
        }

        [Theory]
        [InlineData(2, 2, "/api/server/shutdown")]
        [InlineData(3, 1, "/api/server/startup")]
        public async Task NodeSwich_RestAndStart_CallTheWorker(int action, int nodeStatus, string path)
        {
            _m.AddWorker("w1", status: nodeStatus, secret: "s1");

            Assert.True(await _m.Nodes.NodeSwich("w1", action));

            var request = _m.Http.Requests.Single();
            Assert.Equal(path, request.Path);
            Assert.Equal("s1", request.Secret);
        }

        [Fact]
        public async Task NodeSwich_MasterOrMissingNode_IsRejected()
        {
            _m.Database.Seed(new ServerNodeEntity { NodeName = "master-node", NodeType = "master", AccessProtocol = "http", Host = "m:1", Status = 0 });

            Assert.False(await _m.Nodes.NodeSwich("master-node", 1));
            Assert.False(await _m.Nodes.NodeSwich("missing", 1));
            Assert.Empty(_m.Http.Requests);
        }

        #endregion

        #region WorkerHealthCheck

        private void Answer(Func<string, HttpResponseMessage> byPath)
        {
            _m.Http.Responder = req => byPath(req.RequestUri.AbsolutePath);
        }

        private void LockBy(string node, out Guid scheduleId)
        {
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", node);
            scheduleId = task.Id;
            var id = task.Id;
            _m.Database.Query(db =>
            {
                var l = db.ScheduleLocks.Single(x => x.ScheduleId == id);
                l.Status = 1;
                l.LockedNode = node;
                l.LockedTime = DateTime.Now;
                return db.SaveChanges();
            });
        }

        [Fact]
        public void HealthCheck_HealthyWorker_UpdatesLastUpdateTime()
        {
            var before = _m.AddWorker("w1", status: 2).LastUpdateTime;

            _m.Nodes.WorkerHealthCheck();

            var node = Node("w1");
            Assert.Equal(2, node.Status);
            Assert.True(node.LastUpdateTime > before);
            Assert.Equal(new[] { "/health", "/api/server/ping" }, _m.Http.Requests.Select(x => x.Path).ToArray());
        }

        [Fact]
        public void HealthCheck_SkipsOfflineWorkers()
        {
            _m.AddWorker("w1", status: 0);

            _m.Nodes.WorkerHealthCheck();

            Assert.Empty(_m.Http.Requests);
        }

        [Fact]
        public void HealthCheck_UnreachableWorker_GoesOfflineAtTheLimitAndReleasesItsLocks()
        {
            _m.AddWorker("w1", status: 2);
            _m.AddWorker("w2", status: 2);
            LockBy("w1", out var lockedByW1);
            LockBy("w2", out var lockedByW2);
            _m.Http.Responder = req => req.RequestUri.Host == "w1"
                ? throw new HttpRequestException("connection refused")
                : new HttpResponseMessage(HttpStatusCode.OK);

            //System_WorkerUnHealthTimes defaults to 3
            _m.Nodes.WorkerHealthCheck();
            _m.Nodes.WorkerHealthCheck();
            Assert.Equal(2, Node("w1").Status);
            Assert.Equal(1, _m.Database.Query(db => db.ScheduleLocks.Single(x => x.ScheduleId == lockedByW1).Status));

            _m.Nodes.WorkerHealthCheck();

            var w1 = Node("w1");
            Assert.Equal(0, w1.Status);
            Assert.Null(w1.AccessSecret);
            var released = _m.Database.Query(db => db.ScheduleLocks.Single(x => x.ScheduleId == lockedByW1));
            Assert.Equal(0, released.Status);
            Assert.Null(released.LockedNode);
            //Other nodes keep their state and locks
            Assert.Equal(2, Node("w2").Status);
            Assert.Equal(1, _m.Database.Query(db => db.ScheduleLocks.Single(x => x.ScheduleId == lockedByW2).Status));
        }

        [Fact]
        public void HealthCheck_RecoveryResetsTheFailureCount()
        {
            _m.AddWorker("w1", status: 2);
            bool down = true;
            _m.Http.Responder = _ => down ? throw new HttpRequestException("down") : new HttpResponseMessage(HttpStatusCode.OK);

            _m.Nodes.WorkerHealthCheck();
            _m.Nodes.WorkerHealthCheck();
            down = false;
            _m.Nodes.WorkerHealthCheck();
            down = true;
            _m.Nodes.WorkerHealthCheck();
            _m.Nodes.WorkerHealthCheck();

            Assert.Equal(2, Node("w1").Status);
        }

        [Fact]
        public void HealthCheck_FailureLimitComesFromConfig()
        {
            _m.Database.Query(db =>
            {
                db.SystemConfigs.Single(x => x.Key == "System_WorkerUnHealthTimes").Value = "1";
                return db.SaveChanges();
            });
            ConfigurationCache.Reload();
            _m.AddWorker("w1", status: 2);
            _m.Http.Responder = _ => FakeHttpHandler.Status(HttpStatusCode.ServiceUnavailable);

            _m.Nodes.WorkerHealthCheck();

            Assert.Equal(0, Node("w1").Status);
        }

        [Fact]
        public void HealthCheck_DisconnectedRunningWorker_ReconnectsAndStartsIt()
        {
            _m.AddWorker("w1", status: 2, secret: "old");
            Answer(path => path switch
            {
                "/api/server/ping" => FakeHttpHandler.Status(HttpStatusCode.Unauthorized),
                "/api/server/connect" => FakeHttpHandler.Status(HttpStatusCode.OK, "fresh"),
                _ => new HttpResponseMessage(HttpStatusCode.OK)
            });

            _m.Nodes.WorkerHealthCheck();

            Assert.Equal(new[] { "/health", "/api/server/ping", "/api/server/connect", "/api/server/startup" }, _m.Http.Requests.Select(x => x.Path).ToArray());
            var node = Node("w1");
            Assert.Equal("fresh", node.AccessSecret);
            //The worker marks itself running when it starts up
            Assert.Equal(1, node.Status);
        }

        [Fact]
        public void HealthCheck_DisconnectedIdleWorker_ReconnectsWithoutStarting()
        {
            _m.AddWorker("w1", status: 1, secret: "old");
            Answer(path => path switch
            {
                "/api/server/ping" => FakeHttpHandler.Status(HttpStatusCode.Unauthorized),
                "/api/server/connect" => FakeHttpHandler.Status(HttpStatusCode.OK, "fresh"),
                _ => new HttpResponseMessage(HttpStatusCode.OK)
            });

            _m.Nodes.WorkerHealthCheck();

            Assert.DoesNotContain("/api/server/startup", _m.Http.Requests.Select(x => x.Path));
            Assert.Equal("fresh", Node("w1").AccessSecret);
        }

        [Fact]
        public void HealthCheck_ReconnectRefused_CountsAsFailure()
        {
            _m.Database.Query(db =>
            {
                db.SystemConfigs.Single(x => x.Key == "System_WorkerUnHealthTimes").Value = "1";
                return db.SaveChanges();
            });
            ConfigurationCache.Reload();
            _m.AddWorker("w1", status: 2, secret: "old");
            Answer(path => path switch
            {
                "/api/server/ping" => FakeHttpHandler.Status(HttpStatusCode.Unauthorized),
                "/api/server/connect" => FakeHttpHandler.Status(HttpStatusCode.Unauthorized, "wrong master"),
                _ => new HttpResponseMessage(HttpStatusCode.OK)
            });

            _m.Nodes.WorkerHealthCheck();

            Assert.Equal(0, Node("w1").Status);
        }

        [Fact]
        public void HealthCheck_OldWorkerWithoutPing_CountsAsHealthy()
        {
            _m.AddWorker("w1", status: 2);
            Answer(path => path == "/api/server/ping" ? FakeHttpHandler.Status(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK));

            for (int i = 0; i < 5; i++) _m.Nodes.WorkerHealthCheck();

            Assert.Equal(2, Node("w1").Status);
            Assert.DoesNotContain("/api/server/connect", _m.Http.Requests.Select(x => x.Path));
        }

        #endregion
    }
}
