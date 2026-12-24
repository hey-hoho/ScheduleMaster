using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using System.Net;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Services
{
    public class DelayedTaskServiceTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices();

        public void Dispose() => _m.Dispose();

        private static ScheduleDelayedEntity NewTask(ScheduleDelayStatus status = ScheduleDelayStatus.Created, string topic = "order")
        {
            return new ScheduleDelayedEntity
            {
                Id = Guid.NewGuid(),
                SourceApp = "shop",
                Topic = topic,
                ContentKey = "order-1",
                DelayTimeSpan = 60,
                DelayAbsoluteTime = DateTime.Now.AddMinutes(1),
                CreateTime = DateTime.Now,
                Status = (int)status,
                NotifyUrl = "http://shop/notify",
                NotifyDataType = "application/json",
                NotifyBody = "{}"
            };
        }

        private ScheduleDelayedEntity Seed(ScheduleDelayStatus status, params string[] executors)
        {
            var task = NewTask(status);
            var entities = new List<object> { task, new ScheduleLockEntity { ScheduleId = task.Id, Status = 0 } };
            entities.AddRange(executors.Select(x => new ScheduleExecutorEntity { ScheduleId = task.Id, WorkerName = x }));
            _m.Database.Seed(entities.ToArray());
            return task;
        }

        private int StatusOf(Guid id) => _m.Database.Query(db => db.ScheduleDelayeds.Single(x => x.Id == id).Status);

        [Fact]
        public async Task Add_SavesTheTaskForItsWorkers()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2");
            var task = NewTask();

            var result = await _m.DelayedTasks.Add(task, new List<string> { "w1", "w2" });

            Assert.True(result.Success, result.Message);
            Assert.Equal(task.Id, result.Data);
            Assert.Equal((int)ScheduleDelayStatus.Ready, StatusOf(task.Id));
            Assert.Equal(2, _m.Database.Query(db => db.ScheduleExecutors.Count(x => x.ScheduleId == task.Id)));
            Assert.NotNull(_m.Database.Query(db => db.ScheduleDelayeds.Single()).DueTime);
            Assert.Empty(_m.Http.Requests);
        }

        [Fact]
        public async Task Add_WithoutExecutors_PicksRunningWorkers()
        {
            _m.AddWorker("w1");
            var task = NewTask();

            var result = await _m.DelayedTasks.Add(task, null);

            Assert.True(result.Success, result.Message);
            Assert.Equal(new[] { "w1" }, _m.Database.Query(db => db.ScheduleExecutors.Where(x => x.ScheduleId == task.Id).Select(x => x.WorkerName).ToArray()));
        }

        [Fact]
        public async Task Add_NoRunningWorker_Fails()
        {
            var result = await _m.DelayedTasks.Add(NewTask(), new List<string>());

            Assert.Equal("没有可用节点!", result.Message);
            Assert.Equal(0, _m.Database.Query(db => db.ScheduleDelayeds.Count()));
        }

        [Fact]
        public async Task Start_SavesWhenItIsDue()
        {
            _m.AddWorker("w1");
            var task = Seed(ScheduleDelayStatus.Failed, "w1");

            Assert.True((await _m.DelayedTasks.Start(task.Id)).Success);

            var saved = _m.Database.Query(db => db.ScheduleDelayeds.Single());
            Assert.Equal((int)ScheduleDelayStatus.Ready, saved.Status);
            Assert.InRange((saved.DueTime.Value - DateTime.Now).TotalSeconds, 50, 60);
        }

        [Fact]
        public async Task Start_ReadyTask_IsRejectedAndKeepsItsTime()
        {
            var ready = Seed(ScheduleDelayStatus.Ready, "w1");

            Assert.False((await _m.DelayedTasks.Start(ready.Id)).Success);

            var saved = _m.Database.Query(db => db.ScheduleDelayeds.Single());
            Assert.Equal((int)ScheduleDelayStatus.Ready, saved.Status);
            Assert.Null(saved.DueTime);
        }

        [Fact]
        public async Task Execute_RunsOnOneWorker()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2");
            var task = Seed(ScheduleDelayStatus.Ready, "w1", "w2");

            Assert.True((await _m.DelayedTasks.Execute(task.Id)).Success);
            Assert.Equal("/api/delayedtask/execute", _m.Http.Requests.Single().Path);

            _m.Http.Responder = _ => FakeHttpHandler.Status(HttpStatusCode.InternalServerError);
            Assert.Equal("任务运行失败!", (await _m.DelayedTasks.Execute(task.Id)).Message);
        }

        [Theory]
        [InlineData(ScheduleDelayStatus.Created)]
        [InlineData(ScheduleDelayStatus.Ready)]
        public async Task Stop_PendingTask_MarksDeleted(ScheduleDelayStatus status)
        {
            _m.AddWorker("w1");
            var task = Seed(status, "w1");

            var result = await _m.DelayedTasks.Stop(task.Id);

            Assert.True(result.Success, result.Message);
            Assert.Equal((int)ScheduleDelayStatus.Deleted, StatusOf(task.Id));
        }

        [Fact]
        public async Task Stop_NoAvailableWorker_StillMarksDeleted()
        {
            var task = Seed(ScheduleDelayStatus.Ready, "w1");

            Assert.True((await _m.DelayedTasks.Stop(task.Id)).Success);
            Assert.Equal((int)ScheduleDelayStatus.Deleted, StatusOf(task.Id));
        }

        [Theory]
        [InlineData(ScheduleDelayStatus.Successed)]
        [InlineData(ScheduleDelayStatus.Failed)]
        public async Task Stop_FinishedTask_IsRejected(ScheduleDelayStatus status)
        {
            var task = Seed(status, "w1");

            Assert.Equal("当前任务状态下不能作废!", (await _m.DelayedTasks.Stop(task.Id)).Message);
            Assert.Equal((int)status, StatusOf(task.Id));
        }

        [Fact]
        public void QueryById_MapsTaskWithExecutors()
        {
            var task = Seed(ScheduleDelayStatus.Ready, "w1", "w2");

            var info = _m.DelayedTasks.QueryById(task.Id);

            Assert.Equal("order", info.Topic);
            Assert.Equal("http://shop/notify", info.NotifyUrl);
            Assert.Equal(new[] { "w1", "w2" }, info.Executors.OrderBy(x => x).ToArray());
            Assert.Null(_m.DelayedTasks.QueryById(Guid.NewGuid()));
        }

        [Fact]
        public void QueryPager_FiltersByWorker()
        {
            Seed(ScheduleDelayStatus.Ready, "w1");
            Seed(ScheduleDelayStatus.Ready, "w2");
            Seed(ScheduleDelayStatus.Successed, "w1");

            var all = _m.DelayedTasks.QueryPager(new ListPager<ScheduleDelayedInfo>(1, 10));
            var onW1 = _m.DelayedTasks.QueryPager(new ListPager<ScheduleDelayedInfo>(1, 10), "w1");

            Assert.Equal(3, all.Total);
            Assert.Equal(2, onW1.Total);
            Assert.All(onW1.Rows, r => Assert.Contains("w1", r.Executors));
        }
    }
}
