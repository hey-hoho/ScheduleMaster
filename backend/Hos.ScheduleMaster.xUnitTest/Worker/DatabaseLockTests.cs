using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.HosLock;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// The lock that keeps a task from running on two workers at once
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class DatabaseLockTests : IDisposable
    {
        private readonly TestDatabase _database = new TestDatabase();
        private readonly TestLeases _leases;
        private readonly Guid _sid = Guid.NewGuid();

        public DatabaseLockTests()
        {
            _leases = new TestLeases(_database);
            _database.Seed(new ScheduleLockEntity { ScheduleId = _sid, Status = 0 });
            _leases.ActAs("worker-a");
        }

        public void Dispose() => _database.Dispose();

        private ScheduleLockEntity Lock() => _database.Query(db => db.ScheduleLocks.Single(x => x.ScheduleId == _sid));

        private DatabaseLock NewLock() => new DatabaseLock(_database.CreateContext(), _leases.Current);

        [Fact]
        public void TryGetLock_FreeLock_IsTakenByThisNode()
        {
            using var locker = NewLock();

            Assert.True(locker.TryGetLock(_sid.ToString()));

            var row = Lock();
            Assert.Equal(1, row.Status);
            Assert.Equal(_leases.Id("worker-a"), row.LockedNode);
            Assert.NotNull(row.LockedTime);
        }

        [Fact]
        public void TryGetLock_HeldByAnotherNode_Fails()
        {
            using (var first = NewLock())
            {
                Assert.True(first.TryGetLock(_sid.ToString()));
                _leases.ActAs("worker-b");
                using var second = NewLock();

                Assert.False(second.TryGetLock(_sid.ToString()));

                Assert.Equal(_leases.Id("worker-a"), Lock().LockedNode);
                _leases.ActAs("worker-a");
            }
        }

        [Fact]
        public void TryGetLock_LeftByThisProcess_IsTakenOver()
        {
            //A failed release left the lock held by this process (#50)
            _database.Query(db =>
            {
                var row = db.ScheduleLocks.Single(x => x.ScheduleId == _sid);
                row.Status = 1;
                row.LockedNode = _leases.Id("worker-a");
                row.LockedTime = DateTime.Now.AddDays(-1);
                return db.SaveChanges();
            });
            using var locker = NewLock();

            Assert.True(locker.TryGetLock(_sid.ToString()));

            Assert.True(Lock().LockedTime > DateTime.Now.AddMinutes(-1));
        }

        [Fact]
        public async Task TryGetLock_HeldByAnotherProcessWithTheSameName_Fails()
        {
            using (var first = NewLock())
            {
                Assert.True(first.TryGetLock(_sid.ToString()));
                //The first process gives up its name while its task still runs, and another one with that name starts
                _database.Query(db => { db.ServerNodes.Single().InstanceId = null; return db.SaveChanges(); });
                var second = _leases.New("worker-a");
                Assert.True(await second.TryAcquire());

                using var locker = new DatabaseLock(_database.CreateContext(), second);
                Assert.False(locker.TryGetLock(_sid.ToString()));
            }
        }

        [Fact]
        public void TryGetLock_WithoutTheNode_Fails()
        {
            using var locker = new DatabaseLock(_database.CreateContext(), _leases.New("worker-b"));

            Assert.False(locker.TryGetLock(_sid.ToString()));
            Assert.Equal(0, Lock().Status);
        }

        [Fact]
        public void Dispose_AfterAnotherProcessTookTheLock_LeavesItAlone()
        {
            using (var locker = NewLock())
            {
                locker.TryGetLock(_sid.ToString());
                _database.Query(db => { db.ScheduleLocks.Single().LockedNode = "someone-else"; return db.SaveChanges(); });
            }

            Assert.Equal((1, "someone-else"), (Lock().Status, Lock().LockedNode));
        }

        [Fact]
        public void TryGetLock_UnknownTask_Fails()
        {
            using var locker = NewLock();

            Assert.False(locker.TryGetLock(Guid.NewGuid().ToString()));
        }

        [Fact]
        public void Dispose_ReleasesTheLockItHolds()
        {
            using (var locker = NewLock())
            {
                locker.TryGetLock(_sid.ToString());
            }

            var row = Lock();
            Assert.Equal(0, row.Status);
            Assert.Null(row.LockedNode);
            Assert.Null(row.LockedTime);
        }

        [Fact]
        public void Dispose_WithoutTheLock_LeavesItAlone()
        {
            using (var holder = NewLock())
            {
                holder.TryGetLock(_sid.ToString());
                _leases.ActAs("worker-b");
                using (var loser = NewLock())
                {
                    Assert.False(loser.TryGetLock(_sid.ToString()));
                }

                Assert.Equal(1, Lock().Status);
                Assert.Equal(_leases.Id("worker-a"), Lock().LockedNode);
                _leases.ActAs("worker-a");
            }
        }

        [Fact]
        public void TryGetLock_SeveralNodes_OnlyTheFirstWins()
        {
            int winners = 0;
            var nodes = Enumerable.Range(0, 5).Select(i => $"worker-{i}").ToList();
            var lockers = new List<DatabaseLock>();

            foreach (var node in nodes)
            {
                _leases.ActAs(node);
                var locker = NewLock();
                lockers.Add(locker);
                if (locker.TryGetLock(_sid.ToString())) winners++;
            }

            Assert.Equal(1, winners);
            Assert.Equal(_leases.Id("worker-0"), Lock().LockedNode);
            //Only the first locker holds the lock, so only its release waits
            lockers.ForEach(x => x.Dispose());
            Assert.Equal(0, Lock().Status);
        }
    }
}
