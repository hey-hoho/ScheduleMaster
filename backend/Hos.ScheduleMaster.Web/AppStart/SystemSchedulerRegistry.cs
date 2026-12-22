using FluentScheduler;
using Hos.ScheduleMaster.Core;

namespace Hos.ScheduleMaster.Web.AppStart
{
    public class SystemSchedulerRegistry : Registry
    {
        public SystemSchedulerRegistry()
        {
            NonReentrantAsDefault();

            //Check worker node heartbeats once a minute
            Schedule<WorkerCheckJob>().ToRunEvery(1).Minutes();

            //Clean up logs and run records by retention days; run once at startup
            Schedule<DataCleanJob>().ToRunNow().AndEvery(1).Hours();
        }
    }

    internal class DataCleanJob : IJob
    {
        public void Execute()
        {
            using (var scope = ConfigurationCache.RootServiceProvider.CreateScope())
            {
                var service = scope.ServiceProvider.GetService<Core.Interface.ISystemService>();
                var provider = new AutowiredServiceProvider();
                provider.PropertyActivate(service, scope.ServiceProvider);
                var (logs, traces) = service.CleanExpiredData();
                if (logs > 0 || traces > 0)
                {
                    Core.Log.LogHelper.Info($"自动清理过期数据：系统日志{logs}条，运行记录{traces}条。");
                }
            }
        }
    }

    internal class WorkerCheckJob : IJob
    {
        /// <summary>
        /// Run the job
        /// </summary>
        public void Execute()
        {
            using (var scope = ConfigurationCache.RootServiceProvider.CreateScope())
            {
                var service = scope.ServiceProvider.GetService<Core.Interface.INodeService>();
                var provider = new AutowiredServiceProvider();
                provider.PropertyActivate(service, scope.ServiceProvider);
                service.WorkerHealthCheck();
            }
        }
    }
}
