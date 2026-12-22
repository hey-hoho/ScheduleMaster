using System.Reflection;
using System.Text.Json;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.AppStart;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.QuartzHost.Controllers;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Quartz;
using Quartz.Impl;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// The status shown on the worker's home page, which anyone can read
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class WorkerStatusTests : IAsyncLifetime
    {
        private static readonly FieldInfo SchedulerField = typeof(QuartzManager).GetField("_scheduler", BindingFlags.NonPublic | BindingFlags.Static);
        private static TaskCompletionSource Release;

        public class WaitingJob : IJob
        {
            public Task Execute(IJobExecutionContext context) => Release.Task;
        }

        private readonly string _savedSecret = QuartzManager.AccessSecret;
        private readonly object _savedScheduler = SchedulerField.GetValue(null);
        private IScheduler _scheduler;

        public async Task InitializeAsync()
        {
            Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ConfigurationCache.SetNode(new ServerNodeEntity { NodeName = "w1", NodeType = "worker", AccessProtocol = "http", Host = "10.1.2.3:30001", MachineName = "HOST-1" });
            var settings = new System.Collections.Specialized.NameValueCollection { ["quartz.scheduler.instanceName"] = $"status-{Guid.NewGuid():N}" };
            _scheduler = await new StdSchedulerFactory(settings).GetScheduler();
            await _scheduler.Start();
        }

        public async Task DisposeAsync()
        {
            Release.TrySetResult();
            SchedulerField.SetValue(null, _savedScheduler);
            QuartzManager.AccessSecret = _savedSecret;
            await _scheduler.Shutdown();
        }

        private static async Task<JsonElement> Status()
        {
            //The database is not needed
            var result = Assert.IsType<OkObjectResult>(await new ServerController(null, null).Status());
            return JsonSerializer.SerializeToElement(result.Value);
        }

        [Theory]
        [InlineData(null, false, "offline")]
        [InlineData("", true, "offline")]
        [InlineData("s3cret", false, "idle")]
        [InlineData("s3cret", true, "running")]
        public async Task State_FollowsTheConnectionAndTheScheduler(string secret, bool scheduling, string expected)
        {
            QuartzManager.AccessSecret = secret;
            SchedulerField.SetValue(null, scheduling ? _scheduler : null);

            Assert.Equal(expected, (await Status()).GetProperty("State").GetString());
        }

        [Fact]
        public async Task Counts_LeaveOutTheSystemJob()
        {
            QuartzManager.AccessSecret = "s3cret";
            SchedulerField.SetValue(null, _scheduler);
            await QuartzManager.Start<TaskClearJob>("task-clear", "0 0 0 1 1 ? 2099");
            await _scheduler.AddJob(JobBuilder.Create<WaitingJob>().WithIdentity("waiting").StoreDurably().Build(), true);
            await _scheduler.ScheduleJob(JobBuilder.Create<WaitingJob>().WithIdentity("running").Build(), TriggerBuilder.Create().StartNow().Build());
            for (int i = 0; i < 100 && (await _scheduler.GetCurrentlyExecutingJobs()).Count == 0; i++) await Task.Delay(50);

            var status = await Status();

            Assert.Equal(1, status.GetProperty("Running").GetInt32());
            Assert.Equal(2, status.GetProperty("Tasks").GetInt32());
        }

        [Fact]
        public async Task Status_TellsNothingAboutAddressesOrSecrets()
        {
            QuartzManager.AccessSecret = "s3cret";
            SchedulerField.SetValue(null, _scheduler);

            string text = (await Status()).GetRawText();

            Assert.Contains("w1", text);
            Assert.DoesNotContain("s3cret", text);
            Assert.DoesNotContain("10.1.2.3", text);
            Assert.DoesNotContain("HOST-1", text);
        }
    }
}
