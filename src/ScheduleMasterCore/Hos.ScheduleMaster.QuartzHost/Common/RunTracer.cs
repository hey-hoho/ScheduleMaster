using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace Hos.ScheduleMaster.QuartzHost.Common
{
    /// <summary>
    /// 运行轨迹记录。
    /// 全部通过EF生成SQL，由各数据库驱动处理表名大小写、Guid存储格式等差异，保证MySQL/SQLServer/PostgreSQL/Oracle行为一致
    /// </summary>
    public class RunTracer
    {
        private SmDbContext _dbContext;

        private Stopwatch _stopwatch;

        private Guid _traceId;

        private readonly int _dateNum = Convert.ToInt32(DateTime.Today.ToString("yyyyMMdd"));

        public RunTracer(SmDbContext dbContext)
        {
            _dbContext = dbContext;
            _stopwatch = new Stopwatch();
        }

        public async Task Begin(Guid traceId, string sid)
        {
            _traceId = traceId;
            var now = DateTime.Now;

            var trace = new ScheduleTraceEntity
            {
                TraceId = traceId,
                ScheduleId = Guid.Parse(sid),
                Node = ConfigurationCache.NodeSetting.IdentityName,
                StartTime = now,
                EndTime = new DateTime(1, 1, 1),
                ElapsedTime = 0,
                Result = (int)ScheduleRunResult.Null
            };
            _dbContext.ScheduleTraces.Add(trace);
            await _dbContext.SaveChangesAsync();
            _dbContext.Entry(trace).State = EntityState.Detached;

            bool isUpdate = true;
            if (!await _dbContext.TraceStatisticss.AnyAsync(x => x.DateNum == _dateNum))
            {
                var stat = new TraceStatisticsEntity
                {
                    DateNum = _dateNum,
                    DateStamp = DateTime.Today.ToTimeStamp(),
                    Success = 0,
                    Fail = 0,
                    Other = 1,
                    LastUpdateTime = now
                };
                _dbContext.TraceStatisticss.Add(stat);
                try
                {
                    await _dbContext.SaveChangesAsync();
                    isUpdate = false;
                }
                catch (DbUpdateException)
                {
                    //其他节点已经插入了当天的统计
                }
                finally
                {
                    _dbContext.Entry(stat).State = EntityState.Detached;
                }
            }
            if (isUpdate)
            {
                await _dbContext.TraceStatisticss
                    .Where(x => x.DateNum == _dateNum)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Other, x => x.Other + 1)
                        .SetProperty(x => x.LastUpdateTime, now));
            }

            _stopwatch.Restart();
        }

        public async Task<double> Complete(ScheduleRunResult result)
        {
            if (_traceId == Guid.Empty) return 0;

            _stopwatch.Stop();

            var now = DateTime.Now;
            var resultValue = (int)result;
            var elapsedSeconds = Math.Round(_stopwatch.Elapsed.TotalSeconds, 3);
            await _dbContext.ScheduleTraces
                .Where(x => x.TraceId == _traceId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Result, resultValue)
                    .SetProperty(x => x.ElapsedTime, elapsedSeconds)
                    .SetProperty(x => x.EndTime, now));

            if (result == ScheduleRunResult.Success)
            {
                await _dbContext.TraceStatisticss
                    .Where(x => x.DateNum == _dateNum)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Success, x => x.Success + 1)
                        .SetProperty(x => x.Other, x => x.Other - 1)
                        .SetProperty(x => x.LastUpdateTime, now));
            }
            else if (result == ScheduleRunResult.Failed)
            {
                await _dbContext.TraceStatisticss
                    .Where(x => x.DateNum == _dateNum)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Fail, x => x.Fail + 1)
                        .SetProperty(x => x.Other, x => x.Other - 1)
                        .SetProperty(x => x.LastUpdateTime, now));
            }

            return Math.Round(_stopwatch.Elapsed.TotalMilliseconds, 3);
        }
    }
}
