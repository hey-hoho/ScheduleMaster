using Hos.ScheduleMaster.Base;
using Hos.ScheduleMaster.Base.Dto;
using Hos.ScheduleMaster.Core.Common;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest
{
    /// <summary>
    /// #57 Under heavy concurrent logging the queue must not lose messages or hang
    /// </summary>
    public class LogQueueTest
    {
        private const int Writers = 8;
        private const int PerWriter = 20000;

        [Fact]
        public void BufferQueue_ConcurrentWriteAndRead_LosesNothing()
        {
            var queue = new BufferQueue<string>();
            var received = new ConcurrentBag<string>();
            int writersDone = 0;

            var reader = Task.Run(() =>
            {
                while (true)
                {
                    bool finished = Volatile.Read(ref writersDone) == Writers;
                    int n = queue.Read((item, index) => received.Add(item));
                    if (n == 0 && finished) break;
                    if (n == 0) Thread.Yield();
                }
            });
            var writers = Enumerable.Range(0, Writers).Select(w => Task.Run(() =>
            {
                for (int i = 0; i < PerWriter; i++)
                {
                    queue.Write($"{w}-{i}");
                }
                Interlocked.Increment(ref writersDone);
            })).ToArray();

            Assert.True(Task.WaitAll(writers, 30000));
            Assert.True(reader.Wait(30000), "reader did not finish");
            Assert.Equal(Writers * PerWriter, received.Count);
            Assert.Equal(Writers * PerWriter, received.Distinct().Count());
            Assert.Equal(0, queue.Count);
        }

        [Fact]
        public void BufferQueue_ReadsAtMostUnitReadCount()
        {
            var queue = new BufferQueue<string> { UnitReadCount = 10 };
            for (int i = 0; i < 25; i++) queue.Write(i.ToString());
            queue.Write(null);

            Assert.Equal(10, queue.Read((item, index) => { }));
            Assert.Equal(10, queue.Read((item, index) => { }));
            Assert.Equal(5, queue.Read((item, index) => { }));
            Assert.Equal(0, queue.Read((item, index) => { }));
        }

        private class NoopTask : TaskBase
        {
            public override void Run(TaskContext context) { }
        }

        [Fact]
        public void TaskLog_ConcurrentWriteAndRead_LosesNothing()
        {
            var task = new NoopTask();
            var context = new TaskContext(task);
            var received = new List<ScheduleLog>();
            int writersDone = 0;

            var reader = Task.Run(() =>
            {
                while (true)
                {
                    bool finished = Volatile.Read(ref writersDone) == Writers;
                    var log = task.ReadLog();
                    if (log != null) { received.Add(log); continue; }
                    if (finished) break;
                    Thread.Yield();
                }
            });
            var writers = Enumerable.Range(0, Writers).Select(w => Task.Run(() =>
            {
                for (int i = 0; i < PerWriter; i++)
                {
                    context.WriteLog($"{w}-{i}");
                }
                Interlocked.Increment(ref writersDone);
            })).ToArray();

            Assert.True(Task.WaitAll(writers, 30000));
            Assert.True(reader.Wait(30000), "reader did not finish");
            Assert.Equal(Writers * PerWriter, received.Count);
            Assert.Equal(Writers * PerWriter, received.Select(x => x.Message).Distinct().Count());
        }
    }
}
