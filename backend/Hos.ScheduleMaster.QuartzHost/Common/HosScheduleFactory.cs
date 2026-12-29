using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.HosSchedule;
using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.QuartzHost.Common
{
    public class HosScheduleFactory
    {
        public static async Task<IHosSchedule> GetHosSchedule(ScheduleContext context)
        {
            IHosSchedule result;
            switch ((ScheduleMetaType)context.Schedule.MetaType)
            {
                case ScheduleMetaType.Assembly:
                    {
                        result = new AssemblySchedule();
                        await LoadPluginFile(context.Schedule);
                        break;
                    }
                case ScheduleMetaType.Http:
                    {
                        result = new HttpSchedule();
                        break;
                    }
                default: throw new InvalidOperationException("unknown schedule type.");
            }
            result.Main = context.Schedule;
            result.CustomParams = ConvertParamsJson(context.Schedule.CustomParamsJson);
            result.Keepers = context.Keepers;
            result.Children = context.Children;
            result.CancellationTokenSource = new System.Threading.CancellationTokenSource();
            try
            {
                result.CreateRunnableInstance(context);
                result.RunnableInstance.TaskId = context.Schedule.Id;
                result.RunnableInstance.CancellationToken = result.CancellationTokenSource.Token;
                result.RunnableInstance.Initialize();
            }
            catch
            {
                //It is tried again and again, so the package must not stay loaded
                QuartzManager.Release(result);
                throw;
            }
            return result;
        }

        /// <summary>
        /// Name of the file that records the local package version (the ETag returned by master), kept in the task's package folder
        /// </summary>
        private const string PackageVersionFileName = ".sm_package_version";

        private static async Task LoadPluginFile(ScheduleEntity model)
        {
            var pluginPath = $"{ConfigurationCache.PluginPathPrefix}\\{model.Id}".ToPhysicalPath();
            //Check the pull strategy
            string policy = ConfigurationCache.GetField<string>("Assembly_ImagePullPolicy");
            if (policy == "IfNotPresent" && Directory.Exists(pluginPath))
            {
                return;
            }
            using (var scope = new ScopeDbContext())
            {
                var master = scope.GetDbContext().ServerNodes.FirstOrDefault(x => x.NodeType == "master");
                if (master == null)
                {
                    throw new InvalidOperationException("master not found.");
                }
                var sourcePath = $"{master.AccessProtocol}://{master.Host}/static/downloadpluginfile?pluginname={Uri.EscapeDataString(model.AssemblyName ?? string.Empty)}";

                using var request = new HttpRequestMessage(HttpMethod.Get, sourcePath);
                //If a local package exists, send its version; master returns 304 when the package has not changed, which avoids downloading it again
                var localVersion = ReadLocalPackageVersion(pluginPath);
                if (localVersion != null)
                {
                    request.Headers.IfNoneMatch.Add(localVersion);
                }

                HttpResponseMessage response;
                try
                {
                    var httpClient = scope.GetService<IHttpClientFactory>().CreateClient();
                    response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                }
                catch (Exception ex)
                {
                    LogHelper.Warn($"下载程序包异常，地址：{sourcePath}", model.Id);
                    throw ex.InnerException ?? ex;
                }

                using (response)
                {
                    if (response.StatusCode == HttpStatusCode.NotModified)
                    {
                        LogHelper.Info($"程序包[{model.AssemblyName}]没有变化，使用本地文件。", model.Id);
                        return;
                    }
                    if (!response.IsSuccessStatusCode)
                    {
                        LogHelper.Warn($"下载程序包失败，地址：{sourcePath}，状态码：{(int)response.StatusCode}", model.Id);
                        throw new InvalidOperationException($"download plugin package failed, status code: {(int)response.StatusCode}.");
                    }

                    var token = Guid.NewGuid().ToString("n");
                    var zipPath = $"{ConfigurationCache.PluginPathPrefix}\\{model.Id:n}.{token}.zip".ToPhysicalPath();
                    var stagingPath = $"{pluginPath}.{token}.tmp";
                    try
                    {
                        using (var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write))
                        {
                            await response.Content.CopyToAsync(fs);
                        }
                        //Extract to a temp folder first and replace the old folder only once the package is complete, so leftover dependencies from the old version cannot cause conflicts
                        ZipFile.ExtractToDirectory(zipPath, stagingPath);
                        if (response.Headers.ETag != null)
                        {
                            File.WriteAllText(Path.Combine(stagingPath, PackageVersionFileName), response.Headers.ETag.ToString());
                        }
                        await ReplaceDirectory(stagingPath, pluginPath);
                        LogHelper.Info($"程序包[{model.AssemblyName}]已更新。", model.Id);
                    }
                    finally
                    {
                        TryDelete(zipPath, false);
                        TryDelete(stagingPath, true);
                    }
                }
            }
        }

        private static EntityTagHeaderValue ReadLocalPackageVersion(string pluginPath)
        {
            var versionFile = Path.Combine(pluginPath, PackageVersionFileName);
            if (!File.Exists(versionFile))
            {
                return null;
            }
            return EntityTagHeaderValue.TryParse(File.ReadAllText(versionFile).Trim(), out var etag) ? etag : null;
        }

        /// <summary>
        /// Replace the old folder with the new one, removing every file in the old folder
        /// </summary>
        internal static async Task ReplaceDirectory(string source, string target)
        {
            if (Directory.Exists(target))
            {
                var backup = $"{target}.{Guid.NewGuid():n}.old";
                for (int i = 1; ; i++)
                {
                    try
                    {
                        Directory.Move(target, backup);
                        break;
                    }
                    catch (IOException) when (i < 3)
                    {
                        //A previously unloaded assembly context may not be collected yet and still hold the files; wait for GC and retry
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        await Task.Delay(500 * i);
                    }
                    catch (UnauthorizedAccessException) when (i < 3)
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        await Task.Delay(500 * i);
                    }
                }
                try
                {
                    Directory.Move(source, target);
                }
                catch
                {
                    //Restore the old folder if replacing it with the new one fails
                    Directory.Move(backup, target);
                    throw;
                }
                TryDelete(backup, true);
            }
            else
            {
                Directory.Move(source, target);
            }
        }

        private static void TryDelete(string path, bool isDirectory)
        {
            try
            {
                if (isDirectory)
                {
                    if (Directory.Exists(path)) Directory.Delete(path, true);
                }
                else if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"清理临时文件失败：{path}，{ex.Message}");
            }
        }

        public static Dictionary<string, object> ConvertParamsJson(string source)
        {
            Dictionary<string, object> result = new Dictionary<string, object>();
            try
            {
                List<ScheduleParam> list = Newtonsoft.Json.JsonConvert.DeserializeObject<List<ScheduleParam>>(source);
                foreach (var item in list)
                {
                    result[item.ParamKey] = item.ParamValue;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
            return result;
        }
    }
}
