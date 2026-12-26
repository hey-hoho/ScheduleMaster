using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.QuartzHost.Common
{
    /// <summary>
    /// Counts the runs of each day for the home page. All nodes share one row per day, so each node adds up its runs in memory and
    /// writes them together every few seconds; otherwise every run on every node would have to wait for that row.
    /// </summary>
    public class RunStatistics
    {
        private readonly object _sync = new object();

        private readonly SemaphoreSlim _writing = new SemaphoreSlim(1);

        private Dictionary<DateTime, Counts> _pending = new Dictionary<DateTime, Counts>();

        /// <param name="Other">Still running, or cancelled because the task was running already</param>
        private record Counts(int Success, int Fail, int Other)
        {
            public static Counts operator +(Counts a, Counts b) => new Counts(a.Success + b.Success, a.Fail + b.Fail, a.Other + b.Other);
        }

        /// <summary>
        /// A run has begun
        /// </summary>
        public void Begin(DateTime day) => Add(day, new Counts(0, 0, 1));

        /// <summary>
        /// A run has ended
        /// </summary>
        /// <param name="day">The day it began</param>
        /// <param name="result"></param>
        public void Complete(DateTime day, ScheduleRunResult result)
        {
            if (result == ScheduleRunResult.Success) Add(day, new Counts(1, 0, -1));
            else if (result == ScheduleRunResult.Failed) Add(day, new Counts(0, 1, -1));
        }

        private void Add(DateTime day, Counts counts)
        {
            lock (_sync) _pending[day] = _pending.TryGetValue(day, out var sum) ? sum + counts : counts;
        }

        /// <summary>
        /// Write what has been counted. When that fails, it is kept for the next time.
        /// </summary>
        /// <param name="wait">Wait when it is being written already, instead of leaving it to the next time</param>
        public async Task Flush(bool wait = true)
        {
            if (!await _writing.WaitAsync(wait ? Timeout.Infinite : 0)) return;
            try
            {
                Dictionary<DateTime, Counts> batch;
                lock (_sync) (batch, _pending) = (_pending, new Dictionary<DateTime, Counts>());
                if (batch.Count == 0) return;
                try
                {
                    using var scope = new ScopeDbContext();
                    foreach (var day in batch.Keys.Order().ToList())
                    {
                        var counts = batch[day];
                        if (counts != new Counts(0, 0, 0)) await Write(scope.GetDbContext(), day, counts);
                        batch.Remove(day);
                    }
                }
                finally
                {
                    foreach (var (day, counts) in batch) Add(day, counts);
                }
            }
            finally
            {
                _writing.Release();
            }
        }

        private static async Task Write(SmDbContext db, DateTime day, Counts counts)
        {
            int number = Convert.ToInt32(day.ToString("yyyyMMdd"));
            if (await Increase(db, number, counts)) return;
            var row = new TraceStatisticsEntity
            {
                DateNum = number,
                DateStamp = day.ToTimeStamp(),
                Success = counts.Success,
                Fail = counts.Fail,
                Other = counts.Other,
                LastUpdateTime = DateTime.Now
            };
            db.TraceStatisticss.Add(row);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                db.Entry(row).State = EntityState.Detached;
                //Another node has inserted the row in the meantime
                if (!await Increase(db, number, counts)) throw;
            }
        }

        private static async Task<bool> Increase(SmDbContext db, int number, Counts counts)
        {
            var (success, fail, other) = counts;
            var now = DateTime.Now;
            return await db.TraceStatisticss.Where(x => x.DateNum == number)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Success, x => x.Success + success)
                    .SetProperty(x => x.Fail, x => x.Fail + fail)
                    .SetProperty(x => x.Other, x => x.Other + other)
                    .SetProperty(x => x.LastUpdateTime, now)) > 0;
        }
    }
}
