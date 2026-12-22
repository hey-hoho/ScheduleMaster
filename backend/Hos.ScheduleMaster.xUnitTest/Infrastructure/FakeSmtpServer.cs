using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Hos.ScheduleMaster.xUnitTest.Infrastructure
{
    /// <summary>
    /// Just enough of an SMTP server on 127.0.0.1 for MailKit to sign in and send: EHLO, AUTH PLAIN/LOGIN, MAIL, RCPT, DATA, QUIT.
    /// No TLS, so MailKit sends in plain text.
    /// </summary>
    public sealed class FakeSmtpServer : IDisposable
    {
        private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();

        public FakeSmtpServer()
        {
            _listener.Start();
            _ = Task.Run(AcceptLoop);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <summary>
        /// The only account and password it accepts
        /// </summary>
        public string Account { get; set; } = "sender@example.com";
        public string Password { get; set; } = "secret";

        /// <summary>
        /// Recipients refused with 550
        /// </summary>
        public HashSet<string> RejectedRecipients { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Whether EHLO offers AUTH
        /// </summary>
        public bool OfferAuth { get; set; } = true;

        public List<ReceivedMail> Received { get; } = new List<ReceivedMail>();

        public List<(string Account, string Password)> SignIns { get; } = new List<(string, string)>();

        public class ReceivedMail
        {
            public string From { get; set; }
            public List<string> To { get; } = new List<string>();
            public string Data { get; set; }
        }

        private async Task AcceptLoop()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
                catch { return; }
                _ = Task.Run(() => Serve(client));
            }
        }

        private async Task Serve(TcpClient client)
        {
            using (client)
            using (var stream = client.GetStream())
            using (var reader = new StreamReader(stream, new UTF8Encoding(false)))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true })
            {
                try
                {
                    await writer.WriteLineAsync("220 fake.smtp ESMTP ready");
                    ReceivedMail mail = null;
                    bool signedIn = false;
                    string line;
                    while ((line = await reader.ReadLineAsync()) != null)
                    {
                        string verb = line.Split(' ')[0].ToUpperInvariant();
                        switch (verb)
                        {
                            case "EHLO":
                                await writer.WriteLineAsync("250-fake.smtp");
                                if (OfferAuth) await writer.WriteLineAsync("250-AUTH PLAIN LOGIN");
                                await writer.WriteLineAsync("250 8BITMIME");
                                break;
                            case "HELO":
                                await writer.WriteLineAsync("250 fake.smtp");
                                break;
                            case "AUTH":
                                signedIn = await Authenticate(line, reader, writer);
                                break;
                            case "MAIL":
                                if (OfferAuth && !signedIn)
                                {
                                    await writer.WriteLineAsync("530 5.7.0 Authentication required");
                                    break;
                                }
                                mail = new ReceivedMail { From = Address(line) };
                                await writer.WriteLineAsync("250 2.1.0 OK");
                                break;
                            case "RCPT":
                                string to = Address(line);
                                if (RejectedRecipients.Contains(to))
                                {
                                    await writer.WriteLineAsync("550 5.1.1 No such user");
                                    break;
                                }
                                mail?.To.Add(to);
                                await writer.WriteLineAsync("250 2.1.5 OK");
                                break;
                            case "DATA":
                                await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                                var data = new StringBuilder();
                                string dataLine;
                                while ((dataLine = await reader.ReadLineAsync()) != null && dataLine != ".")
                                {
                                    data.AppendLine(dataLine.StartsWith("..") ? dataLine.Substring(1) : dataLine);
                                }
                                mail.Data = data.ToString();
                                lock (Received) Received.Add(mail);
                                await writer.WriteLineAsync("250 2.0.0 Queued");
                                break;
                            case "QUIT":
                                await writer.WriteLineAsync("221 2.0.0 Bye");
                                return;
                            case "RSET":
                            case "NOOP":
                                await writer.WriteLineAsync("250 2.0.0 OK");
                                break;
                            default:
                                await writer.WriteLineAsync("502 5.5.2 Command not recognized");
                                break;
                        }
                    }
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            }
        }

        private async Task<bool> Authenticate(string line, StreamReader reader, StreamWriter writer)
        {
            var parts = line.Split(' ');
            string mechanism = parts.Length > 1 ? parts[1].ToUpperInvariant() : "";
            string account, password;
            if (mechanism == "PLAIN")
            {
                string response = parts.Length > 2 ? parts[2] : null;
                if (response == null)
                {
                    await writer.WriteLineAsync("334 ");
                    response = await reader.ReadLineAsync();
                }
                var fields = Encoding.UTF8.GetString(Convert.FromBase64String(response)).Split('\0');
                account = fields[1];
                password = fields[2];
            }
            else if (mechanism == "LOGIN")
            {
                await writer.WriteLineAsync("334 " + Convert.ToBase64String(Encoding.ASCII.GetBytes("Username:")));
                account = Encoding.UTF8.GetString(Convert.FromBase64String(await reader.ReadLineAsync()));
                await writer.WriteLineAsync("334 " + Convert.ToBase64String(Encoding.ASCII.GetBytes("Password:")));
                password = Encoding.UTF8.GetString(Convert.FromBase64String(await reader.ReadLineAsync()));
            }
            else
            {
                await writer.WriteLineAsync("504 5.5.4 Unrecognized authentication type");
                return false;
            }
            lock (SignIns) SignIns.Add((account, password));
            if (account == Account && password == Password)
            {
                await writer.WriteLineAsync("235 2.7.0 Authentication successful");
                return true;
            }
            await writer.WriteLineAsync("535 5.7.8 Authentication credentials invalid");
            return false;
        }

        private static string Address(string line)
        {
            int start = line.IndexOf('<'), end = line.IndexOf('>');
            return start >= 0 && end > start ? line.Substring(start + 1, end - start - 1) : "";
        }

        /// <summary>
        /// A port with nothing listening on it
        /// </summary>
        public static int FreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
        }
    }
}
