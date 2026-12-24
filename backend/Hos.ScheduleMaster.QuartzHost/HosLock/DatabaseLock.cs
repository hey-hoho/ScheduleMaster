using System;
using System.Linq;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.QuartzHost.HosLock
{
    public class DatabaseLock : IHosLock
    {
        private bool _isLocked;

        private SmDbContext _dbContext;

        private readonly Lease.NodeLease _lease;

        private Guid _key;

        private string _owner;

        public DatabaseLock(SmDbContext dbContext, Lease.NodeLease lease)
        {
            _dbContext = dbContext;
            _lease = lease;
        }

        public void Dispose()
        {
            if (_isLocked)
            {
                //Let EF generate the SQL so each database provider handles differences such as table name casing and Guid storage format (hand-written SQL does not match on Oracle)
                //Leave the lock alone if it was released in the meantime and another process holds it now
                try
                {
                    _dbContext.ScheduleLocks
                        .Where(x => x.ScheduleId == _key && x.LockedNode == _owner)
                        .ExecuteUpdate(s => s
                            .SetProperty(x => x.Status, 0)
                            .SetProperty(x => x.LockedTime, (DateTime?)null)
                            .SetProperty(x => x.LockedNode, (string)null));
                }
                catch (Exception ex)
                {
                    //This process can take it again at the next run, and it is released when the node leaves
                    LogHelper.Warn($"任务锁释放失败：{(ex.InnerException ?? ex).Message}", _key);
                }
            }
        }

        /// <summary>
        /// Acquire the task lock.
        /// The owner is the instance id of this process and not the node name, so two processes with the same name exclude each other.
        /// RootJob is marked DisallowConcurrentExecution, so the same task never runs concurrently in this process,
        /// so a lock it already holds was left by a failed release and can be taken again (#50)
        /// </summary>
        public bool TryGetLock(string key)
        {
            _key = Guid.Parse(key);
            _owner = _lease.InstanceId;
            if (_owner == null) return false;
            DateTime? now = DateTime.Now;
            _isLocked = _dbContext.ScheduleLocks
                .Where(x => x.ScheduleId == _key && (x.Status == 0 || x.LockedNode == _owner))
                .ExecuteUpdate(s => s
                    .SetProperty(x => x.Status, 1)
                    .SetProperty(x => x.LockedTime, now)
                    .SetProperty(x => x.LockedNode, _owner)) > 0;
            return _isLocked;
        }
    }
}
