using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Hos.ScheduleMaster.LoadTest;

/// <summary>
/// Turns the saved results of a folder into Markdown tables
/// </summary>
public static class Summary
{
    public static string Of(string folder)
    {
        var results = Directory.GetFiles(folder, "*.json").Select(x => JsonDocument.Parse(File.ReadAllText(x)).RootElement).OrderBy(x => x.GetProperty("Time").GetDateTime()).ToList();
        var text = new StringBuilder();
        foreach (var flow in new[] { "Scheduled", "Delayed" })
        {
            var rows = results.Where(x => Has(x, flow, out _)).ToList();
            if (rows.Count == 0) continue;
            text.AppendLine($"### {flow} tasks").AppendLine()
                .AppendLine("| Test | Planned | Missing | Repeated | Runs/s | p50 ms | p99 ms | Max ms | Keeps up | Worker CPU % | Worker MB | Database CPU % | Disk sync ms |")
                .AppendLine("|---|--:|--:|--:|--:|--:|--:|--:|:-:|--:|--:|--:|--:|");
            foreach (var x in rows)
            {
                Has(x, flow, out var f);
                Has(f, "Lag", out var lag);
                text.AppendLine($"| {x.GetProperty("Name")} | {f.GetProperty("Planned")} | {f.GetProperty("Missing")} | {f.GetProperty("Repeated")} | {f.GetProperty("Throughput")} | {Number(lag, "P50")} | {Number(lag, "P99")} | {Number(lag, "Max")} | {(f.GetProperty("KeepsUp").GetBoolean() ? "yes" : "no")} | {Use(x, "worker1", "CpuAverage")} | {Use(x, "worker1", "MemoryMax")} | {Use(x, "database", "CpuAverage")} | {Sync(x)} |");
            }
            text.AppendLine();
        }
        var others = results.Where(x => !Has(x, "Scheduled", out _) && !Has(x, "Delayed", out _)).ToList();
        if (others.Count > 0) text.AppendLine("### Other tests").AppendLine();
        foreach (var x in others) text.AppendLine($"- {x.GetProperty("Name")}: {(Has(x, "Error", out var error) ? $"**{error}**" : Has(x, "Extra", out var extra) ? JsonSerializer.Serialize(extra) : "")}");
        return text.ToString();
    }

    private static bool Has(JsonElement parent, string name, out JsonElement value)
    {
        value = default;
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;
    }

    private static string Number(JsonElement parent, string name) => Has(parent, name, out var value) ? value.GetDouble().ToString("0", CultureInfo.InvariantCulture) : "";

    private static string Use(JsonElement result, string process, string value) => Has(result, "Usage", out var usage) && Has(usage, process, out var one) ? Number(one, value) : "";

    private static string Sync(JsonElement result) => Has(result, "DiskSyncDuring", out var sync) ? sync.GetProperty("P50").GetDouble().ToString("0.00", CultureInfo.InvariantCulture) : "";
}
