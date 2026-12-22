using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Interface
{
    public interface INodeService
    {

        /// <summary>
        /// Get a page of nodes
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        ListPager<ServerNodeEntity> QueryNodePager(ListPager<ServerNodeEntity> pager);

        /// <summary>
        /// Get a node by name
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        ServerNodeEntity GetNodeByName(string name);

        /// <summary>
        /// Add a node
        /// </summary>
        /// <param name="entity"></param>
        /// <returns></returns>
        bool AddNode(ServerNodeEntity entity);

        /// <summary>
        /// Edit a node
        /// </summary>
        /// <param name="entity"></param>
        /// <returns></returns>
        bool EditNode(ServerNodeEntity entity);

        /// <summary>
        /// Delete a node
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        bool DeleteNode(string name);

        /// <summary>
        /// Count workers with the given status
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        int QueryWorkerCount(int? status);

        /// <summary>
        /// Get all workers
        /// </summary>
        /// <returns></returns>
        List<ServerNodeEntity> QueryWorkerList();

        /// <summary>
        /// Operate on a node
        /// </summary>
        /// <param name="nodeName"></param>
        /// <param name="status">1-connect 2-idle 3-running</param>
        /// <returns></returns>
        Task<bool> NodeSwich(string nodeName, int status);

        /// <summary>
        /// Get the workers running the given task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        List<ServerNodeEntity> GetAvaliableWorkerForSchedule(Guid sid);

        /// <summary>
        /// Get all available workers
        /// </summary>
        /// <returns></returns>
        List<ServerNodeEntity> GetAllAvaliableWorker();

        /// <summary>
        /// Get the given number of available workers (chosen by weight)
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="size"></param>
        /// <returns></returns>
        List<ServerNodeEntity> GetAvaliableWorkerByPriority(Guid? sid, int size = 1);

        /// <summary>
        /// Worker health check
        /// </summary>
        void WorkerHealthCheck();
    }
}
