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
    }
}
