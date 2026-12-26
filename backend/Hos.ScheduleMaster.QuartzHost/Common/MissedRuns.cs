using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.HosLock;
using Microsoft.EntityFrameworkCore;
using Quartz;
using Quartz.Listener;
using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Hos.ScheduleMaster.QuartzHost.Common
{
    /// <summary>
    /// Leaves a run record and a log when Quartz skips planned runs of a task because they could not start in time.
    /// Without it nobody would find out that they are missing.
    /// </summary>
    public sealed class MissedRuns : TriggerListenerSupport
    {
        private const int Attempts = 3;

        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

        /// <summary>
        /// How late a run may start; Quartz skips it after that
        /// </summary>
        private readonly TimeSpan _maxLate;

        private readonly Channel<Skipped> _queue = Channel.CreateUnbounded<Skipped>(new UnboundedChannelOptions { SingleReader = true });

        private readonly CancellationTokenSource _closing = new CancellationTokenSource();

        private readonly Task _worker;

        /// <summary>
        /// When the last run of each task began and ended. A task never runs twice at the same time, so a long run delays the next one.
        /// </summary>
        private readonly ConcurrentDictionary<Guid, Period> _runs = new ConcurrentDictionary<Guid, Period>();

        private volatile Period _standby;

        public MissedRuns(TimeSpan maxLate)
        {
            _maxLate = maxLate;
            _worker = Task.Run(Work);
        }

        public override string Name => nameof(MissedRuns);

        /// <param name="Tail">Only what other nodes still had time for when the runs were skipped here</param>
        private record Skipped(Guid Sid, ICronTrigger Plan, DateTimeOffset First, DateTimeOffset SeenAt, string Reason, bool Tail = false);

        private record Period(DateTimeOffset From, DateTimeOffset To);

        /// <summary>
        /// Triggers were held back during this time
        /// </summary>
        public void AddStandby(DateTimeOffset from, DateTimeOffset to) => _standby = new Period(from, to);

        public override Task TriggerComplete(ITrigger trigger, IJobExecutionContext context, SchedulerInstruction triggerInstructionCode, CancellationToken cancellationToken = default)
        {
            if (Guid.TryParse(trigger.JobKey.Name, out var sid)) _runs[sid] = new Period(context.FireTimeUtc, DateTimeOffset.UtcNow);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Quartz holds its lock during this call, so only take a note here.
        /// A one-time task and a run asked for by hand start late instead of being skipped.
        /// </summary>
        public override Task TriggerMisfired(ITrigger trigger, CancellationToken cancellationToken = default)
        {
            if (trigger is ICronTrigger && trigger.Key.Name == trigger.JobKey.Name && Guid.TryParse(trigger.Key.Name, out var sid)
                && trigger.GetNextFireTimeUtc() is { } first)
            {
                _queue.Writer.TryWrite(new Skipped(sid, (ICronTrigger)trigger.Clone(), first, DateTimeOffset.UtcNow, Reason(sid, first)));
            }
            return Task.CompletedTask;
        }

        private string Reason(Guid sid, DateTimeOffset planned)
        {
            //What took most of the waiting time
            bool Delayed(Period x) => x != null && x.To - (x.From > planned ? x.From : planned) >= _maxLate / 2;
            if (_runs.TryGetValue(sid, out var run) && Delayed(run))
            {
                return $"上一次运行从{Text(run.From)}持续到{Text(run.To)}，它结束之前不会开始新的运行。";
            }
            if (Delayed(_standby)) return "节点当时和数据库失去了联系，暂停了触发。";
            return $"没能在{_maxLate.TotalSeconds:0}秒内开始运行，通常是因为节点的线程都在忙。可以调大MaxConcurrency，或者增加节点。";
        }

        private async Task Work()
        {
            await foreach (var skipped in _queue.Reader.ReadAllAsync())
            {
                for (int i = 1; ; i++)
                {
                    try
                    {
                        await Handle(skipped);
                        break;
                    }
                    catch (Exception ex)
                    {
                        if (i < Attempts && !_closing.IsCancellationRequested)
                        {
                            await Task.Delay(RetryDelay, _closing.Token).ContinueWith(_ => { });
                            continue;
                        }
                        LogHelper.Error($"计划在{Text(skipped.First)}的运行被错过，但是运行记录没有保存。{skipped.Reason}", ex, skipped.Sid);
                        break;
                    }
                }
            }
        }

        private async Task Handle(Skipped x)
        {
            using var scope = new ScopeDbContext();
            var db = scope.GetDbContext();
            if (x.Tail || await db.ScheduleExecutors.CountAsync(e => e.ScheduleId == x.Sid) < 2)
            {
                await Save(db, x, x.SeenAt);
                return;
            }
            //The other nodes of the task skip these too, but may still run the later ones
            await Save(db, x, x.SeenAt - _maxLate);
            if (x.Plan.GetFireTimeAfter(x.SeenAt - _maxLate) <= x.SeenAt) _ = CheckLater(x with { Tail = true });
        }

        private async Task CheckLater(Skipped x)
        {
            try
            {
                await Task.Delay(_maxLate, _closing.Token);
                _queue.Writer.TryWrite(x);
            }
            catch (OperationCanceledException)
            {
                //The other nodes run on and take care of them
            }
        }

        /// <summary>
        /// Record the skipped runs up to this time as one run record, unless another node ran them or has recorded them
        /// </summary>
        private async Task Save(SmDbContext db, Skipped x, DateTimeOffset until)
        {
            var (count, first, last) = Count(x, until, await FireRecord.GetLast(db, x.Sid));
            if (count == 0) return;

            var traceId = Guid.NewGuid();
            var planned = first.LocalDateTime;
            using (var transaction = await db.Database.BeginTransactionAsync())
            {
                if (!await FireRecord.TryTake(db, x.Sid, last)) return;
                db.ScheduleTraces.Add(new ScheduleTraceEntity
                {
                    TraceId = traceId,
                    ScheduleId = x.Sid,
                    Node = ConfigurationCache.NodeSetting.IdentityName,
                    StartTime = planned,
                    EndTime = planned,
                    ElapsedTime = 0,
                    Result = (int)ScheduleRunResult.Missed,
                    TriggerType = (int)ScheduleTriggerType.Plan
                });
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            string what = count == 1 ? $"计划在{Text(first)}的运行被错过" : $"计划在{Text(first)}到{Text(last)}之间的{count}次运行被错过";
            LogHelper.Warn($"{what}：{x.Reason}", x.Sid, traceId);
        }

        private static (int Count, DateTimeOffset First, DateTimeOffset Last) Count(Skipped x, DateTimeOffset until, DateTimeOffset? taken)
        {
            DateTimeOffset? next = taken >= x.First ? x.Plan.GetFireTimeAfter(taken) : x.First;
            var (count, first, last) = (0, next ?? default, default(DateTimeOffset));
            for (; next <= until; next = x.Plan.GetFireTimeAfter(next))
            {
                count++;
                last = next.Value;
            }
            return (count, first, last);
        }

        private static string Text(DateTimeOffset time) => time.LocalDateTime.ToString(time.LocalDateTime.Date == DateTime.Today ? "HH:mm:ss" : "yyyy-MM-dd HH:mm:ss");

        /// <summary>
        /// Save what has been noted so far
        /// </summary>
        public async Task Close(TimeSpan timeout)
        {
            _closing.Cancel();
            _queue.Writer.TryComplete();
            await Task.WhenAny(_worker, Task.Delay(timeout));
        }
    }
}
