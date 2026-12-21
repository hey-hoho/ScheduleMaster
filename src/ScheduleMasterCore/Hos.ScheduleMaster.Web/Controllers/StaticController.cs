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
    /// 一些公共的静态页面
    /// </summary>
    public class StaticController : Controller
    {
        /// <summary>
        /// 404页面
        /// </summary>
        /// <returns></returns>
        public ActionResult Page404()
        {
            return View();
        }

        /// <summary>
        /// 下载插件包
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
            //worker根据ETag判断程序包是否有更新，没有变化时返回304
            var etag = new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}\"");
            return PhysicalFile(file.FullName, "application/octet-stream", $"{pluginName}.zip", file.LastWriteTimeUtc, etag);
        }
    }
}