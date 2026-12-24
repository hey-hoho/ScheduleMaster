using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Services.RemoteCaller
{
    [ServiceMapTo(typeof(ScheduleServiceClient))]
    public class ScheduleServiceClient : ServerClient
    {
        public ScheduleServiceClient(IHttpClientFactory httpClientFactory) : base(httpClientFactory) { }

        /// <summary>
        /// Loading a task may need a download. A worker that takes longer goes on with it, so this is not a failure.
        /// </summary>
        private static readonly TimeSpan SyncTimeout = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Ask a worker to bring a task to what the database says. Can be called for several workers at the same time.
        /// </summary>
        public Task<WorkerAnswer> Sync(ServerNodeEntity node, Guid sid) => Ask(node, "/api/quartz/sync", CreateRequestContent(sid), SyncTimeout);

        /// <summary>
        /// Run a task once on this worker
        /// </summary>
        /// <param name="node"></param>
        /// <param name="sid"></param>
        /// <param name="trigger"></param>
        /// <param name="previousResult">Result of the task that triggers it, as JSON</param>
        public Task<WorkerAnswer> RunOnce(ServerNodeEntity node, Guid sid, RunTrigger trigger, string previousResult = null)
        {
            var args = new Dictionary<string, string> { ["sid"] = sid.ToString(), ["triggerType"] = trigger.Type.ToString() };
            if (trigger.Id.HasValue) args["triggerId"] = trigger.Id.ToString();
            if (!string.IsNullOrEmpty(trigger.Name)) args["triggerName"] = trigger.Name;
            if (previousResult != null) args["previousResult"] = previousResult;
            return Ask(node, "/api/quartz/runonce", new FormUrlEncodedContent(args), SyncTimeout);
        }

        private async Task<WorkerAnswer> Ask(ServerNodeEntity node, string router, HttpContent content, TimeSpan timeout)
        {
            HttpClient client = CreateClient(node);
            client.Timeout = timeout;
            try
            {
                using var response = await client.PostAsync(router, content);
                if (await ClientResponse(response)) return new WorkerAnswer(node, WorkerReply.Done);
                return response.StatusCode switch
                {
                    HttpStatusCode.BadRequest => new WorkerAnswer(node, WorkerReply.Refused, await response.Content.ReadAsStringAsync()),
                    HttpStatusCode.Unauthorized => new WorkerAnswer(node, WorkerReply.Unauthorized),
                    HttpStatusCode.ServiceUnavailable => new WorkerAnswer(node, WorkerReply.NotReady),
                    _ => new WorkerAnswer(node, WorkerReply.Unknown)
                };
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                Log.LogHelper.Warn($"请求地址：{client.BaseAddress}{router.TrimStart('/')}，响应消息：{(ex.InnerException ?? ex).Message}");
                bool sent = ex is not HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.SecureConnectionError };
                return new WorkerAnswer(node, sent ? WorkerReply.Unknown : WorkerReply.NotReached);
            }
        }
    }

    public enum WorkerReply
    {
        Done,

        /// <summary>
        /// The worker cannot do it and says why
        /// </summary>
        Refused,

        /// <summary>
        /// The secret is not the one of the running process
        /// </summary>
        Unauthorized,

        /// <summary>
        /// The worker does not run tasks at the moment
        /// </summary>
        NotReady,

        /// <summary>
        /// There was no connection, so the worker has not done anything
        /// </summary>
        NotReached,

        /// <summary>
        /// No answer in time or an error; the worker may have done it
        /// </summary>
        Unknown
    }

    public record WorkerAnswer(ServerNodeEntity Node, WorkerReply Reply, string Message = null);
}
