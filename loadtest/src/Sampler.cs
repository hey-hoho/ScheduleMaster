using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Hos.ScheduleMaster.LoadTest;

public record Usage(double CpuAverage, double CpuMax, double MemoryAverage, double MemoryMax, double MemoryLast, int ThreadsMax);

/// <summary>
/// Notes every second how much CPU and memory each process uses. CPU is in percent of one core, memory in MB.
/// </summary>
public class Sampler : IDisposable
{
    private record Sample(DateTime Time, double Cpu, double Memory, int Threads);

    private readonly Dictionary<string, Process> _processes = new();
    private readonly Dictionary<string, TimeSpan> _lastCpu = new();
    private readonly Dictionary<string, List<Sample>> _samples = new();
    private readonly CancellationTokenSource _stop = new();
    private Process _docker;
    private string _dockerName;
    private Thread _thread;
    private readonly List<(DateTime Time, double Milliseconds)> _disk = new();
    private Thread _diskThread;

    /// <summary>
    /// Why the test must stop to keep the computer usable
    /// </summary>
    public string Overload { get; private set; }

    public void Watch(string name, Process process)
    {
        lock (_samples)
        {
            _processes[name] = process;
            _samples[name] = new();
        }
    }

    /// <summary>
    /// A database in a container; its CPU and memory come from "docker stats"
    /// </summary>
    public void WatchContainer(string name, string container)
    {
        _dockerName = name;
        lock (_samples) _samples[name] = new();
        _docker = Process.Start(new ProcessStartInfo("docker", $"stats {container} --format \"{{{{.CPUPerc}}}} {{{{.MemUsage}}}}\"") { RedirectStandardOutput = true, UseShellExecute = false });
        _docker.OutputDataReceived += (_, e) =>
        {
            //12.34% 512.3MiB / 1.8GiB, with control characters that clear the screen
            var match = System.Text.RegularExpressions.Regex.Match(e.Data ?? "", @"([\d.]+)% ([\d.]+)(KiB|MiB|GiB)");
            if (!match.Success) return;
            double memory = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * match.Groups[3].Value switch { "GiB" => 1024, "MiB" => 1, _ => 1 / 1024d };
            lock (_samples) _samples[name].Add(new(DateTime.Now, double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), memory, 0));
        };
        _docker.BeginOutputReadLine();
    }

    public void Start()
    {
        lock (_samples) _samples["computer"] = new();
        _thread = new Thread(() =>
        {
            var last = Stopwatch.GetTimestamp();
            var (lastBusy, lastTotal) = SystemCpu();
            int full = 0;
            while (!_stop.Token.WaitHandle.WaitOne(1000))
            {
                double seconds = Stopwatch.GetElapsedTime(last).TotalSeconds;
                last = Stopwatch.GetTimestamp();
                lock (_samples)
                {
                    foreach (var (name, process) in _processes)
                    {
                        try
                        {
                            var (cpu, memory, threads) = Read(process);
                            if (_lastCpu.TryGetValue(name, out var before))
                            {
                                _samples[name].Add(new(DateTime.Now, (cpu - before).TotalSeconds / seconds * 100, memory / 1048576d, threads));
                            }
                            _lastCpu[name] = cpu;
                        }
                        catch (InvalidOperationException) { }
                    }
                    var (busy, total) = SystemCpu();
                    double all = total > lastTotal ? (busy - lastBusy) * 100d / (total - lastTotal) : 0;
                    (lastBusy, lastTotal) = (busy, total);
                    double free = FreeMemory();
                    _samples["computer"].Add(new(DateTime.Now, all, free, 0));
                    full = all > 97 ? full + 1 : 0;
                    if (free < 1200) Overload ??= $"only {free:0} MB of memory left";
                    if (full >= 15) Overload ??= "the CPU was full for 15 seconds";
                }
            }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>
    /// CPU of "computer" is in percent of all cores, and its memory is what is free
    /// </summary>
    public Dictionary<string, Usage> Summary(DateTime from, DateTime to)
    {
        lock (_samples)
        {
            return _samples.ToDictionary(x => x.Key, x =>
            {
                var range = x.Value.Where(s => s.Time >= from && s.Time <= to).ToList();
                if (range.Count == 0) return null;
                return new Usage(Round(range.Average(s => s.Cpu)), Round(range.Max(s => s.Cpu)), Round(range.Average(s => s.Memory)), Round(range.Max(s => s.Memory)), Round(range[^1].Memory), range.Max(s => s.Threads));
            });
        }
    }

    /// <summary>
    /// The memory of a process over time, one value for each period
    /// </summary>
    public List<double> MemoryTrend(string name, DateTime from, DateTime to, int periods)
    {
        lock (_samples)
        {
            double length = (to - from).TotalSeconds / periods;
            return Enumerable.Range(0, periods).Select(i => _samples[name].Where(s => s.Time >= from.AddSeconds(i * length) && s.Time < from.AddSeconds((i + 1) * length)).ToList())
                .Where(x => x.Count > 0).Select(x => Round(x.Average(s => s.Memory))).ToList();
        }
    }

    private static double Round(double value) => Math.Round(value, 1);

    public void Dispose()
    {
        _stop.Cancel();
        _thread?.Join(3000);
        _diskThread?.Join(3000);
        if (_docker is { HasExited: false }) _docker.Kill(true);
        _docker?.Dispose();
    }

    /// <summary>
    /// Milliseconds to write 4 KB safely to the disk
    /// </summary>
    public static Lag DiskSync(string folder)
    {
        using var disk = new Disk(folder, "disk-sync.tmp");
        return Milliseconds(Enumerable.Range(0, 300).Select(_ => disk.Sync()));
    }

    /// <summary>
    /// The same during the test, once a second
    /// </summary>
    public Lag DiskSync(DateTime from, DateTime to)
    {
        lock (_disk) return Milliseconds(_disk.Where(x => x.Time >= from && x.Time <= to).Select(x => x.Milliseconds));
    }

    public void WatchDisk(string folder)
    {
        _diskThread = new Thread(() =>
        {
            using var disk = new Disk(folder, "disk-watch.tmp");
            while (!_stop.Token.WaitHandle.WaitOne(1000))
            {
                double time = disk.Sync();
                lock (_disk) _disk.Add((DateTime.Now, time));
            }
        }) { IsBackground = true };
        _diskThread.Start();
    }

    //Lag rounds to 0.1, which is too coarse here
    private static Lag Milliseconds(IEnumerable<double> times)
    {
        var lag = Lag.Of(times.Select(x => x * 100));
        return lag == null ? null : new(Round2(lag.P50), Round2(lag.P95), Round2(lag.P99), Round2(lag.Max));

        static double Round2(double value) => Math.Round(value / 100, 2);
    }

    private sealed class Disk : IDisposable
    {
        private const int Blocks = 1000;
        private readonly FileStream _file;
        private readonly byte[] _data = new byte[4096];
        private int _next;

        public Disk(string folder, string name)
        {
            _file = new FileStream(Path.Combine(folder, name), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            _file.SetLength(Blocks * _data.Length);
            _file.Flush(true);
        }

        public double Sync()
        {
            _file.Position = _next++ % Blocks * _data.Length;
            _file.Write(_data);
            var start = Stopwatch.GetTimestamp();
            _file.Flush(true);
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        public void Dispose() => _file.Dispose();
    }

    #region Operating system

    private static (TimeSpan Cpu, long Memory, int Threads) Read(Process process)
    {
        if (OperatingSystem.IsWindows() && Environment.Is64BitProcess && _systemList.Contains(process.Id)) return ReadFromSystemList(process.Id);
        try
        {
            process.Refresh();
            return (process.TotalProcessorTime, process.WorkingSet64, process.Threads.Count);
        }
        catch (System.ComponentModel.Win32Exception) when (OperatingSystem.IsWindows())
        {
            //A database that runs as a service cannot be opened without administrator rights, but the list of all processes has the same numbers
            _systemList.Add(process.Id);
            return ReadFromSystemList(process.Id);
        }
    }

    private static readonly HashSet<int> _systemList = new();

    private static (TimeSpan, long, int) ReadFromSystemList(int id)
    {
        const int SystemProcessInformation = 5;
        int size = 1 << 20;
        while (true)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                int status = NtQuerySystemInformation(SystemProcessInformation, buffer, size, out int needed);
                if (status == unchecked((int)0xC0000004))
                {
                    size = needed + (1 << 16);
                    continue;
                }
                if (status != 0) throw new InvalidOperationException($"NtQuerySystemInformation: {status:x}");
                //SYSTEM_PROCESS_INFORMATION on a 64-bit system
                for (var entry = buffer; ; entry += Marshal.ReadInt32(entry))
                {
                    if (Marshal.ReadInt64(entry, 80) == id)
                    {
                        return (new TimeSpan(Marshal.ReadInt64(entry, 40) + Marshal.ReadInt64(entry, 48)), Marshal.ReadInt64(entry, 144), Marshal.ReadInt32(entry, 4));
                    }
                    if (Marshal.ReadInt32(entry) == 0) throw new InvalidOperationException($"Process {id} has ended");
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int kind, IntPtr buffer, int size, out int needed);

    private static (long Busy, long Total) SystemCpu()
    {
        if (OperatingSystem.IsWindows())
        {
            GetSystemTimes(out long idle, out long kernel, out long user);
            //The time of the kernel includes the idle time
            return (kernel + user - idle, kernel + user);
        }
        var parts = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(long.Parse).ToArray();
        return (parts.Sum() - parts[3] - parts[4], parts.Sum());
    }

    private static double FreeMemory()
    {
        if (OperatingSystem.IsWindows())
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            GlobalMemoryStatusEx(ref status);
            return status.AvailablePhysical / 1048576d;
        }
        var line = File.ReadLines("/proc/meminfo").First(x => x.StartsWith("MemAvailable"));
        return long.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) / 1024d;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    #endregion
}
