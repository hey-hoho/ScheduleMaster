using System;
using System.Collections.Concurrent;

namespace Hos.ScheduleMaster.Core.Common
{
    /// <summary>
    /// 线程安全的批量读取缓冲队列：多个线程并发写入，由后台线程分批读出
    /// by hoho
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public class BufferQueue<T> where T : class
    {
        //ConcurrentQueue按段分配存储、出队后段即被回收，不需要再用两个队列交替读写。
        //原来的Switch会在写入线程拿到队列引用后把它换成读队列，高并发下可能造成消息积压（#57）
        private readonly ConcurrentQueue<T> _queue = new ConcurrentQueue<T>();

        /// <summary>
        /// 每次批量读出的数量，默认为1000
        /// </summary>
        public int UnitReadCount = 1000;

        /// <summary>
        /// 当前队列中的消息数量
        /// </summary>
        public int Count => _queue.Count;

        /// <summary>
        /// 写入消息
        /// </summary>
        /// <param name="message"></param>
        public void Write(T message)
        {
            if (message == null) return;
            _queue.Enqueue(message);
        }

        /// <summary>
        /// 读取一批消息（最多UnitReadCount条），在Action中会传入消息对象和索引
        /// </summary>
        /// <param name="action"></param>
        /// <returns>本次读出的数量</returns>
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
        /// 清空队列
        /// </summary>
        public void Clear()
        {
            while (_queue.TryDequeue(out _)) { }
        }
    }
}
