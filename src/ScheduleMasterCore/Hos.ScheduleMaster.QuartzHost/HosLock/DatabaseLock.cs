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
                //使用EF生成SQL，由各数据库驱动处理表名大小写、Guid存储格式等差异（Oracle下手写SQL无法匹配）
                _dbContext.ScheduleLocks
                    .Where(x => x.ScheduleId == _key)
                    .ExecuteUpdate(s => s
                        .SetProperty(x => x.Status, 0)
                        .SetProperty(x => x.LockedTime, (DateTime?)null)
                        .SetProperty(x => x.LockedNode, (string)null));
            }
        }

        /// <summary>
        /// 获取任务锁。
        /// RootJob标记了DisallowConcurrentExecution，同一节点上同一任务不会并发执行，
        /// 所以锁如果被本节点持有，只可能是进程崩溃或释放失败遗留的僵尸锁，可以直接接管（#50）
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
