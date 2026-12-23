using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.Core.Services.RemoteCaller
{
    [ServiceMapTo(typeof(ServerClient))]
    public class ServerClient
    {
        protected IHttpClientFactory _httpClientFactory;

        protected ServerNodeEntity _server;

        public ServerClient(IHttpClientFactory httpClientFactory)
        {
            this._httpClientFactory = httpClientFactory;
        }

        protected HttpClient CreateClient() => CreateClient(_server);

        protected HttpClient CreateClient(ServerNodeEntity server)
        {
            if (server == null)
            {
                throw new ArgumentException("no target worker that can send the request.");
            }
            HttpClient client = _httpClientFactory.CreateClient("workercaller");
            client.DefaultRequestHeaders.Add("sm_secret", server.AccessSecret);
            client.BaseAddress = new Uri($"{server.AccessProtocol}://{server.Host}");
            return client;
        }

        public ServerNodeEntity Server
        {
            set
            {
                _server = value;
            }
        }

        /// <summary>
        /// Ask the worker to do now what its row says. It answers once it has done so, or after a few seconds while its tasks are still running.
        /// </summary>
        /// <returns>Whether the worker answered</returns>
        public async Task<bool> Sync()
        {
            HttpClient client = CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            try
            {
                return await ClientResponse(await client.PostAsync("/api/server/sync", null));
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                Log.LogHelper.Warn($"请求地址：{client.BaseAddress}api/server/sync，响应消息：{(ex.InnerException ?? ex).Message}");
                return false;
            }
        }

        protected HttpContent CreateRequestContent(Guid sid)
        {
            List<KeyValuePair<string, string>> args = new List<KeyValuePair<string, string>>();
            args.Add(new KeyValuePair<string, string>("sid", sid.ToString()));
            return new FormUrlEncodedContent(args);
        }

        protected async Task<bool> ClientResponse(HttpResponseMessage response)
        {
            bool success = response.IsSuccessStatusCode;
            if (!success)
            {
                Log.LogHelper.Warn($"响应码：{response.StatusCode.GetHashCode().ToString()}，请求地址：{response.RequestMessage.RequestUri.AbsoluteUri}，响应消息：{await response.Content.ReadAsStringAsync()}");
            }
            return success;
        }

        protected async Task<bool> PostRequest(string router, Guid sid)
        {
            HttpClient client = CreateClient();
            var content = CreateRequestContent(sid);
            var response = await client.PostAsync(router, content);
            return await ClientResponse(response);
        }
    }
}
