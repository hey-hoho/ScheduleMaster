using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Microsoft.AspNetCore.Mvc;

namespace Hos.ScheduleMaster.Web.Controllers
{
    /// <summary>
    /// Files that the workers download
    /// </summary>
    [Route("static")]
    public class StaticController : ControllerBase
    {
        /// <summary>
        /// Download the plugin package
        /// </summary>
        /// <param name="pluginName"></param>
        /// <returns></returns>
        [HttpGet("downloadpluginfile"), HttpHead("downloadpluginfile")]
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
