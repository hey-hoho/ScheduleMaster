using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using Hos.ScheduleMaster.Core.Services.RemoteCaller;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Services
{
    [ServiceMapTo(typeof(INodeService))]
    public class NodeService : BaseService, INodeService
    {
        private readonly ServerClient _serverClient;

        private readonly NodeMonitor _monitor;

        public NodeService(ServerClient serverClient, NodeMonitor monitor)
        {
            _serverClient = serverClient;
            _monitor = monitor;
        }

        /// <summary>
        /// Get a page of nodes
        /// </summary>
        /// <param name="pager"></param>
        /// <returns></returns>
        public ListPager<ServerNodeEntity> QueryNodePager(ListPager<ServerNodeEntity> pager)
        {
            return _repositoryFactory.ServerNodes.WherePager(pager, m => true, m => m.NodeType, false);
        }

        /// <summary>
        /// Get a node by name
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public ServerNodeEntity GetNodeByName(string name)
        {
            return _repositoryFactory.ServerNodes.FirstOrDefault(x => x.NodeName == name);
        }

        /// <summary>
        /// The state of a node, which depends on its heartbeat and not only on what is stored
        /// </summary>
        public NodeState GetState(ServerNodeEntity node) => _monitor.GetState(node);

        /// <summary>
        /// Set the weight of a worker. Its other settings come from its own configuration.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="priority"></param>
        /// <returns></returns>
        public bool SetPriority(string name, int priority)
        {
            return _repositoryFactory.ServerNodes.Table
                .Where(x => x.NodeName == name && x.NodeType == "worker")
                .ExecuteUpdate(s => s.SetProperty(x => x.Priority, priority)) > 0;
        }

        /// <summary>
        /// Delete a worker that is offline
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public bool DeleteNode(string name)
        {
            var node = ReadNode(name);
            if (node == null || node.NodeType == "master" || _monitor.GetState(node) != NodeState.Offline)
            {
                return false;
            }
            //Delete it only as it was seen, so that a worker that came back in the meantime stays
            int deleted = _repositoryFactory.ServerNodes.Table
                .Where(x => x.NodeName == name && x.InstanceId == node.InstanceId && x.HeartbeatSeq == node.HeartbeatSeq)
                .ExecuteDelete();
            if (deleted == 0) return false;
            _repositoryFactory.ScheduleExecutors.Table.Where(x => x.WorkerName == name).ExecuteDelete();
            return true;
        }

        /// <summary>
        /// Read a node from the database, also when this context has seen it before
        /// </summary>
        public ServerNodeEntity ReadNode(string name) => _repositoryFactory.ServerNodes.TableNoTracking.FirstOrDefault(x => x.NodeName == name);

        /// <summary>
        /// Get all workers
        /// </summary>
        /// <returns></returns>
        public List<ServerNodeEntity> QueryWorkerList()
        {
            var query = _repositoryFactory.ServerNodes.WhereNoTracking(x => x.NodeType == "worker").OrderByDescending(x => x.LastUpdateTime);
            return query.ToList();
        }

        /// <summary>
        /// Let a worker take tasks or rest. This also works while it is offline and applies once it is back.
        /// </summary>
        /// <param name="nodeName"></param>
        /// <param name="run"></param>
        /// <returns>The state of the node afterwards, null if there is no such worker</returns>
        public async Task<NodeState?> SetDesiredState(string nodeName, bool run)
        {
            int desired = (int)(run ? NodeState.Running : NodeState.Idle);
            int updated = await _repositoryFactory.ServerNodes.Table
                .Where(x => x.NodeName == nodeName && x.NodeType == "worker")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.DesiredState, desired));
            var node = updated > 0 ? ReadNode(nodeName) : null;
            if (node == null) return null;
            if (_monitor.IsOnline(node))
            {
                //Only makes it faster: the worker reads its row every few seconds anyway
                _serverClient.Server = node;
                if (await _serverClient.Sync()) node = ReadNode(nodeName);
            }
            return node == null ? null : _monitor.GetState(node);
        }

        /// <summary>
        /// Get the workers running the given task
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public List<ServerNodeEntity> GetAvaliableWorkerForSchedule(Guid sid)
        {
            var workers = _repositoryFactory.ScheduleExecutors.TableNoTracking.Where(x => x.ScheduleId == sid).Select(x => x.WorkerName).ToHashSet();
            return GetAllAvaliableWorker().Where(x => workers.Contains(x.NodeName)).ToList();
        }

        /// <summary>
        /// Get all available workers
        /// </summary>
        /// <returns></returns>
        public List<ServerNodeEntity> GetAllAvaliableWorker()
        {
            return _repositoryFactory.ServerNodes.TableNoTracking.Where(x => x.NodeType == "worker").ToList()
                .Where(x => _monitor.GetState(x) == NodeState.Running).ToList();
        }

        /// <summary>
        /// Get the given number of available workers (chosen by weight)
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="size"></param>
        /// <returns></returns>
        public List<ServerNodeEntity> GetAvaliableWorkerByPriority(Guid? sid, int size = 1)
        {
            List<ServerNodeEntity> result = new List<ServerNodeEntity>();
            List<ServerNodeEntity> candidates = new List<ServerNodeEntity>(sid.HasValue ? GetAvaliableWorkerForSchedule(sid.Value) : GetAllAvaliableWorker());
            //Pick without replacement so that every round picks a new worker and the loop always ends
            while (result.Count < size && candidates.Count > 0)
            {
                var worker = WorkerSelect(candidates);
                result.Add(worker);
                candidates.Remove(worker);
            }
            return result;
        }

        /// <summary>
        /// Pick a worker in proportion to weight
        /// </summary>
        /// <param name="list"></param>
        /// <returns></returns>
        public ServerNodeEntity WorkerSelect(List<ServerNodeEntity> list)
        {
            if (list == null || list.Count == 0) return null;
            //A priority below 0 counts as 0
            int sum = list.Sum(x => Math.Max(x.Priority, 0));
            if (sum == 0)
            {
                //No worker has a weight, so pick one at random
                return list[Random.Shared.Next(list.Count)];
            }
            int rnd = Random.Shared.Next(sum);
            foreach (var node in list)
            {
                rnd -= Math.Max(node.Priority, 0);
                if (rnd < 0) return node;
            }
            return list[list.Count - 1];
        }

    }
}
