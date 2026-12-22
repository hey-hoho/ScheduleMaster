using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    public class ClearLogForm
    {
        public int? Category { get; set; }

        /// <summary>
        /// Only the logs that belong to no task
        /// </summary>
        public bool SystemOnly { get; set; }

        public Guid? TaskId { get; set; }

        public DateTime? From { get; set; }

        /// <summary>
        /// Logs at or after this time are kept
        /// </summary>
        public DateTime? To { get; set; }
    }

    [Route(Prefix + "/logs")]
    public class LogsController : ConsoleApiController
    {
        /// <summary>
        /// Most logs shown for one run or one delayed task
        /// </summary>
        public const int DetailLimit = 500;

        [Autowired]
        public ISystemService _systemService { get; set; }

        [Autowired]
        public IConsoleQueryService _queryService { get; set; }

        [HttpGet]
        public ActionResult List(Guid? taskId, int? category, DateTime? from, DateTime? to, int page = 1, int size = 10)
        {
            var data = _queryService.QueryLogs(taskId, category, from, to, PageOf(page), SizeOf(size));
            return Done(new { data.Total, data.More, Rows = data.Rows.Select(View) });
        }

        public static object View(SystemLogEntity log) => new
        {
            log.Id,
            log.Category,
            log.Message,
            log.StackTrace,
            log.Node,
            log.ScheduleId,
            Time = log.CreateTime
        };

        [HttpPost("clear")]
        public async Task<ActionResult> Clear([FromBody] ClearLogForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            if (form.To == null) return Fail("请选择清理多久以前的日志");
            if (form.From >= form.To) return Fail("结束日期不能早于开始日期");
            int count = await _systemService.DeleteLog(form.TaskId, form.Category, form.From, form.To, form.SystemOnly);
            return Done(new { Count = count });
        }
    }
}
