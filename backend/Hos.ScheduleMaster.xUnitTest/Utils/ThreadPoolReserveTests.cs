using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using System.Diagnostics;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Utils
{
    [Collection(GlobalStateCollection.Name)]
    public class ThreadPoolReserveTests : IDisposable
    {
        private readonly int _workers;
        private readonly int _ports;

        public ThreadPoolReserveTests()
        {
            ThreadPool.GetMinThreads(out _workers, out _ports);
        }

        public void Dispose() => ThreadPool.SetMinThreads(_workers, _ports);

        private static int Minimum()
        {
            ThreadPool.GetMinThreads(out int workers, out _);
            return workers;
        }

        [Fact]
        public void Set_OnlyRaisesTheMinimum()
        {
            int before = Minimum();

            ThreadPoolReserve.Set(before + 50);
            Assert.Equal(before + 50, Minimum());

            ThreadPoolReserve.Set(1);
            Assert.Equal(before + 50, Minimum());
        }

        [Fact]
        public void Set_MoreThanThePoolMayHave_IsLimited()
        {
            ThreadPool.GetMaxThreads(out int most, out _);

            ThreadPoolReserve.Set(int.MaxValue);

            Assert.Equal(most, Minimum());
        }

        [Fact]
        public async Task ManyThreadsThatWait_StartAtOnce()
        {
            const int Calls = 150;
            ThreadPoolReserve.Set(Calls + 50);
            using var all = new CountdownEvent(Calls);
            var watch = Stopwatch.StartNew();

            //Each one waits until all others run as well
            await Task.WhenAll(Enumerable.Range(0, Calls).Select(_ => Task.Run(() =>
            {
                all.Signal();
                Assert.True(all.Wait(TimeSpan.FromSeconds(30)));
            })));

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"took {watch.Elapsed}");
        }
    }
}
