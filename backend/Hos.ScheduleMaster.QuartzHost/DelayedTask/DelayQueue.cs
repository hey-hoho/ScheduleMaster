namespace Hos.ScheduleMaster.QuartzHost.DelayedTask
{
    /// <summary>
    /// Delay queue implemented with a timing wheel
    /// by hoho
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public class DelayQueue<T> where T : DelayQueueSlot
    {
        private List<T>[] _queue;

        private volatile int _currentSlot = 0;



        private int _count = 0;

        private static object _lockObj = new object();

        public DelayQueue(int length)
        {
            _queue = new List<T>[length];
            for (int i = 0; i < length; i++)
            {
                _queue[i] = new List<T>();
            }
        }

        public int Count => _count;

        public bool IsEmpty
        {
            get
            {
                return _count == 0;
            }
        }

        public bool Insert(T item, int delaySeconds)
        {


            lock (_lockObj)
            {
                //Compute where the message goes from its consume time
                item.CycleNum = delaySeconds / _queue.Length;
                item.Slot = (delaySeconds + _currentSlot) % _queue.Length;
                item.Version = 0;
                item.TimeSpan = delaySeconds;
                //Add it to the delay queue
                _queue[item.Slot].Add(item);
                Interlocked.Increment(ref _count);
                return true;
            }
        }

        public bool Remove(string slotKey)
        {
            lock (_lockObj) return RemoveItem(slotKey);
        }

        private bool RemoveItem(string slotKey)
        {
            var item = _queue.SelectMany(x => x).FirstOrDefault(x => x.Key == slotKey);
            if (item == null) return false;
            if (_queue[item.Slot] != null)
            {
                int v = item.Version;
                if (Interlocked.CompareExchange(ref item.Version, v + 1, v) == v)
                {
                    _queue[item.Slot].Remove(item);
                    Interlocked.Decrement(ref _count);
                    return true;
                }
            }
            return false;
        }

        public void Clear()
        {
            lock (_lockObj)
            {
                foreach (var list in _queue) list.Clear();
                _count = 0;
            }
        }

        public void Read()
        {
            //Many tasks can be added at the same time, such as after a restart
            lock (_lockObj) ReadSlot();
        }

        private void ReadSlot()
        {
            if (_queue.Length > _currentSlot)
            {
                var list = _queue[_currentSlot];
                if (list != null)
                {
                    //Due in this round; run the business work on a separate thread
                    var target = list.Where(x => x.CycleNum == 0).ToList();
                    target.ForEach(item =>
                    {
                        int v = item.Version;
                        if (Interlocked.CompareExchange(ref item.Version, v + 1, v) == v)
                        {
                            Task.Run(() =>
                            {
                                item.Callback(item);
                            });
                            //Remove the expired ones
                            list.Remove(item);
                            Interlocked.Decrement(ref _count);
                        }
                    });
                    //The rest wait for the next round
                    list.ForEach(item =>
                    {
                        item.CycleNum--;
                        //System.Diagnostics.Debug.WriteLine($"@@Slot: {item.Slot.ToString()}, cycles left: {item.CycleNum.ToString()}");
                    });
                }
                //Move forward one slot
                _currentSlot++;
                //At the end, start again from the beginning
                if (_currentSlot >= _queue.Length)
                {
                    _currentSlot = 0;
                }
            }
        }
    }

    public class DelayQueueSlot
    {
        internal volatile int Version;

        public string Key { get; set; }

        public int TimeSpan { get; internal set; }

        internal int Slot { get; set; }

        internal int CycleNum { get; set; }

        public Func<DelayQueueSlot, Task> Callback { get; set; }
    }
}
