using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.QuartzHost.DelayedTask
{
    /// <summary>
    /// Runs the delayed tasks of this node. The database is the only place that knows them: each node looks for tasks that are due and
    /// claims them by moving their time on, so nothing is lost when a node stops, and any node of a task can make the next attempt.
    /// </summary>
    public static class DelayPlanManager
    {
        /// <summary>
        /// A callback that takes longer has failed. Must be well below <see cref="ScheduleDelayedEntity.ClaimTime"/>.
        /// </summary>
        private static readonly TimeSpan CallbackTimeout = TimeSpan.FromSeconds(100);

        /// <summary>
        /// Callbacks that this node makes at the same time; the rest stays in the database for the next round or another node
        /// </summary>
        private static int MaxRunning => ConfigurationCache.NodeSetting.MaxDelayedCallbacks;

        /// <summary>
        /// When several nodes look for the same tasks, each picks from this many times what it can run
        /// </summary>
        private const int Spread = 4;

        /// <summary>
        /// How long to keep that up after another node was faster
        /// </summary>
        private static readonly TimeSpan SpreadTime = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Callbacks that use the database at the same time. When many tasks are due at once, the nodes together would otherwise
        /// need more connections than the database allows (100 on PostgreSQL by default).
        /// </summary>
        private static readonly SemaphoreSlim _database = new(8);

        /// <summary>
        /// Tasks that this node has started and not finished. Those that wait for the database are not claimed yet, so they are still due.
        /// </summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, bool> _started = new();

        private static volatile bool _enabled;
        private static int _polling;
        private static int _working;

        /// <summary>
        /// When another node last took a task that this one wanted
        /// </summary>
        private static long _lostAt = long.MinValue / 2;

        /// <summary>
        /// A task could not be started because of an error
        /// </summary>
        private static volatile bool _trouble;

        private static volatile int _count;

        /// <summary>
        /// Whether this node runs delayed tasks
        /// </summary>
        public static bool IsEnabled => _enabled;

        /// <summary>
        /// Number of delayed tasks waiting for their time, counted a moment ago
        /// </summary>
        public static int Count => _count;

        /// <summary>
        /// Start to run delayed tasks
        /// </summary>
        public static void Init()
        {
            AdoptOldTasks();
            Volatile.Write(ref _lostAt, long.MinValue / 2);
            _enabled = true;
        }

        /// <summary>
        /// Take no more tasks and let the running callbacks finish. One that takes too long is made again after its claim has ended.
        /// </summary>
        public static async Task Stop(TimeSpan wait)
        {
            _enabled = false;
            _count = 0;
            var end = DateTime.UtcNow + wait;
            while (!_started.IsEmpty && DateTime.UtcNow < end) await Task.Delay(50);
        }

        private static bool IsAbsolute => string.Equals(ConfigurationCache.GetField<string>("DelayTask_DelayPattern"), "absolute", StringComparison.OrdinalIgnoreCase);

        private static IQueryable<ScheduleDelayedEntity> ReadyTasks(SmDbContext db)
        {
            string node = ConfigurationCache.NodeSetting.IdentityName;
            return db.ScheduleDelayeds.Where(x => x.Status == (int)ScheduleDelayStatus.Ready
                && db.ScheduleExecutors.Any(e => e.ScheduleId == x.Id && e.WorkerName == node));
        }

        /// <summary>
        /// Versions before 3.0.0 did not save when a task is due
        /// </summary>
        private static void AdoptOldTasks()
        {
            using var scope = new ScopeDbContext();
            var db = scope.GetDbContext();
            var now = DateTime.Now;
            foreach (var task in ReadyTasks(db).AsNoTracking().Where(x => x.DueTime == null).ToList())
            {
                if (IsAbsolute && task.FailedRetrys == 0 && task.DelayAbsoluteTime < now)
                {
                    //Older versions never ran these and left them as they are, so they may be from long ago
                    LogHelper.Warn($"延时任务[{task.Topic}:{task.ContentKey}]在升级之前就已经过期，没有自动执行。如果还需要，可以在控制台立即执行。", task.Id);
                    continue;
                }
                DateTime? due = task.FailedRetrys > 0 && task.ExecuteTime.HasValue ? task.ExecuteTime.Value.AddSeconds(RetryDelay(task.FailedRetrys))
                    : IsAbsolute ? task.DelayAbsoluteTime
                    : task.CreateTime.AddSeconds(task.DelayTimeSpan);
                db.ScheduleDelayeds.Where(x => x.Id == task.Id && x.Status == (int)ScheduleDelayStatus.Ready && x.DueTime == null)
                    .ExecuteUpdate(s => s.SetProperty(x => x.DueTime, due));
            }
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
        /// Start the callbacks of the tasks that are due, and go on while there may be more than this node can run at once.
        /// Called every second.
        /// </summary>
        public static async Task Work()
        {
            //The timer does not wait for the end
            if (Interlocked.Exchange(ref _working, 1) == 1) return;
            try
            {
                _trouble = false;
                while (true)
                {
                    int free = MaxRunning - _started.Count;
                    var started = await Poll();
                    if (started.Length == 0 || started.Length < free) return;
                    //Look again when a part of them has ended, so that not every one costs a query
                    while (_enabled && _started.Count > MaxRunning * 3 / 4) await Task.Delay(20);
                    //Tasks that failed because of the database are still due: do not try them again and again
                    if (_trouble) return;
                }
            }
            finally
            {
                Volatile.Write(ref _working, 0);
            }
        }

        /// <summary>
        /// Start the callbacks of the tasks that are due, as many as this node can run at once
        /// </summary>
        /// <returns>The callbacks that were started</returns>
        public static async Task<Task[]> Poll()
        {
            if (!_enabled || Interlocked.Exchange(ref _polling, 1) == 1) return Array.Empty<Task>();
            try
            {
                int free = MaxRunning - _started.Count;
                if (free <= 0) return Array.Empty<Task>();
                var due = await FindDue();
                if (!_enabled) return Array.Empty<Task>();
                return due.Where(x => !_started.ContainsKey(x.Id)).Take(free).ToList().Select(x =>
                {
                    _started[x.Id] = true;
                    return Task.Run(() => Run(x.Id, x.Time));
                }).ToArray();
            }
            finally
            {
                Volatile.Write(ref _polling, 0);
            }
        }

        /// <summary>
        /// Count the waiting tasks, only to show the number. With very many tasks this takes long, so nothing may wait for it.
        /// </summary>
        /// <returns>Whether this node could count them</returns>
        public static async Task<bool> CountWaiting(CancellationToken token = default)
        {
            if (!_enabled) return false;
            using var scope = new ScopeDbContext();
            if (!scope.GetService<Lease.NodeLease>().IsValid) return false;
            var db = scope.GetDbContext();
            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
            int count = await ReadyTasks(db).CountAsync(token);
            if (!_enabled) return false;
            _count = count;
            return true;
        }

        private static async Task<List<(Guid Id, DateTime Time)>> FindDue()
        {
            using var scope = new ScopeDbContext();
            //Cut off from the database, or another process has taken over the node
            if (!scope.GetService<Lease.NodeLease>().IsValid) return new();
            var now = DateTime.Now;
            bool contested = Environment.TickCount64 - Volatile.Read(ref _lostAt) < SpreadTime.TotalMilliseconds;
            //Only columns of the index, so that this does not wait for the updates of other nodes
            var due = await ReadyTasks(scope.GetDbContext()).Where(x => x.DueTime <= now)
                .OrderBy(x => x.DueTime).Take(contested ? MaxRunning * Spread : MaxRunning).Select(x => new { x.Id, x.DueTime }).ToListAsync();
            var result = due.Select(x => (x.Id, x.DueTime.Value)).ToArray();
            //The nodes of a task see the same list, so they would all go for its first ones and most would come too late
            if (contested) Random.Shared.Shuffle(result);
            return result.ToList();
        }

        private static async Task Run(Guid sid, DateTime due)
        {
            try
            {
                if (_enabled) await ClaimAndRun(sid, due);
            }
            catch (Exception ex)
            {
                //The task stays ready and is due again when the claim ends
                _trouble = true;
                LogHelper.Error("延时任务执行时发生意外错误，稍后会重新执行。", ex, sid);
            }
            finally
            {
                _started.TryRemove(sid, out _);
            }
        }

        private static async Task ClaimAndRun(Guid sid, DateTime due)
        {
            var traceId = Guid.NewGuid();
            using var scope = new ScopeDbContext();
            var tracer = scope.GetService<Common.RunTracer>();
            var claim = await WithDatabase(() => Claim(scope.GetDbContext(), tracer, sid, due, traceId));
            if (claim == null) return;

            Exception failure = null;
            try
            {
                failure = await Send(scope, claim.Task, traceId);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            bool gaveUp = await SaveResult(claim, failure, traceId);
            try
            {
                await WithDatabase(() => tracer.Complete(failure == null ? ScheduleRunResult.Success : ScheduleRunResult.Failed));
            }
            catch (Exception ex)
            {
                LogHelper.Error("延时任务的运行记录没有保存。", ex, sid, traceId);
            }
            if (gaveUp) await SendMail(claim.Task, failure);
        }

        private static async Task<T> WithDatabase<T>(Func<Task<T>> work)
        {
            await _database.WaitAsync();
            try
            {
                return await work();
            }
            finally
            {
                _database.Release();
            }
        }

        private record Claimed(ScheduleDelayedEntity Task, string Name, DateTime? Until)
        {
            /// <summary>
            /// The task, as long as this node still has it
            /// </summary>
            public IQueryable<ScheduleDelayedEntity> Row(SmDbContext db) =>
                db.ScheduleDelayeds.Where(x => x.Id == Task.Id && x.Status == (int)ScheduleDelayStatus.Ready && x.DueTime == Until);
        }

        /// <returns>Null if another node has the task or it was cancelled</returns>
        private static async Task<Claimed> Claim(SmDbContext db, Common.RunTracer tracer, Guid sid, DateTime due, Guid traceId)
        {
            var entity = await db.ScheduleDelayeds.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sid);
            if (entity == null) return null;

            //Only one node can change the time from this value, and the claim is also what allows this node to save the result:
            //the task may be cancelled at any time, or be taken by another node if this one stops for too long
            var started = ScheduleDelayedEntity.WholeSeconds(DateTime.Now);
            DateTime? executeTime = started, claim = started + ScheduleDelayedEntity.ClaimTime;
            int taken = await db.ScheduleDelayeds.Where(x => x.Id == sid && x.Status == (int)ScheduleDelayStatus.Ready && x.DueTime == due)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExecuteTime, executeTime).SetProperty(x => x.DueTime, claim));
            if (taken == 0)
            {
                Volatile.Write(ref _lostAt, Environment.TickCount64);
                return null;
            }
            string name = $"延时任务[{entity.Topic}:{entity.ContentKey}]";
            var result = new Claimed(entity, name, claim);
            if (entity.IsClaimed())
            {
                LogHelper.Info($"{name}上次执行没有正常结束，可能是节点中途停止了，现在重新执行。", sid, traceId);
            }
            else if (due < started.AddSeconds(-10))
            {
                LogHelper.Info($"{name}应在{due:yyyy-MM-dd HH:mm:ss}执行，当时没有节点能执行，现在补上。", sid, traceId);
            }

            try
            {
                await tracer.Begin(traceId, sid.ToString(), new RunTrigger(ScheduleTriggerType.Plan));
            }
            catch (Exception)
            {
                //Nothing has been sent yet, so do not keep the others waiting until the claim ends
                DateTime? soon = DateTime.Now.AddSeconds(5);
                await result.Row(db).ExecuteUpdateAsync(s => s.SetProperty(x => x.DueTime, soon));
                throw;
            }
            return result;
        }

        /// <summary>
        /// Save the result. The callback would be made again without it, so do not give up at the first error of the database.
        /// </summary>
        /// <returns>Whether the task has failed for good</returns>
        private static async Task<bool> SaveResult(Claimed claim, Exception failure, Guid traceId)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return await WithDatabase(async () =>
                    {
                        using var scope = new ScopeDbContext();
                        return await TrySaveResult(scope.GetDbContext(), claim, failure, traceId);
                    });
                }
                catch (Exception ex) when (attempt < 4)
                {
                    LogHelper.Error($"{claim.Name}的执行结果没有保存，稍后重试。", ex, claim.Task.Id, traceId);
                }
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2));
            }
        }

        private static async Task<bool> TrySaveResult(SmDbContext db, Claimed claim, Exception failure, Guid traceId)
        {
            var (entity, name, _) = claim;
            var sid = entity.Id;
            var claimed = claim.Row(db);

            if (failure == null)
            {
                DateTime? finished = DateTime.Now;
                await claimed.ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.FinishTime, finished)
                    .SetProperty(x => x.Status, (int)ScheduleDelayStatus.Successed));
                LogHelper.Info($"{name}执行成功。", sid, traceId);
                return false;
            }

            int maxRetry = ConfigurationCache.GetField<int>("DelayTask_RetryTimes");
            if (entity.FailedRetrys < (maxRetry > 0 ? maxRetry : 3))
            {
                int retry = entity.FailedRetrys + 1;
                int delay = RetryDelay(retry);
                DateTime? next = DateTime.Now.AddSeconds(delay);
                if (await claimed.ExecuteUpdateAsync(s => s.SetProperty(x => x.FailedRetrys, retry).SetProperty(x => x.DueTime, next)) == 0)
                {
                    LogHelper.Error($"{name}执行失败。执行期间任务已经作废，不再重试。", failure, sid, traceId);
                    return false;
                }
                LogHelper.Error($"{name}执行失败，将在{delay}秒后开始第{retry}次重试。", failure, sid, traceId);
                return false;
            }

            string remark = $"重试{entity.FailedRetrys}次后失败结束";
            if (await claimed.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, (int)ScheduleDelayStatus.Failed).SetProperty(x => x.Remark, remark)) == 0)
            {
                LogHelper.Error($"{name}执行失败。执行期间任务已经作废。", failure, sid, traceId);
                return false;
            }
            LogHelper.Error($"{name}{remark}。", failure, sid, traceId);
            return true;
        }

        private static async Task SendMail(ScheduleDelayedEntity entity, Exception failure)
        {
            using var scope = new ScopeDbContext();
            var user = await scope.GetDbContext().SystemUsers.FirstOrDefaultAsync(x => x.UserName == entity.CreateUserName && !string.IsNullOrEmpty(x.Email));
            if (user != null)
            {
                var keeper = new List<KeyValuePair<string, string>>() { new KeyValuePair<string, string>(user.RealName, user.Email) };
                MailKitHelper.SendMail(keeper, $"延时任务异常 — {entity.Topic}:{entity.ContentKey}",
                    Common.QuartzManager.GetErrorEmailContent($"{entity.Topic}:{entity.ContentKey}", failure));
            }
        }

        /// <summary>
        /// Make the callback
        /// </summary>
        /// <returns>Null if the receiver has confirmed it</returns>
        private static async Task<Exception> Send(ScopeDbContext scope, ScheduleDelayedEntity entity, Guid traceId)
        {
            using var httpClient = scope.GetService<IHttpClientFactory>().CreateClient();
            httpClient.Timeout = CallbackTimeout;
            string body = entity.NotifyBody.Replace("\r\n", "");
            //When the task is created, make sure the arguments are key-value json
            using HttpContent request = entity.NotifyDataType == "application/x-www-form-urlencoded"
                ? new FormUrlEncodedContent(Newtonsoft.Json.JsonConvert.DeserializeObject<IEnumerable<KeyValuePair<string, string>>>(body))
                : new StringContent(body, System.Text.Encoding.UTF8, "application/json");

            LogHelper.Info($"即将请求：{entity.NotifyUrl}", entity.Id, traceId);
            using var response = await httpClient.PostAsync(entity.NotifyUrl, request);
            var content = await response.Content.ReadAsStringAsync();
            LogHelper.Info($"请求结束，响应码：{response.StatusCode.GetHashCode()}，响应内容：{(response.Content.Headers.ContentType?.MediaType == "text/html" ? "html文档" : content)}", entity.Id, traceId);

            return response.IsSuccessStatusCode && content.Contains("success") ? null : new Exception("Unexpected result returned.");
        }
    }
}
