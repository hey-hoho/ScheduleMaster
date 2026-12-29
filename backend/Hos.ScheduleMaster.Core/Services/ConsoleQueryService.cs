using Hos.ScheduleMaster.Core.Dto;
using Hos.ScheduleMaster.Core.Interface;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Hos.ScheduleMaster.Core.Services
{
    [ServiceMapTo(typeof(IConsoleQueryService))]
    public class ConsoleQueryService : BaseService, IConsoleQueryService
    {
        /// <summary>
        /// Run records and logs are counted only up to this number: counting a large table in full is slow (#28)
        /// </summary>
        public const int CountLimit = 10000;

        public TaskListPage QueryTasks(TaskListQuery query)
        {
            var tasks = _repositoryFactory.Schedules.TableNoTracking.Where(x => x.Status != (int)ScheduleStatus.Deleted);
            if (!string.IsNullOrWhiteSpace(query.Title))
            {
                string title = query.Title.Trim();
                tasks = tasks.Where(x => x.Title.Contains(title));
            }
            if (!string.IsNullOrEmpty(query.Worker))
            {
                var executors = _repositoryFactory.ScheduleExecutors.TableNoTracking;
                tasks = tasks.Where(x => executors.Any(e => e.WorkerName == query.Worker && e.ScheduleId == x.Id));
            }
            if (query.KeeperId.HasValue)
            {
                var keepers = _repositoryFactory.ScheduleKeepers.TableNoTracking;
                tasks = tasks.Where(x => keepers.Any(k => k.UserId == query.KeeperId.Value && k.ScheduleId == x.Id));
            }

            //There are few tasks compared with runs, so sort and count their keys in memory: one query gives the order and every tab count
            var keys = tasks.Select(x => new { x.Id, x.Status, x.CreateTime }).ToList();
            var failures = QueryFailures();
            var page = new TaskListPage
            {
                Counts = new TaskTabCounts
                {
                    All = keys.Count,
                    Failed = keys.Count(x => failures.ContainsKey(x.Id)),
                    Running = keys.Count(x => x.Status == (int)ScheduleStatus.Running),
                    Paused = keys.Count(x => x.Status == (int)ScheduleStatus.Paused),
                    Stopped = keys.Count(x => x.Status == (int)ScheduleStatus.Stop)
                }
            };
            var matched = keys.Where(x => query.Tab switch
            {
                "failed" => failures.ContainsKey(x.Id),
                "running" => x.Status == (int)ScheduleStatus.Running,
                "paused" => x.Status == (int)ScheduleStatus.Paused,
                "stopped" => x.Status == (int)ScheduleStatus.Stop,
                _ => true
            }).ToList();
            page.Total = matched.Count;

            static int Order(int status) => status == (int)ScheduleStatus.Running ? 0 : status == (int)ScheduleStatus.Paused ? 1 : 2;
            var ids = matched
                .OrderBy(x => failures.ContainsKey(x.Id) ? 0 : 1)
                .ThenBy(x => Order(x.Status))
                .ThenByDescending(x => x.CreateTime)
                .Skip((query.Page - 1) * query.Size).Take(query.Size)
                .Select(x => x.Id).ToList();
            if (ids.Count == 0)
            {
                return page;
            }

            var rows = _repositoryFactory.Schedules.TableNoTracking.Where(x => ids.Contains(x.Id)).Select(x => new TaskListItem
            {
                Id = x.Id,
                Title = x.Title,
                MetaType = x.MetaType,
                RunLoop = x.RunLoop,
                CronExpression = x.CronExpression,
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                LastRunTime = x.LastRunTime,
                NextRunTime = x.NextRunTime,
                TotalRunCount = x.TotalRunCount,
                Status = x.Status,
                CreateTime = x.CreateTime
            }).ToList().ToDictionary(x => x.Id);
            var workers = _repositoryFactory.ScheduleExecutors.TableNoTracking
                .Where(x => ids.Contains(x.ScheduleId)).Select(x => new { x.ScheduleId, x.WorkerName }).ToList()
                .ToLookup(x => x.ScheduleId, x => x.WorkerName);
            foreach (var id in ids)
            {
                if (!rows.TryGetValue(id, out var row)) continue;
                row.Executors = workers[id].OrderBy(x => x).ToList();
                page.Rows.Add(row);
                if (failures.TryGetValue(id, out var failure)) page.Failures[id] = failure;
            }
            return page;
        }

        public Dictionary<Guid, TaskFailure> QueryFailures(Guid? scheduleId = null)
        {
            var tasks = _repositoryFactory.Schedules.TableNoTracking.Where(x => x.Status != (int)ScheduleStatus.Deleted);
            if (scheduleId.HasValue)
            {
                tasks = tasks.Where(x => x.Id == scheduleId.Value);
            }
            //LastRunTime is written after each success, so a failed run that started later means the last run failed
            var query = from s in tasks
                        join t in _repositoryFactory.ScheduleTraces.TableNoTracking on s.Id equals t.ScheduleId
                        where t.Result == (int)ScheduleRunResult.Failed && (s.LastRunTime == null || t.StartTime > s.LastRunTime)
                        group t by t.ScheduleId into g
                        select new TaskFailure { ScheduleId = g.Key, LastTime = g.Max(x => x.StartTime), Count = g.Count() };
            return query.ToList().ToDictionary(x => x.ScheduleId);
        }

        public List<RunMinute> QueryRunsToday(ICollection<Guid> scheduleIds)
        {
            if (scheduleIds.Count == 0)
            {
                return new List<RunMinute>();
            }
            var today = DateTime.Today;
            return _repositoryFactory.ScheduleTraces.TableNoTracking
                .Where(x => scheduleIds.Contains(x.ScheduleId) && x.StartTime >= today)
                .GroupBy(x => new { x.ScheduleId, x.StartTime.Hour, x.StartTime.Minute, x.Result })
                .Select(g => new RunMinute
                {
                    ScheduleId = g.Key.ScheduleId,
                    Hour = g.Key.Hour,
                    Minute = g.Key.Minute,
                    Result = g.Key.Result,
                    Count = g.Count(),
                    LastTime = g.Max(x => x.StartTime)
                }).ToList();
        }

        public Dictionary<Guid, int> QueryFailedToday()
        {
            var today = DateTime.Today;
            return _repositoryFactory.ScheduleTraces.TableNoTracking
                .Where(x => x.Result == (int)ScheduleRunResult.Failed && x.StartTime >= today)
                .GroupBy(x => x.ScheduleId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToList().ToDictionary(x => x.Key, x => x.Count);
        }

        public Dictionary<Guid, DateTime> QueryMissed(DateTime since)
        {
            return _repositoryFactory.ScheduleTraces.TableNoTracking
                .Where(x => x.Result == (int)ScheduleRunResult.Missed && x.StartTime >= since)
                .GroupBy(x => x.ScheduleId)
                .Select(g => new { g.Key, Last = g.Max(x => x.StartTime) })
                .ToList().ToDictionary(x => x.Key, x => x.Last);
        }

        public SystemLogEntity QueryLastError(Guid scheduleId, DateTime since)
        {
            return _repositoryFactory.SystemLogs.TableNoTracking
                .Where(x => x.CreateTime >= since && x.ScheduleId == scheduleId && x.Category == (int)LogCategory.Error)
                .OrderByDescending(x => x.CreateTime).ThenByDescending(x => x.Id)
                .FirstOrDefault();
        }

        public Dictionary<string, int> QueryBusyCounts()
        {
            var since = DateTime.Now.AddDays(-1);
            var open = _repositoryFactory.ScheduleTraces.TableNoTracking
                .Where(x => x.Result == (int)ScheduleRunResult.Null && x.StartTime >= since)
                .Select(x => new { x.ScheduleId, x.Node, x.StartTime }).ToList()
                .GroupBy(x => x.ScheduleId).Select(g => g.OrderByDescending(x => x.StartTime).First()).ToList();
            if (open.Count == 0)
            {
                return new Dictionary<string, int>();
            }
            //A task never runs twice at the same time, so a record left open by a node that crashed is out of date once the task has run again
            var from = open.Min(x => x.StartTime);
            var later = new Dictionary<Guid, DateTime>();
            foreach (var ids in open.Select(x => x.ScheduleId).Chunk(500))
            {
                var part = _repositoryFactory.ScheduleTraces.TableNoTracking
                    .Where(x => ids.Contains(x.ScheduleId) && x.StartTime >= from && x.Result != (int)ScheduleRunResult.Missed)
                    .GroupBy(x => x.ScheduleId).Select(g => new { g.Key, Last = g.Max(x => x.StartTime) }).ToList();
                part.ForEach(x => later[x.Key] = x.Last);
            }
            return open.Where(x => !string.IsNullOrEmpty(x.Node) && later.TryGetValue(x.ScheduleId, out var last) && last <= x.StartTime)
                .GroupBy(x => x.Node).ToDictionary(g => g.Key, g => g.Count());
        }

        public Dictionary<string, int> QueryTaskCounts()
        {
            return (from e in _repositoryFactory.ScheduleExecutors.TableNoTracking
                    join s in _repositoryFactory.Schedules.TableNoTracking on e.ScheduleId equals s.Id
                    where s.Status == (int)ScheduleStatus.Running || s.Status == (int)ScheduleStatus.Paused
                    group e by e.WorkerName into g
                    select new { g.Key, Count = g.Count() }).ToList()
                .Where(x => !string.IsNullOrEmpty(x.Key)).ToDictionary(x => x.Key, x => x.Count);
        }

        public List<TaskListItem> QueryTasksWithoutWorker(ICollection<string> workers)
        {
            var executors = _repositoryFactory.ScheduleExecutors.TableNoTracking;
            return _repositoryFactory.Schedules.TableNoTracking
                .Where(x => x.Status == (int)ScheduleStatus.Running && !executors.Any(e => e.ScheduleId == x.Id && workers.Contains(e.WorkerName)))
                .OrderByDescending(x => x.CreateTime)
                .Select(x => new TaskListItem { Id = x.Id, Title = x.Title }).ToList();
        }

        public BoundedPage<ScheduleTraceEntity> QueryTraces(Guid scheduleId, int? result, DateTime? from, DateTime? to, int page, int size)
        {
            var query = _repositoryFactory.ScheduleTraces.TableNoTracking.Where(x => x.ScheduleId == scheduleId);
            if (result.HasValue) query = query.Where(x => x.Result == result.Value);
            if (from.HasValue) query = query.Where(x => x.StartTime >= from.Value);
            if (to.HasValue) query = query.Where(x => x.StartTime < to.Value);
            return Bounded(query, query.OrderByDescending(x => x.StartTime).ThenByDescending(x => x.TraceId), page, size);
        }

        public HashSet<Guid> QueryExistingTasks(ICollection<Guid> ids)
        {
            if (ids.Count == 0) return new HashSet<Guid>();
            return _repositoryFactory.Schedules.TableNoTracking
                .Where(x => ids.Contains(x.Id) && x.Status != (int)ScheduleStatus.Deleted).Select(x => x.Id).ToHashSet();
        }

        public List<SystemLogEntity> QueryTraceLogs(Guid scheduleId, Guid traceId, int limit)
        {
            return _repositoryFactory.SystemLogs.TableNoTracking
                .Where(x => x.TraceId == traceId && x.ScheduleId == scheduleId)
                .OrderBy(x => x.CreateTime).ThenBy(x => x.Id).Take(limit).ToList();
        }

        public BoundedPage<SystemLogEntity> QueryLogs(Guid? scheduleId, int? category, DateTime? from, DateTime? to, int page, int size)
        {
            var query = _repositoryFactory.SystemLogs.TableNoTracking;
            if (scheduleId.HasValue) query = query.Where(x => x.ScheduleId == scheduleId.Value);
            if (category.HasValue) query = query.Where(x => x.Category == category.Value);
            if (from.HasValue) query = query.Where(x => x.CreateTime >= from.Value);
            if (to.HasValue) query = query.Where(x => x.CreateTime < to.Value);
            return Bounded(query, query.OrderByDescending(x => x.CreateTime).ThenByDescending(x => x.Id), page, size);
        }

        private static BoundedPage<T> Bounded<T>(IQueryable<T> query, IOrderedQueryable<T> ordered, int page, int size) where T : class, IEntity
        {
            var rows = ordered.Skip((page - 1) * size).Take(size).ToList();
            //One row above the limit is enough to know that there are more
            int count = query.Select(x => 1).Take(CountLimit + 1).Count();
            return new BoundedPage<T> { Rows = rows, Total = Math.Min(count, CountLimit), More = count > CountLimit };
        }

        public DelayedListPage QueryDelayed(DelayedListQuery query)
        {
            var tasks = _repositoryFactory.ScheduleDelayeds.TableNoTracking;
            var executors = _repositoryFactory.ScheduleExecutors.TableNoTracking;
            if (query.From.HasValue) tasks = tasks.Where(x => x.CreateTime >= query.From.Value);
            if (query.To.HasValue) tasks = tasks.Where(x => x.CreateTime < query.To.Value);
            if (!string.IsNullOrWhiteSpace(query.Topic))
            {
                string topic = query.Topic.Trim();
                tasks = tasks.Where(x => x.Topic.Contains(topic));
            }
            if (!string.IsNullOrWhiteSpace(query.ContentKey))
            {
                string key = query.ContentKey.Trim();
                tasks = tasks.Where(x => x.ContentKey.Contains(key));
            }
            if (!string.IsNullOrEmpty(query.Worker))
            {
                tasks = tasks.Where(x => executors.Any(e => e.WorkerName == query.Worker && e.ScheduleId == x.Id));
            }
            var page = new DelayedListPage
            {
                Counts = tasks.GroupBy(x => x.Status).Select(g => new { g.Key, Count = g.Count() }).ToList().ToDictionary(x => x.Key, x => x.Count)
            };
            if (query.Status.HasValue)
            {
                tasks = tasks.Where(x => x.Status == query.Status.Value);
                page.Total = page.Counts.GetValueOrDefault(query.Status.Value);
            }
            else
            {
                page.Total = page.Counts.Values.Sum();
            }
            page.Rows = tasks.OrderByDescending(x => x.CreateTime).ThenBy(x => x.Id)
                .Skip((query.Page - 1) * query.Size).Take(query.Size)
                .Select(x => new ScheduleDelayedInfo
                {
                    Id = x.Id,
                    SourceApp = x.SourceApp,
                    Topic = x.Topic,
                    ContentKey = x.ContentKey,
                    DelayTimeSpan = x.DelayTimeSpan,
                    DelayAbsoluteTime = x.DelayAbsoluteTime,
                    CreateTime = x.CreateTime,
                    DueTime = x.DueTime,
                    ExecuteTime = x.ExecuteTime,
                    FinishTime = x.FinishTime,
                    FailedRetrys = x.FailedRetrys,
                    Status = x.Status
                }).ToList();
            var ids = page.Rows.Select(x => x.Id).ToList();
            if (ids.Count > 0)
            {
                var workers = executors.Where(x => ids.Contains(x.ScheduleId)).Select(x => new { x.ScheduleId, x.WorkerName }).ToList()
                    .ToLookup(x => x.ScheduleId, x => x.WorkerName);
                page.Rows.ForEach(x => x.Executors = workers[x.Id].OrderBy(w => w).ToList());
            }
            return page;
        }

        public List<ScheduleDelayedEntity> QueryDelayedDue(DateTime from, DateTime to, bool absolute, int limit)
        {
            var ready = _repositoryFactory.ScheduleDelayeds.TableNoTracking.Where(x => x.Status == (int)ScheduleDelayStatus.Ready);
            if (absolute)
            {
                return ready.Where(x => (x.DueTime ?? x.DelayAbsoluteTime) >= from && (x.DueTime ?? x.DelayAbsoluteTime) < to)
                    .OrderBy(x => x.DueTime ?? x.DelayAbsoluteTime).Take(limit).ToList();
            }
            return ready.Where(x => (x.DueTime ?? x.CreateTime.AddSeconds(x.DelayTimeSpan)) >= from && (x.DueTime ?? x.CreateTime.AddSeconds(x.DelayTimeSpan)) < to)
                .OrderBy(x => x.DueTime ?? x.CreateTime.AddSeconds(x.DelayTimeSpan)).Take(limit).ToList();
        }

        public int CountDelayedFailed(DateTime since)
        {
            return _repositoryFactory.ScheduleDelayeds.TableNoTracking.Count(x => x.Status == (int)ScheduleDelayStatus.Failed && x.ExecuteTime >= since);
        }

        public List<SystemLogEntity> QueryDelayedLogs(Guid id, int limit)
        {
            return _repositoryFactory.SystemLogs.TableNoTracking
                .Where(x => x.ScheduleId == id)
                .OrderBy(x => x.CreateTime).ThenBy(x => x.Id).Take(limit).ToList();
        }
    }
}
