namespace Hos.ScheduleMaster.QuartzHost.AppStart
{
    public abstract class BackgroundTimerHostedService : IHostedService, IDisposable
    {
        private readonly Timer _timer;
        private readonly TimeSpan _period;
        protected readonly ILogger Logger;

        protected BackgroundTimerHostedService(TimeSpan period, ILogger logger)
        {
            Logger = logger;
            _period = period;
            _timer = new Timer(Execute, null, Timeout.Infinite, 0);
        }

        public void Execute(object state = null)
        {
            //The hosted service starts before Startup.Configure, when the root container is not ready yet, so skip this run;
            //AppLifetimeHostedService does a full initialization once the app has started
            if (Core.ConfigurationCache.RootServiceProvider == null) return;
            try
            {
                //Logger.LogInformation("Begin execute service");
                ExecuteAsync().Wait();
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Execute exception");
            }
            finally
            {
                //Logger.LogInformation("Execute finished");
            }
        }

        protected abstract Task ExecuteAsync();

        /// <summary>
        /// How long to wait before the first run; random, so that the nodes do not all ask the database at the same time
        /// </summary>
        protected virtual TimeSpan FirstDelay => TimeSpan.FromSeconds(Random.Shared.Next(10));

        public virtual void Dispose()
        {
            _timer?.Dispose();
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            //Logger.LogInformation("Service is starting.");
            _timer.Change(FirstDelay, _period);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            //Logger.LogInformation("Service is stopping.");

            _timer?.Change(Timeout.Infinite, 0);

            return Task.CompletedTask;
        }
    }

    public class ConfigurationRefreshService : BackgroundTimerHostedService
    {
        ILogger<ConfigurationRefreshService> _logger;
        public ConfigurationRefreshService(ILogger<ConfigurationRefreshService> logger) : base(TimeSpan.FromMinutes(10), logger)
        {
            _logger = logger;
        }

        protected override Task ExecuteAsync()
        {
            Core.ConfigurationCache.Reload();
            _logger.LogInformation($"ConfigurationRefresh Finished.");
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Writes the number of runs, which the home page shows, every few seconds
    /// </summary>
    public class RunStatisticsService : BackgroundTimerHostedService
    {
        private readonly Common.RunStatistics _statistics;

        public RunStatisticsService(Common.RunStatistics statistics, ILogger<RunStatisticsService> logger) : base(TimeSpan.FromSeconds(3), logger)
        {
            _statistics = statistics;
        }

        protected override TimeSpan FirstDelay => TimeSpan.FromSeconds(Random.Shared.Next(3));

        protected override Task ExecuteAsync() => _statistics.Flush(false);
    }

    public class DelayedTaskConsumerService : BackgroundTimerHostedService
    {
        ILogger<DelayedTaskConsumerService> _logger;
        public DelayedTaskConsumerService(ILogger<DelayedTaskConsumerService> logger) : base(TimeSpan.FromSeconds(1), logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Tasks may have come due while the node was down
        /// </summary>
        protected override TimeSpan FirstDelay => TimeSpan.Zero;

        protected override Task ExecuteAsync() => DelayedTask.DelayPlanManager.Poll();
    }
}
