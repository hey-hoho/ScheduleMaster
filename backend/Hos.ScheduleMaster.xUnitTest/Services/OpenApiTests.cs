using System.Net;
using System.Text.Json;
using Hos.ScheduleMaster.Web.ApiControllers;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Services
{
    /// <summary>
    /// The open API called over HTTP, because the framework reads the parameters
    /// </summary>
    public class OpenApiTests : IAsyncLifetime
    {
        private readonly MasterServices _m = new MasterServices();
        private IHost _host;
        private HttpClient _client;

        public async Task InitializeAsync()
        {
            _host = await new HostBuilder().ConfigureWebHost(web => web.UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddTransient(_ => new TaskController { _scheduleService = _m.Schedules });
                    services.AddControllers().AddApplicationPart(typeof(TaskController).Assembly).AddControllersAsServices()
                        .AddJsonOptions(x => x.JsonSerializerOptions.PropertyNamingPolicy = null);
                })
                .Configure(app => app.UseRouting().UseEndpoints(x => x.MapControllers()))).StartAsync();
            _client = _host.GetTestClient();
        }

        public async Task DisposeAsync()
        {
            _client.Dispose();
            await _host.StopAsync();
            _host.Dispose();
            _m.Dispose();
        }

        private void AddTasks(int count)
        {
            for (int i = 1; i <= count; i++)
            {
                var task = MasterServices.NewSchedule(i % 6 == 0 ? $"report{i}" : $"t{i}");
                task.CreateTime = DateTime.Today.AddMinutes(i);
                _m.Database.Seed(task);
            }
        }

        [Theory]
        [InlineData("", 12, 10, "report12")]
        [InlineData("?pageNumber=2", 12, 2, "t2")]
        [InlineData("?pageSize=5", 12, 5, "report12")]
        [InlineData("?pageNumber=2&pageSize=5", 12, 5, "t7")]
        [InlineData("?name=report", 2, 2, "report12")]
        [InlineData("?pageNumber=&pageSize=", 12, 10, "report12")]
        [InlineData("?pageNumber=0&pageSize=-1", 12, 10, "report12")]
        [InlineData("?pageNumber=2147483647&pageSize=2147483647", 12, 0, null)]
        public async Task QueryList_PagingCanBeLeftOut(string query, int total, int rows, string first)
        {
            AddTasks(12);

            var response = await _client.GetAsync("/api/Task/QueryList" + query);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(total, body.GetProperty("total").GetInt32());
            Assert.Equal(rows, body.GetProperty("rows").GetArrayLength());
            if (first != null) Assert.Equal(first, body.GetProperty("rows")[0].GetProperty("Title").GetString());
        }

        [Theory]
        [InlineData("[{\"ParamKey\":\"k1\",\"ParamValue\":\"v1\",\"ParamRemark\":\"\"}]", 1)]
        [InlineData(null, 0)]
        public async Task QueryList_ReturnsTheSavedFields(string parameters, int count)
        {
            var task = MasterServices.NewSchedule("full");
            task.EndDate = new DateTime(2099, 1, 1);
            task.Remark = "note";
            task.CustomParamsJson = parameters;
            _m.Database.Seed(task);

            var row = JsonDocument.Parse(await _client.GetStringAsync("/api/Task/QueryList")).RootElement.GetProperty("rows")[0];

            Assert.Equal(task.MetaType, row.GetProperty("MetaType").GetInt32());
            Assert.Equal(task.CronExpression, row.GetProperty("CronExpression").GetString());
            Assert.Equal(task.AssemblyName, row.GetProperty("AssemblyName").GetString());
            Assert.Equal(task.ClassName, row.GetProperty("ClassName").GetString());
            Assert.Equal(task.EndDate, row.GetProperty("EndDate").GetDateTime());
            Assert.Equal("note", row.GetProperty("Remark").GetString());
            Assert.Equal("admin", row.GetProperty("CreateUserName").GetString());
            Assert.Equal(count, row.GetProperty("Params").GetArrayLength());
        }

        [Theory]
        [InlineData("?pageNumber=abc")]
        [InlineData("?pageSize=99999999999")]
        public async Task QueryList_NotANumber_IsABadRequest(string query)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/Task/QueryList" + query)).StatusCode);
        }
    }
}
