using System;
using System.Linq;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.QuartzHost.HosLock
{
    public class DatabaseLock : IHosLock
    {
        private bool _isLocked;

        private SmDbContext _dbContext;

        private Guid _key;

        public DatabaseLock(SmDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public void Dispose()
        {
            if (_isLocked)
            {
                System.Threading.Thread.Sleep(1000);
                //Let EF generate the SQL so each database provider handles differences such as table name casing and Guid storage format (hand-written SQL does not match on Oracle)
                _dbContext.ScheduleLocks
                    .Where(x => x.ScheduleId == _key)
                    .ExecuteUpdate(s => s
                        .SetProperty(x => x.Status, 0)
                        .SetProperty(x => x.LockedTime, (DateTime?)null)
                        .SetProperty(x => x.LockedNode, (string)null));
            }
        }

        /// <summary>
        /// Acquire the task lock.
        /// RootJob is marked DisallowConcurrentExecution, so the same task never runs concurrently on the same node,
        /// so a lock held by this node can only be a zombie lock left by a crash or a failed release, and can be taken over directly (#50)
        /// </summary>
        public bool TryGetLock(string key)
        {
            _key = Guid.Parse(key);
            var node = ConfigurationCache.NodeSetting.IdentityName;
            DateTime? now = DateTime.Now;
            _isLocked = _dbContext.ScheduleLocks
                .Where(x => x.ScheduleId == _key && (x.Status == 0 || x.LockedNode == node))
                .ExecuteUpdate(s => s
                    .SetProperty(x => x.Status, 1)
                    .SetProperty(x => x.LockedTime, now)
                    .SetProperty(x => x.LockedNode, node)) > 0;
            return _isLocked;
        }
    }
}
