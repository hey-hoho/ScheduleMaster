using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Interface;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.ConsoleApi
{
    public class TestEmailForm
    {
        public string Server { get; set; }

        public string Port { get; set; }

        public string Account { get; set; }

        /// <summary>
        /// Empty to use the saved password
        /// </summary>
        public string Password { get; set; }

        public string To { get; set; }
    }

    [Route(Prefix + "/settings")]
    public class SettingsController : ConsoleApiController
    {
        [Autowired]
        public ISystemService _systemService { get; set; }

        /// <summary>
        /// Settings that hold a whole number, with the smallest and largest value
        /// </summary>
        private static readonly Dictionary<string, (int Min, int Max)> Numbers = new Dictionary<string, (int, int)>
        {
            ["System_WorkerUnHealthTimes"] = (1, 100),
            ["System_LogRetentionDays"] = (0, 36500),
            ["System_TraceRetentionDays"] = (0, 36500),
            ["Http_RequestTimeout"] = (1, 86400),
            ["DelayTask_RetryTimes"] = (1, 100),
            ["DelayTask_RetrySpans"] = (1, 86400),
            [ConfigurationCache.Email_SmtpPort] = (1, 65535)
        };

        private static readonly Dictionary<string, string[]> Choices = new Dictionary<string, string[]>
        {
            ["Assembly_ImagePullPolicy"] = new[] { "Always", "IfNotPresent" },
            ["DelayTask_DelayPattern"] = new[] { "Relative", "Absolute" }
        };

        [HttpGet]
        public ActionResult Get()
        {
            var values = _systemService.GetConfigList().ToDictionary(x => x.Key, x => x.Value ?? "");
            //The password never leaves the server
            bool hasPassword = values.Remove(ConfigurationCache.Email_FromAccountPwd, out var password) && !string.IsNullOrEmpty(password);
            return Done(new { Values = values, HasPassword = hasPassword });
        }

        [HttpPut]
        public ActionResult Save([FromBody] Dictionary<string, string> values)
        {
            if (values == null || values.Count == 0) return Fail("没有要保存的设置");
            var known = _systemService.GetConfigList().Select(x => x.Key).ToHashSet();
            var items = values.Where(x => known.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value?.Trim() ?? "");
            //Empty means that the password was not changed
            if (items.TryGetValue(ConfigurationCache.Email_FromAccountPwd, out var password))
            {
                if (string.IsNullOrEmpty(password)) items.Remove(ConfigurationCache.Email_FromAccountPwd);
                else items[ConfigurationCache.Email_FromAccountPwd] = values[ConfigurationCache.Email_FromAccountPwd];
            }

            var errors = new Dictionary<string, string>();
            foreach (var (key, value) in items)
            {
                if (Numbers.TryGetValue(key, out var range))
                {
                    //Alert mails are optional, so the port may stay empty
                    if (key == ConfigurationCache.Email_SmtpPort && value == "") continue;
                    if (!int.TryParse(value, out int number) || number < range.Min || number > range.Max) errors[key] = $"请填写 {range.Min} 到 {range.Max} 之间的整数";
                }
                else if (Choices.TryGetValue(key, out var choices) && !choices.Contains(value)) errors[key] = "请选择一项";
                else if (value.Length > 1000) errors[key] = "最多 1000 个字符";
            }
            if (errors.Count > 0) return Invalid(errors);
            if (items.Count > 0)
            {
                if (!_systemService.SaveConfig(items, CurrentUser.UserName)) return Fail("设置保存失败");
                ConfigurationCache.Reload();
            }
            return Done();
        }

        /// <summary>
        /// Send a test email with the email settings as they are in the form, saved or not
        /// </summary>
        [HttpPost("test-email")]
        public async Task<ActionResult> TestEmail([FromBody] TestEmailForm form)
        {
            if (form == null) return Fail("提交的数据格式不正确");
            var setting = new MailServerSetting
            {
                Server = form.Server?.Trim(),
                Port = int.TryParse(form.Port?.Trim(), out int port) ? port : 0,
                Account = form.Account?.Trim(),
                Password = string.IsNullOrEmpty(form.Password) ? ConfigurationCache.GetField<string>(ConfigurationCache.Email_FromAccountPwd) : form.Password
            };
            string invalid = setting.Validate();
            if (invalid != null) return Fail(invalid);
            string to = form.To?.Trim();
            if (string.IsNullOrEmpty(to) || !MailServerSetting.IsEmailAddress(to)) return Fail("请填写有效的收件人邮箱");

            string content = $"<p>这是一封来自ScheduleMaster的测试邮件，收到说明告警邮件配置正确。</p>"
                + $"<p>发送时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}<br/>发送节点：{System.Net.WebUtility.HtmlEncode(ConfigurationCache.NodeSetting?.IdentityName)}<br/>操作人：{System.Net.WebUtility.HtmlEncode(CurrentUser?.UserName)}</p>";
            try
            {
                await Task.Run(() => MailKitHelper.SendMail(setting,
                    new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(to, to) },
                    "ScheduleMaster 测试邮件", content));
            }
            catch (Exception ex)
            {
                return Fail(MailKitHelper.DescribeError(ex));
            }
            return Done(new { To = to });
        }
    }
}
