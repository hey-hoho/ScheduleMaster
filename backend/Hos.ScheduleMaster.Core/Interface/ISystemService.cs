using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Interface
{
    public interface ISystemService
    {
        /// <summary>
        /// Get all configs
        /// </summary>
        /// <returns></returns>
        List<SystemConfigEntity> GetConfigList();

        /// <summary>
        /// Save configs
        /// </summary>
        /// <param name="items"></param>
        /// <param name="updateUserName"></param>
        /// <returns></returns>
        bool SaveConfig(Dictionary<string, string> items, string updateUserName);

        /// <summary>
        /// Get a page of logs
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        ListPager<SystemLogEntity> QueryLogPager(ListPager<SystemLogEntity> pager);

        /// <summary>
        /// Delete logs matching the conditions
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="category"></param>
        /// <param name="startdate"></param>
        /// <param name="enddate"></param>
        /// <returns></returns>
        Task<int> DeleteLog(Guid? sid, int? category, DateTime? startdate, DateTime? enddate, bool systemOnly = false);

        /// <summary>
        /// Delete system logs and run records older than the configured retention days
        /// </summary>
        /// <returns>Number of logs and run records deleted</returns>
        (int logs, int traces) CleanExpiredData();

    }
}
