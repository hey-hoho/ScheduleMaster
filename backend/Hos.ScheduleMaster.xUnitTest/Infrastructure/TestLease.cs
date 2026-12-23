using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Lease;

namespace Hos.ScheduleMaster.xUnitTest.Infrastructure
{
    /// <summary>
    /// A clock that stands still until the test moves it
    /// </summary>
    public class ManualTime : TimeProvider
    {
        private long _seconds = 1000;

        public override long TimestampFrequency => 1;

        public override long GetTimestamp() => Interlocked.Read(ref _seconds);

        public void Advance(int seconds) => Interlocked.Add(ref _seconds, seconds);
    }

    /// <summary>
    /// Worker processes that hold a lease on a test database
    /// </summary>
    public class TestLeases
    {
        private readonly TestDatabase _database;
        private readonly Dictionary<string, NodeLease> _leases = new Dictionary<string, NodeLease>();

        public TestLeases(TestDatabase database)
        {
            _database = database;
        }

        public ManualTime Time { get; } = new ManualTime();

        public NodeLease Current { get; private set; }

        public static void SetNode(string name)
        {
            ConfigurationCache.SetNode(new ServerNodeEntity { NodeName = name, NodeType = "worker", AccessProtocol = "http", Host = $"{name}:30001", Priority = 1, MaxConcurrency = 20 });
        }

        /// <summary>
        /// A process with this node name that has not joined yet
        /// </summary>
        public NodeLease New(string name, int leaseSeconds = 30)
        {
            SetNode(name);
            return new NodeLease(_database.CreateContext, new LeaseSetting { LeaseSeconds = leaseSeconds }, Time);
        }

        /// <summary>
        /// Act as the process that holds this node; the first call lets it join
        /// </summary>
        public NodeLease ActAs(string name)
        {
            SetNode(name);
            if (!_leases.TryGetValue(name, out var lease))
            {
                lease = _leases[name] = New(name);
                if (!lease.TryAcquire().GetAwaiter().GetResult()) throw new InvalidOperationException($"{name} is already held");
            }
            return Current = lease;
        }

        /// <summary>
        /// The instance id of that process, which owns its locks
        /// </summary>
        public string Id(string name) => _leases[name].InstanceId;
    }
}
