using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Interface
{
    public interface IScheduleService
    {
        /// <summary>
        /// Get all tasks that are not deleted
        /// </summary>
        /// <returns></returns>
        List<ScheduleEntity> QueryAll();

        /// <summary>
        /// Get a page of tasks
        /// </summary>
        /// <param name="pager"></param>
        ///  <param name="userId"></param>
        ///  <param name="workerName"></param>
        /// <returns></returns>
        ListPager<ScheduleInfo> QueryPager(ListPager<ScheduleInfo> pager, int? userId, string workerName = "");

        /// <summary>
        /// Get a task by id
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        ScheduleEntity QueryById(Guid sid);

        /// <summary>
        /// Get task details
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        ScheduleContext QueryScheduleContext(Guid sid);

        /// <summary>
        /// Count tasks with the given status
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        int QueryScheduleCount(int? status);

        /// <summary>
        /// Count runs with the given result
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        int QueryTraceCount(int? status);

        /// <summary>
        /// Get the weekly run report
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        IEnumerable<KeyValuePair<long, int>> QueryTraceWeeklyReport(int? status);

        /// <summary>
        /// Get the HTTP settings of a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        ScheduleHttpOptionEntity QueryScheduleHttpOptions(Guid sid);

        /// <summary>
        /// Get the guardians of a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        List<ScheduleKeeperEntity> QueryScheduleKeepers(Guid sid);

        /// <summary>
        /// Get the nodes assigned to run a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        List<ScheduleExecutorEntity> QueryScheduleExecutors(Guid sid);

        /// <summary>
        /// Get the child tasks of a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        List<ScheduleReferenceEntity> QueryScheduleReferences(Guid sid);

        /// <summary>
        /// Add a task
        /// </summary>
        /// <param name="model"></param>
        /// <param name="httpOption"></param>
        /// <param name="keepers"></param>
        /// <param name="nexts"></param>
        /// <param name="executors"></param>
        /// <returns></returns>
        ServiceResponseMessage Add(ScheduleEntity model, ScheduleHttpOptionEntity httpOption, List<int> keepers, List<Guid> nexts, List<string> executors = null);

        /// <summary>
        /// Edit a task
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        ServiceResponseMessage Edit(ScheduleInfo model);

        /// <summary>
        /// Start a task
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        Task<ServiceResponseMessage> Start(ScheduleEntity task);

        /// <summary>
        /// Pause a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        Task<ServiceResponseMessage> Pause(Guid sid);

        /// <summary>
        /// Resume a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        Task<ServiceResponseMessage> Resume(Guid sid);

        /// <summary>
        /// Run a task once
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="userName">Who asks for it</param>
        /// <returns></returns>
        Task<ServiceResponseMessage> RunOnce(Guid sid, string userName = null);

        /// <summary>
        /// Stop a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        Task<ServiceResponseMessage> Stop(Guid sid);

        /// <summary>
        /// Delete a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        ServiceResponseMessage Delete(Guid sid);

        /// <summary>
        /// Get a page of run records
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        ListPager<ScheduleTraceEntity> QueryTracePager(ListPager<ScheduleTraceEntity> pager);

        /// <summary>
        /// Get the logs of a run
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        ListPager<SystemLogEntity> QueryTraceDetail(ListPager<SystemLogEntity> pager);

        /// <summary>
        /// Add a run record
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        Guid AddRunTrace(Guid sid);

        /// <summary>
        /// Update a run record
        /// </summary>
        /// <param name="traceId"></param>
        /// <param name="timeSpan"></param>
        /// <param name="result"></param>
        /// <returns></returns>
        bool UpdateRunTrace(Guid traceId, double timeSpan, ScheduleRunResult result);

    }
}
