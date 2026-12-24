using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Services.RemoteCaller
{
    [ServiceMapTo(typeof(WorkerDispatcher))]
    public class WorkerDispatcher
    {
        [Autowired]
        public INodeService _nodeService { get; set; }

        private ScheduleServiceClient _scheduleClient;

        private DelayedTaskServiceClient _delayedTaskServiceClient;

        public WorkerDispatcher(ScheduleServiceClient scheduleClient, DelayedTaskServiceClient delayedTaskServiceClient)
        {
            _scheduleClient = scheduleClient;
            _delayedTaskServiceClient = delayedTaskServiceClient;
        }

        /// <summary>
        /// Ask all available workers of a task to bring it to what the database says
        /// </summary>
        public async Task<List<WorkerAnswer>> ScheduleSync(Guid sid)
        {
            var nodes = _nodeService.GetAvaliableWorkerForSchedule(sid);
            var answers = await Task.WhenAll(nodes.Select(x => _scheduleClient.Sync(x, sid)));
            var result = new List<WorkerAnswer>();
            foreach (var answer in answers)
            {
                result.Add(await RetryWithNewSecret(answer, node => _scheduleClient.Sync(node, sid)));
            }
            return result;
        }

        /// <summary>
        /// Run a task once on one of its workers. Goes on to the next one only if the task has certainly not run.
        /// </summary>
        /// <returns>The last answer, null without a worker</returns>
        public async Task<WorkerAnswer> ScheduleRunOnce(Guid sid, RunTrigger trigger)
        {
            WorkerAnswer answer = null;
            foreach (var node in _nodeService.GetAvaliableWorkerByPriority(sid, int.MaxValue))
            {
                answer = await RetryWithNewSecret(await _scheduleClient.RunOnce(node, sid, trigger), x => _scheduleClient.RunOnce(x, sid, trigger));
                if (answer.Reply is WorkerReply.Done or WorkerReply.Unknown) break;
            }
            return answer;
        }

        /// <summary>
        /// A worker that has just restarted has a new secret
        /// </summary>
        private async Task<WorkerAnswer> RetryWithNewSecret(WorkerAnswer answer, Func<ServerNodeEntity, Task<WorkerAnswer>> ask)
        {
            if (answer.Reply != WorkerReply.Unauthorized) return answer;
            var node = _nodeService.ReadNode(answer.Node.NodeName);
            return node?.AccessSecret == null || node.AccessSecret == answer.Node.AccessSecret ? answer : await ask(node);
        }

        public async Task<bool> DelayedTaskExecute(Guid sid)
        {
            ServerNodeEntity node = _nodeService.GetAvaliableWorkerByPriority(sid).FirstOrDefault();

            _delayedTaskServiceClient.Server = node;
            return await _delayedTaskServiceClient.Execute(sid);
        }
    }
}
