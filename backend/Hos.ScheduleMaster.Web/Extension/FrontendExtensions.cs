using Hos.ScheduleMaster.Web.ConsoleApi;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace Hos.ScheduleMaster.Web.Extension
{
    /// <summary>
    /// Serves the console pages, built from the frontend directory into wwwroot when the master is published
    /// </summary>
    public static class FrontendExtensions
    {
        public static IApplicationBuilder UseFrontendFiles(this IApplicationBuilder app)
        {
            app.UseDefaultFiles();
            return app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = SetCache });
        }

        private static void SetCache(StaticFileResponseContext context)
        {
            //The build puts a hash of the content in the names under /assets, so a new version never reuses a name;
            //everything else, above all index.html, has to be checked on every visit
            bool hashed = context.Context.Request.Path.StartsWithSegments("/assets");
            context.Context.Response.Headers[HeaderNames.CacheControl] = hashed ? "public,max-age=31536000,immutable" : "no-cache";
        }

        /// <summary>
        /// Every address that is neither a file nor an endpoint opens the console, which shows its own page for unknown addresses
        /// </summary>
        public static void MapFrontend(this IEndpointRouteBuilder endpoints)
        {
            endpoints.Map(ConsoleApiController.Prefix + "/{**rest}", context =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return context.Response.WriteAsJsonAsync(new ConsoleResult { Success = false, Message = "没有这个接口" }, ConsoleJson.Options);
            });
            foreach (var prefix in new[] { "api", "static", "plugins", "assets" })
            {
                endpoints.Map(prefix + "/{**rest}", context =>
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                });
            }
            endpoints.MapFallback(async context =>
            {
                var index = context.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider.GetFileInfo("index.html");
                if (index.Exists)
                {
                    context.Response.ContentType = "text/html; charset=utf-8";
                    context.Response.Headers[HeaderNames.CacheControl] = "no-cache";
                    await context.Response.SendFileAsync(index);
                    return;
                }
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("这个 master 里没有控制台页面。开发时请在 frontend 目录运行 npm run dev；发布时请先运行 npm run build。");
            });
        }
    }
}
