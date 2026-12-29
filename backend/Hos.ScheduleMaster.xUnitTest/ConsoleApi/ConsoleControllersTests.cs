using System.Security.Claims;
using System.Text.Json;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Web.ConsoleApi;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.ConsoleApi
{
    /// <summary>
    /// The controllers behind the console pages, called as the signed-in admin
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class ConsoleControllersTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices();

        public ConsoleControllersTests()
        {
            _m.UseAsRootProvider();
            ConfigurationCache.Reload();
        }

        public void Dispose() => _m.Dispose();

        private T As<T>(T controller) where T : ConsoleApiController
        {
            controller._accountService = _m.Accounts;
            var context = new DefaultHttpContext();
            context.Items[ConsoleLoginAttribute.UserKey] = _m.Accounts.GetUserById(1);
            controller.ControllerContext = new ControllerContext { HttpContext = context };
            return controller;
        }

        /// <summary>
        /// The response as the page gets it
        /// </summary>
        private static JsonElement Read(ActionResult result)
        {
            var json = Assert.IsType<JsonResult>(result);
            return JsonSerializer.SerializeToElement(json.Value, (JsonSerializerOptions)json.SerializerSettings);
        }

        private static string Error(JsonElement body, string field)
        {
            Assert.False(body.GetProperty("success").GetBoolean());
            return body.GetProperty("errors").GetProperty(field).GetString();
        }

        private TasksController Tasks() => As(new TasksController { _scheduleService = _m.Schedules, _nodeService = _m.Nodes, _queryService = _m.Queries });

        private static TaskForm HttpTask(Action<TaskForm> change = null)
        {
            var form = new TaskForm
            {
                Title = " sync ",
                MetaType = (int)ScheduleMetaType.Http,
                RunLoop = true,
                Cron = "0 0/5 * * * ?",
                Method = "POST",
                Url = "http://localhost/api",
                ContentType = TaskForm.FormType,
                Headers = new List<ParamForm> { new ParamForm { Key = "X-A", Value = "1" }, new ParamForm { Key = "" } },
                BodyParams = new List<ParamForm> { new ParamForm { Key = "id", Value = "7" } },
                Params = new List<ParamForm>(),
                Keepers = new List<int> { 1, 1 },
                Workers = new List<string> { "w1" }
            };
            change?.Invoke(form);
            return form;
        }

        [Fact]
        public async Task CreateTask_CanBeReadBackIntoTheForm()
        {
            _m.AddWorker("w1");
            var next = _m.AddSchedule(title: "next");

            var created = Read(await Tasks().Create(HttpTask(x => x.Nexts = new List<Guid> { next.Id })));
            var id = created.GetProperty("data").GetProperty("id").GetGuid();
            var data = Read(Tasks().Get(id)).GetProperty("data");

            Assert.True(created.GetProperty("success").GetBoolean());
            Assert.Equal("sync", data.GetProperty("view").GetProperty("title").GetString());
            Assert.Equal("admin", data.GetProperty("createUserName").GetString());
            Assert.Equal("X-A", Assert.Single(data.GetProperty("headers").EnumerateArray()).GetProperty("key").GetString());
            Assert.Equal("7", Assert.Single(data.GetProperty("bodyParams").EnumerateArray()).GetProperty("value").GetString());
            Assert.Equal(1, Assert.Single(data.GetProperty("keepers").EnumerateArray()).GetProperty("id").GetInt32());
            Assert.Equal("next", Assert.Single(data.GetProperty("nexts").EnumerateArray()).GetProperty("title").GetString());
            //The worker reads the settings in the format of the old pages
            Assert.Equal("[{\"ParamKey\":\"id\",\"ParamValue\":\"7\",\"ParamRemark\":\"\"}]", _m.Schedules.QueryScheduleHttpOptions(id).Body);
        }

        [Fact]
        public async Task CreateTask_RunNow_TellsWhyItDidNotStart()
        {
            _m.AddWorker("w1", status: 1);

            var data = Read(await Tasks().Create(HttpTask(x => x.RunNow = true))).GetProperty("data");

            Assert.False(data.GetProperty("started").GetBoolean());
            Assert.Contains("节点管理", data.GetProperty("reason").GetString());
        }

        [Theory]
        [InlineData("title", "")]
        [InlineData("cron", "* * *")]
        [InlineData("cron", "")]
        [InlineData("url", "localhost/api")]
        [InlineData("method", "PATCH")]
        [InlineData("contentType", "text/xml")]
        public async Task CreateTask_BadField_IsReportedNextToIt(string field, string value)
        {
            _m.AddWorker("w1");
            var form = HttpTask();
            typeof(TaskForm).GetProperty(char.ToUpper(field[0]) + field[1..]).SetValue(form, value);

            Assert.NotEmpty(Error(Read(await Tasks().Create(form)), field));
            Assert.Empty(_m.Schedules.QueryAll());
        }

        [Fact]
        public async Task CreateTask_ChecksTheTimesAndTheNodes()
        {
            _m.AddWorker("w1");
            var now = DateTime.Now;

            Assert.Contains("晚于", Error(Read(await Tasks().Create(HttpTask(x => { x.StartDate = now; x.EndDate = now.AddDays(-1); }))), "endDate"));
            Assert.Contains("已经过去", Error(Read(await Tasks().Create(HttpTask(x => { x.EndDate = now.AddDays(-1); x.RunNow = true; }))), "endDate"));
            Assert.Contains("w9", Error(Read(await Tasks().Create(HttpTask(x => x.Workers.Add("w9")))), "workers"));
            Assert.NotEmpty(Error(Read(await Tasks().Create(HttpTask(x => x.Workers.Clear()))), "workers"));
        }

        [Fact]
        public async Task CreateTask_Assembly_NeedsANameThatIsAFileName()
        {
            _m.AddWorker("w1");

            var body = Read(await Tasks().Create(HttpTask(x => { x.MetaType = 1; x.AssemblyName = "../Demo"; })));

            Assert.NotEmpty(Error(body, "assemblyName"));
            Assert.NotEmpty(Error(body, "className"));
        }

        [Fact]
        public async Task EditTask_NeverLinksATaskToItself()
        {
            _m.AddWorker("w1");
            var id = Read(await Tasks().Create(HttpTask())).GetProperty("data").GetProperty("id").GetGuid();

            var body = Read(Tasks().Edit(id, HttpTask(x => { x.Title = "renamed"; x.Nexts = new List<Guid> { id }; x.RunLoop = false; })));

            Assert.True(body.GetProperty("success").GetBoolean());
            Assert.Equal("renamed", _m.GetSchedule(id).Title);
            Assert.Null(_m.GetSchedule(id).CronExpression);
            Assert.Empty(_m.Schedules.QueryScheduleReferences(id));
        }

        [Fact]
        public async Task GetTask_ListsTheTasksThatTriggerIt()
        {
            _m.AddWorker("w1");
            var next = _m.AddSchedule(title: "next");
            var first = Read(await Tasks().Create(HttpTask(x => { x.Title = "b"; x.Nexts = new List<Guid> { next.Id }; }))).GetProperty("data").GetProperty("id").GetGuid();
            await Tasks().Create(HttpTask(x => { x.Title = "a"; x.Nexts = new List<Guid> { next.Id }; }));
            await Tasks().Create(HttpTask(x => x.Title = "unrelated"));

            string[] Previous(Guid id) => Read(Tasks().Get(id)).GetProperty("data").GetProperty("previous").EnumerateArray().Select(x => x.GetProperty("title").GetString()).ToArray();

            Assert.Equal(new[] { "a", "b" }, Previous(next.Id));
            Assert.Empty(Previous(first));
        }

        [Fact]
        public void Traces_TellWhatTriggeredThem()
        {
            var task = _m.AddSchedule(title: "t");
            var first = _m.AddSchedule(title: "first");
            var deleted = _m.AddSchedule(ScheduleStatus.Deleted, "gone");
            var triggers = new[] { new RunTrigger(ScheduleTriggerType.Task, "first", first.Id), new RunTrigger(ScheduleTriggerType.Task, "gone", deleted.Id), new RunTrigger(ScheduleTriggerType.Manual, "admin"), new RunTrigger(ScheduleTriggerType.Plan) };
            _m.Database.Seed(triggers.Select((x, i) => (object)new ScheduleTraceEntity { TraceId = Guid.NewGuid(), ScheduleId = task.Id, StartTime = DateTime.Now.AddMinutes(-i), TriggerType = (int)x.Type, TriggerName = x.Name, TriggerId = x.Id }).ToArray());

            var rows = Read(Tasks().Traces(task.Id, null, null, null)).GetProperty("data").GetProperty("rows").EnumerateArray()
                .Select(x => (x.GetProperty("triggerType").GetInt32(), x.GetProperty("triggerName").GetString(), x.GetProperty("triggerId").GetString())).ToArray();

            Assert.Equal(new[] { (3, "first", first.Id.ToString()), (3, "gone", null), (2, "admin", null), (1, null, null) }, rows);
        }

        [Fact]
        public void GetTask_Missing_Is404()
        {
            var deleted = _m.AddSchedule(ScheduleStatus.Deleted);

            Assert.Equal(404, Assert.IsType<JsonResult>(Tasks().Get(Guid.NewGuid())).StatusCode);
            Assert.Equal(404, Assert.IsType<JsonResult>(Tasks().Get(deleted.Id)).StatusCode);
        }

        [Fact]
        public void CronPreview_ShowsTheNextRunsAndTheWholeFirstDay()
        {
            var data = Read(Tasks().CronPreview("0 0 9,18 * * ?", new DateTime(2099, 1, 1, 12, 0, 0), null)).GetProperty("data");

            Assert.Equal("2099-01-01 18:00:00", data.GetProperty("times")[0].GetString());
            Assert.Equal(5, data.GetProperty("times").GetArrayLength());
            Assert.Equal(2, data.GetProperty("dayCount").GetInt32());
            Assert.Equal(new[] { 9 * 12, 18 * 12 }, data.GetProperty("slots").EnumerateArray().Select(x => x.GetInt32()));
            Assert.False(Read(Tasks().CronPreview("bad", null, null)).GetProperty("success").GetBoolean());
        }

        [Fact]
        public void Dashboard_ListsWhatNeedsAttention()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2", status: 0);
            var broken = _m.AddSchedule(ScheduleStatus.Running, "broken", "w1");
            _m.AddSchedule(ScheduleStatus.Running, "stuck", "w2");
            _m.Database.Seed(
                new ScheduleTraceEntity { TraceId = Guid.NewGuid(), ScheduleId = broken.Id, StartTime = DateTime.Now, EndTime = DateTime.Now, Result = 2, Node = "w1" },
                new ScheduleTraceEntity { TraceId = Guid.NewGuid(), ScheduleId = broken.Id, StartTime = DateTime.Now.AddMinutes(-1), EndTime = DateTime.Now, Result = 4, Node = "w1" },
                new SystemLogEntity { Category = 3, Message = "boom", ScheduleId = broken.Id, CreateTime = DateTime.Now.AddSeconds(1) },
                new TraceStatisticsEntity { DateNum = int.Parse(DateTime.Today.ToString("yyyyMMdd")), DateStamp = DateTime.Today.ToTimeStamp(), Success = 3, Fail = 1, Other = 1, LastUpdateTime = DateTime.Now });

            var data = Read(As(new DashboardController { _scheduleService = _m.Schedules, _nodeService = _m.Nodes, _queryService = _m.Queries }).Get()).GetProperty("data");

            Assert.Equal(new[] { "task-failed", "task-no-worker", "node-offline", "task-missed" }, data.GetProperty("attention").EnumerateArray().Select(x => x.GetProperty("kind").GetString()));
            Assert.Equal("boom", data.GetProperty("attention")[0].GetProperty("error").GetString());
            Assert.Equal((5, 1), (data.GetProperty("today").GetProperty("total").GetInt32(), data.GetProperty("today").GetProperty("failed").GetInt32()));
            Assert.Equal("broken", data.GetProperty("timeline")[0].GetProperty("title").GetString());
            Assert.Equal(6, data.GetProperty("upcoming").GetArrayLength());
            Assert.Equal(DateTime.Today.ToString("yyyy-MM-dd HH:mm:ss"), data.GetProperty("days")[9].GetProperty("date").GetString());
        }

        [Fact]
        public void Dashboard_NoNodeWorks_IsOneItemForAllTasks()
        {
            _m.AddWorker("w1", status: 1);
            _m.AddSchedule(ScheduleStatus.Running, "a", "w1");
            _m.AddSchedule(ScheduleStatus.Running, "b", "w1");

            var data = Read(As(new DashboardController { _scheduleService = _m.Schedules, _nodeService = _m.Nodes, _queryService = _m.Queries }).Get()).GetProperty("data");

            var item = Assert.Single(data.GetProperty("attention").EnumerateArray());
            Assert.Equal(("no-worker", 2), (item.GetProperty("kind").GetString(), item.GetProperty("count").GetInt32()));
        }

        private DelayedTasksController Delayed() => As(new DelayedTasksController { _taskService = _m.DelayedTasks, _nodeService = _m.Nodes, _queryService = _m.Queries });

        private static DelayedForm DelayedTask() => new DelayedForm
        {
            SourceApp = "shop",
            Topic = "pay",
            ContentKey = "SO1",
            DelaySeconds = 60,
            DelayTime = DateTime.Now.AddMinutes(1),
            NotifyUrl = "http://localhost/notify",
            ContentType = TaskForm.JsonType,
            Body = "{\"a\":1}",
            Workers = new List<string> { "w1" }
        };

        [Fact]
        public async Task CreateDelayedTask_WaitsForItsTime()
        {
            _m.AddWorker("w1");

            var body = Read(await Delayed().Create(DelayedTask()));
            var data = Read(Delayed().Get(body.GetProperty("data").GetProperty("id").GetGuid())).GetProperty("data");

            Assert.True(body.GetProperty("data").GetProperty("started").GetBoolean());
            Assert.Equal((int)ScheduleDelayStatus.Ready, data.GetProperty("status").GetInt32());
            Assert.Equal("admin", data.GetProperty("createUserName").GetString());
            Assert.NotEqual(JsonValueKind.Null, data.GetProperty("due").ValueKind);
        }

        [Fact]
        public async Task CreateDelayedTask_FormData_IsSavedAsTheListTheWorkerReads()
        {
            _m.AddWorker("w1");
            var form = DelayedTask();
            form.ContentType = TaskForm.FormType;
            form.BodyParams = new List<ParamForm> { new ParamForm { Key = "id", Value = "7" } };

            var id = Read(await Delayed().Create(form)).GetProperty("data").GetProperty("id").GetGuid();

            var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<IEnumerable<KeyValuePair<string, string>>>(_m.DelayedTasks.QueryById(id).NotifyBody);
            Assert.Equal(new KeyValuePair<string, string>("id", "7"), Assert.Single(saved));
        }

        [Fact]
        public async Task CreateDelayedTask_BadFields_AreReported()
        {
            var body = Read(await Delayed().Create(new DelayedForm { ContentType = TaskForm.JsonType, Body = "{bad" }));

            Assert.Equal(new[] { "body", "contentKey", "delaySeconds", "delayTime", "notifyUrl", "sourceApp", "topic", "workers" },
                body.GetProperty("errors").EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal).ToArray().Order(StringComparer.OrdinalIgnoreCase).OrderBy(x => x == "delayTime" ? "delaySeconds1" : x, StringComparer.Ordinal));
        }

        [Fact]
        public void DueTime_IsTheSavedOneOrWorkedOutForOlderTasks()
        {
            var now = DateTime.Now;
            var settings = new DelayedSettings { RetryTimes = 3, RetrySeconds = 10 };
            var task = new ScheduleDelayedEntity { Status = 2, CreateTime = now.AddMinutes(-1), DelayTimeSpan = 120, DelayAbsoluteTime = now.AddHours(3) };

            Assert.Equal(now.AddMinutes(1), settings.DueTime(task, now));
            Assert.Equal(now.AddHours(3), new DelayedSettings { Absolute = true }.DueTime(task, now));

            task.FailedRetrys = 2;
            task.ExecuteTime = now.AddSeconds(-5);
            Assert.Equal(now.AddSeconds(15), settings.DueTime(task, now));

            task.ExecuteTime = now.AddHours(-1);
            Assert.Null(settings.DueTime(task, now));

            task.DueTime = now.AddMinutes(5);
            Assert.Equal(now.AddMinutes(5), settings.DueTime(task, now));
        }

        private NodesController Nodes() => As(new NodesController { _nodeService = _m.Nodes, _queryService = _m.Queries });

        [Theory]
        [InlineData(0, true)]
        [InlineData(1000, true)]
        [InlineData(1001, false)]
        [InlineData(-1, false)]
        [InlineData(null, false)]
        public void EditNode_ChangesOnlyTheWeight(int? priority, bool valid)
        {
            _m.AddWorker("w1", priority: 5);

            var body = Read(Nodes().Edit("w1", new NodeForm { Priority = priority }));

            Assert.Equal(valid, body.GetProperty("success").GetBoolean());
            Assert.Equal(valid ? priority : 5, _m.GetNode("w1").Priority);
        }

        [Fact]
        public async Task DisableAndEnableNode_AnswerWithTheStateAfterwards()
        {
            _m.AddWorker("w1");
            _m.AddWorker("w2", status: 0);

            Assert.Equal((int)NodeState.Resting, Read(await Nodes().Disable("w1")).GetProperty("data").GetProperty("status").GetInt32());
            Assert.Equal((int)NodeState.Offline, Read(await Nodes().Disable("w2")).GetProperty("data").GetProperty("status").GetInt32());
            var list = Read(Nodes().List()).GetProperty("data").EnumerateArray().ToDictionary(x => x.GetProperty("name").GetString(), x => x.GetProperty("enabled").GetBoolean());
            Assert.False(list["w1"]);
            Assert.False(list["w2"]);
            Assert.Equal((int)NodeState.Running, Read(await Nodes().Enable("w1")).GetProperty("data").GetProperty("status").GetInt32());
            Assert.False(Read(await Nodes().Enable("missing")).GetProperty("success").GetBoolean());
        }

        [Fact]
        public void Nodes_ShowSinceWhenTheyRunAndTheirTasks()
        {
            var start = new DateTime(2026, 12, 1, 8, 0, 0);
            _m.AddWorker("w1");
            _m.AddWorker("w2", status: 0);
            _m.Database.Query(db => { foreach (var x in db.ServerNodes) { x.StartTime = start; x.MachineId = "abc123"; } return db.SaveChanges(); });
            var task = MasterServices.NewSchedule("t");
            task.Status = (int)ScheduleStatus.Running;
            _m.Database.Seed(task, new ScheduleExecutorEntity { ScheduleId = task.Id, WorkerName = "w1" });

            var list = Read(Nodes().List()).GetProperty("data").EnumerateArray().ToDictionary(x => x.GetProperty("name").GetString());

            Assert.Equal(("2026-12-01 08:00:00", 1, "abc123"), (list["w1"].GetProperty("startTime").GetString(), list["w1"].GetProperty("tasks").GetInt32(), list["w1"].GetProperty("machineId").GetString()));
            //One that is offline does not run any more
            Assert.Equal((JsonValueKind.Null, 0), (list["w2"].GetProperty("startTime").ValueKind, list["w2"].GetProperty("tasks").GetInt32()));
        }

        [Fact]
        public void Nodes_DoNotShowTheSecret()
        {
            _m.AddWorker("w1", secret: "top-secret");

            Assert.DoesNotContain("top-secret", Read(Nodes().List()).GetRawText());
        }

        private static readonly IConfiguration Config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string> { ["AppSettings:AdminDefaultPwd"] = "reset-me" }).Build();

        private UsersController Users() => As(new UsersController { _config = Config });

        private int AddUser(string name) => Read(Users().Add(new UserForm { UserName = name, Password = "p1", RealName = name })).GetProperty("data").GetProperty("id").GetInt32();

        [Fact]
        public void Users_AddEditLockAndReset()
        {
            int id = AddUser("tom");
            Assert.NotNull(_m.Accounts.LoginCheck("tom", "p1"));

            Read(Users().Edit(id, new UserForm { RealName = "Tom", Email = "tom@example.com" }));
            Read(Users().Disable(id));
            Assert.Null(_m.Accounts.LoginCheck("tom", "p1"));
            var list = Read(Users().List("tom")).GetProperty("data");
            Assert.Equal((1, 2, 1), (list.GetProperty("total").GetInt32(), list.GetProperty("all").GetInt32(), list.GetProperty("locked").GetInt32()));
            Assert.DoesNotContain("password", list.GetRawText(), StringComparison.OrdinalIgnoreCase);

            Read(Users().Enable(id));
            Read(Users().ResetPassword(id));
            Assert.Equal("tom@example.com", _m.Accounts.LoginCheck("tom", "reset-me").Email);
        }

        [Fact]
        public void Users_TakenNameOrBadEmail_IsReported()
        {
            AddUser("tom");

            Assert.Contains("已存在", Error(Read(Users().Add(new UserForm { UserName = "TOM", Password = "x", RealName = "x" })), "userName"));
            Assert.NotEmpty(Error(Read(Users().Add(new UserForm { UserName = "a", Password = "x", RealName = "x", Email = "nope" })), "email"));
            Assert.NotEmpty(Error(Read(Users().Add(new UserForm { UserName = new string('a', 21), Password = "x", RealName = "x" })), "userName"));
        }

        [Fact]
        public void Users_CannotLockOrDeleteThemselves()
        {
            Assert.False(Read(Users().Disable(1)).GetProperty("success").GetBoolean());
            Assert.False(Read(Users().Delete(1)).GetProperty("success").GetBoolean());
            Assert.Equal(1, _m.Accounts.GetUserById(1).Status);
        }

        private SettingsController Settings() => As(new SettingsController { _systemService = _m.System });

        private string Saved(string key) => _m.Database.Query(db => db.SystemConfigs.Single(x => x.Key == key).Value);

        [Fact]
        public void Settings_PasswordIsNeverSent_AndAnEmptyOneKeepsIt()
        {
            Assert.False(Read(Settings().Get()).GetProperty("data").GetProperty("hasPassword").GetBoolean());

            Read(Settings().Save(new Dictionary<string, string> { [ConfigurationCache.Email_FromAccountPwd] = "s3cret" }));
            Read(Settings().Save(new Dictionary<string, string> { [ConfigurationCache.Email_FromAccountPwd] = "", ["Http_RequestTimeout"] = "30" }));
            var body = Read(Settings().Get());

            Assert.Equal("s3cret", Saved(ConfigurationCache.Email_FromAccountPwd));
            Assert.Equal("30", Saved("Http_RequestTimeout"));
            Assert.True(body.GetProperty("data").GetProperty("hasPassword").GetBoolean());
            Assert.DoesNotContain("s3cret", body.GetRawText());
            Assert.Equal(30, ConfigurationCache.GetField<int>("Http_RequestTimeout"));
        }

        [Theory]
        [InlineData("Http_RequestTimeout", "0")]
        [InlineData("Http_RequestTimeout", "abc")]
        [InlineData("System_LogRetentionDays", "-1")]
        [InlineData("DelayTask_DelayPattern", "Never")]
        public void Settings_BadValue_SavesNothing(string key, string value)
        {
            string before = Saved(key);

            var body = Read(Settings().Save(new Dictionary<string, string> { [key] = value, ["Email_SmtpServer"] = "changed" }));

            Assert.NotEmpty(Error(body, key));
            Assert.Equal(before, Saved(key));
            Assert.NotEqual("changed", Saved("Email_SmtpServer"));
        }

        [Fact]
        public void Login_EndsWhenThePasswordChangesOrTheAccountIsLocked()
        {
            var user = _m.Accounts.GetUserById(1);
            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ConsoleLoginAttribute.StampClaim, ConsoleLoginAttribute.Stamp(user))
            }, "cookie"));
            SystemUserEntity Find() => ConsoleLoginAttribute.FindUser(principal, id => _m.Database.Query(db => db.SystemUsers.FirstOrDefault(x => x.Id == id)));

            Assert.NotNull(Find());
            Assert.Null(ConsoleLoginAttribute.FindUser(new ClaimsPrincipal(new ClaimsIdentity()), _ => user));

            _m.Accounts.UpdateUserStatus(1, 0);
            Assert.Null(Find());
            _m.Accounts.UpdateUserStatus(1, 1);
            Assert.NotNull(Find());
            _m.Accounts.UpdateUserPassword(1, "new");
            Assert.Null(Find());
        }

        [Fact]
        public async Task ChangePassword_ChecksTheCurrentOne()
        {
            var session = As(new SessionController { _config = Config });

            Assert.NotEmpty(Error(Read(await session.ChangePassword(new PasswordForm { Current = "wrong", Password = "new" })), "current"));
            Assert.NotEmpty(Error(Read(await session.ChangePassword(new PasswordForm { Current = "111111", Password = "111111" })), "password"));
            Assert.NotEmpty(Error(Read(await session.ChangePassword(new PasswordForm { Current = "111111", Password = new string('x', 21) })), "password"));
            Assert.Contains("初始密码", Error(Read(await session.ChangePassword(new PasswordForm { Current = "111111", Password = "reset-me" })), "password"));
            Assert.NotNull(_m.Accounts.LoginCheck("admin", "111111"));
        }

        /// <summary>
        /// The status code that the filter answers for a method of a controller, null when it lets the request through
        /// </summary>
        private int? Refusal<T>(string method)
        {
            var user = _m.Accounts.GetUserById(1);
            var services = new ServiceCollection().AddSingleton(Config).AddScoped(_ => _m.Database.CreateContext()).BuildServiceProvider();
            using var scope = services.CreateScope();
            var http = new DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider,
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "1"),
                    new Claim(ConsoleLoginAttribute.StampClaim, ConsoleLoginAttribute.Stamp(user))
                }, "cookie"))
            };
            var action = new ActionDescriptor { EndpointMetadata = typeof(T).GetMethod(method).GetCustomAttributes(true).ToList() };
            var context = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), action), new List<IFilterMetadata>());
            new ConsoleLoginAttribute().OnAuthorization(context);
            return (context.Result as JsonResult)?.StatusCode;
        }

        [Theory]
        [InlineData("111111")]
        [InlineData("reset-me")]
        public void InitialPassword_AllowsNothingButChangingIt(string password)
        {
            _m.Accounts.UpdateUserPassword(1, password);

            Assert.Equal(403, Refusal<TasksController>(nameof(TasksController.List)));
            Assert.Equal(403, Refusal<UsersController>(nameof(UsersController.Add)));
            Assert.Null(Refusal<SessionController>(nameof(SessionController.Get)));
            Assert.Null(Refusal<SessionController>(nameof(SessionController.ChangePassword)));
            Assert.Null(Refusal<SessionController>(nameof(SessionController.Logout)));
            Assert.True(Read(As(new SessionController { _config = Config }).Get()).GetProperty("data").GetProperty("mustChangePassword").GetBoolean());

            _m.Accounts.UpdateUserPassword(1, "my-own");

            Assert.Null(Refusal<TasksController>(nameof(TasksController.List)));
            Assert.False(Read(As(new SessionController { _config = Config }).Get()).GetProperty("data").GetProperty("mustChangePassword").GetBoolean());
        }

        [Fact]
        public void InitialPassword_WithoutOneForResets_IsThatOfANewInstallation()
        {
            var empty = new ConfigurationBuilder().Build();

            Assert.True(InitialPassword.IsUsedBy(empty, _m.Accounts.GetUserById(1)));
            Assert.False(InitialPassword.Is(empty, null));
            Assert.False(InitialPassword.Is(empty, "reset-me"));
        }

        [Fact]
        public async Task ClearLogs_SystemOnly_KeepsTheLogsOfTasks()
        {
            var old = DateTime.Now.AddDays(-10);
            _m.Database.Seed(
                new SystemLogEntity { Category = 1, Message = "system", CreateTime = old },
                new SystemLogEntity { Category = 1, Message = "task", ScheduleId = Guid.NewGuid(), CreateTime = old },
                new SystemLogEntity { Category = 1, Message = "new", CreateTime = DateTime.Now });
            var logs = As(new LogsController { _systemService = _m.System, _queryService = _m.Queries });

            Assert.False(Read(await logs.Clear(new ClearLogForm())).GetProperty("success").GetBoolean());
            var body = Read(await logs.Clear(new ClearLogForm { SystemOnly = true, To = DateTime.Now.AddDays(-1) }));

            Assert.Equal(1, body.GetProperty("data").GetProperty("count").GetInt32());
            for (int i = 0; i < 100 && _m.Database.Query(db => db.SystemLogs.Count()) > 2; i++) await Task.Delay(50);
            Assert.Equal(new[] { "new", "task" }, _m.Database.Query(db => db.SystemLogs.Select(x => x.Message).OrderBy(x => x).ToArray()));
        }
    }
}
