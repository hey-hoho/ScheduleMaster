using System.Data.Common;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.LoadTest;

public static class Database
{
    private static readonly string[] Tables =
    {
        "schedules", "schedulehttpoptions", "scheduleexecutors", "schedulelocks", "schedulekeepers", "schedulereferences",
        "scheduledelayeds", "scheduletraces", "systemlogs", "tracestatistics", "servernodes"
    };

    /// <summary>
    /// The tests empty the tables, so they only run on a database (or an Oracle user) that was made for them
    /// </summary>
    public static void Configure()
    {
        var connection = Environment.GetEnvironmentVariable("DbConnector__ConnectionString") ?? throw new InvalidOperationException("Set DbConnector__Provider and DbConnector__ConnectionString");
        var provider = Enum.Parse<DbProvider>(Environment.GetEnvironmentVariable("DbConnector__Provider") ?? "mysql", true);
        var parts = new DbConnectionStringBuilder { ConnectionString = connection };
        var keys = provider == DbProvider.Oracle ? new[] { "user id" } : new[] { "database", "initial catalog" };
        var name = keys.Where(parts.ContainsKey).Select(x => parts[x].ToString()).FirstOrDefault() ?? "";
        if (!name.Contains("loadtest", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The tests delete all data, so the name of the {(provider == DbProvider.Oracle ? "user" : "database")} must contain \"loadtest\", but it is \"{name}\"");
        }
        ConfigurationCache.DbConnector = new DbConnector { Provider = provider, ConnectionString = connection, Version = Environment.GetEnvironmentVariable("DbConnector__Version") };
    }

    public static DbProvider Provider => ConfigurationCache.DbConnector.Provider;

    public static SmDbContext Open() => new();

    public static void Empty()
    {
        using var db = Open();
        db.Database.SetCommandTimeout(300);
        foreach (var table in Tables)
        {
#pragma warning disable EF1002
            db.Database.ExecuteSqlRaw($"TRUNCATE TABLE {(Provider == DbProvider.Oracle ? $"\"{table}\"" : table)}");
#pragma warning restore EF1002
        }
    }

    /// <summary>
    /// Adds rows in batches, on a few connections
    /// </summary>
    public static async Task Add<T>(IReadOnlyCollection<T> rows) where T : class
    {
        await Parallel.ForEachAsync(rows.Chunk(1000), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (batch, token) =>
        {
            using var db = Open();
            db.Database.SetCommandTimeout(120);
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            db.Set<T>().AddRange(batch);
            await db.SaveChangesAsync(token);
        });
    }

    /// <summary>
    /// Lets the database know how much data there is now; it would otherwise find out in the middle of the test
    /// </summary>
    public static void Analyze()
    {
        using var db = Open();
        db.Database.SetCommandTimeout(120);
        if (Provider == DbProvider.MySQL) db.Database.ExecuteSqlRaw("ANALYZE TABLE scheduledelayeds, scheduleexecutors, schedules, schedulelocks");
        if (Provider == DbProvider.PostgreSQL) db.Database.ExecuteSqlRaw("ANALYZE");
    }

    private static async Task<List<object[]>> Read(string sql)
    {
        using var db = Open();
        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = await command.ExecuteReaderAsync();
        var rows = new List<object[]>();
        while (await reader.ReadAsync())
        {
            var row = new object[reader.FieldCount];
            reader.GetValues(row);
            rows.Add(row);
        }
        return rows;
    }

    public record Counters(DateTime Time, Dictionary<string, double> Status, Dictionary<string, (string Text, double Count, double Seconds, double LockSeconds)> Statements);

    /// <summary>
    /// What MySQL has done so far: on the whole server, and for each kind of statement in this database
    /// </summary>
    public static async Task<Counters> ReadCounters()
    {
        if (Provider != DbProvider.MySQL) return null;
        var status = (await Read("SHOW GLOBAL STATUS WHERE Variable_name IN ('Questions','Com_commit','Innodb_row_lock_waits','Innodb_row_lock_time','Innodb_os_log_fsyncs','Threads_connected','Threads_running','Innodb_data_written')"))
            .ToDictionary(x => x[0].ToString(), x => double.Parse(x[1].ToString()));
        var statements = (await Read("SELECT digest, MAX(digest_text), SUM(count_star), SUM(sum_timer_wait)/1e12, SUM(sum_lock_time)/1e12 FROM performance_schema.events_statements_summary_by_digest WHERE schema_name = DATABASE() GROUP BY digest"))
            .ToDictionary(x => x[0].ToString(), x => (x[1].ToString(), Convert.ToDouble(x[2]), Convert.ToDouble(x[3]), Convert.ToDouble(x[4])));
        return new(DateTime.Now, status, statements);
    }

    public static object Difference(Counters before, Counters after)
    {
        if (before == null) return null;
        double seconds = (after.Time - before.Time).TotalSeconds;
        double PerSecond(string name) => Math.Round((after.Status[name] - before.Status[name]) / seconds, 1);
        double waits = after.Status["Innodb_row_lock_waits"] - before.Status["Innodb_row_lock_waits"];
        return new
        {
            Seconds = Math.Round(seconds, 1),
            StatementsPerSecond = PerSecond("Questions"),
            LogFsyncsPerSecond = PerSecond("Innodb_os_log_fsyncs"),
            MegabytesWrittenPerSecond = Math.Round(PerSecond("Innodb_data_written") / 1048576, 2),
            RowLockWaitsPerSecond = PerSecond("Innodb_row_lock_waits"),
            RowLockWaitMilliseconds = waits > 0 ? Math.Round((after.Status["Innodb_row_lock_time"] - before.Status["Innodb_row_lock_time"]) / waits, 1) : 0,
            Connections = after.Status["Threads_connected"],
            Top = after.Statements.Select(x =>
            {
                var old = before.Statements.GetValueOrDefault(x.Key);
                return (x.Value.Text, Count: x.Value.Count - old.Count, Seconds: x.Value.Seconds - old.Seconds);
            }).Where(x => x.Count > 0).OrderByDescending(x => x.Seconds).Take(8)
            .Select(x => new { Sql = x.Text.Length > 170 ? x.Text[..170] : x.Text, x.Count, TotalSeconds = Math.Round(x.Seconds, 2), AverageMilliseconds = Math.Round(x.Seconds / x.Count * 1000, 2) }).ToList()
        };
    }
}
