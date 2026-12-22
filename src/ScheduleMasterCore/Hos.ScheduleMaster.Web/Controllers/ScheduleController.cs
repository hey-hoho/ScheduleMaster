using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Web.Filters;
using Microsoft.AspNetCore.Mvc.Rendering;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Common;
using Microsoft.AspNetCore.Http;
using System.IO;
using Hos.ScheduleMaster.Web.Extension;

namespace Hos.ScheduleMaster.Web.Controllers
{
    [Route("/[controller]/[action]")]
    public class ScheduleController : AdminController
    {
        [Autowired]
        public IScheduleService _scheduleService { get; set; }

        [Autowired]
        public INodeService _nodeService { get; set; }

        /// <summary>
        /// Task list page
        /// </summary>
        /// <returns></returns>
        public ActionResult Index()
        {
            ViewBag.PagerQueryUrl = Url.Action("QueryPager", "Schedule");
            return View();
        }

        /// <summary>
        /// Query paged data
        /// </summary>
        /// <param name="status"></param>
        /// <param name="title"></param>
        /// <param name="workerName"></param>
        /// <returns></returns>
        [HttpGet]
        public ActionResult QueryPager(int? status, string title = "", string workerName = "")
        {
            return QueryList(null, status, title, workerName);
        }

        /// <summary>
        /// List of tasks I am the guardian of
        /// </summary>
        /// <param name="status"></param>
        /// <param name="title"></param>
        /// <param name="workerName"></param>
        /// <returns></returns>
        [HttpGet]
        public ActionResult QueryCurrentUserPager(int? status, string title, string workerName)
        {
            return QueryList(CurrentAdmin.Id, status, title, workerName);
        }

        /// <summary>
        /// Common list query
        /// </summary>
        /// <param name="userId"></param>
        /// <param name="status"></param>
        /// <param name="title"></param>
        /// <param name="workerName"></param>
        /// <returns></returns>
        private ActionResult QueryList(int? userId, int? status, string title, string workerName)
        {
            var pager = new ListPager<ScheduleInfo>(PageIndex, PageSize);
            if (status.HasValue && status.Value >= 0)
            {
                pager.AddFilter(m => m.Status == status.Value);
            }
            if (!string.IsNullOrEmpty(title))
            {
                pager.AddFilter(m => m.Title.Contains(title));
            }
            pager = _scheduleService.QueryPager(pager, userId, workerName);
            return GridData(pager.Total, pager.Rows);
        }

        /// <summary>
        /// Detail page
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public ActionResult Detail(Guid sid)
        {
            var model = _scheduleService.QueryScheduleContext(sid);
            if (model == null || model.Schedule == null)
            {
                return PageNotFound();
            }
            return View(model);
        }

        /// <summary>
        /// Create task page
        /// </summary>
        /// <returns></returns>
        public ActionResult Create()
        {
            ViewBag.UserList = _accountService.GetUserAll();
            ViewBag.TaskList = _scheduleService.QueryAll().ToDictionary(x => x.Id, x => x.Title);
            ViewBag.WorkerList = _nodeService.QueryWorkerList();
            return View();
        }

        /// <summary>
        /// Upload a file
        /// </summary>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult> Upload()
        {
            IFormFile file = Request.Form.Files["file"];
            if (file != null && file.Length > 0)
            {
                //Take only the file name to prevent path traversal
                var fileName = file.FileName?.Split('/', '\\').Last();
                if (!string.Equals(Path.GetExtension(fileName), ".zip", StringComparison.OrdinalIgnoreCase)
                    || !PluginPackage.IsValidName(Path.GetFileNameWithoutExtension(fileName)))
                {
                    return BadRequest("invalid package file name.");
                }
                var filePath = $"{ConfigurationCache.PluginPathPrefix}\\{fileName}".ToPhysicalPath();
                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await file.CopyToAsync(stream);
                }
            }
            return Content("ok");
        }

        /// <summary>
        /// Create a task
        /// </summary>
        /// <param name="task"></param>
        /// <returns></returns>
        private static bool IsValidCron(string expression)
        {
            return !string.IsNullOrWhiteSpace(expression) && Quartz.CronExpression.IsValidExpression(expression.Trim());
        }

        /// <summary>
        /// Preview the next run times of a cron expression (#76)
        /// </summary>
        /// <param name="expression">Cron expression</param>
        /// <param name="startDate">Task start time; when later than now, count from the start time</param>
        /// <param name="count">Number of run times to return, 1-20</param>
        /// <returns></returns>
        [HttpGet]
        public ActionResult CronPreview(string expression, DateTime? startDate, int count = 5)
        {
            if (!IsValidCron(expression))
            {
                return this.JsonNet(false, "Cron表达式格式不正确");
            }
            var cron = new Quartz.CronExpression(expression.Trim()) { TimeZone = TimeZoneInfo.Local };
            var from = DateTimeOffset.Now;
            if (startDate.HasValue && startDate.Value > DateTime.Now)
            {
                from = new DateTimeOffset(startDate.Value).AddSeconds(-1);
            }
            count = Math.Clamp(count, 1, 20);
            var times = new List<string>();
            var next = cron.GetTimeAfter(from);
            while (next.HasValue && times.Count < count)
            {
                times.Add(next.Value.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"));
                next = cron.GetTimeAfter(next.Value);
            }
            if (!times.Any())
            {
                return this.JsonNet(false, "该表达式不会再触发");
            }
            return this.JsonNet(true, data: times);
        }

        [HttpPost]
        public async Task<ActionResult> Create(ScheduleInfo task)
        {
            if (!ModelState.IsValid)
            {
                return this.JsonNet(false, "数据验证失败！");
            }
            if (task.RunLoop && !IsValidCron(task.CronExpression))
            {
                return this.JsonNet(false, "Cron表达式格式不正确！");
            }
            var admin = CurrentAdmin;
            ScheduleEntity main = new ScheduleEntity
            {
                MetaType = task.MetaType,
                CronExpression = task.CronExpression,
                EndDate = task.EndDate,
                Remark = task.Remark,
                StartDate = task.StartDate,
                Title = task.Title,
                Status = (int)ScheduleStatus.Stop,
                CustomParamsJson = task.CustomParamsJson,
                RunLoop = task.RunLoop,
                TotalRunCount = 0,
                CreateUserName = admin.UserName
            };
            if (task.MetaType == (int)ScheduleMetaType.Assembly)
            {
                main.AssemblyName = task.AssemblyName;
                main.ClassName = task.ClassName;
            }
            ScheduleHttpOptionEntity httpOption = null;
            if (task.MetaType == (int)ScheduleMetaType.Http)
            {
                httpOption = new ScheduleHttpOptionEntity
                {
                    RequestUrl = task.HttpRequestUrl,
                    Method = task.HttpMethod,
                    ContentType = task.HttpContentType,
                    Headers = task.HttpHeaders,
                    Body = task.HttpBody
                };
            }
            var result = _scheduleService.Add(main, httpOption, task.Keepers, task.Nexts, task.Executors);
            if (result.Status == ResultStatus.Success)
            {
                if (task.RunNow)
                {
                    var start = await _scheduleService.Start(main);
                    return this.JsonNet(true, "任务创建成功！启动状态为：" + (start.Status == ResultStatus.Success ? "成功" : "失败"), Url.Action("Index"));
                }
                return this.JsonNet(true, "任务创建成功！", Url.Action("Index"));
            }
            return this.JsonNet(false, "任务创建失败！");
        }

        /// <summary>
        /// Edit task page
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        public ActionResult Edit(Guid id)
        {
            var model = _scheduleService.QueryById(id);
            if (model == null)
            {
                return PageNotFound();
            }
            ViewBag.UserList = _accountService.GetUserAll();
            ViewBag.TaskList = _scheduleService.QueryAll().ToDictionary(x => x.Id, x => x.Title);
            ViewBag.WorkerList = _nodeService.QueryWorkerList();
            ScheduleInfo viewer = ObjectMapper<ScheduleEntity, ScheduleInfo>.Convert(model);
            if (model.MetaType == (int)ScheduleMetaType.Http)
            {
                ObjectMapper<ScheduleHttpOptionEntity, ScheduleInfo>.Convert(_scheduleService.QueryScheduleHttpOptions(id), viewer);
            }
            viewer.Keepers = _scheduleService.QueryScheduleKeepers(id).Select(x => x.UserId).ToList();
            viewer.Nexts = _scheduleService.QueryScheduleReferences(id).Select(x => x.ChildId).ToList();
            viewer.Executors = _scheduleService.QueryScheduleExecutors(id).Select(x => x.WorkerName).ToList();
            return View("Create", viewer);
        }

        /// <summary>
        /// Edit task information
        /// </summary>
        /// <param name="task"></param>
        /// <returns></returns>
        [HttpPost]
        //[ApiParamValidation]
        public ActionResult Edit(ScheduleInfo task)
        {
            if (!ModelState.IsValid)
            {
                return this.JsonNet(false, "数据验证失败！");
            }
            if (task.RunLoop && !IsValidCron(task.CronExpression))
            {
                return this.JsonNet(false, "Cron表达式格式不正确！");
            }
            var result = _scheduleService.Edit(task);
            if (result.Status == ResultStatus.Success)
            {
                return this.JsonNet(true, "任务编辑成功！", Url.Action("Index"));
            }
            return this.JsonNet(false, "任务编辑失败！");
        }

        /// <summary>
        /// Start a task
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult> Start([FromQuery]Guid id)
        {
            var task = _scheduleService.QueryById(id);
            var result = await _scheduleService.Start(task);
            return this.JsonNet(result.Status == ResultStatus.Success, result.Message);
        }

        /// <summary>
        /// Pause a task
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult> Pause([FromQuery]Guid id)
        {
            var result = await _scheduleService.Pause(id);
            return this.JsonNet(result.Status == ResultStatus.Success, result.Message);
        }

        /// <summary>
        /// Run once now
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult> RunOnce([FromQuery]Guid id)
        {
            var result = await _scheduleService.RunOnce(id);
            return this.JsonNet(result.Status == ResultStatus.Success, result.Message);
        }

        /// <summary>
        /// Resume a task
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult> Resume([FromQuery]Guid id)
        {
            var result = await _scheduleService.Resume(id);
            return this.JsonNet(result.Status == ResultStatus.Success, result.Message);
        }

        /// <summary>
        /// Stop a task
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpPost]
        public async Task<ActionResult> Stop([FromQuery]Guid id)
        {
            var result = await _scheduleService.Stop(id);
            return this.JsonNet(result.Status == ResultStatus.Success, result.Message);
        }

        /// <summary>
        /// Delete a task
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        [HttpPost]
        public ActionResult Delete([FromQuery]Guid id)
        {
            var result = _scheduleService.Delete(id);
            return this.JsonNet(result.Status == ResultStatus.Success, result.Message);
        }

        /// <summary>
        /// Task run record page
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        public ActionResult TraceLog()
        {
            return View();
        }

        /// <summary>
        /// Query paged run records
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="result"></param>
        /// <param name="startDate"></param>
        /// <param name="endDate"></param>
        /// <returns></returns>
        public ActionResult QueryTraceLog(Guid? sid, int? result, DateTime startDate, DateTime endDate)
        {
            if (!sid.HasValue)
            {
                return NotFound();
            }
            var pager = new ListPager<ScheduleTraceEntity>(PageIndex, PageSize);
            pager.AddFilter(m => m.ScheduleId == sid.Value);
            pager.AddFilter(m => m.StartTime >= startDate && m.StartTime <= endDate);
            if (result.HasValue)
            {
                pager.AddFilter(m => m.Result == result.Value);
            }
            pager = _scheduleService.QueryTracePager(pager);
            return GridData(pager.Total, pager.Rows);
        }

        /// <summary>
        /// Query run record logs
        /// </summary>
        /// <param name="sid"></param>
        /// <param name="tid"></param>
        /// <returns></returns>
        public ActionResult QueryTraceDetail(Guid sid, Guid tid)
        {
            var pager = new ListPager<SystemLogEntity>(PageIndex, PageSize);
            pager.AddFilter(m => m.ScheduleId == sid);
            pager.AddFilter(m => m.TraceId == tid);
            pager = _scheduleService.QueryTraceDetail(pager);
            return GridData(pager.Total, pager.Rows);
        }
    }
}
