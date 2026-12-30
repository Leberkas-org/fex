using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Fex.App.Appearance;
using Fex.App.Previews;
using Fex.App.Windows;
using Fex.Previews;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests.Previews;

public sealed class DocumentTests : IDisposable
{
    private readonly TestShell _shell = new();

    public DocumentTests() => _shell.Services.Settings.Update(s => s with { ShowPreviewPane = true });

    public void Dispose()
    {
        _shell.Dispose();
        Palette.Current.Apply(new PlatformColorValues());
    }

    private async Task<(ExplorerWindow Window, DocumentView View)> Open(string markdown)
    {
        _shell.Temp.File("page.md", markdown);
        var window = await _shell.Open();
        return (window, await Click(window, "page.md"));
    }

    private static async Task<DocumentView> Click(ExplorerWindow window, string name)
    {
        window.Click(name);
        await WaitFor(() => window.Preview.Shown is DocumentView { IsComplete: true }, "a page");
        await WaitFor(() => true);
        return (DocumentView)window.Preview.Shown!;
    }

    private static List<DocumentText> Texts(DocumentView view) => [.. view.GetVisualDescendants().OfType<DocumentText>()];

    /// <summary>A page directly from data, as another plugin could return it.</summary>
    private static async Task<(Window Window, DocumentView View)> Show(PreviewResult.Document document, double width = 400)
    {
        var view = new DocumentView(document);
        var window = new Window { Width = width, Height = 500, Content = view };
        window.Show();
        await WaitFor(() => view.IsComplete, "the whole page");
        await WaitFor(() => true);
        return (window, view);
    }

    private static DocumentBlock.Paragraph Paragraph(string text) => new([new DocumentRun(text)]);

    private static Point MiddleOf(Window window, DocumentText text, int link = 0) =>
        text.TranslatePoint(text.AreasOf(link).First().Center, window)!.Value;

    [AvaloniaFact]
    public async Task Every_kind_of_block()
    {
        var (window, view) = await Open("""
            # Title

            Some **bold** text.

            - [x] done
            - [ ] open

            3. three
            4. four

            > quoted

            ```csharp
            return 5;
            ```

            | Name | Size |
            |------|-----:|
            | a    | 1    |

            ![Missing](https://example.com/a.png)

            ---
            """);

        Assert.Equal(
            ["Title", "Some bold text.", "done", "open", "three", "four", "quoted", "Name", "Size", "a", "1", "Missing"],
            Texts(view).Select(t => t.Text));
        Assert.True(Texts(view)[0].FontSize > Texts(view)[1].FontSize);
        Assert.Equal(1, AutomationProperties.GetHeadingLevel(Texts(view)[0]));
        Assert.Equal(
            ["\u2611", "\u2610", "3.", "4."],
            view.GetVisualDescendants().OfType<TextBlock>().Where(t => t is not SelectableTextBlock).Select(t => t.Text));
        var code = Assert.Single(view.GetVisualDescendants().OfType<CodeView>());
        Assert.Equal([CodeStyle.Keyword, CodeStyle.Number], code.Spans.Select(s => s.Style));
        Assert.Null(window.Preview.Note);
    }

    [AvaloniaFact]
    public async Task Picture_beside_the_page()
    {
        _shell.Temp.File("a.svg", "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'><rect width='40' height='20' fill='red'/></svg>");
        var (_, view) = await Open("![A picture](a.svg)\n\n[![Linked](a.svg)](#x)");

        var pictures = view.GetVisualDescendants().OfType<Image>().ToList();

        Assert.Equal(new Size(40, 20), pictures[0].Bounds.Size);
        Assert.Equal("A picture", AutomationProperties.GetName(pictures[0]));
        Assert.Equal("#x", ToolTip.GetTip(pictures[1].FindAncestorOfType<Button>()!));
    }

    [AvaloniaFact]
    public async Task Selecting_and_copying()
    {
        var (window, view) = await Open("Some **bold** text\n\n```\ncode here\n```\n");
        var text = Texts(view)[0];
        text.Focus();
        window.Press(Key.A, RawInputModifiers.Control);
        window.Press(Key.C, RawInputModifiers.Control);
        Assert.Equal("Some bold text", await window.Clipboard!.TryGetTextAsync());

        var code = view.GetVisualDescendants().OfType<CodeView>().Single();
        window.Drag(code.TranslatePoint(code.PointAt(0), window)!.Value, code.TranslatePoint(code.PointAt(4), window)!.Value);
        window.Press(Key.C, RawInputModifiers.Control);
        Assert.Equal("code", await window.Clipboard!.TryGetTextAsync());

        // With the mouse in a paragraph as well.
        var from = text.TranslatePoint(new Point(1, 8), window)!.Value;
        window.Drag(from, from + new Vector(300, 0));
        Assert.Equal("Some bold text", text.SelectedText);
        window.Press(Key.Delete);
        Assert.Empty(_shell.Requests);
    }

    [AvaloniaTheory]
    [InlineData(120)]
    [InlineData(400)]
    public async Task Wide_parts_scroll_on_their_own(double width)
    {
        var wide = new string('x', 300);
        var cell = new DocumentCell([Paragraph("some words in a cell")]);
        var columns = Enumerable.Repeat(new DocumentColumn(cell), 10).ToList();

        var (_, view) = await Show(new PreviewResult.Document(
        [
            Paragraph(string.Concat(Enumerable.Repeat("words ", 50))), new DocumentBlock.Code(wide),
            new DocumentBlock.Grid(columns, [Enumerable.Repeat(cell, 10).ToList()]), Paragraph(wide),
        ]), width);

        Assert.True(view.Scroll.Extent.Width <= view.Scroll.Viewport.Width);
        var inner = view.Scroll.GetVisualDescendants().OfType<ScrollViewer>().ToList();
        Assert.Equal(2, inner.Count);
        Assert.All(inner, s => Assert.True(s.Extent.Width > s.Viewport.Width && s.Bounds.Width <= width));
    }

    [AvaloniaFact]
    public async Task Wheel_over_a_code_block_scrolls_the_page()
    {
        var (window, view) = await Show(new PreviewResult.Document(
            [new DocumentBlock.Code(string.Concat(Enumerable.Repeat(new string('x', 200) + "\n", 100)))]));

        window.MouseWheel(new Point(200, 200), new Vector(0, -3));
        await WaitFor(() => view.Scroll.Offset.Y > 50, "scrolling");
    }

    [AvaloniaFact]
    public async Task Senseless_data()
    {
        DocumentBlock deep = Paragraph("deep");
        for (var i = 0; i < 100; i++)
            deep = new DocumentBlock.Quote([deep]);
        var picture = new PreviewResult.Image(100, 100, 400, PreviewPixelFormat.Bgra32Premultiplied, new byte[8], 1, 1);

        var (_, view) = await Show(new PreviewResult.Document(
        [
            new DocumentBlock.Heading(99, [new DocumentRun("H")]), new DocumentBlock.Heading(-1, []), new DocumentBlock.Paragraph([]), deep,
            new DocumentBlock.Picture(picture, "Broken", -5), new DocumentBlock.Grid([], []),
            new DocumentBlock.Grid([new DocumentColumn(new DocumentCell([]), (DocumentAlignment)9)], [[], [new([]), new([])]]),
            new DocumentBlock.BulletList([], int.MaxValue), new DocumentBlock.BulletList([new([]), new([])], int.MaxValue),
            new DocumentBlock.Code("x", [new CodeSpan(5, 5, CodeStyle.Keyword)]), Paragraph("end"),
        ]));

        Assert.True(view.IsShortened);
        Assert.Equal(["H", "", "Broken", "end"], Texts(view).Select(t => t.Text));
    }

    [AvaloniaFact]
    public async Task Very_long_page_is_built_in_steps_and_limited()
    {
        var document = new PreviewResult.Document([.. Enumerable.Range(0, 5000).Select(i => Paragraph($"{i}"))]);
        Assert.False(new DocumentView(document).IsComplete);

        var (_, view) = await Show(document);

        Assert.True(view.IsShortened);
        Assert.Equal(DocumentView.MaxParts, ((Panel)view.Scroll.Content!).Children.Count);
    }

    [AvaloniaFact]
    public async Task Shortened_page_has_a_note()
    {
        var (window, _) = await Open(string.Concat(Enumerable.Repeat("Some words in a line.\n\n", 3000)));

        Assert.Equal("Only the beginning of the file is shown.", window.Preview.Note);
    }

    // Links

    [AvaloniaFact]
    public async Task Web_link_with_the_mouse()
    {
        var (window, view) = await Open("Go to [the *page*](https://example.com/a?b=c) now");
        var text = Texts(view)[0];
        Assert.Single(text.Links);

        window.MouseMove(MiddleOf(window, text));
        Assert.Equal("https://example.com/a?b=c", ToolTip.GetTip(text));
        window.Click(MiddleOf(window, text));
        await WaitFor(() => _shell.Websites.Count == 1, "the website");
        Assert.Equal("https://example.com/a?b=c", _shell.Websites[0].AbsoluteUri);

        // Beside the link, and while selecting its text.
        window.MouseMove(text.TranslatePoint(new Point(3, 8), window)!.Value);
        Assert.Null(ToolTip.GetTip(text));
        window.Click(text.TranslatePoint(new Point(3, 8), window)!.Value);
        var area = text.AreasOf(0).First();
        window.Drag(text.TranslatePoint(area.TopLeft + new Point(12, 8), window)!.Value, text.TranslatePoint(area.TopRight + new Point(-4, 8), window)!.Value);
        Assert.NotEqual("", text.SelectedText);
        Assert.Single(_shell.Websites);
    }

    [AvaloniaFact]
    public async Task Links_with_the_keyboard()
    {
        var (window, view) = await Open("[one](https://example.com/1) and [two](https://example.com/2)\n\nnothing here\n\n[three](https://example.com/3)");
        var texts = Texts(view);

        texts[0].FocusLink(0);
        window.Press(Key.Enter);
        window.Press(Key.Tab);
        Assert.Equal(1, texts[0].FocusedLink);
        window.Press(Key.Enter);
        window.Press(Key.Tab);
        Assert.True(texts[2].IsFocused);
        Assert.Equal(0, texts[2].FocusedLink);
        window.Press(Key.Space);
        window.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.True(texts[0].IsFocused);
        Assert.Equal(1, texts[0].FocusedLink);

        await WaitFor(() => _shell.Websites.Count == 3, "three websites");
        Assert.Equal(["/1", "/2", "/3"], _shell.Websites.Select(w => w.AbsolutePath));
        Assert.Empty(_shell.Opened);
    }

    [AvaloniaFact]
    public async Task Links_for_screen_readers()
    {
        var (_, view) = await Open("Go to [the page](https://example.com/) now");

        var peer = ControlAutomationPeer.CreatePeerForElement(Texts(view)[0]);
        var link = Assert.Single(peer.GetChildren());

        Assert.Equal("Go to the page now", peer.GetName());
        Assert.Equal((AutomationControlType.Hyperlink, "the page"), (link.GetAutomationControlType(), link.GetName()));
        Assert.True(link.GetBoundingRectangle().Width > 20);
        Assert.IsAssignableFrom<IInvokeProvider>(link).Invoke();
        await WaitFor(() => _shell.Websites.Count == 1, "the website");
    }

    [AvaloniaFact]
    public async Task Link_to_a_heading()
    {
        var filler = string.Concat(Enumerable.Repeat("words\n\n", 60));
        var (window, view) = await Open($"[down](#gr%C3%BC%C3%9Fe-more) [nowhere](#none)\n\n{filler}## Grüße more\n\n{filler}");
        var heading = Texts(view).Single(t => t.Text == "Grüße more");

        window.Click(MiddleOf(window, Texts(view)[0], 1));
        Assert.Equal(0, view.Scroll.Offset.Y);
        window.Click(MiddleOf(window, Texts(view)[0]));
        await WaitFor(() => Math.Abs(heading.TranslatePoint(default, view)!.Value.Y) < 20, "the heading at the top");
        Assert.Empty(_shell.Websites);
    }

    [AvaloniaFact]
    public async Task Links_to_local_files_only_show_them()
    {
        _shell.Temp.File("tool.exe", "x");
        _shell.Temp.Folder("docs");
        _shell.Temp.File("docs/other file.md", "# Other");
        var (window, view) = await Open("[program](tool.exe) [page](docs/other%20file.md#part) [folder](./docs)");
        var tab = window.Tabs.Active!;

        window.Click(MiddleOf(window, Texts(view)[0], 0));
        await WaitFor(() => tab.Selection.Selected.Select(i => i.Name).SequenceEqual(["tool.exe"]), "the selected program");

        view = await Click(window, "page.md");
        window.Click(MiddleOf(window, Texts(view)[0], 1));
        await WaitFor(() => tab.Selection.Selected.Select(i => i.Name).SequenceEqual(["other file.md"]), "the selected page");
        await WaitFor(() => window.Preview.Shown is DocumentView other && other != view, "the preview of the other page");

        window.Press(Key.Left, RawInputModifiers.Alt);
        await Loaded(tab, _shell.Folder);
        await ShowsItems(window, "docs", "page.md", "tool.exe");
        window.Click("docs");
        view = await Click(window, "page.md");
        window.Click(MiddleOf(window, Texts(view)[0], 2));
        await WaitFor(() => tab.Items.Select(i => i.Name).SequenceEqual(["other file.md"]), "the folder");

        Assert.Empty(_shell.Opened);
        Assert.Empty(_shell.Websites);
        Assert.Null(tab.Error);
    }

    [AvaloniaFact]
    public async Task Other_links_do_nothing()
    {
        var program = _shell.Temp.File("tool.exe", "x");
        string[] addresses =
        [
            "none.txt", "none/none.txt", program, new Uri(program).AbsoluteUri, "/Windows/notepad.exe", "file:///C:/Windows/notepad.exe",
            "//localhost/share/a.exe", "\\\\\\\\localhost\\\\share\\\\a.exe", "javascript:alert(1)", "mailto:a@example.com", "ms-settings:", "ftp://example.com/a",
            "vscode://file/a", "http://", "https:", "data:text/html,x", "nul",
        ];
        var (window, view) = await Open(string.Concat(addresses.Select(a => $"[x](<{a}>)\n\n")));
        var links = Texts(view).Where(t => t.Links.Count == 1).ToList();
        Assert.Equal(addresses.Length, links.Count);

        foreach (var link in links)
            link.Activate(0);
        await Task.Delay(300);
        await WaitFor(() => true);

        Assert.Empty(_shell.Opened);
        Assert.Empty(_shell.Websites);
        Assert.Equal(_shell.Folder, window.Tabs.Active!.Location);
        Assert.Equal(["page.md"], window.Tabs.Active.Selection.Selected.Select(i => i.Name));
        Assert.Same(view, window.Preview.Shown);
    }

    [AvaloniaTheory]
    [InlineData("https://example.com", "https://example.com/")]
    [InlineData("HTTP://user@Example.com:81/ä?b#c", "http://user@example.com:81/%C3%A4?b#c")]
    [InlineData("https://ex\u0430mple.com/", "https://xn--exmple-4nf.com/")]
    [InlineData("docs/a.md", "docs/a.md")]
    [InlineData("a\nb", "ab")]
    public void Real_address(string address, string expected) => Assert.Equal(expected, DocumentLink.Describe(address));

    [AvaloniaFact]
    public async Task Theme_change_keeps_the_page()
    {
        var (window, view) = await Open("A [link](https://example.com)\n\n```cs\nreturn 5;\n```");
        await WaitFor(() => true);

        foreach (var theme in new[]
        {
            new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Dark },
            new PlatformColorValues { ContrastPreference = ColorContrastPreference.High },
            new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Light },
        })
        {
            Palette.Current.Apply(theme);
            await WaitFor(() => true);
            Texts(view)[0].SelectAll();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var color = Assert.IsAssignableFrom<ISolidColorBrush>(Palette.Current.Link).Color;
            Assert.Contains(Texts(view)[0].TextLayout.TextLines.SelectMany(l => l.TextRuns), r => Palette.Current.IsContrast
                || r.Properties?.ForegroundBrush is ISolidColorBrush brush && brush.Color == color);
        }

        Assert.Same(view, window.Preview.Shown);
    }
}
