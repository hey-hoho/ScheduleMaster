using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Interface
{
    public interface IDelayedTaskService
    {
        /// <summary>
        /// Get a page of tasks
        /// </summary>
        /// <param name="pager"></param>
        ///  <param name="workerName"></param>
        /// <returns></returns>
        ListPager<ScheduleDelayedInfo> QueryPager(ListPager<ScheduleDelayedInfo> pager, string workerName = "");

        /// <summary>
        /// Get a task by id
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        ScheduleDelayedInfo QueryById(Guid sid);

        /// <summary>
        /// Create a delayed task
        /// </summary>
        /// <param name="entity"></param>
        /// <param name="executors"></param>
        /// <returns></returns>
        Task<ServiceResponseMessage> Add(ScheduleDelayedEntity entity,List<string> executors);

        /// <summary>
        /// Start a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        Task<ServiceResponseMessage> Start(Guid sid);

        /// <summary>
        /// Run a delayed task now
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        Task<ServiceResponseMessage> Execute(Guid sid);

        /// <summary>
        /// Cancel a task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        Task<ServiceResponseMessage> Stop(Guid sid);
    }
}
