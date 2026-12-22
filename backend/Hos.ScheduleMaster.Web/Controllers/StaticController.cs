using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.Controllers
{
    /// <summary>
    /// Some common static pages
    /// </summary>
    public class StaticController : Controller
    {
        /// <summary>
        /// 404 page
        /// </summary>
        /// <returns></returns>
        public ActionResult Page404()
        {
            return View();
        }

        /// <summary>
        /// Download the plugin package
        /// </summary>
        /// <param name="pluginName"></param>
        /// <returns></returns>
        public IActionResult DownloadPluginFile(string pluginName)
        {
            if (!PluginPackage.IsValidName(pluginName))
            {
                return NotFound();
            }
            var file = new FileInfo($"{ConfigurationCache.PluginPathPrefix}\\{pluginName}.zip".ToPhysicalPath());
            if (!file.Exists)
            {
                return NotFound();
            }
            //The worker uses the ETag to check whether the package has changed; return 304 when unchanged
            var etag = new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}\"");
            return PhysicalFile(file.FullName, "application/octet-stream", $"{pluginName}.zip", file.LastWriteTimeUtc, etag);
        }
    }
}