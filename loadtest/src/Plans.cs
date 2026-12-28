using Hos.ScheduleMaster.Core.Models;

namespace Hos.ScheduleMaster.LoadTest;

/// <summary>
/// Scheduled tasks that together run at a steady rate, or all at the same second
/// </summary>
public class ScheduledLoad
{
    public int Tasks { get; init; }

    public int Interval { get; init; }

    /// <summary>
    /// All tasks run in the same second instead of being spread over the interval
    /// </summary>
    public bool Together { get; init; }

    public DateTime Start { get; init; }

    public int Seconds { get; init; }

    private int Offset(int task) => Together ? Start.Second % Interval : task % Interval;

    public string Cron(int task) => Interval == 60 ? $"{Offset(task)} * * * * ?" : $"{Offset(task)}/{Interval} * * * * ?";

    /// <summary>
    /// When each run of a task is due. The start and end time of the tasks are set, so this is known exactly.
    /// </summary>
    public List<DateTime> Due(int task)
    {
        var first = Start.AddSeconds((Offset(task) - Start.Second % Interval + Interval) % Interval);
        return Enumerable.Range(0, (int)Math.Ceiling(Seconds / (double)Interval) + 1).Select(x => first.AddSeconds(x * Interval)).Where(x => x < Start.AddSeconds(Seconds)).ToList();
    }

    public int Runs => Enumerable.Range(0, Tasks).Sum(x => Due(x).Count);

    /// <param name="workers">The workers of each task</param>
    /// <param name="url">Null for tasks of the given class in a package</param>
    /// <returns>The ids of the tasks</returns>
    public async Task<List<Guid>> Save(Func<int, IEnumerable<string>> workers, Func<int, string> url, string package = null, string className = null)
    {
        var tasks = Enumerable.Range(0, Tasks).Select(i => new ScheduleEntity
        {
            Title = $"load{i}",
            MetaType = (int)(url == null ? ScheduleMetaType.Assembly : ScheduleMetaType.Http),
            RunLoop = true,
            CronExpression = Cron(i),
            AssemblyName = package,
            ClassName = className,
            CustomParamsJson = "[]",
            Status = (int)ScheduleStatus.Running,
            StartDate = Start,
            EndDate = Start.AddSeconds(Seconds - 0.5),
            CreateTime = DateTime.Now,
            CreateUserId = 1,
            CreateUserName = "admin",
            Generation = 1
        }).ToList();
        await Database.Add(tasks);
        await Database.Add(tasks.Select(x => new ScheduleLockEntity { ScheduleId = x.Id }).ToList());
        await Database.Add(tasks.SelectMany((x, i) => workers(i).Select(w => new ScheduleExecutorEntity { ScheduleId = x.Id, WorkerName = w })).ToList());
        if (url != null) await Database.Add(tasks.Select((x, i) => new ScheduleHttpOptionEntity { ScheduleId = x.Id, RequestUrl = url(i), Method = "POST", ContentType = "application/json", Headers = "[]", Body = "{}" }).ToList());
        return tasks.Select(x => x.Id).ToList();
    }
}

public static class DelayedLoad
{
    public static async Task Save(IEnumerable<(string Key, DateTime Due, string Url)> tasks, Func<int, IEnumerable<string>> workers)
    {
        int index = 0;
        //In parts, so that a big stock does not need much memory
        foreach (var part in tasks.Chunk(20000))
        {
            var rows = part.Select(x => new ScheduleDelayedEntity
            {
                SourceApp = "loadtest",
                Topic = "load",
                ContentKey = x.Key,
                DelayTimeSpan = 60,
                DelayAbsoluteTime = x.Due,
                DueTime = x.Due,
                CreateTime = DateTime.Now,
                CreateUserName = "admin",
                Status = (int)ScheduleDelayStatus.Ready,
                NotifyUrl = x.Url,
                NotifyDataType = "application/json",
                NotifyBody = "{\"order\":\"2026122400001\"}"
            }).ToList();
            //Workers look for tasks by these rows, so they go in first: a task never exists without them
            await Database.Add(rows.SelectMany(x => { int i = index++; return workers(i).Select(w => new ScheduleExecutorEntity { ScheduleId = x.Id, WorkerName = w }); }).ToList());
            await Database.Add(rows);
        }
    }
}
