using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Filters;
using Hos.ScheduleMaster.QuartzHost.HosLock;
using Hos.ScheduleMaster.QuartzHost.Lease;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hos.ScheduleMaster.QuartzHost
{
    public class Startup
    {
        public Startup(IConfiguration configuration)
        {
            Configuration = configuration;
        }

        public IConfiguration Configuration { get; }

        // This method gets called by the runtime. Use this method to add services to the container.
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddControllersWithViews(config =>
            {
                //Add global filters
                config.Filters.Add(typeof(ApiValidationFilter));
                config.Filters.Add(typeof(GlobalExceptionFilter));
            });
            services.AddHealthChecks().AddCheck<Lease.LeaseHealthCheck>("lease", tags: new[] { "ready" });
            services.AddHttpClient();

            Configuration.GetSection("NodeSetting").Get<NodeSetting>()?.Validate();
            services.AddScheduleMasterDb(Configuration);
            //Lease on the node name
            services.AddNodeLease(Configuration);
            //Task lock: database or Redis, from LockSetting
            services.AddHosLock(Configuration);
            services.AddTransient<Core.Interface.IScheduleService, Core.Services.ScheduleService>();
            services.AddSingleton<Common.RunStatistics>();
            services.AddScoped<Common.RunTracer>();
            //Triggers next tasks on other workers
            services.AddTransient<Core.Services.RemoteCaller.ScheduleServiceClient>();

            services.AddHostedService<AppStart.AppLifetimeHostedService>();
            services.AddHostedService<AppStart.ConfigurationRefreshService>();
            services.AddHostedService<AppStart.DelayedTaskConsumerService>();
            services.AddHostedService<AppStart.DelayedTaskCountService>();
            services.AddHostedService<AppStart.RunStatisticsService>();
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }

            //app.UseHttpsRedirection();

            app.UseDefaultFiles();
            app.UseStaticFiles();

            app.UseRouting();

            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
                //The process is alive
                endpoints.MapHealthChecks("/health", new HealthCheckOptions { Predicate = x => !x.Tags.Contains("ready") });
                //It holds the node and can take requests from the master
                endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = x => x.Tags.Contains("ready") });
            });

            ConfigurationCache.RootServiceProvider = app.ApplicationServices;

        }

    }
}
