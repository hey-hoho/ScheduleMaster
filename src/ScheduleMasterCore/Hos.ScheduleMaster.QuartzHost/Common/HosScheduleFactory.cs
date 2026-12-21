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
            result.CreateRunnableInstance(context);
            result.RunnableInstance.TaskId = context.Schedule.Id;
            result.RunnableInstance.CancellationToken = result.CancellationTokenSource.Token;
            result.RunnableInstance.Initialize();
            return result;
        }

        /// <summary>
        /// 记录本地程序包版本（master返回的ETag）的文件名，存放在任务的程序包目录中
        /// </summary>
        private const string PackageVersionFileName = ".sm_package_version";

        private static async Task LoadPluginFile(ScheduleEntity model)
        {
            var pluginPath = $"{ConfigurationCache.PluginPathPrefix}\\{model.Id}".ToPhysicalPath();
            //看一下拉取策略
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
                //本地已有程序包时带上版本号，master上的程序包没有变化会返回304，避免重复下载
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
                        //先解压到临时目录，确认程序包完整后再整体替换旧目录，避免旧版本残留的依赖文件引起冲突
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
        /// 用新目录替换旧目录，旧目录中的文件全部清除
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
                        //之前卸载的程序集上下文可能还没有被回收，文件仍被占用，等待GC后重试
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
                    //新目录替换失败时还原旧目录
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
