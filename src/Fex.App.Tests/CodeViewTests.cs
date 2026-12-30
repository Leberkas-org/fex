using System.Diagnostics;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Fex.App.Panes;
using Fex.App.Services;
using Fex.App.Windows;
using Fex.Previews;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests;

public sealed class CodeViewTests : IDisposable
{
    private const string Sample = "class Name\n{\n\treturn \"text\"; // note\n}\n";

    private readonly TestShell _shell = new();

    public CodeViewTests() => _shell.Services.Settings.Update(s => s with { ShowPreviewPane = true });

    public void Dispose()
    {
        _shell.Dispose();
        Palette.Current.Apply(new PlatformColorValues());
    }

    private static CodeView? ViewOf(ExplorerWindow window) => (window.Preview.Shown as ScrollViewer)?.Content as CodeView;

    private static (Window Window, CodeView View) Show(string text, IReadOnlyList<CodeSpan>? spans = null, double width = 400, double height = 300)
    {
        var view = new CodeView(text, spans, new Thickness(12, 8));
        var window = new Window
        {
            Width = width, Height = height,
            Content = new ScrollViewer { Content = view, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto },
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        return (window, view);
    }

    private static Point At(Window window, CodeView view, int position) => view.TranslatePoint(view.PointAt(position), window)!.Value;

    private static async Task<string?> Clipboard(Window window) => await window.Clipboard!.TryGetTextAsync();

    [AvaloniaFact]
    public async Task Source_file_has_colors_and_follows_the_theme_without_a_new_request()
    {
        _shell.Temp.File("a.cs", "class Name\n{\n\tstring Get() => \"text\"; // note\n}\n");
        Palette.Current.Apply(new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Light });
        var window = await _shell.Open();
        window.Click("a.cs");
        await WaitFor(() => ViewOf(window) is not null, "source code");
        var view = ViewOf(window)!;
        Assert.Equal([CodeStyle.Keyword, CodeStyle.Type, CodeStyle.Keyword, CodeStyle.Function, CodeStyle.String, CodeStyle.Comment], view.Spans.Select(s => s.Style));

        await WaitFor(() => Colors(window, view).Contains(Color.FromRgb(0x00, 0x00, 0xE0)), "light keyword");
        Palette.Current.Apply(new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Dark });
        await WaitFor(() => Colors(window, view).Contains(Color.FromRgb(0x6C, 0xB0, 0xEA)), "dark keyword");

        Assert.Same(view, ViewOf(window));
    }

    /// <summary>All colors in the area of the view. Letters have a few pixels of their full color.</summary>
    private static HashSet<Color> Colors(Window window, CodeView view)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var from = view.TranslatePoint(default, window)!.Value;
        var colors = new HashSet<Color>();
        for (var y = (int)from.Y; y < Math.Min(from.Y + 90, frame.PixelSize.Height); y++)
        {
            for (var x = (int)from.X; x < Math.Min(from.X + 250, frame.PixelSize.Width); x++)
            {
                var p = System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + x * 4);
                colors.Add(pixels.Format == PixelFormat.Rgba8888
                    ? Color.FromRgb((byte)p, (byte)(p >> 8), (byte)(p >> 16)) : Color.FromRgb((byte)(p >> 16), (byte)(p >> 8), (byte)p));
            }
        }

        return colors;
    }

    [AvaloniaFact]
    public async Task Selecting_with_the_mouse()
    {
        var (window, view) = Show(Sample);
        var word = Sample.IndexOf("return", StringComparison.Ordinal);

        window.Drag(At(window, view, word), At(window, view, word + 6));
        Assert.Equal("return", view.SelectedText);
        window.Press(Key.C, RawInputModifiers.Control);
        Assert.Equal("return", await Clipboard(window));

        // Upwards, over several lines.
        window.Drag(At(window, view, word + 2), At(window, view, 6));
        Assert.Equal("Name\n{\n\tre", view.SelectedText);

        window.Click(At(window, view, 2));
        Assert.Equal("", view.SelectedText);
        window.Click(At(window, view, 10), RawInputModifiers.Shift);
        Assert.Equal("ass Name", view.SelectedText);
    }

    [AvaloniaFact]
    public void Several_clicks_select_a_word_and_a_line()
    {
        var (window, view) = Show(Sample);
        var at = At(window, view, Sample.IndexOf("turn", StringComparison.Ordinal));

        window.Click(at);
        window.Click(at);
        Assert.Equal("return", view.SelectedText);
        window.Click(at);
        Assert.Equal("\treturn \"text\"; // note", view.SelectedText);
    }

    [AvaloniaFact]
    public async Task Selecting_with_the_keyboard()
    {
        var (window, view) = Show(Sample.Replace("\n", "\r\n"));
        view.Focus();

        window.Press(Key.A, RawInputModifiers.Control);
        Assert.Equal(view.Text, view.SelectedText);
        window.Press(Key.C, RawInputModifiers.Control);
        Assert.Equal(view.Text, await Clipboard(window));

        window.Press(Key.Home, RawInputModifiers.Control);
        window.Press(Key.Right, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal("class ", view.SelectedText);
        window.Press(Key.End, RawInputModifiers.Shift);
        Assert.Equal("class Name", view.SelectedText);
        window.Press(Key.Right, RawInputModifiers.Shift);
        Assert.Equal("class Name\r\n", view.SelectedText);
        window.Press(Key.Left, RawInputModifiers.Shift);
        Assert.Equal("class Name", view.SelectedText);
        window.Press(Key.Home);
        window.Press(Key.Down, RawInputModifiers.Shift);
        window.Press(Key.Down, RawInputModifiers.Shift);
        Assert.Equal("class Name\r\n{\r\n", view.SelectedText);
        window.Press(Key.Up, RawInputModifiers.Shift);
        window.Press(Key.Up, RawInputModifiers.Shift);
        window.Press(Key.Up, RawInputModifiers.Shift);
        Assert.Equal("", view.SelectedText);
        window.Press(Key.End, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(view.Text, view.SelectedText);
    }

    [AvaloniaFact]
    public void Every_position_can_be_reached_and_found()
    {
        const string text = "a\tb\r\n\r\näöü 世界 😀 x\n\n";
        var (window, view) = Show(text);
        view.Focus();
        window.Press(Key.Home, RawInputModifiers.Control);

        var length = 0;
        for (var i = 0; i < 50 && length < text.Length; i++)
        {
            window.Press(Key.Right, RawInputModifiers.Shift);
            Assert.True(view.SelectedText.Length > length);
            length = view.SelectedText.Length;
            Assert.False(char.IsHighSurrogate(view.SelectedText[^1]));
            Assert.Equal(length, view.PositionAt(view.PointAt(length)));
        }

        Assert.Equal(text.Length, length);
        for (var i = 0; i < 50 && length > 0; i++)
        {
            window.Press(Key.Left, RawInputModifiers.Shift);
            Assert.True(view.SelectedText.Length < length);
            length = view.SelectedText.Length;
        }
    }

    [AvaloniaFact]
    public async Task Keys_do_not_touch_the_file()
    {
        _shell.Temp.File("a.cs", Sample);
        var window = await _shell.Open();
        window.Click("a.cs");
        await WaitFor(() => ViewOf(window) is not null, "source code");
        var view = ViewOf(window)!;

        view.Focus();
        window.Press(Key.A, RawInputModifiers.Control);
        window.Press(Key.X, RawInputModifiers.Control);
        window.Press(Key.Delete);

        Assert.Equal(Sample, view.SelectedText);
        Assert.Empty(_shell.Requests);
    }

    [AvaloniaFact]
    public void Only_visible_lines_are_laid_out()
    {
        var text = string.Concat(Enumerable.Range(0, 1000).Select(i => $"line {i}\n"));
        var (window, view) = Show(text);
        Assert.InRange(view.LaidOut, 10, 40);

        view.Focus();
        window.Press(Key.End, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        Assert.True(((ScrollViewer)window.Content!).Offset.Y > 5000);
        Assert.InRange(view.LaidOut, 10, 150);
    }

    [AvaloniaFact]
    public void Very_long_line_goes_on_in_the_next_rows()
    {
        var text = new string('x', CodeView.MaxRowLength - 1) + string.Concat(Enumerable.Repeat("😀", 1000)) + "\nend";
        var (window, view) = Show(text);

        Assert.Equal(7, view.RowCount);
        view.Focus();
        window.Press(Key.A, RawInputModifiers.Control);
        Assert.Equal(text, view.SelectedText);
    }

    [AvaloniaFact]
    public void Senseless_spans_are_left_out()
    {
        CodeSpan[] spans =
        [
            new(-5, 3, CodeStyle.Keyword), new(0, 5, CodeStyle.Keyword), new(3, 4, CodeStyle.String), new(6, 0, CodeStyle.String),
            new(6, -1, CodeStyle.String), new(6, 4, (CodeStyle)99), new(11, int.MaxValue, CodeStyle.Comment), new(int.MaxValue, 1, CodeStyle.Comment),
            new(2, 1, CodeStyle.Number),
        ];

        var (_, view) = Show(Sample, spans);

        Assert.Equal([new(0, 5, CodeStyle.Keyword), new(6, 4, (CodeStyle)99)], view.Spans);
    }

    [AvaloniaFact]
    public void Empty_text()
    {
        var (window, view) = Show("");
        view.Focus();

        foreach (var key in new[] { Key.Down, Key.Up, Key.Left, Key.Right, Key.End, Key.PageDown })
            window.Press(key, RawInputModifiers.Shift);

        Assert.Equal("", view.SelectedText);
    }

    [AvaloniaFact]
    public void Screen_readers_get_the_whole_text()
    {
        var (_, view) = Show(Sample);

        var peer = ControlAutomationPeer.CreatePeerForElement(view);

        Assert.Equal(Sample, Assert.IsAssignableFrom<IValueProvider>(peer).Value);
        Assert.True(((IValueProvider)peer).IsReadOnly);
        Assert.Equal(AutomationControlType.Document, peer.GetAutomationControlType());
    }

    [AvaloniaTheory]
    [InlineData(PlatformThemeVariant.Light)]
    [InlineData(PlatformThemeVariant.Dark)]
    public void Colors_are_readable(PlatformThemeVariant theme)
    {
        Palette.Current.Apply(new PlatformColorValues { ThemeVariant = theme });
        var palette = Palette.Current;

        foreach (var style in Enum.GetValues<CodeStyle>())
        {
            // Code blocks in documents lie on the second one.
            foreach (var background in new[] { palette.Content, palette.Bar })
                Assert.True(Contrast(palette.CodeBrush(style), background) >= 4.5, $"{style}: {Contrast(palette.CodeBrush(style), background):0.0}");
        }

        CodeStyle[] different = [CodeStyle.Keyword, CodeStyle.String, CodeStyle.Number, CodeStyle.Comment];
        Assert.Equal(4, different.Select(s => ((ISolidColorBrush)palette.CodeBrush(s)).Color).Distinct().Count());
    }

    [AvaloniaFact]
    public void Contrast_themes_have_one_color()
    {
        Palette.Current.Apply(new PlatformColorValues { ContrastPreference = ColorContrastPreference.High });

        Assert.All(Enum.GetValues<CodeStyle>(), s => Assert.Same(Palette.Current.Text, Palette.Current.CodeBrush(s)));

        // Selected text is drawn in another way there.
        var (window, view) = Show(Sample);
        view.SelectAll();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Assert.NotNull(window.CaptureRenderedFrame());
    }

    private static double Contrast(IBrush one, IBrush other)
    {
        static double Luminance(IBrush brush)
        {
            static double Linear(byte c) => c <= 10 ? c / 3294.6 : Math.Pow((c / 255.0 + 0.055) / 1.055, 2.4);
            var color = ((ISolidColorBrush)brush).Color;
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }

        var (a, b) = (Luminance(one), Luminance(other));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }
}
