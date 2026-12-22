using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using MailKit.Security;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Mail
{
    /// <summary>
    /// Sending email with given server settings, and explaining why it failed
    /// </summary>
    public class MailKitHelperTests : IDisposable
    {
        private readonly FakeSmtpServer _smtp = new FakeSmtpServer();

        public void Dispose() => _smtp.Dispose();

        private MailServerSetting Setting(string password = "secret") => new MailServerSetting
        {
            Server = "127.0.0.1",
            Port = _smtp.Port,
            Account = _smtp.Account,
            Password = password
        };

        private static List<KeyValuePair<string, string>> To(string address) =>
            new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(address, address) };

        [Fact]
        public void SendMail_WithTheGivenSettings_SignsInAndDelivers()
        {
            MailKitHelper.SendMail(Setting(), To("ops@example.com"), "测试主题", "<p>hello</p>");

            var sign = Assert.Single(_smtp.SignIns);
            Assert.Equal(("sender@example.com", "secret"), sign);
            var mail = Assert.Single(_smtp.Received);
            Assert.Equal("sender@example.com", mail.From);
            Assert.Equal(new[] { "ops@example.com" }, mail.To);
            Assert.Contains("Subject:", mail.Data);
        }

        [Fact]
        public void SendMail_WrongPassword_FailsToSignIn()
        {
            var ex = Assert.Throws<AuthenticationException>(() =>
                MailKitHelper.SendMail(Setting("wrong"), To("ops@example.com"), "t", "c"));

            Assert.Empty(_smtp.Received);
            Assert.Contains("账号和密码", MailKitHelper.DescribeError(ex));
        }

        [Fact]
        public void SendMail_NothingListening_FailsToConnect()
        {
            var setting = Setting();
            setting.Port = FakeSmtpServer.FreePort();

            var ex = Assert.ThrowsAny<Exception>(() => MailKitHelper.SendMail(setting, To("ops@example.com"), "t", "c"));

            Assert.StartsWith("连接邮件服务器失败", MailKitHelper.DescribeError(ex));
        }

        [Fact]
        public void SendMail_RecipientRefused_SaysTheServerRefused()
        {
            _smtp.RejectedRecipients.Add("nobody@example.com");

            var ex = Assert.ThrowsAny<Exception>(() => MailKitHelper.SendMail(Setting(), To("nobody@example.com"), "t", "c"));

            Assert.Contains("拒绝发送（550）", MailKitHelper.DescribeError(ex));
            Assert.Empty(_smtp.Received);
        }

        [Fact]
        public void SendMail_ServerWithoutSignIn_SaysSo()
        {
            _smtp.OfferAuth = false;

            var ex = Assert.ThrowsAny<Exception>(() => MailKitHelper.SendMail(Setting(), To("ops@example.com"), "t", "c"));

            Assert.Contains("不支持账号登录", MailKitHelper.DescribeError(ex));
        }

        [Fact]
        public void DescribeError_UnknownException_KeepsTheMessage()
        {
            Assert.Equal("发送失败：boom", MailKitHelper.DescribeError(new InvalidOperationException("boom")));
        }

        [Theory]
        [InlineData(null, 25, "a@example.com", "邮件服务器")]
        [InlineData(" ", 25, "a@example.com", "邮件服务器")]
        [InlineData("smtp.example.com", 0, "a@example.com", "端口")]
        [InlineData("smtp.example.com", 70000, "a@example.com", "端口")]
        [InlineData("smtp.example.com", 25, "", "发件人账号")]
        [InlineData("smtp.example.com", 25, "not an address", "有效的邮箱")]
        [InlineData("smtp.example.com", 25, "sender", "有效的邮箱")]
        [InlineData("smtp.example.com", 25, "Sender <sender@example.com>", "有效的邮箱")]
        public void Validate_ReportsWhatIsMissing(string server, int port, string account, string expected)
        {
            var setting = new MailServerSetting { Server = server, Port = port, Account = account, Password = "x" };

            Assert.Contains(expected, setting.Validate());
        }

        [Fact]
        public void Validate_CompleteSettings_Passes()
        {
            Assert.Null(new MailServerSetting { Server = "smtp.example.com", Port = 465, Account = "a@example.com", Password = "" }.Validate());
        }
    }
}
