using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Repository;
using Hos.ScheduleMaster.Core.Services;
using Hos.ScheduleMaster.Core.Services.RemoteCaller;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Infrastructure
{
    /// <summary>
    /// The master's services wired as in the application (one context per request scope),
    /// on an in-memory database, with workers answered by <see cref="FakeHttpHandler"/>
    /// </summary>
    public sealed class MasterServices : IDisposable
    {
        public TestDatabase Database { get; } = new TestDatabase();

        public FakeHttpHandler Http { get; } = new FakeHttpHandler();

        public ManualTime Time { get; } = new ManualTime();

        public NodeMonitor Monitor { get; }

        public SmDbContext Db { get; }

        public NodeService Nodes { get; }

        public WorkerDispatcher Dispatcher { get; }

        public ScheduleService Schedules { get; }

        public DelayedTaskService DelayedTasks { get; }

        public AccountService Accounts { get; }

        public SystemService System { get; }

        public ConsoleQueryService Queries { get; }

        public MasterServices()
        {
            var httpFactory = new FakeHttpClientFactory(Http);
            Db = Database.CreateContext();
            var unitOfWork = new UnitOfWork<SmDbContext>(Db);
            var repositories = new RepositoryFactory(Db);

            T Init<T>(T service) where T : BaseService
            {
                service._unitOfWork = unitOfWork;
                service._repositoryFactory = repositories;
                return service;
            }

            Monitor = new NodeMonitor(Time);
            Nodes = Init(new NodeService(new ServerClient(httpFactory), Monitor));
            Dispatcher = new WorkerDispatcher(new ScheduleServiceClient(httpFactory), new DelayedTaskServiceClient(httpFactory)) { _nodeService = Nodes };
            Schedules = Init(new ScheduleService { _nodeService = Nodes, _workerDispatcher = Dispatcher });
            DelayedTasks = Init(new DelayedTaskService { _nodeService = Nodes, _workerDispatcher = Dispatcher });
            Accounts = Init(new AccountService());
            System = Init(new SystemService());
            Queries = Init(new ConsoleQueryService());
        }

        /// <summary>
        /// Make ScopeDbContext (used by background work) open contexts on this database.
        /// Only for tests in <see cref="GlobalStateCollection"/>.
        /// </summary>
        public MasterServices UseAsRootProvider()
        {
            ConfigurationCache.RootServiceProvider = Database.CreateServiceProvider();
            return this;
        }

        /// <summary>
        /// Add a worker that is running (2), idle as wanted (1) or offline (0)
        /// </summary>
        public ServerNodeEntity AddWorker(string name, int status = 2, int priority = 1, string secret = "secret")
        {
            var node = new ServerNodeEntity
            {
                NodeName = name,
                NodeType = "worker",
                MachineName = "test",
                AccessProtocol = "http",
                Host = $"{name}:30001",
                AccessSecret = secret,
                Status = status,
                DesiredState = status == 1 ? 1 : 2,
                InstanceId = status == 0 ? null : InstanceOf(name),
                HeartbeatSeq = 1,
                Priority = priority,
                MaxConcurrency = 20,
                LastUpdateTime = DateTime.Now.AddMinutes(-10)
            };
            Database.Seed(node);
            return node;
        }

        public static string InstanceOf(string name) => $"instance-{name}";

        public ServerNodeEntity GetNode(string name) => Database.Query(db => db.ServerNodes.SingleOrDefault(x => x.NodeName == name));

        /// <summary>
        /// Watch the heartbeats, as the job on the master does
        /// </summary>
        public void Watch()
        {
            using var db = Database.CreateContext();
            Monitor.Check(db);
        }

        /// <summary>
        /// Let the time pass with the checks of the master in between; the given workers send heartbeats
        /// </summary>
        public void Pass(int seconds, params string[] alive)
        {
            for (int i = 0; i < seconds; i += NodeMonitor.CheckSeconds)
            {
                Time.Advance(NodeMonitor.CheckSeconds);
                using (var db = Database.CreateContext())
                {
                    foreach (var node in db.ServerNodes.Where(x => alive.Contains(x.NodeName))) node.HeartbeatSeq++;
                    db.SaveChanges();
                }
                Watch();
            }
        }

        public ScheduleEntity AddSchedule(ScheduleStatus status = ScheduleStatus.Stop, string title = "task", params string[] executors)
        {
            var schedule = NewSchedule(title);
            schedule.Status = (int)status;
            var entities = new List<object> { schedule, new ScheduleLockEntity { ScheduleId = schedule.Id, Status = 0 } };
            entities.AddRange(executors.Select(x => new ScheduleExecutorEntity { ScheduleId = schedule.Id, WorkerName = x }));
            Database.Seed(entities.ToArray());
            return schedule;
        }

        public static ScheduleEntity NewSchedule(string title = "task")
        {
            return new ScheduleEntity
            {
                Id = Guid.NewGuid(),
                Title = title,
                MetaType = (int)ScheduleMetaType.Assembly,
                RunLoop = true,
                CronExpression = "0/5 * * * * ?",
                AssemblyName = "Demo",
                ClassName = "Demo.Simple",
                Status = (int)ScheduleStatus.Stop,
                StartDate = DateTime.Today,
                CreateTime = DateTime.Now,
                CreateUserName = "admin"
            };
        }

        public ScheduleEntity GetSchedule(Guid id) => Database.Query(db => db.Schedules.Single(x => x.Id == id));

        public void Dispose()
        {
            Db.Dispose();
            Database.Dispose();
        }
    }

    /// <summary>
    /// Tests that change static state (ConfigurationCache, the scheduler in QuartzManager, environment variables) run one at a time
    /// </summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class GlobalStateCollection
    {
        public const string Name = "Global state";
    }
}
