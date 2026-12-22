using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Threading;

namespace Hos.ScheduleMaster.Core.Log
{
    /// <summary>
    /// System log manager: logs go to an in-memory queue first and a background thread writes them to the database in batches
    /// </summary>
    public class LogManager
    {
        /// <summary>
        /// The log queue. It is initialized statically so writing a log before Init does not fail
        /// </summary>
        public static BufferQueue<SystemLogEntity> Queue = new BufferQueue<SystemLogEntity>();

        /// <summary>
        /// Interval between batch writes to the database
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
        /// Write all queued logs to the database.
        /// Each batch uses its own DbContext; a failed batch is dropped and does not stop the writer thread (#57)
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

        /// <summary>
        /// Length of the text columns on Oracle; the other databases have no limit
        /// </summary>
        private const int OracleTextLength = 2000;

        /// <summary>
        /// Shorten a text that does not fit the column, because the whole batch would be lost otherwise
        /// </summary>
        private static string Fit(string text)
        {
            if (text == null || text.Length <= OracleTextLength || ConfigurationCache.DbConnector?.Provider != DbProvider.Oracle) return text;
            return text.Substring(0, OracleTextLength - 1) + "…";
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
                    item.Message = Fit(item.Message);
                    item.StackTrace = Fit(item.StackTrace);
                    db.SystemLogs.Add(item);
                }
                db.SaveChanges();
            }
        }

        /// <summary>
        /// Stop the background thread and write the remaining logs to the database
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
