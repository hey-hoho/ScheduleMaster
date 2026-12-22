using Hos.ScheduleMaster.Base;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest
{
    public class TaskBaseTest
    {
        private class BlockingTask : TaskBase
        {
            public readonly ManualResetEventSlim Started = new ManualResetEventSlim();
            public readonly ManualResetEventSlim Release = new ManualResetEventSlim();
            public int Runs;

            public override void Run(TaskContext context)
            {
                Interlocked.Increment(ref Runs);
                Started.Set();
                Release.Wait(10000);
            }
        }

        [Fact]
        public void InstanceRun_WhilePreviousRunIsActive_ThrowsConflict()
        {
            var task = new BlockingTask();
            var first = Task.Run(() => new TaskContext(task).InstanceRun());
            Assert.True(task.Started.Wait(5000));

            Assert.Throws<RunConflictException>(() => new TaskContext(task).InstanceRun());

            task.Release.Set();
            Assert.True(first.Wait(5000));
            //Can run again after the previous run ends
            new TaskContext(task).InstanceRun();
            Assert.Equal(2, task.Runs);
        }

        [Fact]
        public void InstanceRun_AfterException_CanRunAgain()
        {
            var task = new FailingTask();
            Assert.Throws<System.InvalidOperationException>(() => new TaskContext(task).InstanceRun());
            Assert.Throws<System.InvalidOperationException>(() => new TaskContext(task).InstanceRun());
        }

        private class FailingTask : TaskBase
        {
            public override void Run(TaskContext context) => throw new System.InvalidOperationException("boom");
        }
    }
}
