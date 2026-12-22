using Hos.ScheduleMaster.Core;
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
        private readonly Guid _sid = Guid.NewGuid();

        public DatabaseLockTests()
        {
            _database.Seed(new ScheduleLockEntity { ScheduleId = _sid, Status = 0 });
            ActAs("worker-a");
        }

        public void Dispose() => _database.Dispose();

        private static void ActAs(string node)
        {
            ConfigurationCache.SetNode(new ServerNodeEntity { NodeName = node, NodeType = "worker", AccessProtocol = "http", Host = $"{node}:30001" });
        }

        private ScheduleLockEntity Lock() => _database.Query(db => db.ScheduleLocks.Single(x => x.ScheduleId == _sid));

        private DatabaseLock NewLock() => new DatabaseLock(_database.CreateContext());

        [Fact]
        public void TryGetLock_FreeLock_IsTakenByThisNode()
        {
            using var locker = NewLock();

            Assert.True(locker.TryGetLock(_sid.ToString()));

            var row = Lock();
            Assert.Equal(1, row.Status);
            Assert.Equal("worker-a", row.LockedNode);
            Assert.NotNull(row.LockedTime);
        }

        [Fact]
        public void TryGetLock_HeldByAnotherNode_Fails()
        {
            using (var first = NewLock())
            {
                Assert.True(first.TryGetLock(_sid.ToString()));
                ActAs("worker-b");
                using var second = NewLock();

                Assert.False(second.TryGetLock(_sid.ToString()));

                Assert.Equal("worker-a", Lock().LockedNode);
                ActAs("worker-a");
            }
        }

        [Fact]
        public void TryGetLock_LeftByThisNode_IsTakenOver()
        {
            //A crash left the lock held by this node (#50)
            _database.Query(db =>
            {
                var row = db.ScheduleLocks.Single(x => x.ScheduleId == _sid);
                row.Status = 1;
                row.LockedNode = "worker-a";
                row.LockedTime = DateTime.Now.AddDays(-1);
                return db.SaveChanges();
            });
            using var locker = NewLock();

            Assert.True(locker.TryGetLock(_sid.ToString()));

            Assert.True(Lock().LockedTime > DateTime.Now.AddMinutes(-1));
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
                ActAs("worker-b");
                using (var loser = NewLock())
                {
                    Assert.False(loser.TryGetLock(_sid.ToString()));
                }

                Assert.Equal(1, Lock().Status);
                Assert.Equal("worker-a", Lock().LockedNode);
                ActAs("worker-a");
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
                ActAs(node);
                var locker = NewLock();
                lockers.Add(locker);
                if (locker.TryGetLock(_sid.ToString())) winners++;
            }

            Assert.Equal(1, winners);
            Assert.Equal("worker-0", Lock().LockedNode);
            //Only the first locker holds the lock, so only its release waits
            lockers.ForEach(x => x.Dispose());
            Assert.Equal(0, Lock().Status);
        }
    }
}
