using System.Text.Json;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Services.RemoteCaller;
using Hos.ScheduleMaster.QuartzHost.HosSchedule;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace Hos.ScheduleMaster.QuartzHost.Common
{
    /// <summary>
    /// Runs the tasks that follow a successful run: here if this node has the task, otherwise on one of the nodes it is assigned to
    /// </summary>
    public static class NextTasks
    {
        public static async Task Trigger(IScheduler scheduler, IHosSchedule schedule, object result)
        {
            var trigger = new RunTrigger(ScheduleTriggerType.Task, schedule.Main.Title, schedule.Main.Id);
            foreach (var (id, title) in schedule.Children)
            {
                try
                {
                    var key = new JobKey(id.ToString());
                    if (await scheduler.CheckExists(key))
                    {
                        await scheduler.TriggerJob(key, QuartzManager.RunData(trigger, result));
                        continue;
                    }
                    string problem = await TriggerElsewhere(id, title, result, trigger);
                    if (problem != null) LogHelper.Warn($"后置任务[{title}]没有正常触发：{problem}。", schedule.Main.Id);
                }
                catch (Exception ex)
                {
                    LogHelper.Error($"触发后置任务[{title}]失败", ex, schedule.Main.Id);
                }
            }
        }

        /// <returns>Why the task does not run, null if it does</returns>
        private static async Task<string> TriggerElsewhere(Guid id, string title, object result, RunTrigger trigger)
        {
            using var scope = new ScopeDbContext();
            var db = scope.GetDbContext();
            if (!await db.Schedules.AnyAsync(x => x.Id == id && x.Status == (int)ScheduleStatus.Running)) return "它不在运行状态";
            string me = ConfigurationCache.NodeSetting.IdentityName;
            var nodes = await db.ServerNodes.AsNoTracking()
                .Where(x => x.NodeType == "worker" && x.NodeName != me && x.InstanceId != null && x.Status == (int)NodeState.Running && x.DesiredState == (int)NodeState.Running
                    && db.ScheduleExecutors.Any(e => e.ScheduleId == id && e.WorkerName == x.NodeName))
                //A node that crashed still looks as if it was running, so try those that were last heard of later
                .OrderByDescending(x => x.LastUpdateTime).ToListAsync();
            string json = ToJson(result, title, trigger.Id.Value);
            var client = scope.GetService<ScheduleServiceClient>();
            foreach (var node in nodes)
            {
                var answer = await client.RunOnce(node, id, trigger, json);
                if (answer.Reply == WorkerReply.Done) return null;
                //Asking another node might run it twice
                if (answer.Reply == WorkerReply.Unknown) return $"节点 {node.NodeName} 没有正常响应，它可能已经开始运行，请查看它的运行日志";
            }
            return "它的执行节点都不能运行它";
        }

        private static string ToJson(object result, string title, Guid from)
        {
            if (result == null) return null;
            try
            {
                return JsonSerializer.Serialize(result);
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is JsonException)
            {
                LogHelper.Warn($"运行结果不能转成JSON，后置任务[{title}]在其他节点运行时收不到它：{ex.Message}", from);
                return null;
            }
        }
    }
}
