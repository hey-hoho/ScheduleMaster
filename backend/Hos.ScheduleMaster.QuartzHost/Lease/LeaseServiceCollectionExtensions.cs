using Hos.ScheduleMaster.Core.Models;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Hos.ScheduleMaster.QuartzHost.Lease
{
    public static class LeaseServiceCollectionExtensions
    {
        public static LeaseSetting AddNodeLease(this IServiceCollection services, IConfiguration configuration)
        {
            var setting = configuration.GetSection(LeaseSetting.SectionName).Get<LeaseSetting>() ?? new LeaseSetting();
            setting.Validate();
            services.AddSingleton(setting);
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<Func<SmDbContext>>(() => new SmDbContext());
            services.AddSingleton<NodeLease>();
            services.AddSingleton<Common.ScheduleReconciler>();
            services.AddSingleton<NodeLifecycle>();
            return setting;
        }
    }

    /// <summary>
    /// Whether the worker holds its node, for a readiness probe
    /// </summary>
    public class LeaseHealthCheck : IHealthCheck
    {
        private readonly NodeLease _lease;

        public LeaseHealthCheck(NodeLease lease)
        {
            _lease = lease;
        }

        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_lease.IsValid ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
        }
    }
}
