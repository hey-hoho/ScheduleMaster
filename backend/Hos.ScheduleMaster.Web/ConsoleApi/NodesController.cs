using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    public class NodeForm
    {
        public int? Priority { get; set; }

        public Dictionary<string, string> Validate()
        {
            var errors = new Dictionary<string, string>();
            if (Priority == null || Priority < 0 || Priority > 1000) errors["priority"] = "请填写 0 到 1000 之间的整数";
            return errors;
        }
    }

    /// <summary>
    /// The node name can contain any character, so it goes in the query string instead of the path
    /// </summary>
    [Route(Prefix + "/nodes")]
    public class NodesController : ConsoleApiController
    {
        /// <summary>
        /// Shown when an operation needs a worker and none of the task's nodes works
        /// </summary>
        public const string NoWorker = "执行节点都不在运行中，请先在节点管理里启用";

        [Autowired]
        public INodeService _nodeService { get; set; }

        [Autowired]
        public IConsoleQueryService _queryService { get; set; }

        [HttpGet]
        public ActionResult List()
        {
            var pager = _nodeService.QueryNodePager(new ListPager<ServerNodeEntity>(1, 1000));
            var busy = _queryService.QueryBusyCounts();
            var tasks = _queryService.QueryTaskCounts();
            return Done(pager.Rows.OrderBy(x => x.NodeType == "worker").ThenBy(x => x.NodeName).Select(x => View(x, _nodeService.GetState(x), busy, tasks)));
        }

        public static object View(ServerNodeEntity node, NodeState state, Dictionary<string, int> busy, Dictionary<string, int> tasks = null) => new
        {
            Name = node.NodeName,
            Type = node.NodeType,
            Machine = node.MachineName,
            node.MachineId,
            Protocol = node.AccessProtocol,
            node.Host,
            Status = (int)state,
            //What the administrator wants, which also counts for a node that is offline
            Enabled = node.DesiredState == (int)NodeState.Running,
            LastUpdate = node.LastUpdateTime,
            StartTime = state == NodeState.Offline ? null : node.StartTime,
            node.Priority,
            node.MaxConcurrency,
            //Only the list of nodes shows it
            Tasks = tasks?.GetValueOrDefault(node.NodeName),
            Busy = state != NodeState.Offline && state != NodeState.Idle ? busy.GetValueOrDefault(node.NodeName) : 0
        };

        [HttpGet("item")]
        public ActionResult Get(string name)
        {
            var node = _nodeService.GetNodeByName(name);
            return node == null ? Missing("节点不存在或已删除") : Done(View(node, _nodeService.GetState(node), new Dictionary<string, int>()));
        }

        /// <summary>
        /// The weight is all that the console decides; the rest comes from the configuration of the worker
        /// </summary>
        [HttpPut("item")]
        public ActionResult Edit(string name, [FromBody] NodeForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            var errors = form.Validate();
            if (errors.Count > 0) return Invalid(errors);
            return _nodeService.SetPriority(name, form.Priority.Value) ? Done() : Missing("节点不存在或已删除");
        }

        [HttpPost("enable")]
        public Task<ActionResult> Enable(string name) => Switch(name, true);

        [HttpPost("disable")]
        public Task<ActionResult> Disable(string name) => Switch(name, false);

        private async Task<ActionResult> Switch(string name, bool run)
        {
            var state = await _nodeService.SetDesiredState(name, run);
            return state == null ? Missing("节点不存在或已删除") : Done(new { Status = (int)state });
        }

        [HttpDelete("item")]
        public ActionResult Delete(string name)
        {
            return _nodeService.DeleteNode(name) ? Done() : Fail("只能删除已下线的节点，请先停止它的 worker 程序");
        }
    }
}
