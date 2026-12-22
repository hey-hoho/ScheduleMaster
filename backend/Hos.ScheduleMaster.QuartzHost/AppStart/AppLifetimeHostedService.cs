using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;

namespace Hos.ScheduleMaster.QuartzHost.AppStart
{
    public class AppLifetimeHostedService : IHostedService
    {
        private readonly IHostApplicationLifetime _appLifetime;

        private readonly IConfiguration _configuration;

        private readonly IServiceProvider _serviceProvider;

        private readonly ILogger<AppLifetimeHostedService> _logger;

        public AppLifetimeHostedService(
            IHostApplicationLifetime appLifetime,
            IConfiguration configuration,
            IServiceProvider serviceProvider,
            ILogger<AppLifetimeHostedService> logger)
        {
            _appLifetime = appLifetime;
            _configuration = configuration;
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _appLifetime.ApplicationStarted.Register(OnStarted);
            _appLifetime.ApplicationStopping.Register(OnStopping);
            _appLifetime.ApplicationStopped.Register(OnStopped);

            return Task.CompletedTask;
        }

        private void OnStarted()
        {
            _logger.LogInformation("Hosted service OnStarted");
            _logger.LogInformation("task lock provider: {0}", _serviceProvider.GetRequiredService<HosLock.LockSetting>().GetProvider());

            string pluginBasePath = ConfigurationCache.PluginPathPrefix.ToPhysicalPath();
            if (!System.IO.Directory.Exists(pluginBasePath))
            {
                System.IO.Directory.CreateDirectory(pluginBasePath);
            }

            //Load the global cache
            ConfigurationCache.Reload();
            //Initialize the log manager
            Core.Log.LogManager.Init();
            //Check whether to register the node automatically from the config file
            if (AppCommandResolver.IsAutoRegister())
            {
                _logger.LogInformation("enabled auto register...");
                //Set the node info
                ConfigurationCache.SetNode(_configuration);
                //Initialize Quartz
                Common.QuartzManager.InitScheduler().Wait();
                //Initialize the delay queue container
                DelayedTask.DelayPlanManager.Init();
            }
        }

        private void OnStopping()
        {
            _logger.LogInformation("Hosted service OnStopping");

            Common.QuartzManager.Shutdown(true).Wait();
            DelayedTask.DelayPlanManager.Clear();
            Core.Log.LogManager.Shutdown();
        }

        private void OnStopped()
        {
            _logger.LogInformation("Hosted service OnStopped");
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Hosted service StopAsync");
            return Task.CompletedTask;
        }
    }
}
