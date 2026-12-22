using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Models;
using Newtonsoft.Json;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    public class ParamForm
    {
        public string Key { get; set; }

        public string Value { get; set; }

        public string Remark { get; set; }

        public static List<ParamForm> Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<ParamForm>();
            try
            {
                return (JsonConvert.DeserializeObject<List<ScheduleParam>>(json) ?? new List<ScheduleParam>())
                    .Select(x => new ParamForm { Key = x.ParamKey, Value = x.ParamValue, Remark = x.ParamRemark }).ToList();
            }
            catch (JsonException)
            {
                //Tasks created through the open API can hold any text
                return new List<ParamForm>();
            }
        }

        public static string Format(IEnumerable<ParamForm> items)
        {
            return JsonConvert.SerializeObject((items ?? Array.Empty<ParamForm>())
                .Where(x => !string.IsNullOrWhiteSpace(x.Key))
                .Select(x => new ScheduleParam { ParamKey = x.Key.Trim(), ParamValue = x.Value ?? "", ParamRemark = x.Remark ?? "" }));
        }
    }

    /// <summary>
    /// The form for creating and editing a task
    /// </summary>
    public class TaskForm
    {
        public const string FormType = "application/x-www-form-urlencoded";

        public const string JsonType = "application/json";

        public static readonly string[] Methods = { "POST", "GET", "PUT", "DELETE" };

        public string Title { get; set; }

        public string Remark { get; set; }

        public int MetaType { get; set; }

        public bool RunLoop { get; set; }

        public string Cron { get; set; }

        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        public string AssemblyName { get; set; }

        public string ClassName { get; set; }

        public string Method { get; set; }

        public string Url { get; set; }

        public string ContentType { get; set; }

        public List<ParamForm> Headers { get; set; }

        /// <summary>
        /// Request body when the content type is JSON
        /// </summary>
        public string Body { get; set; }

        /// <summary>
        /// Request body when the content type is a form
        /// </summary>
        public List<ParamForm> BodyParams { get; set; }

        public List<string> Workers { get; set; }

        public List<ParamForm> Params { get; set; }

        public List<int> Keepers { get; set; }

        public List<Guid> Nexts { get; set; }

        public bool RunNow { get; set; }

        /// <summary>
        /// Trim the texts and return the problems by field name
        /// </summary>
        public Dictionary<string, string> Validate()
        {
            var errors = new Dictionary<string, string>();
            string Text(string field, string value, int max, string required = null)
            {
                value = value?.Trim();
                if (string.IsNullOrEmpty(value))
                {
                    if (required != null) errors[field] = required;
                    return null;
                }
                if (value.Length > max) errors[field] = $"最多 {max} 个字符";
                return value;
            }

            Title = Text("title", Title, 100, "请填写任务名称");
            Remark = Text("remark", Remark, 500);
            if (RunLoop)
            {
                Cron = Text("cron", Cron, 50, "请填写 Cron 表达式");
                if (Cron != null && !errors.ContainsKey("cron") && !CronPlan.IsValid(Cron)) errors["cron"] = "Cron 表达式格式不正确";
            }
            else
            {
                Cron = null;
            }
            if (EndDate.HasValue && StartDate.HasValue && EndDate <= StartDate) errors["endDate"] = "停止时间要晚于开始时间";

            if (MetaType == (int)ScheduleMetaType.Assembly)
            {
                AssemblyName = Text("assemblyName", AssemblyName, 200, "请填写程序集名称");
                if (AssemblyName != null && !PluginPackage.IsValidName(AssemblyName)) errors["assemblyName"] = "不能包含文件名里不允许的字符";
                ClassName = Text("className", ClassName, 200, "请填写执行类名称");
            }
            else if (MetaType == (int)ScheduleMetaType.Http)
            {
                Url = Text("url", Url, 500, "请填写请求地址");
                if (Url != null && !IsHttpUrl(Url)) errors["url"] = "请填写以 http:// 或 https:// 开头的完整地址";
                if (!Methods.Contains(Method)) errors["method"] = "请选择请求方式";
                if (ContentType != FormType && ContentType != JsonType) errors["contentType"] = "请选择数据格式";
            }
            else
            {
                errors["metaType"] = "请选择任务类型";
            }
            if (Workers == null || Workers.Count == 0) errors["workers"] = "请至少选择一个执行节点";
            return errors;
        }

        public static bool IsHttpUrl(string value)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        public ScheduleInfo ToInfo(Guid id)
        {
            var info = new ScheduleInfo
            {
                Id = id,
                Title = Title,
                Remark = Remark,
                MetaType = MetaType,
                RunLoop = RunLoop,
                CronExpression = Cron,
                StartDate = StartDate,
                EndDate = EndDate,
                CustomParamsJson = ParamForm.Format(Params),
                Keepers = (Keepers ?? new List<int>()).Distinct().ToList(),
                Nexts = (Nexts ?? new List<Guid>()).Where(x => x != id).Distinct().ToList(),
                Executors = Workers.Distinct().ToList()
            };
            if (MetaType == (int)ScheduleMetaType.Assembly)
            {
                info.AssemblyName = AssemblyName;
                info.ClassName = ClassName;
            }
            else
            {
                info.HttpMethod = Method;
                info.HttpRequestUrl = Url;
                info.HttpContentType = ContentType;
                info.HttpHeaders = ParamForm.Format(Headers);
                info.HttpBody = ContentType == FormType ? ParamForm.Format(BodyParams) : Body ?? "";
            }
            return info;
        }
    }
}
