using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    /// <summary>
    /// How the workers run delayed tasks
    /// </summary>
    public class DelayedSettings
    {
        /// <summary>
        /// Run at the absolute time instead of a number of seconds after the creation
        /// </summary>
        public bool Absolute { get; set; }

        public int RetryTimes { get; set; }

        public int RetrySeconds { get; set; }

        public static DelayedSettings Load()
        {
            int times = ConfigurationCache.GetField<int>("DelayTask_RetryTimes");
            int seconds = ConfigurationCache.GetField<int>("DelayTask_RetrySpans");
            return new DelayedSettings
            {
                Absolute = string.Equals(ConfigurationCache.GetField<string>("DelayTask_DelayPattern"), "absolute", StringComparison.OrdinalIgnoreCase),
                //The same defaults as the worker
                RetryTimes = times > 0 ? times : 3,
                RetrySeconds = seconds > 0 ? seconds : 10
            };
        }

        /// <summary>
        /// When a ready task will run. Null when that cannot be told: before version 3.0.0 a reset was not recorded on the task
        /// </summary>
        public DateTime? DueTime(ScheduleDelayedEntity task, DateTime now)
        {
            if (task.Status != (int)ScheduleDelayStatus.Ready || task.IsClaimed()) return null;
            var due = task.DueTime.HasValue ? task.DueTime.Value
                : task.FailedRetrys > 0 && task.ExecuteTime.HasValue ? task.ExecuteTime.Value.AddSeconds(RetrySeconds * task.FailedRetrys)
                : Absolute ? task.DelayAbsoluteTime : task.CreateTime.AddSeconds(task.DelayTimeSpan);
            //The worker may be a moment late
            return due >= now.AddSeconds(-5) ? due : null;
        }
    }

    public class DelayedForm
    {
        public string SourceApp { get; set; }

        public string Topic { get; set; }

        public string ContentKey { get; set; }

        public int DelaySeconds { get; set; }

        public DateTime? DelayTime { get; set; }

        public string NotifyUrl { get; set; }

        public string ContentType { get; set; }

        /// <summary>
        /// Callback data when the content type is JSON
        /// </summary>
        public string Body { get; set; }

        /// <summary>
        /// Callback data when the content type is a form
        /// </summary>
        public List<ParamForm> BodyParams { get; set; }

        public List<string> Workers { get; set; }

        public Dictionary<string, string> Validate(bool absolute)
        {
            var errors = new Dictionary<string, string>();
            string Text(string field, string value, int max, string required)
            {
                value = value?.Trim();
                if (string.IsNullOrEmpty(value)) errors[field] = required;
                else if (value.Length > max) errors[field] = $"最多 {max} 个字符";
                return value;
            }

            SourceApp = Text("sourceApp", SourceApp, 50, "请填写来源");
            Topic = Text("topic", Topic, 100, "请填写主题");
            ContentKey = Text("contentKey", ContentKey, 100, "请填写业务关键字");
            NotifyUrl = Text("notifyUrl", NotifyUrl, 255, "请填写回调地址");
            if (!errors.ContainsKey("notifyUrl") && !TaskForm.IsHttpUrl(NotifyUrl)) errors["notifyUrl"] = "请填写以 http:// 或 https:// 开头的完整地址";
            if (DelaySeconds < 1 || DelaySeconds > 99999999) errors["delaySeconds"] = "请填写 1 到 99999999 之间的秒数";
            if (DelayTime == null) errors["delayTime"] = "请填写延迟绝对时间";
            else if (absolute && DelayTime <= DateTime.Now) errors["delayTime"] = "要晚于现在的时间";
            if (ContentType != TaskForm.FormType && ContentType != TaskForm.JsonType) errors["contentType"] = "请选择数据格式";
            else if (NotifyBody().Length > 1000) errors["body"] = "回调参数最多 1000 个字符";
            else if (ContentType == TaskForm.JsonType && !string.IsNullOrWhiteSpace(Body) && !IsJson(Body)) errors["body"] = "回调参数不是正确的 JSON";
            if (Workers == null || Workers.Count == 0) errors["workers"] = "请至少选择一个执行节点";
            return errors;
        }

        /// <summary>
        /// The worker reads form data as a list of keys and values
        /// </summary>
        public string NotifyBody()
        {
            if (ContentType == TaskForm.FormType)
            {
                return JsonConvert.SerializeObject((BodyParams ?? new List<ParamForm>()).Where(x => !string.IsNullOrWhiteSpace(x.Key))
                    .Select(x => new KeyValuePair<string, string>(x.Key.Trim(), x.Value ?? "")));
            }
            return string.IsNullOrWhiteSpace(Body) ? "{}" : Body.Trim();
        }

        private static bool IsJson(string text)
        {
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(text);
                return true;
            }
            catch (System.Text.Json.JsonException)
            {
                return false;
            }
        }
    }

    [Route(Prefix + "/delayed-tasks")]
    public class DelayedTasksController : ConsoleApiController
    {
        private const int DueLimit = 200;

        [Autowired]
        public IDelayedTaskService _taskService { get; set; }

        [Autowired]
        public IConsoleQueryService _queryService { get; set; }

        [Autowired]
        public INodeService _nodeService { get; set; }

        [HttpGet]
        public ActionResult List(int? status, string topic, string contentKey, string worker, DateTime? from, DateTime? to, int page = 1, int size = 10)
        {
            var result = _queryService.QueryDelayed(new DelayedListQuery
            {
                Status = status,
                Topic = topic,
                ContentKey = contentKey,
                Worker = worker,
                From = from,
                To = to,
                Page = PageOf(page),
                Size = SizeOf(size)
            });
            var settings = DelayedSettings.Load();
            var now = DateTime.Now;
            return Done(new
            {
                result.Total,
                result.Counts,
                Rows = result.Rows.Select(x => new
                {
                    x.Id,
                    x.SourceApp,
                    x.Topic,
                    x.ContentKey,
                    x.Status,
                    x.DelayTimeSpan,
                    x.DelayAbsoluteTime,
                    x.CreateTime,
                    x.ExecuteTime,
                    x.FinishTime,
                    Retries = x.FailedRetrys,
                    Workers = x.Executors,
                    Due = settings.DueTime(x, now)
                })
            });
        }

        /// <summary>
        /// The tasks due within the next hour
        /// </summary>
        [HttpGet("due")]
        public ActionResult Due()
        {
            var now = DateTime.Now;
            var rows = _queryService.QueryDelayedDue(now, now.AddHours(1), DelayedSettings.Load().Absolute, DueLimit + 1);
            var settings = DelayedSettings.Load();
            return Done(new
            {
                From = now,
                More = rows.Count > DueLimit,
                Rows = rows.Take(DueLimit).Where(x => !x.IsClaimed()).Select(x => new { x.Id, x.Topic, x.ContentKey, Time = x.DueTime ?? (settings.Absolute ? x.DelayAbsoluteTime : x.CreateTime.AddSeconds(x.DelayTimeSpan)) })
            });
        }

        [HttpGet("options")]
        public ActionResult Options()
        {
            return Done(new
            {
                Workers = _nodeService.QueryWorkerList().OrderBy(x => x.NodeName).Select(x => new { Name = x.NodeName, Status = (int)_nodeService.GetState(x) }),
                Settings = DelayedSettings.Load()
            });
        }

        [HttpGet("{id:guid}")]
        public ActionResult Get(Guid id)
        {
            var task = _taskService.QueryById(id);
            if (task == null) return Missing("延时任务不存在");
            var settings = DelayedSettings.Load();
            return Done(new
            {
                task.Id,
                task.SourceApp,
                task.Topic,
                task.ContentKey,
                task.Status,
                task.DelayTimeSpan,
                task.DelayAbsoluteTime,
                task.CreateTime,
                task.CreateUserName,
                task.ExecuteTime,
                task.FinishTime,
                Retries = task.FailedRetrys,
                task.Remark,
                task.NotifyUrl,
                task.NotifyDataType,
                task.NotifyBody,
                Workers = task.Executors.OrderBy(x => x),
                Due = settings.DueTime(task, DateTime.Now),
                Settings = settings,
                Logs = _queryService.QueryDelayedLogs(id, LogsController.DetailLimit).Select(LogsController.View)
            });
        }

        [HttpPost]
        public async Task<ActionResult> Create([FromBody] DelayedForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            var errors = form.Validate(DelayedSettings.Load().Absolute);
            if (!errors.ContainsKey("workers"))
            {
                var workers = _nodeService.QueryWorkerList().ToDictionary(x => x.NodeName, x => _nodeService.GetState(x));
                var unknown = form.Workers.FirstOrDefault(x => !workers.ContainsKey(x));
                if (unknown != null) errors["workers"] = $"节点 {unknown} 已经不存在，请重新选择";
                else if (!form.Workers.Any(x => workers[x] == NodeState.Running)) errors["workers"] = NodesController.NoWorker;
            }
            if (errors.Count > 0) return Invalid(errors);

            var entity = new ScheduleDelayedEntity
            {
                SourceApp = form.SourceApp,
                Topic = form.Topic,
                ContentKey = form.ContentKey,
                DelayTimeSpan = form.DelaySeconds,
                DelayAbsoluteTime = form.DelayTime.Value,
                NotifyUrl = form.NotifyUrl,
                NotifyDataType = form.ContentType,
                NotifyBody = form.NotifyBody(),
                Status = (int)ScheduleDelayStatus.Created,
                CreateUserName = CurrentUser.UserName
            };
            var result = await _taskService.Add(entity, form.Workers.Distinct().ToList());
            //The task is saved even when no worker accepts it; the page then offers to reset it
            bool saved = result.Success || result.Data is Guid;
            return saved
                ? Done(new { entity.Id, Started = result.Success, Reason = result.Success ? null : result.Message?.TrimEnd('!', '！') })
                : From(result);
        }

        private bool HasWorker(Guid id) => _nodeService.GetAvaliableWorkerForSchedule(id).Any();

        /// <summary>
        /// Call back now
        /// </summary>
        [HttpPost("{id:guid}/execute")]
        public async Task<ActionResult> Execute(Guid id)
        {
            var task = _taskService.QueryById(id);
            if (task == null) return Missing("延时任务不存在");
            if (!HasWorker(id)) return Fail(NodesController.NoWorker);
            Record(task, "手动执行");
            var result = await _taskService.Execute(id);
            return result.Success ? Done() : Fail("回调没有成功，原因请看这个任务的日志");
        }

        /// <summary>
        /// Wait for the delay again
        /// </summary>
        [HttpPost("{id:guid}/reset")]
        public async Task<ActionResult> Reset(Guid id)
        {
            var task = _taskService.QueryById(id);
            if (task == null) return Missing("延时任务不存在");
            if (task.Status == (int)ScheduleDelayStatus.Ready) return Fail("任务正在等待执行，不需要重置");
            var settings = DelayedSettings.Load();
            if (settings.Absolute && task.DelayAbsoluteTime <= DateTime.Now)
            {
                return Fail("延迟绝对时间已经过去，不能重置。可以改用“立即执行”");
            }
            if (!HasWorker(id)) return Fail(NodesController.NoWorker);
            var result = await _taskService.Start(id);
            if (!result.Success) return From(result);
            Record(task, "重置");
            return Done();
        }

        [HttpPost("{id:guid}/void")]
        public async Task<ActionResult> Void(Guid id)
        {
            var task = _taskService.QueryById(id);
            if (task == null) return Missing("延时任务不存在");
            var result = await _taskService.Stop(id);
            if (result.Success) Record(task, "作废");
            return From(result);
        }

        /// <summary>
        /// The task itself does not record these operations, so its log is the only place to find them
        /// </summary>
        private void Record(ScheduleDelayedEntity task, string action)
        {
            LogHelper.Info($"延时任务[{task.Topic}:{task.ContentKey}]被{CurrentUser.UserName}{action}。", task.Id);
        }
    }
}
