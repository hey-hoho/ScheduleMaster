using System.Reflection;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.AppStart;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Moq;
using Quartz;
using Quartz.Impl;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// The cleanup of tasks that are stopped in the database but still scheduled on the worker
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class TaskClearJobTests : IAsyncLifetime
    {
        private static readonly FieldInfo SchedulerField = typeof(QuartzManager).GetField("_scheduler", BindingFlags.NonPublic | BindingFlags.Static);

        private readonly MasterServices _m = new MasterServices().UseAsRootProvider();
        private object _previous;
        private IScheduler _scheduler;

        public async Task InitializeAsync()
        {
            ConfigurationCache.SetNode(new ServerNodeEntity { NodeName = "w1", NodeType = "worker", AccessProtocol = "http", Host = "w1:30001" });
            var settings = new System.Collections.Specialized.NameValueCollection { ["quartz.scheduler.instanceName"] = $"clear-{Guid.NewGuid():N}" };
            _scheduler = await new StdSchedulerFactory(settings).GetScheduler();
            _previous = SchedulerField.GetValue(null);
            SchedulerField.SetValue(null, _scheduler);
        }

        public async Task DisposeAsync()
        {
            SchedulerField.SetValue(null, _previous);
            await _scheduler.Shutdown();
            _m.Database.Dispose();
        }

        private async Task<JobKey> Schedule(ScheduleEntity task)
        {
            var key = new JobKey(task.Id.ToString().ToLower());
            await _scheduler.AddJob(JobBuilder.Create<TaskClearJob>().WithIdentity(key).StoreDurably().Build(), true);
            return key;
        }

        private Task Clear()
        {
            var context = new Mock<IJobExecutionContext>();
            context.SetupGet(x => x.Scheduler).Returns(_scheduler);
            return new TaskClearJob().Execute(context.Object);
        }

        [Fact]
        public async Task Execute_StopsATaskOnlyWhenItLooksStoppedTwice()
        {
            var key = await Schedule(_m.AddSchedule(ScheduleStatus.Stop, "left", "w1"));

            await Clear();
            Assert.True(await _scheduler.CheckExists(key));

            await Clear();
            Assert.False(await _scheduler.CheckExists(key));
        }

        [Fact]
        public async Task Execute_KeepsATaskThatWasJustBeingStarted()
        {
            var task = _m.AddSchedule(ScheduleStatus.Stop, "starting", "w1");
            var key = await Schedule(task);
            await Clear();

            //Master marks the task as running once every worker has started it
            using (var db = _m.Database.CreateContext())
            {
                db.Schedules.Single(x => x.Id == task.Id).Status = (int)ScheduleStatus.Running;
                db.SaveChanges();
            }
            await Clear();
            await Clear();

            Assert.True(await _scheduler.CheckExists(key));
        }
    }
}
