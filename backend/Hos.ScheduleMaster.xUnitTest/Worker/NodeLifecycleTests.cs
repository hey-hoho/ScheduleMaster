using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.QuartzHost.DelayedTask;
using Hos.ScheduleMaster.QuartzHost.Lease;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Reflection;
using Quartz;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// A worker from joining to leaving, with a real scheduler and the shortest lease (heartbeat every 3 seconds, tasks held back after 6)
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class NodeLifecycleTests : IAsyncLifetime
    {
        private readonly MasterServices _m = new MasterServices().UseAsRootProvider();
        private readonly Mock<IHostApplicationLifetime> _host = new Mock<IHostApplicationLifetime>();
        private readonly NodeLifecycle _worker;
        private volatile bool _databaseDown;

        public NodeLifecycleTests()
        {
            TestLeases.SetNode("w1");
            var setting = new LeaseSetting { LeaseSeconds = 9 };
            Func<SmDbContext> context = () => _databaseDown ? throw new InvalidOperationException("the database is down") : _m.Database.CreateContext();
            var lease = new NodeLease(context, setting, TimeProvider.System);
            _worker = new NodeLifecycle(lease, new ScheduleReconciler(context, lease, TimeProvider.System, NullLogger<ScheduleReconciler>.Instance), setting, context, _host.Object, NullLogger<NodeLifecycle>.Instance);
        }

        public Task InitializeAsync() => Task.CompletedTask;

        public async Task DisposeAsync()
        {
            await _worker.Stop();
            _m.Dispose();
        }

        private static IScheduler Scheduler => (IScheduler)typeof(QuartzManager).GetField("_scheduler", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

        private async Task Until(Func<bool> condition, string what, int seconds = 15)
        {
            for (int i = 0; i < seconds * 20; i++)
            {
                if (condition()) return;
                await Task.Delay(50);
            }
            Assert.Fail($"{what} did not happen within {seconds} seconds, state is {_worker.State}");
        }

        private void Want(int desired) => _m.Database.Query(db => { db.ServerNodes.Single(x => x.NodeName == "w1").DesiredState = desired; return db.SaveChanges(); });

        [Fact]
        public async Task Worker_JoinsRestsRunsAndLeaves()
        {
            var task = _m.AddSchedule(ScheduleStatus.Running, "t", "w1");
            _m.Database.Query(db => { var t = db.Schedules.Single(); (t.MetaType, t.CronExpression) = ((int)ScheduleMetaType.Http, "0 0 0 1 1 ? 2099"); return db.SaveChanges(); });
            bool Loaded() => QuartzManager.GetLoaded(task.Id).GetAwaiter().GetResult() != null;
            Assert.Equal("joining", _worker.State);
            _worker.Start();
            await Until(() => _m.GetNode("w1")?.Status == 2, "running");
            Assert.Equal("running", _worker.State);
            Assert.True(DelayPlanManager.IsEnabled);
            await Until(Loaded, "loading the task", 5);

            Want(1);
            await _worker.Sync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(("idle", 1), (_worker.State, _m.GetNode("w1").Status));
            Assert.Null(Scheduler);
            Assert.False(DelayPlanManager.IsEnabled);

            Want(2);
            await _worker.Sync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(("running", 2), (_worker.State, _m.GetNode("w1").Status));
            await Until(Loaded, "loading the task again", 5);

            await _worker.Stop();
            var node = _m.GetNode("w1");
            Assert.Equal((null, 0, 2), (node.InstanceId, node.Status, node.DesiredState));
            Assert.Null(Scheduler);
        }

        [Fact]
        public async Task Worker_WaitsForTheDatabase()
        {
            _databaseDown = true;
            _worker.Start();
            await Task.Delay(500);
            Assert.Equal("joining", _worker.State);

            _databaseDown = false;

            await Until(() => _worker.State == "running", "joining");
        }

        [Fact]
        public async Task Worker_HoldsTasksBackWithoutTheDatabase()
        {
            _worker.Start();
            await Until(() => _worker.State == "running", "running");

            _databaseDown = true;
            await Until(() => _worker.State == "fenced" && Scheduler.InStandbyMode, "holding tasks back");

            _databaseDown = false;
            await Until(() => _worker.State == "running" && !Scheduler.InStandbyMode, "running again");
        }

        [Fact]
        public async Task Worker_ThatLostItsNode_StopsAndJoinsAgain()
        {
            _worker.Start();
            await Until(() => _m.GetNode("w1")?.Status == 2, "running");

            _m.Database.Query(db => { db.ServerNodes.Single(x => x.NodeName == "w1").InstanceId = "another"; return db.SaveChanges(); });
            await Until(() => _worker.State == "joining" && Scheduler == null, "stopping");
            Assert.Equal("another", _m.GetNode("w1").InstanceId);

            //The other process stops sending heartbeats
            await Until(() => _worker.State == "running", "taking the node back", 25);
            Assert.NotEqual("another", _m.GetNode("w1").InstanceId);
        }

        [Fact]
        public async Task OldTables_StopTheProgram()
        {
            using (var db = _m.Database.CreateContext()) db.Database.ExecuteSqlRaw("ALTER TABLE servernodes DROP COLUMN leaseseconds");
            int code = Environment.ExitCode;

            _worker.Start();
            await Until(() => _host.Invocations.Any(x => x.Method.Name == nameof(IHostApplicationLifetime.StopApplication)), "stopping the program");

            Assert.Equal(1, Environment.ExitCode);
            Environment.ExitCode = code;
        }
    }
}
