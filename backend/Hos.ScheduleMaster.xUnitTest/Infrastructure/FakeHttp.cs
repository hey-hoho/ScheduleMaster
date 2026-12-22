using System.Collections.Concurrent;
using System.Net;

namespace Hos.ScheduleMaster.xUnitTest.Infrastructure
{
    /// <summary>
    /// A request seen by <see cref="FakeHttpHandler"/>
    /// </summary>
    public record RecordedRequest(HttpMethod Method, Uri Uri, string Secret, string Body)
    {
        public string Path => Uri.AbsolutePath;

        public string Host => Uri.Authority;
    }

    /// <summary>
    /// Answers HTTP requests without a network and records them.
    /// By default every request succeeds; set <see cref="Responder"/> to change that per request.
    /// </summary>
    public class FakeHttpHandler : HttpMessageHandler
    {
        private readonly ConcurrentQueue<RecordedRequest> _requests = new ConcurrentQueue<RecordedRequest>();

        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);

        public IReadOnlyList<RecordedRequest> Requests => _requests.ToList();

        /// <summary>
        /// Paths of the recorded requests, as "host/path"
        /// </summary>
        public IReadOnlyList<string> Calls => _requests.Select(x => $"{x.Host}{x.Path}").ToList();

        public void Reset()
        {
            _requests.Clear();
            Responder = _ => new HttpResponseMessage(HttpStatusCode.OK);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            request.Headers.TryGetValues("sm_secret", out var secrets);
            _requests.Enqueue(new RecordedRequest(request.Method, request.RequestUri, secrets?.FirstOrDefault(), body));
            var response = Responder(request);
            response.RequestMessage ??= request;
            return response;
        }

        public static HttpResponseMessage Status(HttpStatusCode code, string content = "")
        {
            return new HttpResponseMessage(code) { Content = new StringContent(content) };
        }
    }

    public class FakeHttpClientFactory : IHttpClientFactory
    {
        private readonly FakeHttpHandler _handler;

        public FakeHttpClientFactory(FakeHttpHandler handler)
        {
            _handler = handler;
        }

        public HttpClient CreateClient(string name) => new HttpClient(_handler, disposeHandler: false);
    }
}
