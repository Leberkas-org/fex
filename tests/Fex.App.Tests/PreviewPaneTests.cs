using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Fex.App.Services;
using Fex.App.Windows;
using Fex.Core.Folders;
using Fex.Previews;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests;

public sealed class PreviewPaneTests : IDisposable
{
    private readonly TestShell _shell = new();

    public PreviewPaneTests() => _shell.Services.Settings.Update(s => s with { ShowPreviewPane = true });

    public void Dispose() => _shell.Dispose();

    private static string? TextOf(ExplorerWindow window) =>
        ((window.Preview.Shown as ScrollViewer)?.Content as SelectableTextBlock)?.Text;

    /// <summary>A plugin for ".x" that always returns the same.</summary>
    private Fixed Add(PreviewResult result)
    {
        var plugin = new Fixed(result);
        _shell.Services.PreviewPlugins.Add(plugin);
        return plugin;
    }

    private async Task<ExplorerWindow> ShowX(PreviewResult result)
    {
        Add(result);
        _shell.Temp.File("a.x");
        var window = await _shell.Open();
        window.Click("a.x");
        await WaitFor(() => window.Preview.Shown is not null && window.Preview.Message is null or not "Select a file to preview.", "a preview");
        return window;
    }

    [AvaloniaFact]
    public async Task Text_follows_the_selection()
    {
        _shell.Temp.File("a.txt", "first");
        _shell.Temp.File("b.txt", "second");
        _shell.Temp.File("c.unknown");
        _shell.Temp.Folder("folder");
        var window = await _shell.Open();
        Assert.Equal("Select a file to preview.", window.Preview.Message);

        window.Click("a.txt");
        await WaitFor(() => TextOf(window) == "first", "first text");
        window.Click("b.txt");
        Assert.Null(TextOf(window));
        await WaitFor(() => TextOf(window) == "second", "second text");
        window.Click("a.txt", RawInputModifiers.Control);
        Assert.Equal("Select a file to preview.", window.Preview.Message);
        window.Click("c.unknown");
        await WaitFor(() => window.Preview.Message == "No preview available.", "message");
        window.Click("folder");
        Assert.Equal("Select a file to preview.", window.Preview.Message);
    }

    [AvaloniaFact]
    public async Task Changed_file_is_shown_again_and_can_be_deleted()
    {
        var path = _shell.Temp.File("a.txt", "old");
        var window = await _shell.Open();
        window.Click("a.txt");
        await WaitFor(() => TextOf(window) == "old", "old text");

        File.WriteAllText(path, "new text");
        await WaitFor(() => TextOf(window) == "new text", "new text");

        window.Press(Key.Delete);
        await ShowsItems(window);
        Assert.Equal("Select a file to preview.", window.Preview.Message);
    }

    [AvaloniaFact]
    public async Task Hidden_pane_creates_no_previews()
    {
        var plugin = Add(new PreviewResult.Text("x"));
        _shell.Temp.File("a.x");
        var window = await _shell.Open();
        window.Press(Key.P, RawInputModifiers.Alt);
        Assert.False(window.Preview.IsVisible);

        window.Click("a.x");
        await Task.Delay(300);
        await WaitFor(() => true);
        Assert.Equal(0, plugin.Calls);

        window.Press(Key.P, RawInputModifiers.Alt);
        await WaitFor(() => TextOf(window) == "x", "preview after showing the pane");
        Assert.True(window.Preview.Bounds.Width > 100);
    }

    [AvaloniaFact]
    public async Task Keys_in_a_text_preview_do_not_touch_the_file()
    {
        _shell.Temp.File("a.txt", "content");
        var window = await _shell.Open();
        window.Click("a.txt");
        await WaitFor(() => TextOf(window) == "content", "text");
        var text = (SelectableTextBlock)((ScrollViewer)window.Preview.Shown!).Content!;

        text.Focus();
        window.Press(Key.A, RawInputModifiers.Control);
        window.Press(Key.Delete);

        Assert.Equal("content", text.SelectedText);
        Assert.Empty(_shell.Requests);
    }

    [AvaloniaFact]
    public async Task Table()
    {
        var rows = Enumerable.Range(0, 500).Select(i => (IReadOnlyList<string>)[$"{i}", "x"]).ToList();
        var window = await ShowX(new PreviewResult.Table(["Number", "Letter"], rows));

        // Rows are added in steps, so that a large table does not block the window.
        List<string?> Cells() => [.. window.Preview.GetVisualDescendants().OfType<SelectableTextBlock>().Select(t => t.Text)];
        await WaitFor(() => Cells().Count >= 2 * 201, "all rows");
        var cells = Cells();
        Assert.Equal(["Number", "Letter", "0", "x"], cells.Take(4));
        Assert.Equal(2 * 201, cells.Count);
        Assert.Equal("Only a part of the table is shown.", window.Preview.Note);
    }

    [AvaloniaFact]
    public async Task Properties()
    {
        var window = await ShowX(new PreviewResult.Properties([new("Artist", "Someone"), new("Length", "3:20")]));

        Assert.Equal(
            ["Artist", "Someone", "Length", "3:20"],
            window.Preview.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
    }

    [AvaloniaFact]
    public async Task Image_with_padded_rows()
    {
        var window = await ShowX(new PreviewResult.Image(2, 2, 12, PreviewPixelFormat.Bgra32Premultiplied, new byte[24], 20, 20));

        Assert.Equal(new Size(2, 2), Assert.IsType<Image>(window.Preview.Shown).Source!.Size);
        Assert.Equal("20 x 20", window.Preview.Note);
    }

    private static PreviewResult.Image Pixels(int size, int original, bool isScalable) =>
        new(size, size, size * 4, PreviewPixelFormat.Bgra32Premultiplied, new byte[size * size * 4], original, original, isScalable);

    [AvaloniaTheory]
    [InlineData(true, 16, true)]
    [InlineData(false, 2000, true)]
    [InlineData(false, 100, false)]
    public async Task Image_is_requested_again_when_there_is_clearly_more_space(bool isScalable, int original, bool expected)
    {
        var plugin = Add(Pixels(100, original, isScalable));
        _shell.Temp.File("a.x");
        var window = await _shell.Open();
        window.Click("a.x");
        await WaitFor(() => window.Preview.Shown is Image, "image");
        var first = plugin.Last!;
        Assert.InRange(first.Width / first.Scaling, 200, Math.Max(200, window.Preview.Bounds.Width - 24));

        // Smaller, and back.
        window.Height -= 100;
        await WaitFor(() => true);
        window.Height += 100;
        await Task.Delay(200);
        await WaitFor(() => true);
        Assert.Equal(1, plugin.Calls);

        window.Height += 400;
        if (expected)
            await WaitFor(() => plugin.Calls >= 2 && plugin.Last!.Height > first.Height * 1.2, "a larger image");
        else
            await Task.Delay(300);
        Assert.Equal(expected, plugin.Calls > 1);
    }

    [AvaloniaFact]
    public async Task Scalable_image_fills_the_pane_and_follows_the_theme()
    {
        var plugin = Add(Pixels(50, 16, isScalable: true));
        _shell.Temp.File("a.x");
        var window = await _shell.Open();
        window.Click("a.x");
        await WaitFor(() => window.Preview.Shown is Image, "image");
        Assert.True(window.Preview.Shown!.Bounds.Width > 150);
        Assert.Equal("16 x 16", window.Preview.Note);
        var isDark = plugin.Last!.IsDark;

        try
        {
            Palette.Current.Apply(new PlatformColorValues { ThemeVariant = isDark ? PlatformThemeVariant.Light : PlatformThemeVariant.Dark });
            await WaitFor(() => plugin.Last!.IsDark != isDark, "request for the other theme");
        }
        finally
        {
            Palette.Current.Apply(new PlatformColorValues { ThemeVariant = isDark ? PlatformThemeVariant.Dark : PlatformThemeVariant.Light });
        }
    }

    [AvaloniaFact]
    public async Task Image_with_missing_pixels_is_refused()
    {
        var window = await ShowX(new PreviewResult.Image(100, 100, 400, PreviewPixelFormat.Bgra32Premultiplied, new byte[8], 1, 1));

        Assert.Equal("This file can't be previewed.", window.Preview.Message);
    }

    [AvaloniaFact]
    public async Task Message_of_a_plugin()
    {
        var window = await ShowX(new PreviewResult.Failed("Damaged."));

        Assert.Equal("Damaged.", window.Preview.Message);
    }

    [AvaloniaFact]
    public async Task Longest_text_is_laid_out_quickly()
    {
        _shell.Temp.File("a.txt", string.Concat(Enumerable.Repeat("Some words in a line of ordinary length.\n", 3000)));
        var window = await _shell.Open();
        window.Click("a.txt");
        await WaitFor(() => TextOf(window) is not null, "text");

        var text = (SelectableTextBlock)((ScrollViewer)window.Preview.Shown!).Content!;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 5; i++)
        {
            text.FontSize = 12 + i % 2;
            window.UpdateLayout();
        }

        TestContext.Current.SendDiagnosticMessage($"Layout of the longest text: {watch.ElapsedMilliseconds / 5} ms");
        TestContext.Current.TestOutputHelper!.WriteLine($"Layout of the longest text: {watch.ElapsedMilliseconds / 5} ms");
        Assert.Equal("Only the beginning of the file is shown.", window.Preview.Note);
    }

    private sealed class Fixed(PreviewResult result) : IPreviewPlugin
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public volatile PreviewRequest? Last;

        public PreviewPluginInfo Info { get; } = new("test", "Test", [".x"]);

        public Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken)
        {
            Last = request;
            Interlocked.Increment(ref _calls);
            return Task.FromResult(result);
        }
    }
}
