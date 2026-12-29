using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.Utilities;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;

namespace Fex.Spikes.Previews;

/// <summary>How long the UI thread is busy with 32K characters of code. Run it with scripts/run-hidden.py.</summary>
internal static class Showing
{
    private static readonly IBrush[] Brushes =
        [.. new[] { 0xFF0000FF, 0xFFA31515, 0xFF098658, 0xFF008000, 0xFF267F99, 0xFF795E26 }.Select(c => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromUInt32((uint)c)))];

    public static void Run() =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);

    private static IBrush BrushOf(Colors.Span span) => Brushes[(uint)span.Scope[0] % (uint)Brushes.Length];

    private sealed class App : Application
    {
        public override void OnFrameworkInitializationCompleted()
        {
            Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
            if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
                return;
            var scroll = new ScrollViewer();
            desktop.MainWindow = new Window { Width = 500, Height = 800, Content = scroll };
            desktop.MainWindow.Opened += async (_, _) =>
            {
                var options = new RegistryOptions(ThemeName.DarkPlus);
                var spans = Colors.Color(new Registry(options).LoadGrammar("source.cs"), Colors.CSharp);
                var few = Colors.Simplify(spans);
                Console.WriteLine($"       {spans.Count} spans, simplified {few.Count}");
                await Task.Delay(500);
                foreach (var wrap in new[] { TextWrapping.Wrap, TextWrapping.NoWrap })
                {
                    await Measure($"plain, {wrap}", () => new SelectableTextBlock { Text = Colors.CSharp, TextWrapping = wrap });
                    await Measure($"simplified, a run per span, {wrap}", () => WithRuns(few, wrap));
                    await Measure($"simplified, spans in the layout, {wrap}", () => new ColoredText(few) { Text = Colors.CSharp, TextWrapping = wrap });
                    foreach (var lines in new[] { 1, 10, 50 })
                        await Measure($"simplified, a control per {lines} lines, {wrap}", () => InParts(few, wrap, lines));

                    // What a control that only lays out what is visible would need.
                    await Measure($"simplified, the first 80 lines only, {wrap}", () => InParts(few, wrap, 1, 80));
                }

                desktop.Shutdown();
            };

            async Task Measure(string name, Func<Control> create)
            {
                var (create1, layout, longest) = (new List<double>(), new List<double>(), new List<double>());
                for (var i = 0; i < 6; i++)
                {
                    scroll.Content = null;
                    await Task.Delay(120);
                    var last = System.Diagnostics.Stopwatch.GetTimestamp();
                    var stall = 0.0;
                    var end = false;
                    void Tick()
                    {
                        stall = Math.Max(stall, System.Diagnostics.Stopwatch.GetElapsedTime(last).TotalMilliseconds);
                        last = System.Diagnostics.Stopwatch.GetTimestamp();
                        if (!end)
                            Dispatcher.UIThread.Post(Tick, DispatcherPriority.Input);
                    }

                    Dispatcher.UIThread.Post(Tick, DispatcherPriority.Input);
                    Control control = null!;
                    create1.Add(Report.Time(() => scroll.Content = control = create()));
                    layout.Add(Report.Time(() => scroll.UpdateLayout()));
                    await Task.Delay(250);
                    end = true;
                    longest.Add(stall);
                }

                Console.WriteLine($"       {name}: longest stall {Report.Range(longest)}; layout {Report.Range(layout)}");
            }

            base.OnFrameworkInitializationCompleted();
        }

        private static SelectableTextBlock WithRuns(List<Colors.Span> spans, TextWrapping wrap)
        {
            var block = new SelectableTextBlock { TextWrapping = wrap };
            var inlines = new InlineCollection();
            var at = 0;
            foreach (var span in spans)
            {
                if (span.Start > at)
                    inlines.Add(new Run(Colors.CSharp[at..span.Start]));
                inlines.Add(new Run(Colors.CSharp.Substring(span.Start, span.Length)) { Foreground = BrushOf(span) });
                at = span.Start + span.Length;
            }

            inlines.Add(new Run(Colors.CSharp[at..]));
            block.Inlines = inlines;
            return block;
        }

        private static StackPanel InParts(List<Colors.Span> spans, TextWrapping wrap, int perPart, int parts = int.MaxValue)
        {
            var panel = new StackPanel();
            var (start, lines, next) = (0, 0, 0);
            for (var i = 0; i < Colors.CSharp.Length && panel.Children.Count < parts; i++)
            {
                if (Colors.CSharp[i] == '\n')
                    lines++;
                if (lines < perPart && i < Colors.CSharp.Length - 1)
                    continue;
                var part = new List<Colors.Span>();
                for (; next < spans.Count && spans[next].Start <= i; next++)
                    part.Add(spans[next] with { Start = spans[next].Start - start });
                panel.Children.Add(new ColoredText(part) { Text = Colors.CSharp[start..i], TextWrapping = wrap });
                (start, lines) = (i + 1, 0);
            }

            return panel;
        }
    }

    private sealed class ColoredText(List<Colors.Span> spans) : SelectableTextBlock
    {
        protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

        protected override TextLayout CreateTextLayout(string? text)
        {
            var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
            var size = Math.Max(1, FontSize);
            return new TextLayout(
                text, typeface, size, Foreground, TextAlignment, TextWrapping, TextTrimming, null, FlowDirection,
                double.IsPositiveInfinity(_constraint.Width) ? double.PositiveInfinity : _constraint.Width, double.PositiveInfinity,
                textStyleOverrides: [.. spans.Select(s => new ValueSpan<TextRunProperties>(s.Start, s.Length, new GenericTextRunProperties(typeface, size, foregroundBrush: BrushOf(s))))]);
        }
    }
}
