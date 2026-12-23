using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;

namespace Hos.ScheduleMaster.Core.EntityFramework
{
    public static class ScheduleLockExtensions
    {
        /// <summary>
        /// Release the task locks in the database held by any of these owners
        /// </summary>
        /// <param name="db"></param>
        /// <param name="owners">Instance ids of worker processes</param>
        public static int ReleaseLocks(this SmDbContext db, params string[] owners)
        {
            return db.ScheduleLocks
                .Where(x => x.Status == 1 && owners.Contains(x.LockedNode))
                .ExecuteUpdate(s => s
                    .SetProperty(x => x.Status, 0)
                    .SetProperty(x => x.LockedTime, (DateTime?)null)
                    .SetProperty(x => x.LockedNode, (string)null));
        }
    }
}
