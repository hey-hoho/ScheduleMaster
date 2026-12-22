using Hos.ScheduleMaster.Web.Controllers;
using Hos.ScheduleMaster.Web.Extension;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Mail
{
    /// <summary>
    /// The test button on the email settings page
    /// </summary>
    public class TestEmailActionTests : IDisposable
    {
        private readonly FakeSmtpServer _smtp = new FakeSmtpServer();

        public void Dispose() => _smtp.Dispose();

        private static SystemController Controller() => new SystemController
        {
            //Not signed in, so there is no current admin to look up
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        private static (bool Success, string Message) Result(ActionResult result)
        {
            var data = JObject.FromObject(Assert.IsType<JsonNetResult>(result).Data);
            return (data.Value<bool>("Success"), data.Value<string>("Message"));
        }

        private Task<ActionResult> Send(string port = null, string password = "secret", string to = "ops@example.com", string server = "127.0.0.1", string account = "sender@example.com") =>
            Controller().TestEmail(server, port ?? _smtp.Port.ToString(), account, password, to);

        [Fact]
        public async Task TestEmail_GoodSettings_SendsATestMail()
        {
            var (success, message) = Result(await Send(to: " ops@example.com "));

            Assert.True(success, message);
            Assert.Contains("ops@example.com", message);
            var mail = Assert.Single(_smtp.Received);
            Assert.Equal(new[] { "ops@example.com" }, mail.To);
        }

        [Fact]
        public async Task TestEmail_UsesTheFormValues_NotTheSavedSettings()
        {
            //Nothing is saved in the configuration cache here; the values come from the request only
            _smtp.Account = "other@example.com";
            _smtp.Password = "p2";

            var (success, message) = Result(await Send(account: "other@example.com", password: "p2"));

            Assert.True(success, message);
            Assert.Equal(("other@example.com", "p2"), Assert.Single(_smtp.SignIns));
        }

        [Fact]
        public async Task TestEmail_WrongPassword_ExplainsIt()
        {
            var (success, message) = Result(await Send(password: "wrong"));

            Assert.False(success);
            Assert.Contains("账号和密码", message);
            Assert.Empty(_smtp.Received);
        }

        [Theory]
        [InlineData("", "ops@example.com", "邮件服务器")]
        [InlineData("abc", "ops@example.com", "端口")]
        [InlineData(null, "", "收件人")]
        [InlineData(null, "not-an-email", "收件人")]
        public async Task TestEmail_BadInput_IsRejectedBeforeConnecting(string port, string to, string expected)
        {
            var (success, message) = Result(await Send(port: port, to: to, server: port == "" ? "" : "127.0.0.1"));

            Assert.False(success);
            Assert.Contains(expected, message);
            Assert.Empty(_smtp.SignIns);
        }
    }
}
