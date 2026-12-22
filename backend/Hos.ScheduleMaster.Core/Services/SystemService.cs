using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Services
{
    [ServiceMapTo(typeof(ISystemService))]
    public class SystemService : BaseService, ISystemService
    {
        /// <summary>
        /// Get all configs
        /// </summary>
        /// <returns></returns>
        public List<SystemConfigEntity> GetConfigList()
        {
            return _repositoryFactory.SystemConfigs.Table.ToList();
        }

        /// <summary>
        /// Save configs
        /// </summary>
        /// <param name="items"></param>
        /// <returns></returns>
        public bool SaveConfig(Dictionary<string, string> items, string updateUserName)
        {
            foreach (var item in items)
            {
                _repositoryFactory.SystemConfigs.UpdateBy(
                    x => x.Key == item.Key,
                    new string[] { "Value", "UpdateTime", "UpdateUserName" },
                    new object[] { items[item.Key], DateTime.Now, updateUserName });
            }
            if (items.Any())
            {
                return _unitOfWork.Commit() > 0;
            }
            return true;
        }

        /// <summary>
        /// Get a page of logs
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        public ListPager<SystemLogEntity> QueryLogPager(ListPager<SystemLogEntity> pager)
        {
            //The log table is large and COUNT(*) is expensive, so the total is not queried (#28).
            //Fetch one extra row to tell whether there is a next page; the total only feeds the pager in the UI, so paging can go on indefinitely (the old fixed total of 600 only showed the latest 600 rows)
            var query = _repositoryFactory.SystemLogs.TableNoTracking;
            if (pager.Filters != null)
            {
                foreach (var filter in pager.Filters)
                {
                    query = query.Where(filter);
                }
            }
            var rows = query.OrderByDescending(x => x.CreateTime).ThenByDescending(x => x.Id)
                .Skip(pager.SkipCount).Take(pager.PageSize + 1).ToList();
            bool hasMore = rows.Count > pager.PageSize;
            if (hasMore) rows.RemoveAt(rows.Count - 1);
            pager.Rows = rows;
            pager.Total = pager.SkipCount + rows.Count + (hasMore ? 1 : 0);
            return pager;
        }

        /// <summary>
        /// Delete logs matching the conditions
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="category"></param>
        /// <param name="startdate"></param>
        /// <param name="enddate"></param>
        /// <param name="systemOnly">Only the logs that belong to no task</param>
        /// <returns></returns>
        public async Task<int> DeleteLog(Guid? sid, int? category, DateTime? startdate, DateTime? enddate, bool systemOnly = false)
        {
            IQueryable<SystemLogEntity> Filter(IQueryable<SystemLogEntity> query)
            {
                if (sid.HasValue)
                {
                    query = query.Where(x => x.ScheduleId == sid.Value);
                }
                if (systemOnly)
                {
                    query = query.Where(x => x.ScheduleId == null);
                }
                if (category.HasValue)
                {
                    query = query.Where(x => x.Category == category.Value);
                }
                if (startdate.HasValue)
                {
                    query = query.Where(x => x.CreateTime >= startdate.Value);
                }
                if (enddate.HasValue)
                {
                    query = query.Where(x => x.CreateTime < enddate.Value);
                }
                return query;
            }
            int rows = await Filter(_repositoryFactory.SystemLogs.Table).CountAsync();
            _ = Task.Run(() =>
            {
                using (var scope = new Core.ScopeDbContext())
                {
                    //Let EF generate the SQL to handle differences in table name casing and Guid storage across databases
                    Filter(scope.GetDbContext().SystemLogs).ExecuteDelete();
                }
            });
            return rows;
        }


        /// <summary>
        /// Rows deleted per batch (an Oracle IN list holds at most 1000 items)
        /// </summary>
        private const int CleanBatchSize = 500;

        /// <summary>
        /// Delete system logs and run records older than the configured retention days (#66).
        /// Deletes in batches to avoid locking the tables for a long time when deleting a lot of data
        /// </summary>
        /// <returns>Number of logs and run records deleted</returns>
        public (int logs, int traces) CleanExpiredData()
        {
            int logs = 0, traces = 0;
            int logDays = ConfigurationCache.GetField<int>("System_LogRetentionDays");
            int traceDays = ConfigurationCache.GetField<int>("System_TraceRetentionDays");
            if (logDays > 0)
            {
                var deadline = DateTime.Now.AddDays(-logDays);
                logs = DeleteInBatches(db =>
                {
                    var ids = db.SystemLogs.Where(x => x.CreateTime < deadline).Select(x => x.Id).Take(CleanBatchSize).ToList();
                    return ids.Count == 0 ? 0 : db.SystemLogs.Where(x => ids.Contains(x.Id)).ExecuteDelete();
                });
            }
            if (traceDays > 0)
            {
                var deadline = DateTime.Now.AddDays(-traceDays);
                traces = DeleteInBatches(db =>
                {
                    var ids = db.ScheduleTraces.Where(x => x.StartTime < deadline).Select(x => x.TraceId).Take(CleanBatchSize).ToList();
                    return ids.Count == 0 ? 0 : db.ScheduleTraces.Where(x => ids.Contains(x.TraceId)).ExecuteDelete();
                });
            }
            return (logs, traces);
        }

        private static int DeleteInBatches(Func<SmDbContext, int> deleteBatch)
        {
            int total = 0;
            using (var scope = new ScopeDbContext())
            {
                var db = scope.GetDbContext();
                while (true)
                {
                    int rows = deleteBatch(db);
                    total += rows;
                    if (rows < CleanBatchSize) break;
                }
            }
            return total;
        }
    }
}
