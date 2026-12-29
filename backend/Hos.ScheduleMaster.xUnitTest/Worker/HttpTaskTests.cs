using System.Net;
using Hos.ScheduleMaster.Base;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.HosSchedule;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// Requests of HTTP tasks
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class HttpTaskTests : IDisposable
    {
        private readonly TestDatabase _database = new TestDatabase();
        private readonly FakeHttpHandler _http = new FakeHttpHandler();

        public HttpTaskTests()
        {
            var services = new ServiceCollection();
            services.AddScoped<SmDbContext>(_ => _database.CreateContext());
            services.AddSingleton<IHttpClientFactory>(new FakeHttpClientFactory(_http));
            ConfigurationCache.RootServiceProvider = services.BuildServiceProvider();
        }

        public void Dispose() => _database.Dispose();

        private static void Run() => new TaskContext(new HttpTask(new ScheduleHttpOptionEntity
        {
            RequestUrl = "http://target/run",
            Method = "POST",
            ContentType = "application/json",
            //A timeout of its own, so that the settings are not needed
            Headers = "[{\"ParamKey\":\"sm-timeout\",\"ParamValue\":\"5\"}]",
            Body = "{}"
        })).InstanceRun();

        [Fact]
        public void Run_WhenTheResponseHasNoContentType_Succeeds()
        {
            _http.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Array.Empty<byte>()) };

            Run();

            Assert.Equal(new[] { "target/run" }, _http.Calls);
        }

        [Theory]
        [InlineData(HttpStatusCode.NotFound)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public void Run_WhenTheAnswerIsAnError_Throws(HttpStatusCode code)
        {
            _http.Responder = _ => FakeHttpHandler.Status(code, "no");

            var ex = Assert.Throws<AggregateException>(Run);

            Assert.Contains(((int)code).ToString(), ex.InnerException.Message);
        }

        [Fact]
        public void Run_WhenTheRequestFails_Throws()
        {
            _http.Responder = _ => throw new HttpRequestException("refused");

            Assert.Throws<AggregateException>(Run);
        }

        /// <summary>
        /// Answers after two seconds
        /// </summary>
        private class SlowHandler : HttpMessageHandler, IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => new HttpClient(this, false);

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                await Task.Delay(2000, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
        }

        private void SetTimeout(int seconds)
        {
            _database.Query(db =>
            {
                db.SystemConfigs.Single(x => x.Key == "Http_RequestTimeout").Value = seconds.ToString();
                return db.SaveChanges();
            });
            ConfigurationCache.Reload();
        }

        [Fact]
        public void Timeout_ChangedInTheSettings_AppliesToAStartedTask()
        {
            var services = new ServiceCollection();
            services.AddScoped<SmDbContext>(_ => _database.CreateContext());
            services.AddSingleton<IHttpClientFactory>(new SlowHandler());
            ConfigurationCache.RootServiceProvider = services.BuildServiceProvider();
            SetTimeout(1);
            var started = new HttpTask(new ScheduleHttpOptionEntity { RequestUrl = "http://target/run", Method = "POST", ContentType = "application/json", Headers = "[]", Body = "{}" });

            var ex = Assert.Throws<AggregateException>(() => new TaskContext(started).InstanceRun());
            Assert.Equal("请求超过1秒没有响应", ex.InnerException.Message);

            SetTimeout(30);
            new TaskContext(started).InstanceRun();
        }
    }
}
