using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace Fex.Spikes.Startup;

/// <summary>Collects measurements in milliseconds since process start.</summary>
internal sealed class Report
{
    private readonly ConcurrentDictionary<string, string> _values = new();
    private readonly double _offset;
    private readonly long _start = Stopwatch.GetTimestamp();

    public Report()
    {
        using var process = Process.GetCurrentProcess();
        _offset = (DateTime.Now - process.StartTime).TotalMilliseconds;
    }

    public double Now => _offset + Stopwatch.GetElapsedTime(_start).TotalMilliseconds;

    public void Mark(string name) => _values.TryAdd(name, Format(Now));

    public void Set(string name, object value) => _values[name] = value is double d ? Format(d) : value.ToString()!;

    public void Write(string path)
    {
        using var process = Process.GetCurrentProcess();
        Set("workingSetMB", process.WorkingSet64 / 1048576d);
        Set("privateMB", process.PrivateMemorySize64 / 1048576d);
        File.WriteAllLines(path, _values.OrderBy(v => v.Key).Select(v => $"{v.Key}={v.Value}"));
    }

    private static string Format(double value) => value.ToString("F1", CultureInfo.InvariantCulture);
}
