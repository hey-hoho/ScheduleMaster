using System.Diagnostics;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.LoadTest;
using Microsoft.EntityFrameworkCore;

const string Help = """
    loadtest <scenario> [options]        see loadtest/README.md

      run       scheduled and delayed tasks, at a steady rate or all at once
      capacity  many scheduled tasks that are loaded but do not run
      create    create delayed tasks through the open API
      summary   show the saved results as Markdown (--results)
    """;
if (args.Length == 0 || args[0].StartsWith('-'))
{
    Console.WriteLine(Help);
    return 1;
}

var options = new Options(args.Skip(1));
string name = options.Text("name", args[0]);
string results = options.Text("results", "results");
if (args[0] == "summary")
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    Console.WriteLine(Summary.Of(results));
    return 0;
}
string published = options.Text("published", "published");
string work = options.Text("work", Path.Combine(Path.GetTempPath(), "sm-loadtest"));
int port = options.Number("port", 32000);
int workers = options.Number("workers", 1);
int threads = options.Number("threads", 20);
int each = options.Number("assign", workers);
string databaseProcess = options.Text("db-pid", "");
string container = options.Text("db-container", "");

Database.Configure();
using var sampler = new Sampler();
using var cluster = new Cluster(published, work, port, sampler);
AppDomain.CurrentDomain.UnhandledException += (_, _) => cluster.Dispose();
Console.CancelKeyPress += (_, _) => cluster.Dispose();
await using var receiver = new Receiver(port + 50);
var result = new Result { Name = name, Scenario = args[0], Provider = Database.Provider.ToString(), Options = options.Used };
try
{
    Func<Task> scenario = args[0] switch
    {
        "run" => Run(),
        "capacity" => Capacity(),
        "create" => Create(),
        _ => throw new ArgumentException($"Unknown scenario {args[0]}")
    };
    options.CheckAllUsed();
    await Prepare();
    await scenario();
}
catch (Exception ex)
{
    result.Error = ex.Message;
    Console.Error.WriteLine(ex);
}
finally
{
    result.Problems = cluster.Problems.OrderByDescending(x => x.Value).Take(15).ToDictionary(x => x.Key, x => x.Value);
    result.MaxCallsAtOnce = receiver.MaxRunning;
    if (Directory.Exists(work)) result.DiskSyncAfter = Sampler.DiskSync(work);
    Directory.CreateDirectory(results);
    await File.WriteAllTextAsync(Path.Combine(results, $"{name}.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
}
Print();
return result.Error == null ? 0 : 1;

async Task Prepare()
{
    Directory.CreateDirectory(work);
    result.DiskSyncBefore = Sampler.DiskSync(work);
    bool exists;
    using (var db = Database.Open()) exists = await db.Database.CanConnectAsync() && await HasTables(db);
    if (exists) Database.Empty();
    //The first master that starts creates the tables
    await cluster.StartMaster();
    await receiver.Start();
    sampler.Watch("loadtest", Process.GetCurrentProcess());
    if (databaseProcess != "") sampler.Watch("database", Process.GetProcessById(int.Parse(databaseProcess)));
    if (container != "") sampler.WatchContainer("database", container);
    sampler.WatchDisk(work);
    sampler.Start();
}

static async Task<bool> HasTables(SmDbContext db)
{
    try
    {
        await db.SystemUsers.AnyAsync();
        return true;
    }
    catch (System.Data.Common.DbException)
    {
        return false;
    }
}

//Task i belongs to this many workers, starting with another one each time
IEnumerable<string> WorkersOf(int i) => Enumerable.Range(0, each).Select(x => Cluster.WorkerName((i + x) % workers + 1));

static DateTime WholeSecond(DateTime time) => new(time.Ticks - time.Ticks % TimeSpan.TicksPerSecond);

Func<Task> Run()
{
    int seconds = options.Number("seconds", 40);
    int rate = options.Number("rate", 0);
    int interval = options.Number("interval", 5);
    int burst = options.Number("burst", 0);
    int callTime = options.Number("ms", 0);
    string kind = options.Text("kind", "http");
    int delayedRate = options.Number("delayed-rate", 0);
    int backlog = options.Number("backlog", 0);
    int pending = options.Number("pending", 0);
    int delayedCallTime = options.Number("delayed-ms", callTime);
    int drain = options.Number("drain", 60);
    if (60 % interval != 0) throw new ArgumentException("The interval must divide a minute");
    return async () =>
    {
        int tasks = burst > 0 ? burst : rate * interval;
        int delayed = backlog > 0 ? backlog : delayedRate * seconds;
        if (pending > 0)
        {
            var later = DateTime.Now.AddDays(1);
            await DelayedLoad.Save(Enumerable.Range(0, pending).Select(i => ($"pending{i}", later.AddMilliseconds(i), receiver.Url("d", -1, 0))), WorkersOf);
        }
        //Enough time to save and load everything before the first task is due
        var start = WholeSecond(DateTime.Now.AddSeconds(15 + workers + tasks / (kind == "assembly" ? 10 : 40) + delayed / 1000));
        ScheduledLoad load = tasks == 0 ? null : new() { Tasks = tasks, Interval = burst > 0 ? 60 : interval, Together = burst > 0, Start = start, Seconds = burst > 0 ? 30 : seconds };
        List<Guid> ids = null;
        if (load != null)
        {
            if (kind == "assembly") AddPackage();
            ids = kind == "assembly" ? await load.Save(WorkersOf, null, "Hos.ScheduleMaster.Demo", "Hos.ScheduleMaster.Demo.Simple") : await load.Save(WorkersOf, i => receiver.Url("s", i, callTime));
        }
        Database.Analyze();
        await cluster.StartWorkers(workers, threads);
        if (load != null) await cluster.WaitUntilLoaded(TasksPerWorker(tasks), 120);
        var due = Enumerable.Range(0, delayed).Select(i => (Task: i, Due: backlog > 0 ? start : start.AddMilliseconds(i * 1000d / delayedRate))).ToList();
        if (delayed > 0) await DelayedLoad.Save(due.Select(x => ($"load{x.Task}", x.Due, receiver.Url("d", x.Task, delayedCallTime))), WorkersOf);
        if (DateTime.Now > start.AddSeconds(-1)) throw new InvalidOperationException("The tasks were not ready before the first one was due");
        await Task.Delay(start - DateTime.Now);

        var before = await Database.ReadCounters();
        int expected = (kind == "http" ? load?.Runs ?? 0 : 0) + delayed;
        int measured = backlog > 0 || burst > 0 ? 5 : seconds;
        await Wait(start.AddSeconds(measured));
        if (backlog > 0 || burst > 0) await Drain();
        var end = DateTime.Now;
        var after = await Database.ReadCounters();
        result.Usage = sampler.Summary(start.AddSeconds(1), end);
        result.DiskSyncDuring = sampler.DiskSync(start, end);
        result.Database = Database.Difference(before, after);
        if (kind != "http") await Task.Delay(3000);
        await Drain();
        //Results and logs are saved after the call
        await Task.Delay(4000);

        double window = backlog > 0 || burst > 0 ? (end - start).TotalSeconds : seconds;
        var scheduledCalls = kind == "http" ? receiver.Scheduled.ToList() : await CallsFromRecords(ids);
        if (load != null) result.Scheduled = Flow.Of(Enumerable.Range(0, tasks).SelectMany(i => load.Due(i).Select(x => (i, x))).ToList(), scheduledCalls, start, window, 1000);
        if (delayed > 0) result.Delayed = Flow.Of(due, receiver.Delayed.ToList(), start, window, 2000);
        result.Records = await Records();
        if (seconds >= 300) result.Extra = new
        {
            MemoryTrend = Enumerable.Range(1, workers).Select(i => $"worker{i}").Append("master").ToDictionary(x => x, x => sampler.MemoryTrend(x, start, end, 10)),
            DiskSyncTrend = Enumerable.Range(0, 10).Select(i => sampler.DiskSync(start + (end - start) / 10 * i, start + (end - start) / 10 * (i + 1))?.P50).ToList()
        };

        async Task Drain()
        {
            var last = DateTime.Now;
            int count = 0;
            while (DateTime.Now < start.AddSeconds(measured + drain))
            {
                int now = receiver.Scheduled.Count + receiver.Delayed.Count;
                if (now >= expected) return;
                if (now != count) (count, last) = (now, DateTime.Now);
                if (DateTime.Now > last.AddSeconds(15)) return;
                CheckOverload();
                await Task.Delay(50);
            }
        }
    };
}

int[] TasksPerWorker(int tasks) => Enumerable.Range(1, workers).Select(w => Enumerable.Range(0, tasks).Count(i => WorkersOf(i).Contains(Cluster.WorkerName(w)))).ToArray();

async Task Wait(DateTime end)
{
    while (DateTime.Now < end)
    {
        CheckOverload();
        await Task.Delay(TimeSpan.FromMilliseconds(Math.Clamp((end - DateTime.Now).TotalMilliseconds, 1, 500)));
    }
}

void CheckOverload()
{
    if (sampler.Overload != null) throw new InvalidOperationException($"Stopped: {sampler.Overload}");
}

//A task in a package calls nothing, so its runs are taken from the records
async Task<List<Receiver.Call>> CallsFromRecords(List<Guid> ids)
{
    var index = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
    using var db = Database.Open();
    return (await db.ScheduleTraces.AsNoTracking().Where(x => x.Result == (int)ScheduleRunResult.Success).Select(x => new { x.ScheduleId, x.StartTime }).ToListAsync())
        .Where(x => index.ContainsKey(x.ScheduleId)).Select(x => new Receiver.Call(index[x.ScheduleId], x.StartTime)).ToList();
}

async Task<Dictionary<string, int>> Records()
{
    using var db = Database.Open();
    var records = (await db.ScheduleTraces.GroupBy(x => x.Result).Select(x => new { x.Key, Count = x.Count() }).ToListAsync()).ToDictionary(x => $"run {(ScheduleRunResult)x.Key}", x => x.Count);
    foreach (var x in await db.ScheduleDelayeds.GroupBy(x => x.Status).Select(x => new { x.Key, Count = x.Count() }).ToListAsync()) records[$"delayed {(ScheduleDelayStatus)x.Key}"] = x.Count;
    records["logs"] = await db.SystemLogs.CountAsync();
    return records;
}

void AddPackage()
{
    var plugins = Path.Combine(cluster.MasterFolder, "wwwroot", "plugins");
    Directory.CreateDirectory(plugins);
    var file = Path.Combine(plugins, "Hos.ScheduleMaster.Demo.zip");
    File.Delete(file);
    using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
    foreach (var part in Directory.GetFiles(Path.Combine(published, "demo")))
    {
        //The worker has its own copy, and a task that derives from another one is not accepted
        if (!Path.GetFileName(part).StartsWith("Hos.ScheduleMaster.Base.")) zip.CreateEntryFromFile(part, Path.GetFileName(part));
    }
}

Func<Task> Capacity()
{
    int tasks = options.Number("tasks", 1000);
    string kind = options.Text("kind", "http");
    int seconds = options.Number("seconds", 30);
    return async () =>
    {
        if (kind == "assembly") AddPackage();
        await cluster.StartWorkers(workers, threads);
        await Task.Delay(8000);
        var empty = sampler.Summary(DateTime.Now.AddSeconds(-4), DateTime.Now)["worker1"];
        //Starts tomorrow, so nothing runs during the test
        var load = new ScheduledLoad { Tasks = tasks, Interval = 60, Start = WholeSecond(DateTime.Now.AddDays(1)), Seconds = 3600 };
        await (kind == "assembly" ? load.Save(WorkersOf, null, "Hos.ScheduleMaster.Demo", "Hos.ScheduleMaster.Demo.Simple") : load.Save(WorkersOf, i => receiver.Url("s", i, 0)));
        Database.Analyze();
        //The workers compare their tasks with the database every 10 seconds
        var expected = TasksPerWorker(tasks);
        await cluster.WaitUntilLoaded(new[] { 1 }, 30);
        var loading = DateTime.Now;
        await cluster.WaitUntilLoaded(expected, 600);
        double loadSeconds = (DateTime.Now - loading).TotalSeconds;
        CheckOverload();
        await Task.Delay(5000);
        var from = DateTime.Now;
        await Wait(from.AddSeconds(seconds));
        result.Usage = sampler.Summary(from, DateTime.Now);
        var full = result.Usage["worker1"];
        result.Extra = new { LoadSeconds = Math.Round(loadSeconds, 1), TasksPerSecond = Math.Round(expected[0] / loadSeconds), EmptyMemory = empty.MemoryAverage, KilobytesPerTask = Math.Round((full.MemoryAverage - empty.MemoryAverage) * 1024 / expected[0], 1) };
    };
}

Func<Task> Create()
{
    int concurrency = options.Number("concurrency", 10);
    int seconds = options.Number("seconds", 20);
    return async () =>
    {
        await cluster.StartWorkers(workers, threads);
        //The account that a new installation starts with
        string password = SecurityHelper.MD5("111111");
        using var http = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = concurrency }) { BaseAddress = new Uri(cluster.MasterUrl) };
        http.DefaultRequestHeaders.Add("ms_auth_user", "admin");
        http.DefaultRequestHeaders.Add("ms_auth_secret", SecurityHelper.MD5($"admin{password}admin"));
        int created = 0, failed = 0;
        string error = null;
        var times = new System.Collections.Concurrent.ConcurrentBag<double>();
        async Task Send(int i, bool count)
        {
            var form = new Dictionary<string, string>
            {
                ["SourceApp"] = "loadtest", ["Topic"] = "load", ["ContentKey"] = $"create{i}", ["DelayTimeSpan"] = "36000", ["DelayAbsoluteTime"] = DateTime.Now.AddHours(10).ToString("yyyy-MM-dd HH:mm:ss"),
                ["CreateUserName"] = "admin", ["NotifyUrl"] = receiver.Url("d", i, 0), ["NotifyDataType"] = "application/json", ["NotifyBody"] = "{\"order\":\"2026122400001\"}"
            };
            foreach (var (worker, n) in WorkersOf(i).Select((x, n) => (x, n))) form[$"Executors[{n}]"] = worker;
            var watch = Stopwatch.StartNew();
            using var response = await http.PostAsync("/api/DelayTask/Create", new FormUrlEncodedContent(form));
            var text = await response.Content.ReadAsStringAsync();
            if (!count) return;
            bool ok = response.IsSuccessStatusCode && JsonSerializer.Deserialize<ServiceResponseMessage>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web)).Success;
            if (ok)
            {
                times.Add(watch.Elapsed.TotalMilliseconds);
                Interlocked.Increment(ref created);
            }
            else
            {
                error ??= text;
                Interlocked.Increment(ref failed);
            }
        }
        for (int i = 0; i < 50; i++) await Send(-i, false);
        int next = 0;
        var before = await Database.ReadCounters();
        var start = DateTime.Now;
        var end = start.AddSeconds(seconds);
        await Task.WhenAll(Enumerable.Range(0, concurrency).Select(_ => Task.Run(async () =>
        {
            while (DateTime.Now < end && sampler.Overload == null) await Send(Interlocked.Increment(ref next), true);
        })));
        double took = (DateTime.Now - start).TotalSeconds;
        result.Usage = sampler.Summary(start.AddSeconds(1), DateTime.Now);
        result.DiskSyncDuring = sampler.DiskSync(start, DateTime.Now);
        result.Database = Database.Difference(before, await Database.ReadCounters());
        CheckOverload();
        result.Records = await Records();
        result.Extra = new { Created = created, Failed = failed, FirstError = error, PerSecond = Math.Round(created / took, 1), Milliseconds = Lag.Of(times) };
    };
}

void Print()
{
    Console.WriteLine($"== {name} ({result.Provider}) disk sync {result.DiskSyncBefore?.P50}/{result.DiskSyncDuring?.P50}/{result.DiskSyncAfter?.P50} ms {result.Error}");
    foreach (var (kind, flow) in new[] { ("scheduled", result.Scheduled), ("delayed", result.Delayed) })
    {
        if (flow == null) continue;
        Console.WriteLine($"{kind,-9} plan {flow.PlannedPerSecond}/s got {flow.ArrivedPerSecond}/s throughput {flow.Throughput}/s best {flow.BestSecond} | {flow.Arrived}/{flow.Planned} missing {flow.Missing} repeated {flow.Repeated} | lag p50 {flow.Lag?.P50} p95 {flow.Lag?.P95} p99 {flow.Lag?.P99} max {flow.Lag?.Max} ms | quarters {string.Join(" ", flow.LagByQuarter ?? new())} | done {flow.FinishedAfterSeconds}s | {(flow.KeepsUp ? "OK" : "BEHIND")}");
    }
    if (result.Extra != null) Console.WriteLine(JsonSerializer.Serialize(result.Extra));
    if (result.Records != null) Console.WriteLine(string.Join(", ", result.Records.Select(x => $"{x.Key}: {x.Value}")));
    foreach (var (process, usage) in result.Usage ?? new())
    {
        if (usage != null) Console.WriteLine($"  {process,-9} cpu {usage.CpuAverage,6}% max {usage.CpuMax,6}%  memory {usage.MemoryAverage,7} MB max {usage.MemoryMax,7}  threads {usage.ThreadsMax}");
    }
    if (result.Database != null) Console.WriteLine(JsonSerializer.Serialize(result.Database, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    foreach (var (text, count) in result.Problems.Take(6)) Console.WriteLine($"  {count} x {text}");
}
