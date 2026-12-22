using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Hos.ScheduleMaster.QuartzHost.HosLock
{
    public static class HosLockServiceCollectionExtensions
    {
        /// <summary>
        /// Register the task lock chosen by LockSetting:Provider in appsettings.json (default: database)
        /// </summary>
        public static LockSetting AddHosLock(this IServiceCollection services, IConfiguration configuration)
        {
            var setting = configuration.GetSection(LockSetting.SectionName).Get<LockSetting>() ?? new LockSetting();
            setting.Redis ??= new RedisLockSetting();
            setting.Validate();
            services.AddSingleton(setting);

            if (setting.GetProvider() == LockProvider.Redis)
            {
                services.AddSingleton<IConnectionMultiplexer>(_ =>
                {
                    var options = ConfigurationOptions.Parse(setting.Redis.ConnectionString);
                    //Start even if Redis is down for now; the lock calls fail until it is back
                    options.AbortOnConnectFail = false;
                    return ConnectionMultiplexer.Connect(options);
                });
                services.AddTransient<IHosLock, RedisLock>();
            }
            else
            {
                services.AddTransient<IHosLock, DatabaseLock>();
            }
            return setting;
        }
    }
}
