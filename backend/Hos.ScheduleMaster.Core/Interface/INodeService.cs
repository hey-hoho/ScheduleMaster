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
        /// Read a node from the database, also when this context has seen it before
        /// </summary>
        ServerNodeEntity ReadNode(string name);

        /// <summary>
        /// The state of a node, which depends on its heartbeat and not only on what is stored
        /// </summary>
        /// <param name="node"></param>
        /// <returns></returns>
        NodeState GetState(ServerNodeEntity node);

        /// <summary>
        /// Set the weight of a worker. Its other settings come from its own configuration.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="priority"></param>
        /// <returns></returns>
        bool SetPriority(string name, int priority);

        /// <summary>
        /// Delete a worker that is offline
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        bool DeleteNode(string name);

        /// <summary>
        /// Get all workers
        /// </summary>
        /// <returns></returns>
        List<ServerNodeEntity> QueryWorkerList();

        /// <summary>
        /// Let a worker take tasks or rest. This also works while it is offline and applies once it is back.
        /// </summary>
        /// <param name="nodeName"></param>
        /// <param name="run"></param>
        /// <returns>The state of the node afterwards, null if there is no such worker</returns>
        Task<NodeState?> SetDesiredState(string nodeName, bool run);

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
    }
}
