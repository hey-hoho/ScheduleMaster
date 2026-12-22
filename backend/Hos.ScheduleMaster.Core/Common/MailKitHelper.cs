using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Text;

namespace Hos.ScheduleMaster.Core.Common
{
    /// <summary>
    /// The SMTP server and sender account used to send email
    /// </summary>
    public class MailServerSetting
    {
        public string Server { get; set; }

        public int Port { get; set; }

        public string Account { get; set; }

        public string Password { get; set; }

        /// <summary>
        /// The settings saved in the system configuration
        /// </summary>
        public static MailServerSetting FromConfiguration()
        {
            return new MailServerSetting
            {
                Server = ConfigurationCache.GetField<string>(ConfigurationCache.Email_SmtpServer),
                Port = ConfigurationCache.GetField<int>(ConfigurationCache.Email_SmtpPort),
                Account = ConfigurationCache.GetField<string>(ConfigurationCache.Email_FromAccount),
                Password = ConfigurationCache.GetField<string>(ConfigurationCache.Email_FromAccountPwd)
            };
        }

        /// <summary>
        /// What is missing or wrong before a connection is tried, or null if nothing is
        /// </summary>
        public string Validate()
        {
            if (string.IsNullOrWhiteSpace(Server)) return "请填写邮件服务器";
            if (Port < 1 || Port > 65535) return "请填写正确的邮件服务器端口（1-65535）";
            if (string.IsNullOrWhiteSpace(Account)) return "请填写发件人账号";
            if (!IsEmailAddress(Account)) return "发件人账号不是有效的邮箱地址";
            return null;
        }

        /// <summary>
        /// A plain address such as ops@example.com: MimeKit alone also accepts "ops" or "Ops &lt;ops@example.com&gt;"
        /// </summary>
        public static bool IsEmailAddress(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            value = value.Trim();
            return MailboxAddress.TryParse(value, out var mailbox)
                && mailbox.Address == value
                && !string.IsNullOrEmpty(mailbox.LocalPart)
                && !string.IsNullOrEmpty(mailbox.Domain);
        }
    }

    public class MailKitHelper
    {
        /// <summary>
        /// How long each step with the SMTP server (connect, sign in, send) may take
        /// </summary>
        public const int TimeoutMilliseconds = 10 * 1000;

        /// <summary>
        ///Send an email with the saved settings
        /// </summary>
        /// <param name="toAddressList">Recipients</param>
        /// <param name="title">Subject</param>
        /// <param name="content">Body</param>
        /// <param name="attachments">Attachments</param>
        /// <returns></returns>
        public static void SendMail(List<KeyValuePair<string, string>> toAddressList, string title, string content, List<KeyValuePair<string, byte[]>> attachments = null)
        {
            SendMail(MailServerSetting.FromConfiguration(), toAddressList, title, content, attachments);
        }

        /// <summary>
        ///Send an email with the given settings
        /// </summary>
        public static void SendMail(MailServerSetting setting, List<KeyValuePair<string, string>> toAddressList, string title, string content, List<KeyValuePair<string, byte[]>> attachments = null)
        {
            var mailMessage = new MimeMessage();
            var fromMailAddress = new MailboxAddress("ScheduleMaster", setting.Account);
            mailMessage.From.Add(fromMailAddress);
            var toMailAddress = toAddressList.Select(x => new MailboxAddress(x.Key, x.Value));
            mailMessage.To.AddRange(toMailAddress);

            var bodyBuilder = new BodyBuilder() { HtmlBody = content };
            if (attachments != null)
            {
                foreach (var item in attachments)
                {
                    bodyBuilder.Attachments.Add(item.Key, item.Value);
                }
            }
            mailMessage.Body = bodyBuilder.ToMessageBody();
            mailMessage.Subject = title;
            using (var smtpClient = new SmtpClient())
            {
                smtpClient.Timeout = TimeoutMilliseconds;
                smtpClient.Connect(setting.Server, setting.Port, SecureSocketOptions.Auto);//Connect to the remote SMTP server
                smtpClient.Authenticate(setting.Account, setting.Password);
                smtpClient.Send(mailMessage);//Send the email
                smtpClient.Disconnect(true);
            }
        }

        /// <summary>
        /// Explain why sending failed, in terms of the settings to check
        /// </summary>
        public static string DescribeError(Exception ex)
        {
            switch (ex)
            {
                case AuthenticationException:
                    return $"登录邮件服务器失败，请检查发件人账号和密码（有的邮箱要用授权码代替登录密码）：{ex.Message}";
                case NotSupportedException when ex.Message.Contains("authentication", StringComparison.OrdinalIgnoreCase):
                    return $"邮件服务器不支持账号登录，请检查服务器和端口：{ex.Message}";
                case SslHandshakeException:
                    return $"与邮件服务器建立加密连接失败，请检查端口（通常SSL为465，STARTTLS为587）：{ex.Message}";
                case SmtpCommandException command:
                    return $"邮件服务器拒绝发送（{(int)command.StatusCode}），请检查发件人账号和收件人地址：{ex.Message}";
                case SmtpProtocolException:
                    return $"邮件服务器的响应无法识别，请检查服务器和端口：{ex.Message}";
                case SocketException:
                case TimeoutException:
                case OperationCanceledException:
                case ServiceNotConnectedException:
                    return $"连接邮件服务器失败，请检查服务器地址、端口和网络：{ex.Message}";
                default:
                    return $"发送失败：{ex.Message}";
            }
        }
    }
}
