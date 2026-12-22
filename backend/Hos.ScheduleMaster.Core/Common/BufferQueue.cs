using System;
using System.Collections.Concurrent;

namespace Hos.ScheduleMaster.Core.Common
{
    /// <summary>
    /// Thread-safe buffer queue read in batches: many threads write concurrently, a background thread reads in batches
    /// by hoho
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public class BufferQueue<T> where T : class
    {
        //ConcurrentQueue allocates storage in segments and reclaims a segment once dequeued, so two alternating read/write queues are no longer needed.
        //The old Switch could turn a queue into the read queue after a writer thread had taken a reference to it, which could leave messages stuck under high concurrency (#57)
        private readonly ConcurrentQueue<T> _queue = new ConcurrentQueue<T>();

        /// <summary>
        /// Number of messages read per batch, 1000 by default
        /// </summary>
        public int UnitReadCount = 1000;

        /// <summary>
        /// Number of messages currently in the queue
        /// </summary>
        public int Count => _queue.Count;

        /// <summary>
        /// Write a message
        /// </summary>
        /// <param name="message"></param>
        public void Write(T message)
        {
            if (message == null) return;
            _queue.Enqueue(message);
        }

        /// <summary>
        /// Read a batch of messages (at most UnitReadCount); the Action receives the message and its index
        /// </summary>
        /// <param name="action"></param>
        /// <returns>Number of messages read</returns>
        public int Read(Action<T, int> action)
        {
            int cnt = 0;
            while (cnt < UnitReadCount && _queue.TryDequeue(out T item))
            {
                action(item, cnt);
                cnt++;
            }
            return cnt;
        }

        /// <summary>
        /// Clear the queue
        /// </summary>
        public void Clear()
        {
            while (_queue.TryDequeue(out _)) { }
        }
    }
}
