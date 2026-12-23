using FluentScheduler;
using Hos.ScheduleMaster.Core;

namespace Hos.ScheduleMaster.Web.AppStart
{
    public class SystemSchedulerRegistry : Registry
    {
        public SystemSchedulerRegistry()
        {
            NonReentrantAsDefault();

            //Watch the heartbeats of the workers
            Schedule<NodeCheckJob>().ToRunNow().AndEvery(Core.Services.NodeMonitor.CheckSeconds).Seconds();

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

    internal class NodeCheckJob : IJob
    {
        private static bool _failed;

        public void Execute()
        {
            try
            {
                using (var scope = new ScopeDbContext())
                {
                    scope.GetService<Core.Services.NodeMonitor>().Check(scope.GetDbContext());
                }
                _failed = false;
            }
            catch (Exception ex)
            {
                //This runs every few seconds, so say it once when the database is down
                if (!_failed) Core.Log.LogHelper.Error("读取节点心跳失败", ex);
                _failed = true;
            }
        }
    }
}
