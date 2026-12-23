using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.QuartzHost.DelayedTask
{
    public class DelayPlanManager
    {
        private static DelayQueue<NotifyPlan> _queue;

        /// <summary>
        /// Whether the queue instance is enabled
        /// </summary>
        public static bool IsEnabled => _queue != null;

        /// <summary>
        /// Number of delayed tasks waiting for their time
        /// </summary>
        public static int Count => _queue?.Count ?? 0;

        /// <summary>
        /// Initialize the queue
        /// </summary>
        public static void Init()
        {
            _queue = new DelayQueue<NotifyPlan>(60);
            //Restore ready tasks that belong to this node
            ReadyRecovery();
        }

        /// <summary>
        /// Clear the queue
        /// </summary>
        public static void Clear()
        {
            if (_queue != null)
            {
                _queue.Clear();
                _queue = null;
            }
        }

        /// <summary>
        /// Insert by task id
        /// </summary>
        /// <param name="sid"></param>
        /// <returns></returns>
        public static async Task<bool> InsertById(Guid sid)
        {
            bool success = false;
            using (var scope = new Core.ScopeDbContext())
            {
                var entity = await scope.GetDbContext().ScheduleDelayeds.FirstOrDefaultAsync(x => x.Id == sid && x.Status != (int)ScheduleDelayStatus.Ready);
                if (entity != null)
                {
                    return InsertByEntity(entity);
                }
            }
            return success;
        }

        /// <summary>
        /// Insert by task entity
        /// </summary>
        /// <param name="entity"></param>
        /// <returns></returns>
        private static bool InsertByEntity(ScheduleDelayedEntity entity)
        {
            var plan = CreatePlan(entity);
            return IsAbsolute ? Insert(plan, entity.DelayAbsoluteTime) : Insert(plan, entity.DelayTimeSpan);
        }

        private static bool IsAbsolute => string.Equals(ConfigurationCache.GetField<string>("DelayTask_DelayPattern"), "absolute", StringComparison.OrdinalIgnoreCase);

        private static NotifyPlan CreatePlan(ScheduleDelayedEntity entity) => new NotifyPlan
        {
            Key = entity.Id.ToString(),
            NotifyUrl = entity.NotifyUrl,
            NotifyDataType = entity.NotifyDataType,
            NotifyBody = entity.NotifyBody,
            Attempt = entity.FailedRetrys,
            Callback = NotifyExecutedEvent
        };

        /// <summary>
        /// Put a ready task back into the queue for the rest of its delay. One that came due while the node was down runs at once.
        /// </summary>
        private static void Restore(ScheduleDelayedEntity entity, DateTime now)
        {
            //Older versions did not save the time
            var due = entity.DueTime
                ?? (entity.FailedRetrys > 0 && entity.ExecuteTime.HasValue ? entity.ExecuteTime.Value.AddSeconds(RetryDelay(entity.FailedRetrys))
                    : IsAbsolute ? entity.DelayAbsoluteTime
                    : entity.CreateTime.AddSeconds(entity.DelayTimeSpan));
            if (due < now)
            {
                string name = $"延时任务[{entity.Topic}:{entity.ContentKey}]";
                if (entity.DueTime == null && IsAbsolute && entity.FailedRetrys == 0)
                {
                    //Older versions never ran these and left them as they are, so they may be from long ago
                    LogHelper.Warn($"{name}在升级之前就已经过期，没有自动执行。如果还需要，可以在控制台立即执行。", entity.Id);
                    return;
                }
                LogHelper.Info($"{name}应在{due:yyyy-MM-dd HH:mm:ss}执行，当时节点没有运行，现在补上。", entity.Id);
            }
            Insert(CreatePlan(entity), (int)Math.Clamp(Math.Ceiling((due - now).TotalSeconds), 1, int.MaxValue / 2));
        }

        /// <summary>
        /// Seconds to wait before the given retry
        /// </summary>
        private static int RetryDelay(int retry)
        {
            int timespan = ConfigurationCache.GetField<int>("DelayTask_RetrySpans");
            return (timespan > 0 ? timespan : 10) * retry;
        }

        /// <summary>
        /// Callback for the task run event
        /// </summary>
        /// <param name="slot"></param>
        /// <returns></returns>
        public static async Task NotifyExecutedEvent(DelayQueueSlot slot)
        {
            if (slot is NotifyPlan plan)
            {
                using (var scope = new ServiceProviderWrapper())
                {
                    if (!scope.GetService<Lease.NodeLease>().IsValid)
                    {
                        //Cut off from the database: keep it until the node is back. If another process took over the node, it has the task already.
                        Insert(plan, 5);
                        return;
                    }
                    var locker = scope.GetService<HosLock.IHosLock>();
                    if (locker.TryGetLock(slot.Key))
                    {
                        //Won the race, run the callback
                        await NotifyRequest(plan);
                    }
                    else
                    {
                        //Lost the race, remove it
                        Remove(plan.Key);
                    }
                }
            }
        }

        private static async Task NotifyRequest(NotifyPlan plan)
        {
            Guid sid = Guid.Parse(plan.Key);
            Guid traceId = Guid.NewGuid();

            using (var scope = new ScopeDbContext())
            {
                var db = scope.GetDbContext();
                var tracer = scope.GetService<Common.RunTracer>();

                var entity = await db.ScheduleDelayeds.FirstOrDefaultAsync(x => x.Id == sid);
                if (entity == null)
                {
                    LogHelper.Info($"不存在的任务ID。", sid, traceId);
                    return;
                }

                //The request to remove it from the queue may not have reached this node
                if (entity.Status == (int)ScheduleDelayStatus.Deleted)
                {
                    LogHelper.Info($"延时任务[{entity.Topic}:{entity.ContentKey}]已经作废，不再执行。", sid, traceId);
                    return;
                }

                //It may be cancelled at any time, so every change below applies only while it is still waiting.
                //The number of failed runs tells whether another node has already made this attempt, which is normal when several nodes have the task.
                var waiting = db.ScheduleDelayeds.Where(x => x.Id == sid && x.FailedRetrys == plan.Attempt
                    && (x.Status == (int)ScheduleDelayStatus.Created || x.Status == (int)ScheduleDelayStatus.Ready));
                DateTime? started = DateTime.Now;
                if (await waiting.ExecuteUpdateAsync(s => s.SetProperty(x => x.ExecuteTime, started)) == 0) return;
                Exception failedException = null;

                try
                {
                    //Create a trace
                    await tracer.Begin(traceId, plan.Key);

                    var httpClient = scope.GetService<IHttpClientFactory>().CreateClient();
                    plan.NotifyBody = plan.NotifyBody.Replace("\r\n", "");
                    HttpContent reqContent = new StringContent(plan.NotifyBody, System.Text.Encoding.UTF8, "application/json");
                    if (plan.NotifyDataType == "application/x-www-form-urlencoded")
                    {
                        //When the task is created, make sure the arguments are key-value json
                        reqContent = new FormUrlEncodedContent(Newtonsoft.Json.JsonConvert.DeserializeObject<IEnumerable<KeyValuePair<string, string>>>(plan.NotifyBody));
                    }

                    LogHelper.Info($"即将请求：{entity.NotifyUrl}", sid, traceId);
                    var response = await httpClient.PostAsync(plan.NotifyUrl, reqContent);
                    var content = await response.Content.ReadAsStringAsync();

                    LogHelper.Info($"请求结束，响应码：{response.StatusCode.GetHashCode().ToString()}，响应内容：{(response.Content.Headers.ContentType?.MediaType == "text/html" ? "html文档" : content)}", sid, traceId);

                    if (response.IsSuccessStatusCode && content.Contains("success"))
                    {
                        await tracer.Complete(ScheduleRunResult.Success);

                        //Update the result fields
                        DateTime? finished = DateTime.Now;
                        await waiting.ExecuteUpdateAsync(s => s
                            .SetProperty(x => x.FinishTime, finished)
                            .SetProperty(x => x.Status, (int)ScheduleDelayStatus.Successed));
                        //Update the log
                        LogHelper.Info($"延时任务[{entity.Topic}:{entity.ContentKey}]执行成功。", sid, traceId);
                    }
                    else
                    {
                        failedException = new Exception("Unexpected result returned.");
                    }
                }
                catch (Exception ex)
                {
                    failedException = ex;
                }
                // Handle the exception
                if (failedException != null)
                {
                    //Update the trace
                    await tracer.Complete(ScheduleRunResult.Failed);
                    //Retry policy on failure
                    int maxRetry = ConfigurationCache.GetField<int>("DelayTask_RetryTimes");
                    if (entity.FailedRetrys < (maxRetry > 0 ? maxRetry : 3))
                    {
                        int retry = plan.Attempt + 1;
                        int delay = RetryDelay(retry);
                        DateTime? due = DateTime.Now.AddSeconds(delay);
                        //Update the result fields
                        if (await waiting.ExecuteUpdateAsync(s => s.SetProperty(x => x.FailedRetrys, retry).SetProperty(x => x.DueTime, due)) == 0)
                        {
                            LogHelper.Error($"延时任务[{entity.Topic}:{entity.ContentKey}]执行失败。执行期间任务已经作废，不再重试。", failedException, sid, traceId);
                            return;
                        }
                        //Put it back into the delay queue
                        plan.Attempt = retry;
                        Insert(plan, delay);
                        //Update the log
                        LogHelper.Error($"延时任务[{entity.Topic}:{entity.ContentKey}]执行失败，将在{delay}秒后开始第{retry}次重试。", failedException, sid, traceId);
                    }
                    else
                    {
                        string remark = $"重试{entity.FailedRetrys}次后失败结束";
                        if (await waiting.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, (int)ScheduleDelayStatus.Failed).SetProperty(x => x.Remark, remark)) == 0)
                        {
                            LogHelper.Error($"延时任务[{entity.Topic}:{entity.ContentKey}]执行失败。执行期间任务已经作废。", failedException, sid, traceId);
                            return;
                        }
                        //Update the log
                        LogHelper.Error($"延时任务[{entity.Topic}:{entity.ContentKey}]重试{entity.FailedRetrys}次后失败结束。", failedException, sid, traceId);
                        //Email notification
                        var user = await db.SystemUsers.FirstOrDefaultAsync(x => x.UserName == entity.CreateUserName && !string.IsNullOrEmpty(x.Email));
                        if (user != null)
                        {
                            var keeper = new List<KeyValuePair<string, string>>() { new KeyValuePair<string, string>(user.RealName, user.Email) };
                            MailKitHelper.SendMail(keeper, $"延时任务异常 — {entity.Topic}:{entity.ContentKey}",
                                    Common.QuartzManager.GetErrorEmailContent($"{entity.Topic}:{entity.ContentKey}", failedException)
                                );
                        }
                    }
                    // .....
                    // This retry policy has a small flaw: retries only happen on the node that won the lock, so a single point of failure can lose the task
                    // Strictly, master should be notified to apply the retry policy across all nodes, but master is also a single point of failure, so on balance retries stay in the current worker; if the worker node fails, reset or run the task manually in the console
                }
            }
        }


        /// <summary>
        /// Restore the node's ready tasks
        /// </summary>
        private static void ReadyRecovery()
        {
            using (var scope = new Core.ScopeDbContext())
            {
                var db = scope.GetDbContext();
                List<ScheduleDelayedEntity> list = (from t in db.ScheduleDelayeds
                                                    join e in db.ScheduleExecutors on t.Id equals e.ScheduleId
                                                    where e.WorkerName == ConfigurationCache.NodeSetting.IdentityName && t.Status == (int)ScheduleDelayStatus.Ready
                                                    select t).ToList();
                var now = DateTime.Now;
                list.ForEach(t => Restore(t, now));
            }
        }

        /// <summary>
        /// Insert a task by relative time
        /// </summary>
        /// <param name="plan"></param>
        /// <param name="delaySeconds"></param>
        /// <returns></returns>
        public static bool Insert(NotifyPlan plan, int delaySeconds)
        {
            return _queue?.Insert(plan, delaySeconds) ?? false;
        }

        /// <summary>
        /// Insert a task by absolute time
        /// </summary>
        /// <param name="plan"></param>
        /// <param name="time"></param>
        /// <returns></returns>
        public static bool Insert(NotifyPlan plan, DateTime time)
        {
            //System.Diagnostics.Debug.WriteLine($"Inserted at {DateTime.Now}");
            var seconds = Math.Round((time - DateTime.Now).TotalSeconds, 0, MidpointRounding.AwayFromZero);
            if (seconds <= 0) return false;
            //System.Diagnostics.Debug.WriteLine($"Time difference {seconds}");
            return _queue?.Insert(plan, (int)seconds) ?? false;
        }

        /// <summary>
        /// Remove a task
        /// </summary>
        /// <param name="key"></param>
        /// <returns></returns>
        public static bool Remove(string key)
        {
            return _queue?.Remove(key) ?? false;
        }

        /// <summary>
        /// Consume one slot's data from the queue
        /// </summary>
        public static void Read()
        {
            _queue?.Read();
        }
    }

    public class NotifyPlan : DelayQueueSlot
    {
        public string NotifyUrl { get; set; }

        public string NotifyDataType { get; set; }

        public string NotifyBody { get; set; }

        /// <summary>
        /// How many runs have failed before this one
        /// </summary>
        public int Attempt { get; set; }
    }
}
