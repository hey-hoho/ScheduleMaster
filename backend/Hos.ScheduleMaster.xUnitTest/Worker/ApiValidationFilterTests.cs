using Hos.ScheduleMaster.QuartzHost.Lease;
using Hos.ScheduleMaster.QuartzHost.Filters;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// The worker API only answers the master it is connected to
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class ApiValidationFilterTests : IDisposable
    {
        private class FakeController
        {
            public void Protected() { }

            [AllowAnonymous]
            public void Open() { }
        }

        private readonly TestDatabase _database = new TestDatabase();
        private readonly NodeLease _lease;

        public ApiValidationFilterTests()
        {
            _lease = new TestLeases(_database).New("w1");
        }

        public void Dispose() => _database.Dispose();

        private ActionExecutingContext Run(string action, string secretHeader)
        {
            var http = new DefaultHttpContext();
            http.Request.Path = "/api/quartz/start";
            if (secretHeader != null) http.Request.Headers["sm_secret"] = secretHeader;
            var descriptor = new ControllerActionDescriptor { MethodInfo = typeof(FakeController).GetMethod(action) };
            var context = new ActionExecutingContext(
                new ActionContext(http, new RouteData(), descriptor),
                new List<IFilterMetadata>(),
                new Dictionary<string, object>(),
                controller: null);
            new ApiValidationFilter(_lease).OnActionExecuting(context);
            return context;
        }

        [Fact]
        public async Task MatchingSecret_IsLetThrough()
        {
            await _lease.TryAcquire();

            Assert.Null(Run(nameof(FakeController.Protected), _lease.Secret).Result);
        }

        [Theory]
        [InlineData("wrong")]
        [InlineData("")]
        [InlineData(null)]
        public async Task OtherSecrets_AreRejected(string header)
        {
            await _lease.TryAcquire();

            Assert.IsType<UnauthorizedResult>(Run(nameof(FakeController.Protected), header).Result);
            Assert.IsType<UnauthorizedResult>(Run(nameof(FakeController.Protected), _lease.Secret[1..]).Result);
            Assert.IsType<UnauthorizedResult>(Run(nameof(FakeController.Protected), _lease.Secret.ToUpper() + " ").Result);
        }

        [Fact]
        public void WorkerWithoutTheNode_RejectsEveryRequest()
        {
            Assert.IsType<UnauthorizedResult>(Run(nameof(FakeController.Protected), "").Result);
            Assert.IsType<UnauthorizedResult>(Run(nameof(FakeController.Protected), null).Result);
        }

        [Fact]
        public void AnonymousAction_NeedsNoSecret()
        {
            Assert.Null(Run(nameof(FakeController.Open), null).Result);
        }
    }
}
