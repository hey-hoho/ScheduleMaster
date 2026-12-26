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

    /// <summary>
    /// Counts the waiting delayed tasks for the home page of the worker
    /// </summary>
    public class DelayedTaskCountService : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

        private readonly ILogger<DelayedTaskCountService> _logger;

        public DelayedTaskCountService(ILogger<DelayedTaskCountService> logger)
        {
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (true)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                //The node has not joined yet, or is cut off
                var interval = TimeSpan.FromSeconds(1);
                if (Core.ConfigurationCache.RootServiceProvider != null)
                {
                    try
                    {
                        if (await DelayedTask.DelayPlanManager.CountWaiting(stoppingToken)) interval = Interval;
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        interval = Interval;
                        _logger.LogWarning("cannot count the delayed tasks: {Message}", (ex.InnerException ?? ex).Message);
                    }
                }
                //The database does not spend more than a small part of its time on this
                var pause = watch.Elapsed * 20;
                await Task.Delay(pause > interval ? pause : interval, stoppingToken);
            }
        }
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

        protected override Task ExecuteAsync() => DelayedTask.DelayPlanManager.Work();
    }
}
