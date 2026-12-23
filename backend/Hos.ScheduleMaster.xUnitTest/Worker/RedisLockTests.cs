using Hos.ScheduleMaster.QuartzHost.HosLock;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using StackExchange.Redis;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// The Redis task lock, with the same rules as the database lock. Runs against a real Redis, see <see cref="RedisFactAttribute"/>.
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class RedisLockTests : IDisposable
    {
        private readonly ConnectionMultiplexer _redis;
        private readonly IDatabase _db;
        //A prefix of its own, so the test never touches real locks
        private readonly string _prefix = $"schedulemaster:test:{Guid.NewGuid():N}:";
        private readonly string _sid = Guid.NewGuid().ToString();
        private readonly LockSetting _setting;
        private readonly TestDatabase _database = new TestDatabase();
        private readonly TestLeases _leases;

        public RedisLockTests()
        {
            _leases = new TestLeases(_database);
            _setting = new LockSetting
            {
                Provider = "redis",
                Redis = new RedisLockSetting { ConnectionString = RedisFactAttribute.ConnectionString, KeyPrefix = _prefix, ExpirySeconds = 30 }
            };
            var options = ConfigurationOptions.Parse(RedisFactAttribute.ConnectionString);
            options.ConnectTimeout = 2000;
            options.AbortOnConnectFail = false;
            _redis = ConnectionMultiplexer.Connect(options);
            _db = _redis.GetDatabase();
            _leases.ActAs("worker-a");
        }

        public void Dispose()
        {
            foreach (var server in _redis.GetServers())
            {
                foreach (var key in server.Keys(pattern: _prefix + "*"))
                {
                    _db.KeyDelete(key);
                }
            }
            _redis.Dispose();
            _database.Dispose();
        }

        private RedisKey Key => _prefix + _sid;

        private RedisLock NewLock() => new RedisLock(_redis, _setting, _leases.Current);

        [RedisFact]
        public void TryGetLock_FreeLock_IsTakenByThisNode()
        {
            using var locker = NewLock();

            Assert.True(locker.TryGetLock(_sid));

            Assert.Equal(_leases.Id("worker-a"), (string)_db.StringGet(Key));
            var ttl = _db.KeyTimeToLive(Key);
            Assert.NotNull(ttl);
            Assert.InRange(ttl.Value.TotalSeconds, 25, 30);
        }

        [RedisFact]
        public void TryGetLock_HeldByAnotherNode_Fails()
        {
            using (var first = NewLock())
            {
                Assert.True(first.TryGetLock(_sid));
                _leases.ActAs("worker-b");
                using (var second = NewLock())
                {
                    Assert.False(second.TryGetLock(_sid));
                }

                Assert.Equal(_leases.Id("worker-a"), (string)_db.StringGet(Key));
                _leases.ActAs("worker-a");
            }
        }

        [RedisFact]
        public void TryGetLock_LeftByThisProcess_IsTakenOver()
        {
            //A failed release left the lock held by this process (#50)
            _db.StringSet(Key, _leases.Id("worker-a"), TimeSpan.FromMinutes(5));
            using var locker = NewLock();

            Assert.True(locker.TryGetLock(_sid));

            Assert.InRange(_db.KeyTimeToLive(Key).Value.TotalSeconds, 25, 30);
        }

        [RedisFact]
        public void TryGetLock_ExpiredLockOfAnotherNode_IsTaken()
        {
            //A worker that crashed while running stops renewing its lock
            _db.StringSet(Key, "worker-b", TimeSpan.FromMilliseconds(200));
            Thread.Sleep(400);
            using var locker = NewLock();

            Assert.True(locker.TryGetLock(_sid));
            Assert.Equal(_leases.Id("worker-a"), (string)_db.StringGet(Key));
        }

        [RedisFact]
        public void Dispose_KeepsTheLockOneMoreSecond()
        {
            using (var locker = NewLock())
            {
                locker.TryGetLock(_sid);
            }

            //A worker whose trigger fires a moment later must not run the same fire again
            Assert.Equal(_leases.Id("worker-a"), (string)_db.StringGet(Key));
            Assert.InRange(_db.KeyTimeToLive(Key).Value.TotalMilliseconds, 1, RedisLock.ReleaseDelayMilliseconds);
            Thread.Sleep(RedisLock.ReleaseDelayMilliseconds + 300);
            Assert.False(_db.KeyExists(Key));

            _leases.ActAs("worker-b");
            using var next = NewLock();
            Assert.True(next.TryGetLock(_sid));
        }

        [RedisFact]
        public void Dispose_WithoutTheLock_LeavesItAlone()
        {
            using (var holder = NewLock())
            {
                holder.TryGetLock(_sid);
                _leases.ActAs("worker-b");
                using (var loser = NewLock())
                {
                    Assert.False(loser.TryGetLock(_sid));
                }

                Assert.Equal(_leases.Id("worker-a"), (string)_db.StringGet(Key));
                Assert.True(_db.KeyTimeToLive(Key).Value.TotalSeconds > 25);
                _leases.ActAs("worker-a");
            }
        }

        [RedisFact]
        public void Dispose_AfterAnotherNodeTookTheLock_LeavesItAlone()
        {
            var locker = NewLock();
            locker.TryGetLock(_sid);
            //The lock expired (Redis was unreachable for a long time, say) and another worker took it
            _db.StringSet(Key, "worker-b", TimeSpan.FromMinutes(1));

            locker.Dispose();

            Assert.Equal("worker-b", (string)_db.StringGet(Key));
            Assert.True(_db.KeyTimeToLive(Key).Value.TotalSeconds > 50);
        }

        [RedisFact]
        public void RunningTask_RenewsTheLock()
        {
            _setting.Redis.ExpirySeconds = 1;
            using (var locker = NewLock())
            {
                Assert.True(locker.TryGetLock(_sid));

                //A run three times longer than the expiry keeps the lock
                Thread.Sleep(3000);
                Assert.Equal(_leases.Id("worker-a"), (string)_db.StringGet(Key));

                _leases.ActAs("worker-b");
                using (var other = NewLock())
                {
                    Assert.False(other.TryGetLock(_sid));
                }
                _leases.ActAs("worker-a");
            }

            //Released: no renewal after the run
            Thread.Sleep(RedisLock.ReleaseDelayMilliseconds + 500);
            Assert.False(_db.KeyExists(Key));
        }

        [RedisFact]
        public void TryGetLock_SeveralNodes_OnlyTheFirstWins()
        {
            int winners = 0;
            var lockers = new List<RedisLock>();

            foreach (var node in Enumerable.Range(0, 5).Select(i => $"worker-{i}"))
            {
                _leases.ActAs(node);
                var locker = NewLock();
                lockers.Add(locker);
                if (locker.TryGetLock(_sid)) winners++;
            }

            Assert.Equal(1, winners);
            Assert.Equal(_leases.Id("worker-0"), (string)_db.StringGet(Key));
            lockers.ForEach(x => x.Dispose());
            Assert.True(_db.KeyTimeToLive(Key).Value.TotalMilliseconds <= RedisLock.ReleaseDelayMilliseconds);
            _leases.ActAs("worker-a");
        }
    }

    /// <summary>
    /// The Redis lock when Redis is down; needs no Redis, so it is apart from the tests that clean up keys in a real one
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class RedisLockUnreachableTests
    {
        [Fact]
        public void TryGetLock_RedisUnreachable_FailsWithoutThrowing()
        {
            using var database = new TestDatabase();
            var lease = new TestLeases(database).ActAs("worker-a");
            var setting = new LockSetting { Provider = "redis", Redis = new RedisLockSetting { ConnectionString = "127.0.0.1:1" } };
            //Nothing listens on port 1
            var options = ConfigurationOptions.Parse("127.0.0.1:1");
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = 500;
            options.SyncTimeout = 500;
            using var unreachable = ConnectionMultiplexer.Connect(options);
            using var locker = new RedisLock(unreachable, setting, lease);

            Assert.False(locker.TryGetLock(Guid.NewGuid().ToString()));
        }
    }
}
