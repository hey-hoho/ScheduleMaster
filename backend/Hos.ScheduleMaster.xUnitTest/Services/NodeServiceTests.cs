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

        private ServerNodeEntity Node(string name) => _m.GetNode(name);

        private void AddMaster() => _m.Database.Seed(new ServerNodeEntity { NodeName = "master-node", NodeType = "master", AccessProtocol = "http", Host = "m:30000", Status = 2, Priority = 1 });

        [Fact]
        public void SetPriority_ChangesNothingElse()
        {
            _m.AddWorker("w1", secret: "keep");
            AddMaster();

            Assert.True(_m.Nodes.SetPriority("w1", 5));
            Assert.False(_m.Nodes.SetPriority("missing", 5));
            Assert.False(_m.Nodes.SetPriority("master-node", 5));

            var node = Node("w1");
            Assert.Equal((5, "keep", 2, 1L), (node.Priority, node.AccessSecret, node.Status, node.HeartbeatSeq));
            Assert.Equal(1, Node("master-node").Priority);
        }

        [Fact]
        public void DeleteNode_RemovesNodeAndItsExecutors()
        {
            _m.AddWorker("w1", status: 0);
            var task = _m.AddSchedule(ScheduleStatus.Stop, "t", "w1", "w2");

            Assert.True(_m.Nodes.DeleteNode("w1"));

            Assert.Null(Node("w1"));
            Assert.Equal(new[] { "w2" }, _m.Database.Query(db => db.ScheduleExecutors.Where(x => x.ScheduleId == task.Id).Select(x => x.WorkerName).ToArray()));
        }

        [Fact]
        public void DeleteNode_OnlineOrMissingNodeOrMaster_IsRejected()
        {
            _m.AddWorker("w1", status: 2);
            _m.AddWorker("w2", status: 1);
            AddMaster();

            Assert.False(_m.Nodes.DeleteNode("w1"));
            Assert.False(_m.Nodes.DeleteNode("w2"));
            Assert.False(_m.Nodes.DeleteNode("missing"));
            Assert.False(_m.Nodes.DeleteNode("master-node"));
            Assert.Equal(3, _m.Database.Query(db => db.ServerNodes.Count()));
        }

        [Fact]
        public void DeleteNode_CrashedNode_WorksOnceItCountsAsOffline()
        {
            _m.AddWorker("w1", status: 2);
            _m.Watch();
            Assert.False(_m.Nodes.DeleteNode("w1"));

            _m.Pass(30);

            Assert.True(_m.Nodes.DeleteNode("w1"));
        }

        [Fact]
        public async Task SetDesiredState_TellsTheWorkerAndReturnsItsState()
        {
            _m.AddWorker("w1", status: 2, secret: "s1");
            //The worker stops scheduling and writes its status before it answers
            _m.Http.Responder = _ =>
            {
                _m.Database.Query(db => { db.ServerNodes.Single().Status = 1; return db.SaveChanges(); });
                return new HttpResponseMessage(HttpStatusCode.OK);
            };

            Assert.Equal(NodeState.Idle, await _m.Nodes.SetDesiredState("w1", false));

            var request = _m.Http.Requests.Single();
            Assert.Equal(("/api/server/sync", "s1"), (request.Path, request.Secret));
            Assert.Equal(1, Node("w1").DesiredState);
        }

        [Fact]
        public async Task SetDesiredState_UnreachableWorker_IsStillSaved()
        {
            _m.AddWorker("w1", status: 1);
            _m.Http.Responder = _ => throw new HttpRequestException("connection refused");

            Assert.Equal(NodeState.Starting, await _m.Nodes.SetDesiredState("w1", true));

            Assert.Equal(2, Node("w1").DesiredState);
        }

        [Fact]
        public async Task SetDesiredState_OfflineWorker_IsSavedWithoutACall()
        {
            _m.AddWorker("w1", status: 0);

            Assert.Equal(NodeState.Offline, await _m.Nodes.SetDesiredState("w1", false));

            Assert.Equal(1, Node("w1").DesiredState);
            Assert.Empty(_m.Http.Requests);
        }

        [Fact]
        public async Task SetDesiredState_MasterOrMissingNode_IsRejected()
        {
            AddMaster();

            Assert.Null(await _m.Nodes.SetDesiredState("master-node", false));
            Assert.Null(await _m.Nodes.SetDesiredState("missing", false));
            Assert.Equal(2, Node("master-node").DesiredState);
        }

        [Fact]
        public void WorkerQueries_IgnoreMasterNodes()
        {
            _m.AddWorker("w1", status: 2);
            _m.AddWorker("w2", status: 0);
            AddMaster();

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
        public void GetAllAvaliableWorker_LeavesOutWorkersThatCannotTakeTasks()
        {
            _m.AddWorker("ok");
            foreach (var (name, desired, status) in new[] { ("resting", 1, 2), ("starting", 2, 1), ("stopping", 2, 3) })
            {
                _m.AddWorker(name);
                _m.Database.Query(db =>
                {
                    var node = db.ServerNodes.Single(x => x.NodeName == name);
                    (node.DesiredState, node.Status) = (desired, status);
                    return db.SaveChanges();
                });
            }
            _m.AddWorker("crashed");
            _m.Watch();
            _m.Pass(30, "ok", "resting", "starting", "stopping");

            Assert.Equal(new[] { "ok" }, _m.Nodes.GetAllAvaliableWorker().Select(x => x.NodeName).ToArray());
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

    public class NodeMonitorTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices();

        public void Dispose() => _m.Dispose();

        private NodeState State(string name) => _m.Monitor.GetState(_m.GetNode(name));

        private Guid LockBy(string owner)
        {
            var task = _m.AddSchedule(ScheduleStatus.Running, "t");
            _m.Database.Query(db =>
            {
                var l = db.ScheduleLocks.Single(x => x.ScheduleId == task.Id);
                (l.Status, l.LockedNode, l.LockedTime) = (1, owner, DateTime.Now);
                return db.SaveChanges();
            });
            return task.Id;
        }

        private bool IsLocked(Guid id) => _m.Database.Query(db => db.ScheduleLocks.Single(x => x.ScheduleId == id).Status == 1);

        [Theory]
        [InlineData(2, 2, NodeState.Running)]
        [InlineData(2, 1, NodeState.Starting)]
        [InlineData(1, 2, NodeState.Resting)]
        [InlineData(1, 1, NodeState.Idle)]
        [InlineData(1, 3, NodeState.Stopping)]
        [InlineData(2, 3, NodeState.Stopping)]
        public void GetState_CombinesWhatIsWantedAndWhatIs(int desired, int status, NodeState expected)
        {
            var node = new ServerNodeEntity { NodeName = "w1", NodeType = "worker", InstanceId = "i", DesiredState = desired, Status = status };

            Assert.Equal(expected, _m.Monitor.GetState(node));
            node.InstanceId = null;
            Assert.Equal(NodeState.Offline, _m.Monitor.GetState(node));
        }

        [Fact]
        public void Worker_GoesOfflineAfterALeaseWithoutHeartbeat()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2");
            //Before the first check and during the first lease nothing is known, so they count as online
            Assert.Equal(NodeState.Running, State("w1"));
            _m.Watch();

            _m.Pass(25, "w2");
            Assert.Equal(NodeState.Running, State("w1"));

            _m.Pass(5, "w2");
            Assert.Equal(NodeState.Offline, State("w1"));
            Assert.Equal(NodeState.Running, State("w2"));
        }

        [Fact]
        public void Worker_IsJudgedByItsOwnLease()
        {
            _m.AddWorker("w1");
            _m.Database.Query(db => { db.ServerNodes.Single().LeaseSeconds = 60; return db.SaveChanges(); });
            _m.Watch();

            _m.Pass(55);
            Assert.Equal(NodeState.Running, State("w1"));
            _m.Pass(5);
            Assert.Equal(NodeState.Offline, State("w1"));
        }

        [Fact]
        public void Worker_IsOnlineAgainWithItsNextHeartbeat()
        {
            _m.AddWorker("w1");
            _m.Watch();
            _m.Pass(30);
            Assert.Equal(NodeState.Offline, State("w1"));

            _m.Pass(5, "w1");

            Assert.Equal(NodeState.Running, State("w1"));
        }

        [Fact]
        public void Worker_NewProcess_IsOnlineAtOnce()
        {
            _m.AddWorker("w1");
            _m.Watch();
            _m.Pass(30);

            _m.Database.Query(db => { db.ServerNodes.Single().InstanceId = "new"; return db.SaveChanges(); });

            Assert.Equal(NodeState.Running, State("w1"));
        }

        [Fact]
        public void GoingOffline_ReleasesOnlyTheLocksOfThatProcess()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2");
            var first = LockBy(MasterServices.InstanceOf("w1"));
            var second = LockBy(MasterServices.InstanceOf("w2"));
            _m.Watch();

            _m.Pass(25, "w2");
            Assert.True(IsLocked(first));
            _m.Pass(5, "w2");

            Assert.False(IsLocked(first));
            Assert.True(IsLocked(second));
        }

        [Fact]
        public void AfterTheMasterCouldNotRead_WorkersGetAFullLeaseAgain()
        {
            _m.AddWorker("w1");
            var id = LockBy(MasterServices.InstanceOf("w1"));
            _m.Watch();

            //The database was down for the master, and probably for the worker too
            _m.Time.Advance(120);
            _m.Watch();
            Assert.Equal(NodeState.Running, State("w1"));
            Assert.True(IsLocked(id));

            _m.Pass(30);
            Assert.Equal(NodeState.Offline, State("w1"));
        }

        [Fact]
        public void Master_HasNoLease()
        {
            Assert.Equal(NodeState.Running, _m.Monitor.GetState(new ServerNodeEntity { NodeName = "m", NodeType = "master", Status = 2 }));
            Assert.Equal(NodeState.Offline, _m.Monitor.GetState(new ServerNodeEntity { NodeName = "m", NodeType = "master", Status = 0 }));
        }
    }
}
