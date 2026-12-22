using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    public class NodeForm
    {
        public string Name { get; set; }

        public string Machine { get; set; }

        public string Protocol { get; set; }

        public string Host { get; set; }

        public int? Priority { get; set; }

        public int? MaxConcurrency { get; set; }

        public Dictionary<string, string> Validate()
        {
            var errors = new Dictionary<string, string>();
            Name = Name?.Trim();
            Machine = Machine?.Trim();
            Host = Host?.Trim();
            if (string.IsNullOrEmpty(Name)) errors["name"] = "请填写节点名称";
            else if (Name.Length > 100) errors["name"] = "最多 100 个字符";
            if (Machine?.Length > 100) errors["machine"] = "最多 100 个字符";
            if (Protocol != "http" && Protocol != "https") errors["protocol"] = "请选择访问协议";
            if (string.IsNullOrEmpty(Host)) errors["host"] = "请填写主机地址";
            else if (!IsHost(Host)) errors["host"] = "格式为 IP:端口，例如 192.168.1.21:30001";
            if (Priority == null || Priority < 0 || Priority > 1000) errors["priority"] = "请填写 0 到 1000 之间的整数";
            if (MaxConcurrency == null || MaxConcurrency < 0 || MaxConcurrency > 200) errors["maxConcurrency"] = "请填写 0 到 200 之间的整数";
            return errors;
        }

        /// <summary>
        /// The worker splits the address at the colon, so both parts are needed
        /// </summary>
        private static bool IsHost(string host)
        {
            var parts = host.Split(':');
            return host.Length <= 100 && parts.Length == 2 && Uri.CheckHostName(parts[0]) != UriHostNameType.Unknown
                && int.TryParse(parts[1], out int port) && port > 0 && port < 65536;
        }

        public ServerNodeEntity ToEntity(string type) => new ServerNodeEntity
        {
            NodeName = Name,
            NodeType = type,
            MachineName = Machine,
            AccessProtocol = Protocol,
            Host = Host,
            Priority = Priority.Value,
            MaxConcurrency = MaxConcurrency.Value
        };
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
            return Done(pager.Rows.OrderBy(x => x.NodeType == "worker").ThenBy(x => x.NodeName).Select(x => View(x, busy)));
        }

        public static object View(ServerNodeEntity node, Dictionary<string, int> busy) => new
        {
            Name = node.NodeName,
            Type = node.NodeType,
            Machine = node.MachineName,
            Protocol = node.AccessProtocol,
            node.Host,
            node.Status,
            LastUpdate = node.LastUpdateTime,
            node.Priority,
            node.MaxConcurrency,
            Busy = node.Status == 2 ? busy.GetValueOrDefault(node.NodeName) : 0
        };

        [HttpGet("item")]
        public ActionResult Get(string name)
        {
            var node = _nodeService.GetNodeByName(name);
            return node == null ? Missing("节点不存在或已删除") : Done(View(node, new Dictionary<string, int>()));
        }

        [HttpPost]
        public ActionResult Add([FromBody] NodeForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            var errors = form.Validate();
            if (!errors.ContainsKey("name") && _nodeService.GetNodeByName(form.Name) != null) errors["name"] = "节点名称已存在";
            if (errors.Count > 0) return Invalid(errors);
            return _nodeService.AddNode(form.ToEntity("worker")) ? Done() : Fail("节点添加失败");
        }

        [HttpPut("item")]
        public ActionResult Edit(string name, [FromBody] NodeForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            form.Name = name;
            var errors = form.Validate();
            if (errors.Count > 0) return Invalid(errors);
            var node = _nodeService.GetNodeByName(name);
            if (node == null) return Missing("节点不存在或已删除");
            return _nodeService.EditNode(form.ToEntity(node.NodeType)) ? Done() : Fail("节点保存失败");
        }

        [HttpPost("connect")]
        public async Task<ActionResult> Connect(string name)
        {
            return await _nodeService.NodeSwich(name, 1) ? Done() : Fail($"没有连上 {name}");
        }

        [HttpPost("enable")]
        public async Task<ActionResult> Enable(string name)
        {
            return await _nodeService.NodeSwich(name, 3) ? Done() : Fail($"{name} 启用失败");
        }

        [HttpPost("disable")]
        public async Task<ActionResult> Disable(string name)
        {
            return await _nodeService.NodeSwich(name, 2) ? Done() : Fail($"{name} 没有进入空闲");
        }

        [HttpDelete("item")]
        public ActionResult Delete(string name)
        {
            return _nodeService.DeleteNode(name) ? Done() : Fail("运行中的节点不能删除，请先让它休息");
        }
    }
}
