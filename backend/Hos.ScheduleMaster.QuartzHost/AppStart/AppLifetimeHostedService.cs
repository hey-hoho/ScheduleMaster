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

        private readonly Lease.NodeLifecycle _lifecycle;

        public AppLifetimeHostedService(
            IHostApplicationLifetime appLifetime,
            IConfiguration configuration,
            IServiceProvider serviceProvider,
            ILogger<AppLifetimeHostedService> logger,
            Lease.NodeLifecycle lifecycle)
        {
            _appLifetime = appLifetime;
            _configuration = configuration;
            _serviceProvider = serviceProvider;
            _logger = logger;
            _lifecycle = lifecycle;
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

            //Set the node info
            ConfigurationCache.SetNode(_configuration);
            //Initialize the log manager
            Core.Log.LogManager.Init();
            //Join as a node; from here on NodeLifecycle starts and stops the scheduling
            _lifecycle.Start();
        }

        private void OnStopping()
        {
            _logger.LogInformation("Hosted service OnStopping");

            _lifecycle.Stop().Wait();
            try
            {
                _serviceProvider.GetRequiredService<Common.RunStatistics>().Flush().Wait();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "the number of the last runs was not saved");
            }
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
