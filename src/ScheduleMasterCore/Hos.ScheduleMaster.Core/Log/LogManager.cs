using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Threading;

namespace Hos.ScheduleMaster.Core.Log
{
    /// <summary>
    /// 系统日志管理：日志先写入内存队列，由后台线程定时批量写入数据库
    /// </summary>
    public class LogManager
    {
        /// <summary>
        /// 日志队列，静态初始化，保证在Init之前写日志也不会出错
        /// </summary>
        public static BufferQueue<SystemLogEntity> Queue = new BufferQueue<SystemLogEntity>();

        /// <summary>
        /// 批量写库的间隔
        /// </summary>
        public static TimeSpan FlushInterval = TimeSpan.FromSeconds(3);

        private static readonly object _stateLock = new object();

        private static readonly object _flushLock = new object();

        private static Thread _worker;

        private static CancellationTokenSource _cts;

        public static void Init()
        {
            lock (_stateLock)
            {
                if (_worker != null) return;
                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                _worker = new Thread(() =>
                {
                    while (!token.IsCancellationRequested)
                    {
                        Flush();
                        token.WaitHandle.WaitOne(FlushInterval);
                    }
                });
                _worker.Name = "sm-log-writer";
                _worker.IsBackground = true;
                _worker.Start();
            }
        }

        /// <summary>
        /// 把队列中的日志全部写入数据库。
        /// 每批使用独立的DbContext，某一批写入失败只丢弃这一批，不会让写日志线程退出（#57）
        /// </summary>
        public static void Flush()
        {
            lock (_flushLock)
            {
                while (true)
                {
                    var batch = new List<SystemLogEntity>();
                    if (Queue.Read((item, index) => batch.Add(item)) == 0)
                    {
                        return;
                    }
                    try
                    {
                        Save(batch);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"[ScheduleMaster] {DateTime.Now:yyyy-MM-dd HH:mm:ss} failed to write {batch.Count} logs to database: {(ex.InnerException ?? ex).Message}");
                        return;
                    }
                }
            }
        }

        private static void Save(List<SystemLogEntity> batch)
        {
            using (var scope = new ScopeDbContext())
            {
                var db = scope.GetDbContext();
                db.ChangeTracker.AutoDetectChangesEnabled = false;
                var node = ConfigurationCache.NodeSetting?.IdentityName;
                foreach (var item in batch)
                {
                    item.Node = node;
                    db.SystemLogs.Add(item);
                }
                db.SaveChanges();
            }
        }

        /// <summary>
        /// 停止后台线程，并把剩余日志写入数据库
        /// </summary>
        public static void Shutdown()
        {
            Thread worker;
            lock (_stateLock)
            {
                worker = _worker;
                _worker = null;
                _cts?.Cancel();
            }
            worker?.Join(TimeSpan.FromSeconds(10));
            Flush();
        }
    }
}
