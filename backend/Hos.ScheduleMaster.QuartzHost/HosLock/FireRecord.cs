using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.QuartzHost.HosLock
{
    /// <summary>
    /// Makes sure that each planned fire of a task runs only once. The task lock alone cannot do that: it only keeps two runs apart,
    /// so a node whose clock is behind would get the lock after a short run and run the same fire again.
    /// </summary>
    public static class FireRecord
    {
        /// <summary>
        /// No node is that far ahead. A later time was written by a node with a wrong clock, and must not keep the others from running the task.
        /// </summary>
        private static readonly TimeSpan MaxAhead = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Take a planned fire. Call this while holding the task lock.
        /// </summary>
        /// <param name="db"></param>
        /// <param name="sid"></param>
        /// <param name="fire">The planned time, which is the same on all nodes</param>
        /// <returns>False if a node has already taken this fire or a later one</returns>
        public static async Task<bool> TryTake(SmDbContext db, Guid sid, DateTimeOffset fire)
        {
            long time = fire.ToUnixTimeMilliseconds();
            long limit = DateTimeOffset.UtcNow.Add(MaxAhead).ToUnixTimeMilliseconds();
            return await db.ScheduleLocks
                .Where(x => x.ScheduleId == sid && (x.LastFire < time || x.LastFire > limit))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastFire, time)) > 0;
        }
    }
}
