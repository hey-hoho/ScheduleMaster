using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace Hos.ScheduleMaster.LoadTest;

/// <summary>
/// One master and some workers, started from published copies
/// </summary>
public class Cluster : IDisposable
{
    private readonly string _published;
    private readonly string _folder;
    private readonly int _port;
    private readonly List<Process> _processes = new();
    private readonly ConcurrentDictionary<string, int> _problems = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    public Sampler Sampler { get; }

    /// <summary>
    /// Warnings and errors in the output of the programs, with the number of times
    /// </summary>
    public IReadOnlyDictionary<string, int> Problems => _problems;

    public string MasterUrl => $"http://127.0.0.1:{_port}";

    public Cluster(string published, string folder, int port, Sampler sampler)
    {
        _published = Path.GetFullPath(published);
        _folder = Path.GetFullPath(folder);
        _port = port;
        Sampler = sampler;
    }

    public static string WorkerName(int number) => $"lt-worker{number}";

    private string WorkerUrl(int number) => $"http://127.0.0.1:{_port + number}";

    public async Task StartMaster()
    {
        Launch("master", Copy("web", "master"), "Hos.ScheduleMaster.Web.dll", _port, "--identity=lt-master");
        await Until(async () => (await Http.GetAsync(MasterUrl)).IsSuccessStatusCode, 90, "the master does not answer");
    }

    public string MasterFolder => Path.Combine(_folder, "master");

    public async Task StartWorkers(int count, int threads)
    {
        for (int i = 1; i <= count; i++)
        {
            Launch($"worker{i}", Copy("worker", $"worker{i}"), "Hos.ScheduleMaster.QuartzHost.dll", _port + i, $"--identity={WorkerName(i)} --maxc={threads}");
        }
        for (int i = 1; i <= count; i++)
        {
            int number = i;
            await Until(async () => (await Http.GetAsync($"{WorkerUrl(number)}/health/ready")).IsSuccessStatusCode, 90, $"worker {number} does not register");
        }
    }

    /// <summary>
    /// Waits until every worker has loaded its scheduled tasks
    /// </summary>
    public async Task WaitUntilLoaded(int[] tasks, int seconds)
    {
        for (int i = 1; i <= tasks.Length; i++)
        {
            int number = i;
            await Until(async () =>
            {
                using var status = JsonDocument.Parse(await Http.GetStringAsync($"{WorkerUrl(number)}/api/server/status"));
                return status.RootElement.GetProperty("tasks").GetInt32() >= tasks[number - 1];
            }, seconds, $"worker {number} has not loaded its {tasks[number - 1]} tasks", 100);
        }
    }

    private static async Task Until(Func<Task<bool>> check, int seconds, string problem, int pause = 300)
    {
        var start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < seconds)
        {
            try
            {
                if (await check()) return;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            await Task.Delay(pause);
        }
        throw new TimeoutException($"{problem} after {seconds} seconds");
    }

    /// <summary>
    /// Each worker needs a folder of its own for the task packages
    /// </summary>
    private string Copy(string source, string name)
    {
        var target = Path.Combine(_folder, name);
        var from = Path.Combine(_published, source);
        var files = Directory.GetFiles(from, "*", SearchOption.AllDirectories);
        //Written last, so that a copy that was interrupted or is from an older build is made again
        var mark = Path.Combine(target, "copied.txt");
        var version = $"{files.Length} {files.Max(File.GetLastWriteTimeUtc):O}";
        if (!File.Exists(mark) || File.ReadAllText(mark) != version)
        {
            if (Directory.Exists(target)) Directory.Delete(target, true);
            foreach (var file in files)
            {
                var to = Path.Combine(target, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(file, to);
            }
            File.WriteAllText(mark, version);
        }
        //Packages of earlier tests
        var plugins = Path.Combine(target, "wwwroot", "plugins");
        if (source == "worker" && Directory.Exists(plugins)) Directory.Delete(plugins, true);
        return target;
    }

    private void Launch(string name, string folder, string program, int port, string arguments)
    {
        var info = new ProcessStartInfo("dotnet", $"{program} --urls=http://127.0.0.1:{port} --ip=127.0.0.1 --port={port} {arguments}")
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        var process = Process.Start(info);
        var log = new StreamWriter(Path.Combine(_folder, $"{name}.log")) { AutoFlush = false };
        bool problem = false;
        void Write(string line)
        {
            if (line == null) return;
            lock (log)
            {
                if (log.BaseStream == null) return;
                log.WriteLine(line);
                //The text of a warning is on the line after its category
                if ((problem || line.StartsWith("[ScheduleMaster]")) && !line.Contains("Health check")) _problems.AddOrUpdate($"{name}: {(line.Length > 160 ? line[..160] : line).Trim()}", 1, (_, x) => x + 1);
                problem = line.StartsWith("warn:") || line.StartsWith("fail:") || line.StartsWith("crit:");
            }
        }
        process.OutputDataReceived += (_, e) => Write(e.Data);
        process.ErrorDataReceived += (_, e) => Write(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.Exited += (_, _) => { lock (log) log.Dispose(); };
        process.EnableRaisingEvents = true;
        _processes.Add(process);
        Sampler.Watch(name, process);
    }

    public void Dispose()
    {
        foreach (var process in _processes)
        {
            try
            {
                process.Kill(true);
                process.WaitForExit(5000);
            }
            catch (InvalidOperationException) { }
        }
    }
}
