using Fex.Spikes.Previews;

// Fex.Spikes.Previews <draw|safety|colors|markdown|show> <output folder>
var folder = Directory.CreateDirectory(args[1]).FullName;
switch (args[0])
{
    case "draw": Drawing.Run(folder); break;
    case "safety": Safety.Run(folder); break;
    case "colors": Colors.Run(folder); break;
    case "markdown": Pages.Run(); break;
    case "show": Showing.Run(); break;
}

return Report.Failures;

internal static class Report
{
    public static int Failures { get; private set; }

    public static void That(string what, bool ok)
    {
        Console.WriteLine($"{(ok ? "ok    " : "FAILED")} {what}");
        Failures += ok ? 0 : 1;
    }

    public static double Time(Action action)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        action();
        return System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    public static string Range(IEnumerable<double> times)
    {
        var sorted = times.Order().ToList();
        return $"median {sorted[sorted.Count / 2]:0.0} ms, range {sorted[0]:0.0} to {sorted[^1]:0.0}";
    }
}
