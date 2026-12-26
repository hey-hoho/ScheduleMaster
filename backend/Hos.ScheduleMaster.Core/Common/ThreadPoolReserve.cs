using System;
using System.Threading;

namespace Hos.ScheduleMaster.Core.Common
{
    /// <summary>
    /// Running tasks and database calls hold threads while they wait. The thread pool starts with one thread per processor and adds
    /// others only slowly, so many calls at once would stand still for seconds, the longer the fewer processors there are.
    /// </summary>
    public static class ThreadPoolReserve
    {
        /// <summary>
        /// For the requests and database calls beside the tasks
        /// </summary>
        public const int Calls = 100;

        /// <summary>
        /// Let this many threads start without a delay. They are only created when they are needed.
        /// A higher minimum that was set for the process is kept.
        /// </summary>
        public static void Set(int threads)
        {
            ThreadPool.GetMinThreads(out int workers, out int completionPorts);
            ThreadPool.GetMaxThreads(out int most, out _);
            threads = Math.Min(threads, most);
            if (workers < threads) ThreadPool.SetMinThreads(threads, completionPorts);
        }
    }
}
