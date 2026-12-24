using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    [Route(Prefix + "/tasks")]
    public class TasksController : ConsoleApiController
    {
        [Autowired]
        public IScheduleService _scheduleService { get; set; }

        [Autowired]
        public IConsoleQueryService _queryService { get; set; }

        [Autowired]
        public INodeService _nodeService { get; set; }

        [HttpGet]
        public ActionResult List(string tab, string title, string worker, bool mine = false, int page = 1, int size = 10)
        {
            var result = _queryService.QueryTasks(new TaskListQuery
            {
                Tab = tab,
                Title = title,
                Worker = worker,
                KeeperId = mine ? CurrentUser.Id : null,
                Page = PageOf(page),
                Size = SizeOf(size)
            });
            var runs = _queryService.QueryRunsToday(result.Rows.Select(x => x.Id).ToList()).ToLookup(x => x.ScheduleId);
            var now = DateTime.Now;
            return Done(new
            {
                result.Total,
                result.Counts,
                Rows = result.Rows.Select(x => TaskViews.Create(x, result.Failures.GetValueOrDefault(x.Id), runs[x.Id], now)).ToList()
            });
        }

        /// <summary>
        /// The choices in the task form and the list filters
        /// </summary>
        [HttpGet("options")]
        public ActionResult Options()
        {
            return Done(new
            {
                Workers = _nodeService.QueryWorkerList().OrderBy(x => x.NodeName).Select(x => new { Name = x.NodeName, Status = (int)_nodeService.GetState(x) }),
                Users = _accountService.GetUserAll().Where(x => x.Status == (int)SystemUserStatus.Available).OrderBy(x => x.Id)
                    .Select(x => new { x.Id, x.UserName, x.RealName, HasEmail = !string.IsNullOrEmpty(x.Email) }),
                Tasks = _scheduleService.QueryAll().OrderBy(x => x.Title).Select(x => new { x.Id, x.Title })
            });
        }

        [HttpGet("{id:guid}")]
        public ActionResult Get(Guid id)
        {
            var context = _scheduleService.QueryScheduleContext(id);
            var task = context.Schedule;
            if (task == null || task.Status == (int)ScheduleStatus.Deleted)
            {
                return Missing("任务不存在或已删除");
            }
            var item = new TaskListItem
            {
                Id = task.Id,
                Title = task.Title,
                MetaType = task.MetaType,
                RunLoop = task.RunLoop,
                CronExpression = task.CronExpression,
                StartDate = task.StartDate,
                EndDate = task.EndDate,
                LastRunTime = task.LastRunTime,
                NextRunTime = task.NextRunTime,
                TotalRunCount = task.TotalRunCount,
                Status = task.Status,
                Executors = context.Executors.OrderBy(x => x).ToList()
            };
            var view = TaskViews.Create(item, _queryService.QueryFailures(id).GetValueOrDefault(id), _queryService.QueryRunsToday(new[] { id }), DateTime.Now);
            var http = task.MetaType == (int)ScheduleMetaType.Http ? context.HttpOption : null;
            bool isForm = http?.ContentType == TaskForm.FormType;
            var keepers = _scheduleService.QueryScheduleKeepers(id).Select(x => x.UserId).ToHashSet();
            return Done(new
            {
                View = view,
                task.Remark,
                task.CreateTime,
                task.CreateUserName,
                task.AssemblyName,
                task.ClassName,
                http?.Method,
                Url = http?.RequestUrl,
                http?.ContentType,
                Headers = ParamForm.Parse(http?.Headers),
                Body = isForm ? null : http?.Body,
                BodyParams = isForm ? ParamForm.Parse(http.Body) : new List<ParamForm>(),
                Params = ParamForm.Parse(task.CustomParamsJson),
                Keepers = _accountService.GetUserAll().Where(x => keepers.Contains(x.Id)).Select(x => new { x.Id, x.RealName, HasEmail = !string.IsNullOrEmpty(x.Email) }),
                Nexts = context.Children.Select(x => new { Id = x.Key, Title = x.Value }),
                Previous = context.Parents.OrderBy(x => x.Value).Select(x => new { Id = x.Key, Title = x.Value })
            });
        }

        [HttpPost]
        public async Task<ActionResult> Create([FromBody] TaskForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            var errors = Check(form, runNow: form.RunNow);
            if (errors.Count > 0) return Invalid(errors);

            var info = form.ToInfo(Guid.NewGuid());
            var main = new ScheduleEntity
            {
                Id = info.Id,
                Title = info.Title,
                Remark = info.Remark,
                MetaType = info.MetaType,
                RunLoop = info.RunLoop,
                CronExpression = info.CronExpression,
                StartDate = info.StartDate,
                EndDate = info.EndDate,
                AssemblyName = info.AssemblyName,
                ClassName = info.ClassName,
                CustomParamsJson = info.CustomParamsJson,
                Status = (int)ScheduleStatus.Stop,
                CreateUserName = CurrentUser.UserName
            };
            var http = info.MetaType != (int)ScheduleMetaType.Http ? null : new ScheduleHttpOptionEntity
            {
                RequestUrl = info.HttpRequestUrl,
                Method = info.HttpMethod,
                ContentType = info.HttpContentType,
                Headers = info.HttpHeaders,
                Body = info.HttpBody
            };
            var result = _scheduleService.Add(main, http, info.Keepers, info.Nexts, info.Executors);
            if (!result.Success) return From(result);
            if (!form.RunNow)
            {
                return Done(new { main.Id, Started = (bool?)null });
            }
            var (reason, waiting) = await StartTask(main);
            return Done(new { main.Id, Started = (bool?)(reason == null), Reason = reason, Waiting = waiting });
        }

        [HttpPut("{id:guid}")]
        public ActionResult Edit(Guid id, [FromBody] TaskForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            var errors = Check(form);
            return errors.Count > 0 ? Invalid(errors) : From(_scheduleService.Edit(form.ToInfo(id)));
        }

        private Dictionary<string, string> Check(TaskForm form, bool runNow = false)
        {
            var errors = form.Validate();
            if (!errors.ContainsKey("workers"))
            {
                var workers = _nodeService.QueryWorkerList().Select(x => x.NodeName).ToHashSet();
                var unknown = form.Workers.FirstOrDefault(x => !workers.Contains(x));
                if (unknown != null) errors["workers"] = $"节点 {unknown} 已经不存在，请重新选择";
            }
            if (runNow && form.EndDate < DateTime.Now) errors.TryAdd("endDate", "停止时间已经过去，任务不能启动");
            return errors;
        }

        [HttpPost("{id:guid}/start")]
        public async Task<ActionResult> Start(Guid id)
        {
            var task = _scheduleService.QueryById(id);
            if (task == null) return Missing("任务不存在或已删除");
            var (reason, waiting) = await StartTask(task);
            return reason == null ? Done(new { Waiting = waiting }) : Fail(reason);
        }

        /// <summary>
        /// Start a task and return the reason if it did not start, and the nodes that will load it later
        /// </summary>
        private async Task<(string Reason, List<string> Waiting)> StartTask(ScheduleEntity task)
        {
            if (!HasWorker(task.Id)) return (NodesController.NoWorker, null);
            var result = await _scheduleService.Start(task);
            if (result.Success) return (null, result.Data as List<string>);
            return (task.MetaType == (int)ScheduleMetaType.Assembly && !PackagesController.Find(task.AssemblyName).Exists
                ? $"任务启动失败：没有找到程序包 {task.AssemblyName}.zip，请先上传"
                : result.Message?.TrimEnd('!', '！'), null);
        }

        /// <summary>
        /// Starting a task and running it once need a worker now; the other operations also work without one
        /// </summary>
        private bool HasWorker(Guid id) => _nodeService.GetAvaliableWorkerForSchedule(id).Any();

        [HttpPost("{id:guid}/pause")]
        public async Task<ActionResult> Pause(Guid id) => From(await _scheduleService.Pause(id));

        [HttpPost("{id:guid}/resume")]
        public async Task<ActionResult> Resume(Guid id) => From(await _scheduleService.Resume(id));

        [HttpPost("{id:guid}/run")]
        public async Task<ActionResult> Run(Guid id) => !HasWorker(id) ? Fail(NodesController.NoWorker) : From(await _scheduleService.RunOnce(id, CurrentUser.UserName));

        [HttpPost("{id:guid}/stop")]
        public async Task<ActionResult> Stop(Guid id) => From(await _scheduleService.Stop(id));

        [HttpDelete("{id:guid}")]
        public ActionResult Delete(Guid id) => From(_scheduleService.Delete(id));

        /// <summary>
        /// Preview the runs of a cron expression (#76): the next ones, and all of the day of the first one
        /// </summary>
        [HttpGet("cron-preview")]
        public ActionResult CronPreview(string cron, DateTime? startDate, DateTime? endDate, int count = 5)
        {
            var plan = CronPlan.Parse(cron);
            if (plan == null) return Fail("Cron 表达式格式不正确");
            var now = DateTime.Now;
            var from = startDate > now ? startDate.Value.AddSeconds(-1) : now;
            var times = plan.Take(Math.Clamp(count, 1, 20), from, endDate?.AddSeconds(1));
            if (times.Count == 0) return Fail(endDate.HasValue ? "在停止时间之前不会运行" : "这个表达式不会再触发");
            var day = times[0].Date;
            //On the first day show the whole day, whatever the time is now, so that the strip shows the pattern
            var dayEnd = endDate.HasValue && endDate < day.AddDays(1) ? endDate.Value : day.AddDays(1);
            return Done(new
            {
                Times = times,
                Day = day,
                Slots = plan.Slots(day.AddSeconds(-1), dayEnd, TaskViews.SlotMinutes),
                DayCount = plan.CountInDay(day.AddSeconds(-1), dayEnd)
            });
        }

        [HttpGet("{id:guid}/traces")]
        public ActionResult Traces(Guid id, int? result, DateTime? from, DateTime? to, int page = 1, int size = 10)
        {
            var data = _queryService.QueryTraces(id, result, from, to, PageOf(page), SizeOf(size));
            var tasks = _queryService.QueryExistingTasks(data.Rows.Where(x => x.TriggerId.HasValue).Select(x => x.TriggerId.Value).Distinct().ToList());
            return Done(new
            {
                data.Total,
                data.More,
                Rows = data.Rows.Select(x => new
                {
                    Id = x.TraceId,
                    x.Node,
                    Start = x.StartTime,
                    //The worker writes the year 1 until the run has ended
                    End = x.EndTime.Year > 1 ? x.EndTime : (DateTime?)null,
                    Seconds = x.ElapsedTime,
                    x.Result,
                    x.TriggerType,
                    x.TriggerName,
                    //Only a task that still exists can be opened
                    TriggerId = x.TriggerId.HasValue && tasks.Contains(x.TriggerId.Value) ? x.TriggerId : null
                })
            });
        }

        [HttpGet("{id:guid}/traces/{traceId:guid}/logs")]
        public ActionResult TraceLogs(Guid id, Guid traceId)
        {
            return Done(_queryService.QueryTraceLogs(id, traceId, LogsController.DetailLimit).Select(LogsController.View));
        }
    }

    /// <summary>
    /// Packages of assembly tasks
    /// </summary>
    [Route(Prefix + "/packages")]
    public class PackagesController : ConsoleApiController
    {
        public static FileInfo Find(string assemblyName)
        {
            return new FileInfo($"{ConfigurationCache.PluginPathPrefix}\\{assemblyName}.zip".ToPhysicalPath());
        }

        [HttpGet]
        public ActionResult Get(string name)
        {
            var file = PluginPackage.IsValidName(name) ? Find(name) : null;
            return Done(file?.Exists == true ? new { Name = file.Name, Size = file.Length, Time = file.LastWriteTime } : null);
        }

        [HttpPost]
        public async Task<ActionResult> Upload(IFormFile file)
        {
            if (file == null || file.Length == 0) return Fail("请选择程序包文件");
            //Take only the file name to prevent path traversal
            var fileName = file.FileName?.Split('/', '\\').Last();
            var name = Path.GetFileNameWithoutExtension(fileName);
            if (!string.Equals(Path.GetExtension(fileName), ".zip", StringComparison.OrdinalIgnoreCase) || !PluginPackage.IsValidName(name))
            {
                return Fail("程序包要用 .zip 文件，文件名和程序集名称一致");
            }
            var target = Find(name);
            Directory.CreateDirectory(target.DirectoryName);
            //A worker may download the package at any moment, so replace it only when the upload is complete
            var part = $"{target.FullName}.{Guid.NewGuid():n}.part";
            try
            {
                using (var stream = new FileStream(part, FileMode.CreateNew))
                {
                    await file.CopyToAsync(stream);
                }
                System.IO.File.Move(part, target.FullName, overwrite: true);
            }
            finally
            {
                System.IO.File.Delete(part);
            }
            return Done(new { Name = target.Name, Assembly = name });
        }
    }
}
