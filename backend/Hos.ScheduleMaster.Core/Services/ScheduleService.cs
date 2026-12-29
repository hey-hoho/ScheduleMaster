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
    [ServiceMapTo(typeof(IScheduleService))]
    public class ScheduleService : BaseService, IScheduleService
    {
        [Autowired]
        public INodeService _nodeService { get; set; }

        [Autowired]
        public WorkerDispatcher _workerDispatcher { get; set; }

        /// <summary>
        /// Get all tasks that are not deleted
        /// </summary>
        /// <returns></returns>
        public List<ScheduleEntity> QueryAll()
        {
            return _repositoryFactory.Schedules.WhereNoTracking(m => m.Status != (int)ScheduleStatus.Deleted).ToList();
        }

        /// <summary>
        /// Get a page of tasks
        /// </summary>
        /// <param name="pager"></param>
        /// <param name="userId"></param>
        /// <returns></returns>
        public ListPager<ScheduleInfo> QueryPager(ListPager<ScheduleInfo> pager, int? userId, string workerName = "")
        {
            bool basUserId = userId.HasValue && userId.Value > 0;
            bool hasWorkerName = !string.IsNullOrEmpty(workerName);
            var schedule = _repositoryFactory.Schedules.Table;
            var keeper = _repositoryFactory.ScheduleKeepers.Table;
            var executor = _repositoryFactory.ScheduleExecutors.Table;
            //Add each filter only when it is given, so that both can apply together
            if (basUserId)
            {
                schedule = schedule.Where(s => keeper.Any(k => k.UserId == userId && k.ScheduleId == s.Id));
            }
            if (hasWorkerName)
            {
                schedule = schedule.Where(s => executor.Any(e => e.WorkerName == workerName && e.ScheduleId == s.Id));
            }
            var query = (from s in schedule
                         select new ScheduleInfo
                         {
                             Id = s.Id,
                             Title = s.Title,
                             MetaType = s.MetaType,
                             Remark = s.Remark,
                             RunLoop = s.RunLoop,
                             CronExpression = s.CronExpression,
                             AssemblyName = s.AssemblyName,
                             ClassName = s.ClassName,
                             CustomParamsJson = s.CustomParamsJson,
                             StartDate = s.StartDate,
                             EndDate = s.EndDate,
                             LastRunTime = s.LastRunTime,
                             NextRunTime = s.NextRunTime,
                             TotalRunCount = s.TotalRunCount,
                             Status = s.Status,
                             CreateTime = s.CreateTime,
                             CreateUserId = s.CreateUserId,
                             CreateUserName = s.CreateUserName,
                             Generation = s.Generation,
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
        /// Get the tasks guarded by the given user
        /// </summary>
        /// <param name="userId"></param>
        /// <param name="pager"></param>
        /// <returns></returns>
        private ListPager<ScheduleEntity> QueryUserSchedule(int userId, ListPager<ScheduleEntity> pager)
        {
            var keeper = _repositoryFactory.ScheduleKeepers.Table;
            var schedule = _repositoryFactory.Schedules.Table;
            var query = (from s in schedule
                         join k in keeper on s.Id equals k.ScheduleId
                         where k.UserId == userId
                         orderby s.CreateTime descending
                         select s);
            return query.WherePager(pager, x => x.Status != (int)ScheduleStatus.Deleted, x => x.CreateTime, false);
        }

        /// <summary>
        /// Get a task by id
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public ScheduleEntity QueryById(Guid sid)
        {
            return _repositoryFactory.Schedules.FirstOrDefault(m => m.Id == sid);
        }

        /// <summary>
        /// Get task details
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public ScheduleContext QueryScheduleContext(Guid sid)
        {
            ScheduleContext context = new ScheduleContext()
            {
                Schedule = QueryById(sid),
                HttpOption = QueryScheduleHttpOptions(sid)
            };
            if (context.Schedule != null)
            {
                context.Keepers = (from t in _repositoryFactory.ScheduleKeepers.Table
                                   join u in _repositoryFactory.SystemUsers.Table on t.UserId equals u.Id
                                   where t.ScheduleId == sid
                                   select new KeyValuePair<string, string>(u.UserName, u.RealName)
                        ).ToList();
                context.Children = (from c in _repositoryFactory.ScheduleReferences.Table
                                    join t in _repositoryFactory.Schedules.Table on c.ChildId equals t.Id
                                    where c.ScheduleId == sid && c.ChildId != sid
                                    select new { t.Id, t.Title }
                                ).ToDictionary(x => x.Id, x => x.Title);
                context.Parents = (from c in _repositoryFactory.ScheduleReferences.Table
                                   join t in _repositoryFactory.Schedules.Table on c.ScheduleId equals t.Id
                                   where c.ChildId == sid && c.ScheduleId != sid && t.Status != (int)ScheduleStatus.Deleted
                                   select new { t.Id, t.Title }
                                ).ToDictionary(x => x.Id, x => x.Title);
                context.Executors = _repositoryFactory.ScheduleExecutors.Where(x => x.ScheduleId == sid).Select(x => x.WorkerName).ToList();
            }
            return context;
        }

        /// <summary>
        /// Count tasks with the given status
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        public int QueryScheduleCount(int? status)
        {
            var query = _repositoryFactory.Schedules.Where(x => x.Status != (int)ScheduleStatus.Deleted);
            if (status.HasValue)
            {
                query = query.Where(x => x.Status == status.Value);
            }
            return query.Count();
        }


        /// <summary>
        /// Count runs with the given result
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        public int QueryTraceCount(int? status)
        {
            var query = _repositoryFactory.TraceStatisticss.TableNoTracking;
            if (!status.HasValue)
            {
                return query.Sum(x => x.Success + x.Fail + x.Other);
            }
            else if (status.Value == 1)
            {
                return query.Sum(x => x.Success);
            }
            else if (status.Value == 2)
            {
                return query.Sum(x => x.Fail);
            }
            return 0;
        }

        /// <summary>
        /// Get the weekly run report
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        public IEnumerable<KeyValuePair<long, int>> QueryTraceWeeklyReport(int? status)
        {
            Dictionary<long, int> result = new Dictionary<long, int>();

            long start = DateTime.Today.AddDays(-9).ToTimeStamp();
            var query = _repositoryFactory.TraceStatisticss.WhereNoTracking(x => x.DateStamp >= start);
            if (!status.HasValue)
            {
                result = query.ToDictionary(x => x.DateStamp, x => x.Success + x.Fail + x.Other);
            }
            else if (status.Value == 1)
            {
                result = query.ToDictionary(x => x.DateStamp, x => x.Success);
            }
            else if (status.Value == 2)
            {
                result = query.ToDictionary(x => x.DateStamp, x => x.Fail);
            }
            for (int i = 9; i >= 0; i--)
            {
                long day = DateTime.Today.AddDays(-i).ToTimeStamp();
                int cnt = 0;
                result.TryGetValue(day, out cnt);
                yield return new KeyValuePair<long, int>(day, cnt);
            }
        }

        /// <summary>
        /// Get the HTTP settings of a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public ScheduleHttpOptionEntity QueryScheduleHttpOptions(Guid sid)
        {
            return _repositoryFactory.ScheduleHttpOptions.FirstOrDefault(x => x.ScheduleId == sid);
        }

        /// <summary>
        /// Get the guardians of a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public List<ScheduleKeeperEntity> QueryScheduleKeepers(Guid sid)
        {
            return _repositoryFactory.ScheduleKeepers.WhereNoTracking(x => x.ScheduleId == sid).ToList();
        }

        /// <summary>
        /// Get the nodes assigned to run a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public List<ScheduleExecutorEntity> QueryScheduleExecutors(Guid sid)
        {
            return _repositoryFactory.ScheduleExecutors.WhereNoTracking(x => x.ScheduleId == sid).ToList();
        }

        /// <summary>
        /// Get the child tasks of a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public List<ScheduleReferenceEntity> QueryScheduleReferences(Guid sid)
        {
            return _repositoryFactory.ScheduleReferences.WhereNoTracking(x => x.ScheduleId == sid).ToList();
        }

        /// <summary>
        /// Add a task
        /// </summary>
        /// <param name="model"></param>
        /// <param name="httpOption"></param>
        /// <param name="keepers"></param>
        /// <param name="nexts"></param>
        /// <param name="executors"></param>
        /// <returns></returns>
        public ServiceResponseMessage Add(ScheduleEntity model, ScheduleHttpOptionEntity httpOption, List<int> keepers, List<Guid> nexts, List<string> executors = null)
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
            model.CreateTime = DateTime.Now;
            var user = _repositoryFactory.SystemUsers.FirstOrDefault(x => x.UserName == model.CreateUserName);
            if (user != null)
            {
                model.CreateUserId = user.Id;
            }
            //Save the task
            _repositoryFactory.Schedules.Add(model);
            //Create and save the task lock
            _repositoryFactory.ScheduleLocks.Add(new ScheduleLockEntity { ScheduleId = model.Id, Status = 0 });
            //Save the HTTP settings
            if (httpOption != null)
            {
                httpOption.ScheduleId = model.Id;
                _repositoryFactory.ScheduleHttpOptions.Add(httpOption);
            }
            //Save the assigned workers
            _repositoryFactory.ScheduleExecutors.AddRange(executors.Select(x => new ScheduleExecutorEntity
            {
                ScheduleId = model.Id,
                WorkerName = x
            }));
            //Save the guardians
            if (keepers != null && keepers.Count > 0)
            {
                _repositoryFactory.ScheduleKeepers.AddRange(keepers.Select(x => new ScheduleKeeperEntity
                {
                    ScheduleId = model.Id,
                    UserId = x
                }));
            }
            //Save the child tasks
            if (nexts != null && nexts.Count > 0)
            {
                _repositoryFactory.ScheduleReferences.AddRange(nexts.Select(x => new ScheduleReferenceEntity
                {
                    ScheduleId = model.Id,
                    ChildId = x
                }));
            }
            //Commit the transaction
            if (_unitOfWork.Commit() > 0)
            {
                return ServiceResult(ResultStatus.Success, "任务创建成功!", model.Id);
            }
            return ServiceResult(ResultStatus.Failed, "数据保存失败!");
        }

        /// <summary>
        /// Edit a task
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        public ServiceResponseMessage Edit(ScheduleInfo model)
        {
            var task = _repositoryFactory.Schedules.FirstOrDefault(m => m.Id == model.Id);
            if (task == null)
            {
                return ServiceResult(ResultStatus.Failed, "任务不存在!");
            }
            if (task.Status != (int)ScheduleStatus.Stop)
            {
                return ServiceResult(ResultStatus.Failed, "在停止状态下才能编辑任务信息!");
            }
            _repositoryFactory.Schedules.UpdateBy(m => m.Id == task.Id, m => new ScheduleEntity
            {
                MetaType = model.MetaType,
                AssemblyName = model.AssemblyName,
                ClassName = model.ClassName,
                CronExpression = model.CronExpression,
                RunLoop = model.RunLoop,
                CustomParamsJson = model.CustomParamsJson,
                EndDate = model.EndDate,
                Remark = model.Remark,
                StartDate = model.StartDate,
                Title = model.Title
            });
            if (model.MetaType == (int)ScheduleMetaType.Http)
            {
                _repositoryFactory.ScheduleHttpOptions.DeleteBy(x => x.ScheduleId == model.Id);
                _repositoryFactory.ScheduleHttpOptions.Add(new ScheduleHttpOptionEntity
                {
                    ScheduleId = model.Id,
                    Body = model.HttpBody,
                    ContentType = model.HttpContentType,
                    Headers = model.HttpHeaders,
                    Method = model.HttpMethod,
                    RequestUrl = model.HttpRequestUrl
                });
            }
            _repositoryFactory.ScheduleKeepers.DeleteBy(x => x.ScheduleId == model.Id);
            _repositoryFactory.ScheduleKeepers.AddRange(model.Keepers.Select(x => new ScheduleKeeperEntity
            {
                ScheduleId = model.Id,
                UserId = x
            }));
            _repositoryFactory.ScheduleReferences.DeleteBy(x => x.ScheduleId == model.Id);
            _repositoryFactory.ScheduleReferences.AddRange(model.Nexts.Select(x => new ScheduleReferenceEntity
            {
                ScheduleId = model.Id,
                ChildId = x
            }));
            _repositoryFactory.ScheduleExecutors.DeleteBy(x => x.ScheduleId == model.Id);
            _repositoryFactory.ScheduleExecutors.AddRange(model.Executors.Select(x => new ScheduleExecutorEntity
            {
                ScheduleId = model.Id,
                WorkerName = x
            }));
            if (_unitOfWork.Commit() > 0)
            {
                return ServiceResult(ResultStatus.Success, "任务编辑成功!");
            }
            return ServiceResult(ResultStatus.Failed, "任务编辑失败!");
        }

        /// <summary>
        /// Start a task
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> Start(ScheduleEntity model)
        {
            if (model == null) return ServiceResult(ResultStatus.Failed, "任务信息不能为空！");
            if (model.Status != (int)ScheduleStatus.Stop)
            {
                return ServiceResult(ResultStatus.Failed, "任务在停止状态下才能启动！");
            }
            if (model.EndDate.HasValue && model.EndDate < DateTime.Now)
            {
                return ServiceResult(ResultStatus.Failed, "任务结束时间不能小于当前时间！");
            }
            if (!_nodeService.GetAvaliableWorkerForSchedule(model.Id).Any())
            {
                return ServiceResult(ResultStatus.Failed, "执行节点都不在运行中！");
            }
            //The task is stopped, so reset its lock, in case a lock left by a failed node keeps the task from ever running (#50).
            //A one-time task that is started again may have the same time as before, so forget the last fire too.
            await _repositoryFactory.ScheduleLocks.Table
                .Where(x => x.ScheduleId == model.Id && _repositoryFactory.Schedules.Table.Any(s => s.Id == x.ScheduleId && s.Status == (int)ScheduleStatus.Stop))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, 0)
                    .SetProperty(x => x.LockedNode, (string)null)
                    .SetProperty(x => x.LockedTime, (DateTime?)null)
                    .SetProperty(x => x.LastFire, 0L));
            //The new generation makes every worker load the task again, also one that missed the last stop.
            //The time of a one-time task is cleared by its run, so that no other worker runs it again.
            DateTime? next = model.RunLoop ? null : model.StartDate ?? DateTime.Now;
            int updated = await _repositoryFactory.Schedules.Table
                .Where(x => x.Id == model.Id && x.Status == (int)ScheduleStatus.Stop)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, (int)ScheduleStatus.Running)
                    .SetProperty(x => x.Generation, x => x.Generation + 1)
                    .SetProperty(x => x.NextRunTime, next));
            if (updated == 0)
            {
                return ServiceResult(ResultStatus.Failed, "任务在停止状态下才能启动！");
            }
            long generation = await ReadGeneration(model.Id);
            var answers = await _workerDispatcher.ScheduleSync(model.Id);
            string reason = await UndoIfRefused(model.Id, generation, answers, ScheduleStatus.Stop);
            if (reason != null)
            {
                return ServiceResult(ResultStatus.Failed, $"任务启动失败：{reason}");
            }
            var waiting = answers.Where(x => x.Reply != WorkerReply.Done).Select(x => x.Node.NodeName).ToList();
            return waiting.Count == 0
                ? ServiceResult(ResultStatus.Success, "任务启动成功!")
                : ServiceResult(ResultStatus.Success, $"任务启动成功，节点 {string.Join("、", waiting)} 没有响应，恢复后会自动加载!", waiting);
        }

        /// <summary>
        /// When a worker says that it cannot load the task, put the task back and tell the workers that loaded it
        /// </summary>
        /// <returns>The reason, null if no worker refused</returns>
        private async Task<string> UndoIfRefused(Guid sid, long generation, List<WorkerAnswer> answers, ScheduleStatus back)
        {
            var refused = answers.FirstOrDefault(x => x.Reply == WorkerReply.Refused);
            if (refused == null) return null;
            //Not if someone has stopped and started it again in the meantime
            if (await ReadGeneration(sid) == generation) await SetStatus(sid, back, ScheduleStatus.Running);
            await _workerDispatcher.ScheduleSync(sid);
            return string.IsNullOrEmpty(refused.Message) ? $"节点 {refused.Node.NodeName} 不能加载任务" : $"{refused.Message.TrimEnd('.', '。')}（节点 {refused.Node.NodeName}）";
        }

        private Task<long> ReadGeneration(Guid sid) => _repositoryFactory.Schedules.Table.Where(x => x.Id == sid).Select(x => x.Generation).FirstOrDefaultAsync();

        /// <summary>
        /// Change the status, unless someone else has changed it in the meantime
        /// </summary>
        private async Task<bool> SetStatus(Guid sid, ScheduleStatus status, params ScheduleStatus[] from)
        {
            var allowed = from.Select(x => (int)x).ToList();
            var tasks = _repositoryFactory.Schedules.Table.Where(x => x.Id == sid && allowed.Contains(x.Status));
            if (status != ScheduleStatus.Stop)
            {
                //Keep the time of a one-time task: without it the task counts as finished
                await tasks.Where(x => x.RunLoop).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextRunTime, (DateTime?)null));
                return await tasks.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, (int)status)) > 0;
            }
            return await tasks.ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, (int)status)
                .SetProperty(x => x.NextRunTime, (DateTime?)null)) > 0;
        }

        /// <summary>
        /// Pause a task. A worker that cannot be reached follows once it reads the database.
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> Pause(Guid sid)
        {
            if (!await SetStatus(sid, ScheduleStatus.Paused, ScheduleStatus.Running))
            {
                return ServiceResult(ResultStatus.Failed, "当前任务状态下不能暂停!");
            }
            await _workerDispatcher.ScheduleSync(sid);
            return ServiceResult(ResultStatus.Success, "任务暂停成功!");
        }

        /// <summary>
        /// Resume a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> Resume(Guid sid)
        {
            if (!await SetStatus(sid, ScheduleStatus.Running, ScheduleStatus.Paused))
            {
                return ServiceResult(ResultStatus.Failed, "当前任务状态下不能恢复运行!");
            }
            long generation = await ReadGeneration(sid);
            string reason = await UndoIfRefused(sid, generation, await _workerDispatcher.ScheduleSync(sid), ScheduleStatus.Paused);
            return reason == null
                ? ServiceResult(ResultStatus.Success, "任务恢复成功!")
                : ServiceResult(ResultStatus.Failed, $"任务恢复失败：{reason}");
        }

        /// <summary>
        /// Run a task once
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="userName">Who asks for it</param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> RunOnce(Guid sid, string userName = null)
        {
            if (!await _repositoryFactory.Schedules.Table.AnyAsync(x => x.Id == sid && x.Status == (int)ScheduleStatus.Running))
            {
                return ServiceResult(ResultStatus.Failed, "任务不在运行状态下!");
            }
            var answer = await _workerDispatcher.ScheduleRunOnce(sid, new RunTrigger(ScheduleTriggerType.Manual, userName));
            return answer?.Reply switch
            {
                WorkerReply.Done => ServiceResult(ResultStatus.Success, "任务运行成功!"),
                WorkerReply.Unknown => ServiceResult(ResultStatus.Failed, $"节点 {answer.Node.NodeName} 没有正常响应，任务可能已经开始运行，请先查看运行日志!"),
                _ => ServiceResult(ResultStatus.Failed, "任务运行失败!")
            };
        }

        /// <summary>
        /// Stop a task. A worker that cannot be reached follows once it reads the database.
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public async Task<ServiceResponseMessage> Stop(Guid sid)
        {
            if (!await SetStatus(sid, ScheduleStatus.Stop, ScheduleStatus.Running, ScheduleStatus.Paused))
            {
                return ServiceResult(ResultStatus.Failed, "当前任务状态下不能停止!");
            }
            await _workerDispatcher.ScheduleSync(sid);
            return ServiceResult(ResultStatus.Success, "任务已停止运行!");
        }

        /// <summary>
        /// Delete a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public ServiceResponseMessage Delete(Guid sid)
        {
            var task = QueryById(sid);
            if (task != null && task.Status != (int)ScheduleStatus.Deleted)
            {
                if (task.Status == (int)ScheduleStatus.Stop)
                {
                    //Only a stopped task can be deleted
                    _repositoryFactory.Schedules.UpdateBy(m => m.Id == task.Id, m => new ScheduleEntity
                    {
                        Status = (int)ScheduleStatus.Deleted,
                        NextRunTime = null
                    });
                    //Delete related data
                    _repositoryFactory.ScheduleHttpOptions.DeleteBy(x => x.ScheduleId == sid);
                    _repositoryFactory.ScheduleExecutors.DeleteBy(x => x.ScheduleId == sid);
                    _repositoryFactory.ScheduleKeepers.DeleteBy(x => x.ScheduleId == sid);
                    _repositoryFactory.ScheduleLocks.DeleteBy(x => x.ScheduleId == sid);
                    _repositoryFactory.ScheduleReferences.DeleteBy(x => x.ScheduleId == sid || x.ChildId == sid);
                    if (_unitOfWork.Commit() > 0)
                    {
                        return ServiceResult(ResultStatus.Success, "任务已删除!");
                    }
                    return ServiceResult(ResultStatus.Failed, "任务删除失败!");
                }
            }
            return ServiceResult(ResultStatus.Failed, "当前任务状态下不能删除!");
        }

        /// <summary>
        /// Get a page of run records
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        public ListPager<ScheduleTraceEntity> QueryTracePager(ListPager<ScheduleTraceEntity> pager)
        {
            _repositoryFactory.ScheduleTraces.WherePager(pager, m => m.TraceId != null, m => m.StartTime, false, false);
            pager.Total = 150;
            return pager;
        }

        /// <summary>
        /// Get the logs of a run
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        public ListPager<SystemLogEntity> QueryTraceDetail(ListPager<SystemLogEntity> pager)
        {
            return _repositoryFactory.SystemLogs.WherePager(pager, m => m.Id > 0, m => m.CreateTime, false);
        }

        /// <summary>
        /// Add a run record
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public Guid AddRunTrace(Guid sid)
        {
            ScheduleTraceEntity entity = new ScheduleTraceEntity();
            entity.TraceId = Guid.NewGuid();
            entity.ScheduleId = sid;
            entity.StartTime = DateTime.Now;
            entity.Result = (int)ScheduleRunResult.Null;
            _repositoryFactory.ScheduleTraces.Add(entity);
            if (_unitOfWork.Commit() > 0)
            {
                return entity.TraceId;
            }
            return Guid.Empty;
        }

        /// <summary>
        /// Update a run record
        /// </summary>
        /// <param name="traceId"></param>
        /// <param name="timeSpan"></param>
        /// <param name="result"></param>
        /// <returns></returns>
        public bool UpdateRunTrace(Guid traceId, double timeSpan, ScheduleRunResult result)
        {
            if (traceId == Guid.Empty)
            {
                return false;
            }
            _repositoryFactory.ScheduleTraces.UpdateBy(x => x.TraceId == traceId, x => new ScheduleTraceEntity
            {
                EndTime = DateTime.Now,
                Result = (int)result,
                ElapsedTime = timeSpan
            });
            return _unitOfWork.Commit() > 0;
        }

    }
}
