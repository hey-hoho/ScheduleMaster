using Hos.ScheduleMaster.Base;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hos.ScheduleMaster.QuartzHost.Common;
using Hos.ScheduleMaster.Core;
using System.Threading;
using System.Net.Http;

namespace Hos.ScheduleMaster.QuartzHost.HosSchedule
{
    public class HttpSchedule : IHosSchedule
    {
        public ScheduleEntity Main { get; set; }
        public Dictionary<string, object> CustomParams { get; set; }
        public List<KeyValuePair<string, string>> Keepers { get; set; }
        public Dictionary<Guid, string> Children { get; set; }
        public TaskBase RunnableInstance { get; set; }

        public CancellationTokenSource CancellationTokenSource { get; set; }

        public void CreateRunnableInstance(ScheduleContext context)
        {
            RunnableInstance = new HttpTask(context.HttpOption);
        }

        public Type GetQuartzJobType()
        {
            return typeof(RunnableJob.HttpJob);
        }

        public void Dispose()
        {
            RunnableInstance = null;
        }
    }
    public class HttpTask : TaskBase
    {
        private readonly ScheduleHttpOptionEntity _option;

        private const int DefaultTimeout = 10;

        private const string HEADER_TIMEOUT = "sm-timeout";

        private readonly Dictionary<string, object> _headers;


        public HttpTask(ScheduleHttpOptionEntity httpOption)
        {
            if (httpOption != null)
            {
                _option = httpOption;

                _headers = HosScheduleFactory.ConvertParamsJson(httpOption.Headers);

                string requestBody = string.Empty;
                string url = httpOption.RequestUrl;
                if (httpOption.ContentType == "application/json")
                {
                    requestBody = httpOption.Body?.Replace("\r\n", "");
                }
                else if (httpOption.ContentType == "application/x-www-form-urlencoded")
                {
                    var formData = HosScheduleFactory.ConvertParamsJson(httpOption.Body);
                    requestBody = string.Join('&', formData.Select(x => $"{x.Key}={System.Net.WebUtility.UrlEncode(x.Value.ToString())}"));
                    if (httpOption.Method.ToLower() == "get" && formData.Count > 0)
                    {
                        url = $"{httpOption.RequestUrl}?{requestBody}";
                    }
                }
                _option.RequestUrl = url;
                _option.Body = requestBody;
            }
        }


        /// <summary>
        /// Seconds to wait for the answer. Read for every run, so that a changed setting also applies to tasks that are already started.
        /// </summary>
        private int GetTimeout()
        {
            if (_headers.TryGetValue(HEADER_TIMEOUT, out var own) && int.TryParse(own?.ToString(), out int seconds) && seconds > 0) return seconds;
            int config = ConfigurationCache.GetField<int>("Http_RequestTimeout");
            return config > 0 ? config : DefaultTimeout;
        }

        public override void Run(TaskContext context)
        {
            if (_option == null) return;
            context.WriteLog($"即将请求：{_option.RequestUrl}");

            DoRequest(context).Wait(CancellationToken);

        }

        private async Task DoRequest(TaskContext context)
        {
            using (var scope = new ScopeDbContext())
            {
                var httpClient = scope.GetService<IHttpClientFactory>().CreateClient();

                foreach (var item in _headers)
                {
                    httpClient.DefaultRequestHeaders.Add(item.Key, item.Value.ToString());
                }

                int timeout = GetTimeout();
                httpClient.Timeout = TimeSpan.FromSeconds(timeout);

                var httpRequest = new HttpRequestMessage
                {
                    Content = new StringContent(_option.Body ?? string.Empty, System.Text.Encoding.UTF8, _option.ContentType),
                    Method = new HttpMethod(_option.Method),
                    RequestUri = new Uri(_option.RequestUrl)
                };

                using var response = await Send(httpClient, httpRequest, timeout);
                context.WriteLog($"请求结束，响应码：{response.StatusCode.GetHashCode().ToString()}，响应内容：{(response.Content.Headers.ContentType?.MediaType == "text/html" ? "html文档" : await response.Content.ReadAsStringAsync())}");
                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"响应码是{(int)response.StatusCode}，不是2xx", null, response.StatusCode);
                }
            }

        }

        private async Task<HttpResponseMessage> Send(HttpClient client, HttpRequestMessage request, int timeout)
        {
            try
            {
                return await client.SendAsync(request, CancellationToken);
            }
            catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
            {
                //Otherwise the log only says that a task was canceled
                throw new TimeoutException($"请求超过{timeout}秒没有响应", ex);
            }
        }

    }
}
