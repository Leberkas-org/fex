using System.Diagnostics;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Templates;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Fex.Spikes.Startup;

/// <summary>
/// Opens a window, loads a folder into a list, writes measurements and exits.
/// Usage: Fex.Spikes.Startup &lt;folder&gt; &lt;report file&gt; [--stay]
/// </summary>
internal static class Program
{
    public static readonly Report Report = new();
    public static string[] Args = [];

    [STAThread]
    public static int Main(string[] args)
    {
        Report.Mark("mainMs");
        Args = args;
        return AppBuilder.Configure<SpikeApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}

internal sealed class SpikeApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new SpikeWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class SpikeWindow : Window
{
    private readonly AvaloniaList<Entry> _items = [];
    private long _lastTick;
    private double _longestStall;
    private bool _firstBatchSeen;

    public SpikeWindow()
    {
        Title = $"fex spike ({Backend.Kind})";
        Width = 1100;
        Height = 700;
        Content = new ListBox
        {
            ItemsSource = _items,
            ItemTemplate = new FuncDataTemplate<Entry>((e, _) => new TextBlock { Text = e?.Name }),
        };

        var report = Program.Report;
        report.Set("backend", Backend.Kind);
        Opened += (_, _) =>
        {
            report.Mark("openedMs");
            RequestAnimationFrame(_ => RequestAnimationFrame(async _ =>
            {
                report.Mark("firstFrameMs");
                await RunAsync(report);
            }));
        };
    }

    private async Task RunAsync(Report report)
    {
        var folder = Program.Args[0];
        var done = new TaskCompletionSource();

        // Measures UI thread stalls as gaps between ticks at the highest priority that still yields to input.
        _lastTick = Stopwatch.GetTimestamp();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(5), DispatcherPriority.Input, (_, _) =>
        {
            _longestStall = Math.Max(_longestStall, Stopwatch.GetElapsedTime(_lastTick).TotalMilliseconds);
            _lastTick = Stopwatch.GetTimestamp();
        });
        timer.Start();

        var requested = report.Now;
        report.Set("loadRequestedMs", requested);
        var stop = await Task.Run(() => Backend.LoadAsync(
            folder,
            report,
            batch => Dispatcher.UIThread.Post(() =>
            {
                _items.AddRange(batch);
                if (_firstBatchSeen) return;
                _firstBatchSeen = true;
                RequestAnimationFrame(_ => RequestAnimationFrame(_ => report.Set("firstItemsAfterMs", report.Now - requested)));
            }),
            () => Dispatcher.UIThread.Post(() =>
            {
                report.Set("allItemsAfterMs", report.Now - requested);
                done.TrySetResult();
            })));

        await done.Task;
        await Task.Delay(1000);
        timer.Stop();
        report.Set("items", _items.Count);
        report.Set("longestStallMs", _longestStall);
        report.Write(Program.Args[1]);
        await stop();
        if (!Program.Args.Contains("--stay")) Close();
    }
}
