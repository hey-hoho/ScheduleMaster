using Hos.ScheduleMaster.QuartzHost.Common;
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

        private readonly string _savedSecret = QuartzManager.AccessSecret;

        public void Dispose() => QuartzManager.AccessSecret = _savedSecret;

        private static ActionExecutingContext Run(string action, string secretHeader)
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
            new ApiValidationFilter().OnActionExecuting(context);
            return context;
        }

        [Fact]
        public void MatchingSecret_IsLetThrough()
        {
            QuartzManager.AccessSecret = "s3cret";

            Assert.Null(Run(nameof(FakeController.Protected), "s3cret").Result);
        }

        [Theory]
        [InlineData("wrong")]
        [InlineData("s3cre")]
        [InlineData("s3cret ")]
        [InlineData("S3CRET")]
        [InlineData("")]
        [InlineData(null)]
        public void OtherSecrets_AreRejected(string header)
        {
            QuartzManager.AccessSecret = "s3cret";

            Assert.IsType<UnauthorizedResult>(Run(nameof(FakeController.Protected), header).Result);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void WorkerNotConnected_RejectsEveryRequest(string workerSecret)
        {
            QuartzManager.AccessSecret = workerSecret;

            Assert.IsType<UnauthorizedResult>(Run(nameof(FakeController.Protected), "").Result);
            Assert.IsType<UnauthorizedResult>(Run(nameof(FakeController.Protected), null).Result);
        }

        [Fact]
        public void AnonymousAction_NeedsNoSecret()
        {
            QuartzManager.AccessSecret = null;

            Assert.Null(Run(nameof(FakeController.Open), null).Result);
        }
    }
}
