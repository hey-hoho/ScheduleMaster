namespace Hos.ScheduleMaster.LoadTest;

/// <summary>
/// How late the calls came, in milliseconds
/// </summary>
public record Lag(double P50, double P95, double P99, double Max)
{
    public static Lag Of(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        if (sorted.Count == 0) return null;
        double At(double share) => Math.Round(sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(share * sorted.Count) - 1)], 1);
        return new(At(0.5), At(0.95), At(0.99), Math.Round(sorted[^1], 1));
    }
}

public class Flow
{
    public int Planned { get; set; }

    /// <summary>
    /// Planned runs that happened
    /// </summary>
    public int Arrived { get; set; }

    public int Missing => Planned - Arrived;

    /// <summary>
    /// Calls that came more often than planned
    /// </summary>
    public int Repeated { get; set; }

    public double PlannedPerSecond { get; set; }

    /// <summary>
    /// Calls that arrived in the measured time, per second
    /// </summary>
    public double ArrivedPerSecond { get; set; }

    /// <summary>
    /// The most calls in one second
    /// </summary>
    public int BestSecond { get; set; }

    /// <summary>
    /// From the first planned time until the last call, with the time after the measured part
    /// </summary>
    public double FinishedAfterSeconds { get; set; }

    /// <summary>
    /// Calls per second from the first planned time until the last call. For runs that are all due at once this is the highest rate.
    /// </summary>
    public double Throughput { get; set; }

    public Lag Lag { get; set; }

    /// <summary>
    /// The median for each quarter of the planned runs; it grows when the system cannot keep up
    /// </summary>
    public List<double> LagByQuarter { get; set; }

    /// <summary>
    /// Nothing is lost or repeated, 99% of the calls are at most a second late for scheduled tasks and two for delayed ones
    /// (which are only looked for once a second), and the delay does not grow
    /// </summary>
    public bool KeepsUp { get; set; }

    public static Flow Of(IReadOnlyList<(int Task, DateTime Due)> planned, IEnumerable<Receiver.Call> calls, DateTime start, double seconds, double limit)
    {
        var arrivals = calls.GroupBy(x => x.Task).ToDictionary(x => x.Key, x => x.Select(c => c.Time).Order().ToList());
        var flow = new Flow { Planned = planned.Count, PlannedPerSecond = Math.Round(planned.Count / seconds, 1) };
        var late = new List<(DateTime Due, double Lag)>();
        //The runs of a task happen in the order they were planned in
        foreach (var task in planned.GroupBy(x => x.Task))
        {
            var due = task.Select(x => x.Due).Order().ToList();
            var times = arrivals.GetValueOrDefault(task.Key) ?? new();
            flow.Repeated += Math.Max(0, times.Count - due.Count);
            for (int i = 0; i < Math.Min(due.Count, times.Count); i++) late.Add((due[i], (times[i] - due[i]).TotalMilliseconds));
        }
        var all = arrivals.Values.SelectMany(x => x).Order().ToList();
        flow.Arrived = late.Count;
        flow.ArrivedPerSecond = Math.Round(all.Count(x => x < start.AddSeconds(seconds)) / seconds, 1);
        if (all.Count == 0) return flow;
        flow.BestSecond = all.GroupBy(x => (long)(x - start).TotalSeconds).Max(x => x.Count());
        flow.FinishedAfterSeconds = Math.Round((all[^1] - start).TotalSeconds, 1);
        flow.Throughput = Math.Round(all.Count / Math.Max(1, (all[^1] - start).TotalSeconds), 1);
        flow.Lag = Lag.Of(late.Select(x => x.Lag));
        flow.LagByQuarter = late.OrderBy(x => x.Due).Chunk(Math.Max(1, (late.Count + 3) / 4)).Select(x => Lag.Of(x.Select(l => l.Lag)).P50).ToList();
        flow.KeepsUp = flow.Missing == 0 && flow.Repeated == 0 && flow.Lag.P99 <= limit && flow.LagByQuarter[^1] <= flow.LagByQuarter[0] + limit / 2;
        return flow;
    }
}

public class Result
{
    public string Name { get; set; }

    public string Scenario { get; set; }

    public DateTime Time { get; set; } = DateTime.Now;

    public string Provider { get; set; }

    public IDictionary<string, string> Options { get; set; }

    public Flow Scheduled { get; set; }

    public Flow Delayed { get; set; }

    /// <summary>
    /// The rows of the run records and the state of the delayed tasks in the database afterwards
    /// </summary>
    public Dictionary<string, int> Records { get; set; }

    public object Extra { get; set; }

    /// <summary>
    /// Milliseconds to write 4 KB safely to the disk, before, during and after the test. The database waits for this at every
    /// commit, and it can change a lot on the same computer: results can only be compared when it is about the same.
    /// </summary>
    public Lag DiskSyncBefore { get; set; }

    public Lag DiskSyncDuring { get; set; }

    public Lag DiskSyncAfter { get; set; }

    public Dictionary<string, Usage> Usage { get; set; }

    public object Database { get; set; }

    public int MaxCallsAtOnce { get; set; }

    public IReadOnlyDictionary<string, int> Problems { get; set; }

    public string Error { get; set; }
}
