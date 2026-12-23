using Hos.ScheduleMaster.QuartzHost.DelayedTask;
using System.Collections.Concurrent;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// The timing wheel behind delayed tasks: one Read() per second, an item delayed by n seconds fires on read n+1
    /// </summary>
    public class DelayQueueTests
    {
        private readonly ConcurrentQueue<string> _fired = new ConcurrentQueue<string>();

        private DelayQueueSlot Item(string key)
        {
            return new DelayQueueSlot
            {
                Key = key,
                Callback = slot =>
                {
                    _fired.Enqueue(slot.Key);
                    return Task.CompletedTask;
                }
            };
        }

        /// <summary>
        /// Read until the item leaves the queue and return the number of reads; items leave the queue synchronously, callbacks run in the background
        /// </summary>
        private static int ReadsUntilFired(DelayQueue<DelayQueueSlot> queue, int maxReads = 1000)
        {
            int before = queue.Count;
            for (int i = 1; i <= maxReads; i++)
            {
                queue.Read();
                if (queue.Count < before) return i;
            }
            return -1;
        }

        private async Task WaitForCallbacks(int count)
        {
            for (int i = 0; i < 100 && _fired.Count < count; i++) await Task.Delay(20);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(9)]
        [InlineData(10)]
        [InlineData(11)]
        [InlineData(25)]
        public void Item_FiresOnReadAfterItsDelay(int delay)
        {
            var queue = new DelayQueue<DelayQueueSlot>(10);
            queue.Insert(Item("a"), delay);

            Assert.Equal(delay + 1, ReadsUntilFired(queue));
        }

        [Theory]
        [InlineData(3, 4)]
        [InlineData(7, 6)]
        [InlineData(9, 15)]
        [InlineData(13, 20)]
        public void Item_InsertedAfterTheWheelMoved_StillWaitsItsDelay(int readsBefore, int delay)
        {
            var queue = new DelayQueue<DelayQueueSlot>(10);
            for (int i = 0; i < readsBefore; i++) queue.Read();

            queue.Insert(Item("a"), delay);

            Assert.Equal(delay + 1, ReadsUntilFired(queue));
        }

        [Fact]
        public async Task Read_RunsCallbacksOfDueItemsOnly()
        {
            var queue = new DelayQueue<DelayQueueSlot>(5);
            queue.Insert(Item("now"), 0);
            queue.Insert(Item("next-round"), 5);
            queue.Insert(Item("later"), 2);

            queue.Read();
            await WaitForCallbacks(1);

            Assert.Equal(new[] { "now" }, _fired.ToArray());
            Assert.Equal(2, queue.Count);
        }

        [Fact]
        public async Task Remove_StopsAnItemFromFiring()
        {
            var queue = new DelayQueue<DelayQueueSlot>(5);
            queue.Insert(Item("keep"), 1);
            queue.Insert(Item("drop"), 1);

            Assert.True(queue.Remove("drop"));
            Assert.False(queue.Remove("drop"));
            Assert.False(queue.Remove("missing"));
            queue.Read();
            queue.Read();
            await WaitForCallbacks(1);
            await Task.Delay(50);

            Assert.Equal(new[] { "keep" }, _fired.ToArray());
            Assert.True(queue.IsEmpty);
        }

        [Fact]
        public void CountAndClear()
        {
            var queue = new DelayQueue<DelayQueueSlot>(5);
            Assert.True(queue.IsEmpty);

            queue.Insert(Item("a"), 1);
            queue.Insert(Item("b"), 30);
            Assert.Equal(2, queue.Count);
            Assert.True(queue.Insert(Item("c"), 30));
            Assert.Equal(3, queue.Count);

            queue.Clear();

            Assert.True(queue.IsEmpty);
            for (int i = 0; i < 40; i++) queue.Read();
            Assert.Empty(_fired);
        }

        [Fact]
        public async Task ManyThreadsAtOnce_NothingIsLost()
        {
            var queue = new DelayQueue<DelayQueueSlot>(3);
            using var stop = new CancellationTokenSource();
            var reader = Task.Run(() => { while (!stop.IsCancellationRequested) queue.Read(); });

            await Task.WhenAll(Enumerable.Range(0, 4).Select(t => Task.Run(() =>
            {
                for (int i = 0; i < 2000; i++)
                {
                    queue.Insert(Item($"{t}-{i}"), i % 7);
                    queue.Remove("none");
                }
            })));
            for (int i = 0; i < 200 && _fired.Count < 8000; i++) await Task.Delay(50);
            stop.Cancel();
            await reader;

            Assert.Equal(8000, _fired.Distinct().Count());
            Assert.Equal(8000, _fired.Count);
            Assert.True(queue.IsEmpty);
        }

        [Fact]
        public void Insert_RecordsTheDelay()
        {
            var queue = new DelayQueue<DelayQueueSlot>(5);
            var item = Item("a");

            queue.Insert(item, 42);

            Assert.Equal(42, item.TimeSpan);
        }
    }
}
