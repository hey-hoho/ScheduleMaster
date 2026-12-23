using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Services.RemoteCaller;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Services
{
    [ServiceMapTo(typeof(IDelayedTaskService))]
    public class DelayedTaskService : BaseService, IDelayedTaskService
    {
        [Autowired]
        public INodeService _nodeService { get; set; }

        [Autowired]
        public WorkerDispatcher _workerDispatcher { get; set; }

        /// <summary>
        /// Get a page of tasks
        /// </summary>
        /// <param name="pager"></param>
        /// <param name="userId"></param>
        /// <returns></returns>
        public ListPager<ScheduleDelayedInfo> QueryPager(ListPager<ScheduleDelayedInfo> pager, string workerName = "")
        {
            bool hasWorkerName = !string.IsNullOrEmpty(workerName);
            var schedule = _repositoryFactory.ScheduleDelayeds.Table;
            var executor = _repositoryFactory.ScheduleExecutors.Table;
            var query = (from s in schedule
                         where hasWorkerName ? (from e in executor where e.WorkerName == workerName && e.ScheduleId == s.Id select 1).Any() : true
                         select new ScheduleDelayedInfo
                         {
                             Id = s.Id,
                             ContentKey = s.ContentKey,
                             DelayAbsoluteTime = s.DelayAbsoluteTime,
                             DelayTimeSpan = s.DelayTimeSpan,
                             ExecuteTime = s.ExecuteTime,
                             FailedRetrys = s.FailedRetrys,
                             SourceApp = s.SourceApp,
                             Topic = s.Topic,
                             Status = s.Status,
                             CreateTime = s.CreateTime,
                             Executors = (from e in executor where e.ScheduleId == s.Id select e.WorkerName).ToList()
                         });
            pager.AddFilter(x => x.Status != (int)ScheduleStatus.Deleted);

            foreach (var filter in pager.Filters)
            {
                query = query.Where(filter);
            }
            var orderList = query.OrderByDescending(x => x.CreateTime);
            pager.Rows = orderList.Skip(pager.SkipCount).Take(pager.PageSize).AsNoTracking().ToList();
            pager.Total = orderList.Count();
            return pager;
        }

        /// <summary>
        /// Get a task by id
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public ScheduleDelayedInfo QueryById(Guid sid)
        {
            var entity = _repositoryFactory.ScheduleDelayeds.TableNoTracking.FirstOrDefault(m => m.Id == sid);
            //The mapper turns null into an empty object, so a missing task must return null here
            if (entity == null)
            {
                return null;
            }
            ScheduleDelayedInfo info = ObjectMapper<ScheduleDelayedEntity, ScheduleDelayedInfo>.Convert(entity);
            info.Executors = _repositoryFactory.ScheduleExecutors.Where(x => x.ScheduleId == sid).Select(x => x.WorkerName).ToList();
            return info;
        }

        /// <summary>
        /// Create a delayed task
        /// </summary>
        /// <param name="entity"></param>
        /// <param name="executors"></param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> Add(ScheduleDelayedEntity entity, List<string> executors)
        {
            if (executors == null || !executors.Any())
            {
                //If no worker is given, pick 2 by weight
                executors = _nodeService.GetAvaliableWorkerByPriority(null, 2).Select(x => x.NodeName).ToList();
            }
            if (!executors.Any())
            {
                return ServiceResult(ResultStatus.Failed, "没有可用节点!");
            }
            entity.CreateTime = DateTime.Now;

            //Save the task
            _repositoryFactory.ScheduleDelayeds.Add(entity);
            //Create and save the task lock
            _repositoryFactory.ScheduleLocks.Add(new ScheduleLockEntity { ScheduleId = entity.Id, Status = 0 });

            //Save the assigned workers
            _repositoryFactory.ScheduleExecutors.AddRange(executors.Select(x => new ScheduleExecutorEntity
            {
                ScheduleId = entity.Id,
                WorkerName = x
            }));

            //Commit the transaction
            if (await _unitOfWork.CommitAsync() > 0)
            {
                //Once saved, dispatch the task to workers and mark it ready
                return await Start(entity.Id);
            }
            return ServiceResult(ResultStatus.Failed, "数据保存失败!");
        }

        /// <summary>
        /// Start a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> Start(Guid sid)
        {
            var tasks = _repositoryFactory.ScheduleDelayeds.Table.Where(x => x.Id == sid);
            var task = await tasks.Select(x => new { x.Status, x.DelayTimeSpan, x.DelayAbsoluteTime }).FirstOrDefaultAsync();
            if (task == null)
            {
                return ServiceResult(ResultStatus.Failed, "任务不存在!");
            }
            //Save when it is due, so that a worker that restarts waits only for the rest of the time.
            //A worker runs it only while it is waiting, and a short delay may be over before all workers have answered.
            bool absolute = string.Equals(ConfigurationCache.GetField<string>("DelayTask_DelayPattern"), "absolute", StringComparison.OrdinalIgnoreCase);
            DateTime? due = absolute ? task.DelayAbsoluteTime : DateTime.Now.AddSeconds(task.DelayTimeSpan);
            int updated = await tasks.Where(x => x.Status == task.Status && x.Status != (int)ScheduleDelayStatus.Ready)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, (int)ScheduleDelayStatus.Created).SetProperty(x => x.DueTime, due));
            if (updated == 0)
            {
                return ServiceResult(ResultStatus.Failed, "任务启动失败!", sid);
            }
            bool success = false;
            try
            {
                success = await _workerDispatcher.DelayedTaskStart(sid);
            }
            finally
            {
                //Unless it has been cancelled or has even run in the meantime
                int status = success ? (int)ScheduleDelayStatus.Ready : task.Status;
                await tasks.Where(x => x.Status == (int)ScheduleDelayStatus.Created).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status));
            }
            if (success)
            {
                return ServiceResult(ResultStatus.Success, "任务启动成功!", sid);
            }
            await _workerDispatcher.DelayedTaskRemove(sid);
            return ServiceResult(ResultStatus.Failed, "任务启动失败!", sid);
        }

        /// <summary>
        /// Run a delayed task now
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> Execute(Guid sid)
        {
            bool success = await _workerDispatcher.DelayedTaskExecute(sid);
            if (success)
            {
                return ServiceResult(ResultStatus.Success, "任务运行成功!");
            }
            else
            {
                return ServiceResult(ResultStatus.Failed, "任务运行失败!");
            }
        }

        /// <summary>
        /// Cancel a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> Stop(Guid sid)
        {
            int updated = await _repositoryFactory.ScheduleDelayeds.Table
                .Where(x => x.Id == sid && (x.Status == (int)ScheduleDelayStatus.Created || x.Status == (int)ScheduleDelayStatus.Ready))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, (int)ScheduleDelayStatus.Deleted));
            if (updated > 0)
            {
                await _workerDispatcher.DelayedTaskRemove(sid);
                return ServiceResult(ResultStatus.Success, "任务已作废!");
            }
            return ServiceResult(ResultStatus.Failed, "当前任务状态下不能作废!");
        }
    }
}
