using FluentScheduler;
using Hos.ScheduleMaster.Core;

namespace Hos.ScheduleMaster.Web.AppStart
{
    public class SystemSchedulerRegistry : Registry
    {
        public SystemSchedulerRegistry()
        {
            NonReentrantAsDefault();

            //对运行节点每分钟一次心跳监测
            Schedule<WorkerCheckJob>().ToRunEvery(1).Minutes();

            //按保留天数自动清理日志和运行记录，启动时先执行一次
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
        /// 执行计划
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
