using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Lease;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// The lease that lets only one process act as a node
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class NodeLeaseTests : IDisposable
    {
        private readonly TestDatabase _database = new TestDatabase();
        private readonly TestLeases _leases;
        private readonly string _autor = Environment.GetEnvironmentVariable("SMCORE_AUTOR");

        public NodeLeaseTests()
        {
            _leases = new TestLeases(_database);
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("SMCORE_AUTOR", _autor);
            _database.Dispose();
        }

        private ServerNodeEntity Row() => _database.Query(db => db.ServerNodes.Single());

        private void Change(Action<ServerNodeEntity> change) => _database.Query(db => { change(db.ServerNodes.Single()); return db.SaveChanges(); });

        private Guid LockBy(string owner)
        {
            var id = Guid.NewGuid();
            _database.Seed(new ScheduleLockEntity { ScheduleId = id, Status = 1, LockedNode = owner, LockedTime = DateTime.Now });
            return id;
        }

        private bool IsLocked(Guid id) => _database.Query(db => db.ScheduleLocks.Single(x => x.ScheduleId == id).Status == 1);

        [Theory]
        [InlineData(null, 2)]
        [InlineData("false", 1)]
        public async Task FirstRegistration_WritesTheConfiguration(string autoRegister, int desired)
        {
            Environment.SetEnvironmentVariable("SMCORE_AUTOR", autoRegister);
            var lease = _leases.New("w1", 60);
            Assert.False(lease.IsHeld);

            Assert.True(await lease.TryAcquire());

            Assert.True(lease.IsHeld && lease.IsValid);
            var row = Row();
            Assert.Equal(("w1", "worker", "w1:30001", 1, 20), (row.NodeName, row.NodeType, row.Host, row.Priority, row.MaxConcurrency));
            Assert.Equal((lease.InstanceId, lease.Secret, 1L, 60, 1, desired), (row.InstanceId, row.AccessSecret, row.HeartbeatSeq, row.LeaseSeconds, row.Status, row.DesiredState));
            Assert.Equal((HostInfo.Id, HostInfo.StartTime), (row.MachineId, row.StartTime));
        }

        [Fact]
        public async Task KnownNode_KeepsWhatTheMasterDecides()
        {
            _database.Seed(new ServerNodeEntity { NodeName = "w1", NodeType = "worker", AccessProtocol = "https", Host = "old:1", Priority = 7, DesiredState = 1, Status = 2, AccessSecret = "old" });
            //A lock from a version that used the node name as the owner
            var left = LockBy("w1");
            var other = LockBy("w2");

            var lease = _leases.New("w1");
            Assert.True(await lease.TryAcquire());

            var row = Row();
            Assert.Equal((7, 1), (row.Priority, row.DesiredState));
            Assert.Equal((HostInfo.Id, HostInfo.StartTime), (row.MachineId, row.StartTime));
            Assert.Equal(("http", "w1:30001", 1, lease.Secret), (row.AccessProtocol, row.Host, row.Status, row.AccessSecret));
            Assert.False(IsLocked(left));
            Assert.True(IsLocked(other));
        }

        [Fact]
        public async Task HeldNode_IsNotTakenWhileItsHeartbeatGoesOn()
        {
            var first = _leases.ActAs("w1");
            var second = _leases.New("w1");

            for (int i = 0; i < 10; i++)
            {
                Assert.False(await second.TryAcquire());
                _leases.Time.Advance(10);
                Assert.True(await first.Renew(NodeState.Running));
            }

            Assert.True(first.IsValid);
            Assert.False(second.IsHeld);
        }

        [Fact]
        public async Task SilentNode_IsTakenAfterAWholeLease()
        {
            var crashed = _leases.ActAs("w1");
            var left = LockBy(crashed.InstanceId);
            var next = _leases.New("w1");

            Assert.False(await next.TryAcquire());
            _leases.Time.Advance(29);
            Assert.False(await next.TryAcquire());
            //The old process has stopped long before
            Assert.False(crashed.IsValid);
            _leases.Time.Advance(1);
            Assert.True(await next.TryAcquire());

            Assert.Equal(next.InstanceId, Row().InstanceId);
            Assert.False(IsLocked(left));
            Assert.False(await crashed.Renew(NodeState.Running));
            Assert.False(crashed.IsHeld);
            Assert.Null(crashed.Secret);
            Assert.Equal(next.InstanceId, Row().InstanceId);
        }

        [Fact]
        public async Task SilentNode_IsJudgedByTheLeaseItWrote()
        {
            Assert.True(await _leases.New("w1", 60).TryAcquire());
            var next = _leases.New("w1", 9);

            Assert.False(await next.TryAcquire());
            _leases.Time.Advance(59);
            Assert.False(await next.TryAcquire());
            _leases.Time.Advance(1);
            Assert.True(await next.TryAcquire());
        }

        [Fact]
        public async Task SilentNode_WantedByTwo_GoesToOne()
        {
            _leases.ActAs("w1");
            var a = _leases.New("w1");
            var b = _leases.New("w1");
            await a.TryAcquire();
            await b.TryAcquire();
            _leases.Time.Advance(30);

            Assert.True(await a.TryAcquire());
            Assert.False(await b.TryAcquire());

            Assert.Equal(a.InstanceId, Row().InstanceId);
        }

        [Fact]
        public async Task ReleasedNode_IsTakenAtOnce()
        {
            var first = _leases.ActAs("w1");
            var held = LockBy(first.InstanceId);

            await first.Release();

            var row = Row();
            Assert.Equal((null, null, 0), (row.InstanceId, row.AccessSecret, row.Status));
            Assert.False(IsLocked(held));
            Assert.False(first.IsHeld);
            Assert.True(await _leases.New("w1").TryAcquire());
        }

        [Fact]
        public async Task Release_AfterLosingTheNode_LeavesTheNewHolderAlone()
        {
            var first = _leases.ActAs("w1");
            Change(x => x.InstanceId = "new-holder");

            await first.Release();

            Assert.Equal("new-holder", Row().InstanceId);
        }

        [Fact]
        public async Task Renew_WritesTheStateAndRaisesTheNumber()
        {
            var lease = _leases.ActAs("w1");
            Change(x => { x.Priority = 9; x.DesiredState = 1; });

            Assert.True(await lease.Renew(NodeState.Stopping));

            var row = Row();
            Assert.Equal((2L, 3, 9, 1), (row.HeartbeatSeq, row.Status, row.Priority, row.DesiredState));
        }

        [Fact]
        public async Task Renew_DeletedNode_LosesItAndCanJoinAgain()
        {
            var lease = _leases.ActAs("w1");
            _database.Query(db => { db.ServerNodes.Remove(db.ServerNodes.Single()); return db.SaveChanges(); });

            Assert.False(await lease.Renew(NodeState.Running));
            Assert.False(lease.IsHeld);
            Assert.True(await lease.TryAcquire());
        }

        [Fact]
        public async Task WithoutHeartbeat_TheLeaseIsNotTrustedAfterTwoThirds()
        {
            var lease = _leases.ActAs("w1");

            _leases.Time.Advance(19);
            Assert.True(lease.IsValid);
            _leases.Time.Advance(1);
            Assert.False(lease.IsValid);
            Assert.True(lease.IsHeld);

            //Nobody took the node, so it goes on
            Assert.True(await lease.Renew(NodeState.Running));
            Assert.True(lease.IsValid);
        }

        [Fact]
        public async Task SlowDatabase_DoesNotProlongTheLease()
        {
            TestLeases.SetNode("w1");
            int slow = 0;
            var lease = new NodeLease(() =>
            {
                _leases.Time.Advance(slow);
                return _database.CreateContext();
            }, new LeaseSetting(), _leases.Time);
            await lease.TryAcquire();

            //The heartbeat counts from when it was sent, not from when the answer came
            slow = 25;
            Assert.True(await lease.Renew(NodeState.Running));

            Assert.False(lease.IsValid);
        }

        [Fact]
        public async Task NameOfAMaster_IsRefused()
        {
            _database.Seed(new ServerNodeEntity { NodeName = "m", NodeType = "master", AccessProtocol = "http", Host = "m:30000", Status = 2 });

            await Assert.ThrowsAsync<InvalidOperationException>(() => _leases.New("m").TryAcquire());

            Assert.Equal("master", Row().NodeType);
        }

        [Theory]
        [InlineData(9, true)]
        [InlineData(8, false)]
        [InlineData(0, false)]
        public void LeaseSetting_HasAMinimum(int seconds, bool valid)
        {
            var error = Record.Exception(() => new LeaseSetting { LeaseSeconds = seconds }.Validate());

            Assert.Equal(valid, error == null);
        }
    }
}
