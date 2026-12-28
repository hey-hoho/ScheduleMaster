using System.Globalization;

namespace Hos.ScheduleMaster.LoadTest;

/// <summary>
/// "--name value" arguments. Every value that was asked for is kept, so that it can be saved with the result.
/// </summary>
public class Options
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public SortedDictionary<string, string> Used { get; } = new();

    public Options(IEnumerable<string> args)
    {
        string name = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--"))
            {
                name = arg[2..];
                _values[name] = "true";
            }
            else if (name != null)
            {
                _values[name] = arg;
                name = null;
            }
            else throw new ArgumentException($"Unexpected argument: {arg}");
        }
    }

    public string Text(string name, string fallback)
    {
        var value = _values.GetValueOrDefault(name) ?? fallback;
        Used[name] = value;
        return value;
    }

    public int Number(string name, int fallback) => int.Parse(Text(name, fallback.ToString()), CultureInfo.InvariantCulture);

    /// <summary>
    /// A misspelled option would silently run another test than the one that was meant
    /// </summary>
    public void CheckAllUsed()
    {
        var unknown = _values.Keys.Where(x => !Used.ContainsKey(x)).ToList();
        if (unknown.Count > 0) throw new ArgumentException($"Unknown options: {string.Join(", ", unknown)}");
    }
}
