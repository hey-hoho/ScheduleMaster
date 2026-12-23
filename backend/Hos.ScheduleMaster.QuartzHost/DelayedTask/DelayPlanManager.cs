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
            bool success = false;
            var plan = new NotifyPlan()
            {
                Key = entity.Id.ToString(),
                NotifyUrl = entity.NotifyUrl,
                NotifyDataType = entity.NotifyDataType,
                NotifyBody = entity.NotifyBody,
                Callback = NotifyExecutedEvent
            };
            string pattern = ConfigurationCache.GetField<string>("DelayTask_DelayPattern");
            if (pattern.ToLower() == "absolute")
            {
                success = Insert(plan, entity.DelayAbsoluteTime);
            }
            else
            {
                success = Insert(plan, entity.DelayTimeSpan);
            }
            return success;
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
                if (entity.Status == (int)ScheduleDelayStatus.Deleted || entity.Status == (int)ScheduleDelayStatus.Successed)
                {
                    LogHelper.Info($"延时任务[{entity.Topic}:{entity.ContentKey}]已经作废或完成，不再执行。", sid, traceId);
                    return;
                }

                entity.ExecuteTime = DateTime.Now;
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
                        entity.FinishTime = DateTime.Now;
                        entity.Status = (int)ScheduleDelayStatus.Successed;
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
                        //Update the result fields
                        entity.FailedRetrys++;
                        //Compute the next delay
                        int timespan = ConfigurationCache.GetField<int>("DelayTask_RetrySpans");
                        int delay = (timespan > 0 ? timespan : 10) * entity.FailedRetrys;
                        //Put it back into the delay queue
                        Insert(plan, delay);
                        //Update the log
                        LogHelper.Error($"延时任务[{entity.Topic}:{entity.ContentKey}]执行失败，将在{delay.ToString()}秒后开始第{entity.FailedRetrys.ToString()}次重试。", failedException, sid, traceId);
                    }
                    else
                    {
                        entity.Status = (int)ScheduleDelayStatus.Failed;
                        entity.Remark = $"重试{entity.FailedRetrys}次后失败结束";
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
                db.Update(entity);
                await db.SaveChangesAsync();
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
                list.AsParallel().ForAll(t =>
                {
                    InsertByEntity(t);
                });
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
    }
}
