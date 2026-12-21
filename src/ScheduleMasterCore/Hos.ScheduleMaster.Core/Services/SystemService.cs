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
        /// 查询所有配置项
        /// </summary>
        /// <returns></returns>
        public List<SystemConfigEntity> GetConfigList()
        {
            return _repositoryFactory.SystemConfigs.Table.ToList();
        }

        /// <summary>
        /// 保存配置信息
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
        /// 查询日志分页数据
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        public ListPager<SystemLogEntity> QueryLogPager(ListPager<SystemLogEntity> pager)
        {
            //日志表数据量大，COUNT(*)代价很高，所以不查询总数（#28）。
            //多取一条判断是否还有下一页，总数只用于前端分页控件，这样可以一直往后翻页，原来写死600条时只能看到最新的600条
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
        /// 根据条件删除日志
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="category"></param>
        /// <param name="startdate"></param>
        /// <param name="enddate"></param>
        /// <returns></returns>
        public async Task<int> DeleteLog(Guid? sid, int? category, DateTime? startdate, DateTime? enddate)
        {
            IQueryable<SystemLogEntity> Filter(IQueryable<SystemLogEntity> query)
            {
                if (sid.HasValue)
                {
                    query = query.Where(x => x.ScheduleId == sid.Value);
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
                    //使用EF生成SQL，兼容各数据库的表名大小写、Guid存储格式差异
                    Filter(scope.GetDbContext().SystemLogs).ExecuteDelete();
                }
            });
            return rows;
        }


        /// <summary>
        /// 每批删除的数量（Oracle的IN列表最多1000项）
        /// </summary>
        private const int CleanBatchSize = 500;

        /// <summary>
        /// 按配置的保留天数清理过期的系统日志和运行记录（#66）。
        /// 分批删除，避免一次删除大量数据时长时间锁表
        /// </summary>
        /// <returns>清理的日志数量和运行记录数量</returns>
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
