using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Hos.ScheduleMaster.Web.Extension;

namespace Hos.ScheduleMaster.Web
{
    public class Program
    {
        public static void Main(string[] args)
        {
            Core.Common.ThreadPoolReserve.Set(ThreadPoolReserveCount);
            CreateHostBuilder(args).Build().Run();
        }

        /// <summary>
        /// Enough for about a hundred requests at the same time
        /// </summary>
        private const int ThreadPoolReserveCount = 200;

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder.UseStartup<Startup>();
                    webBuilder.UseUrls("http://*:30000");
                })
                //.UseDefaultServiceProvider(options =>
                //{
                //    options.ValidateScopes = false;
                //})
            ;


    }
}
