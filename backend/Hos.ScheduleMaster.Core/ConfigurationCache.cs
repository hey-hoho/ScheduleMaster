using Microsoft.Extensions.Configuration;
using System.Collections.Concurrent;

namespace Hos.ScheduleMaster.Core
{
    public static class ConfigurationCache
    {
        public const string PluginPathPrefix = "\\wwwroot\\plugins";

        public static DbConnector DbConnector { get; set; }

        public static NodeSetting NodeSetting { get; private set; }

        public static IServiceProvider RootServiceProvider { get; set; }

        private static ConcurrentDictionary<string, string> _cacheContainer;

        static ConfigurationCache()
        {
            //Start with a capacity of 100 to avoid frequent resizing as configs grow; 100 is enough in practice
            //Concurrency level 1 means only one thread updates at a time
            _cacheContainer = new ConcurrentDictionary<string, string>(1, 100);
        }

        /// <summary>
        /// Node configuration
        /// </summary>
        /// <param name="configuration"></param>
        public static void SetNode(IConfiguration configuration)
        {
            NodeSetting = configuration.GetSection("NodeSetting").Get<NodeSetting>();

            string identity = AppCommandResolver.GetCommandLineArgsValue("identity");
            if (!string.IsNullOrEmpty(identity))
            {
                NodeSetting.IdentityName = identity;
            }
            string protocol = AppCommandResolver.GetCommandLineArgsValue("protocol");
            if (!string.IsNullOrEmpty(protocol))
            {
                NodeSetting.Protocol = protocol;
            }
            string ip = AppCommandResolver.GetCommandLineArgsValue("ip");
            if (!string.IsNullOrEmpty(ip))
            {
                NodeSetting.IP = ip;
            }
            string port = AppCommandResolver.GetCommandLineArgsValue("port");
            if (!string.IsNullOrEmpty(port))
            {
                NodeSetting.Port = Convert.ToInt32(port);
            }
            string priority = AppCommandResolver.GetCommandLineArgsValue("priority");
            if (!string.IsNullOrEmpty(priority))
            {
                NodeSetting.Priority = Convert.ToInt32(priority);
            }
            string maxConcurrency = AppCommandResolver.GetCommandLineArgsValue("maxc");
            if (!string.IsNullOrEmpty(maxConcurrency))
            {
                NodeSetting.MaxConcurrency = Convert.ToInt32(maxConcurrency);
            }
            NodeSetting.MachineName = Environment.MachineName;
        }

        /// <summary>
        /// Node configuration
        /// </summary>
        /// <param name="model"></param>
        public static void SetNode(Models.ServerNodeEntity model)
        {
            if (model == null) return;
            NodeSetting = new NodeSetting();
            NodeSetting.IdentityName = model.NodeName;
            NodeSetting.Role = model.NodeType;
            NodeSetting.Protocol = model.AccessProtocol;
            NodeSetting.IP = model.Host.Split(':')[0];
            NodeSetting.Port = Convert.ToInt32(model.Host.Split(':')[1]);
            NodeSetting.Priority = model.Priority;
            NodeSetting.MachineName = model.MachineName;
            NodeSetting.MaxConcurrency = model.MaxConcurrency;
        }

        public static void Reload()
        {
            using (var scope = new ScopeDbContext())
            {
                var configList = scope.GetDbContext().SystemConfigs.ToList();
                foreach (var item in configList)
                {
                    _cacheContainer[item.Key] = item.Value;
                }
            }
        }

        public static T GetField<T>(string key)
        {
            if (_cacheContainer == null)
            {
                Reload();
            }
            if (!_cacheContainer.ContainsKey(key))
            {
                return default(T);
            }
            string value = _cacheContainer[key];
            try
            {
                return (T)Convert.ChangeType(value, typeof(T));
            }
            catch (Exception)
            {
                return default(T);
            }
        }

        #region Config keys

        #region Email

        public const string Email_SmtpServer = "Email_SmtpServer";

        public const string Email_SmtpPort = "Email_SmtpPort";

        public const string Email_FromAccount = "Email_FromAccount";

        public const string Email_FromAccountPwd = "Email_FromAccountPwd";

        #endregion

        #endregion

    }

    public class AppCommandResolver
    {
        private static List<string> CommandLineArgs = Environment.GetCommandLineArgs().ToList();

        /// <summary>
        /// Whether a worker that registers for the first time starts to take tasks right away; if not, it stays idle until an administrator enables it
        /// </summary>
        /// <returns></returns>
        public static bool IsAutoRegister()
        {
            //Read the environment variable first
            string option = Environment.GetEnvironmentVariable("SMCORE_AUTOR");
            //Then check whether it is also set in the command-line arguments
            string cmdArg = GetCommandLineArgsValue("autor");
            if (!string.IsNullOrEmpty(cmdArg))
            {
                option = cmdArg;
            }
            return option != "false";
        }

        /// <summary>
        /// Get a command-line argument value
        /// </summary>
        /// <param name="key"></param>
        /// <returns></returns>
        public static string GetCommandLineArgsValue(string key)
        {
            string cmdArg = CommandLineArgs.FirstOrDefault(x => x.StartsWith($"--{key}="));
            if (!string.IsNullOrEmpty(cmdArg))
            {
                return cmdArg.Split('=')[1];
            }
            return string.Empty;
        }
    }

    public class NodeSetting
    {
        public string IdentityName { get; set; }

        public string Role { get; set; }

        public string Protocol { get; set; }

        public string IP { get; set; }

        private string _machineName;
        public string MachineName
        {
            get { return _machineName; }
            set { if (string.IsNullOrEmpty(value)) { _machineName = Environment.MachineName; } else { _machineName = value; } }
        }

        public int Port { get; set; }

        public int Priority { get; set; }

        public int MaxConcurrency { get; set; }

        /// <summary>
        /// Seconds that a planned run may start late. After that it is skipped and recorded as missed.
        /// </summary>
        public int MaxLateSeconds { get; set; } = 60;

        /// <summary>
        /// Callbacks of delayed tasks that a node makes at the same time
        /// </summary>
        public int MaxDelayedCallbacks { get; set; } = 100;

        /// <summary>
        /// Check the settings when the program starts, so a mistake stops it at once
        /// </summary>
        public void Validate()
        {
            if (MaxLateSeconds < 1)
            {
                throw new InvalidOperationException("NodeSetting:MaxLateSeconds must be at least 1.");
            }
            if (MaxDelayedCallbacks < 1)
            {
                throw new InvalidOperationException("NodeSetting:MaxDelayedCallbacks must be at least 1.");
            }
        }
    }

    public class DbConnector
    {
        public DbProvider Provider { get; set; }

        public string ConnectionString { get; set; }

        /// <summary>
        /// Database version
        /// </summary>
        public string Version { get; set; }
    }

    public enum DbProvider
    {
        MySQL,
        SQLServer,
        PostgreSQL,
        Oracle
    }
}
