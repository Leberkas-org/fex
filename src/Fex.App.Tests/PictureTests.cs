using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using Fex.App.Appearance;
using Fex.App.StatusBar;
using Fex.App.Windows;
using Fex.Core.Git;
using Fex.Core.Settings;
using Fex.Core.StatusBar;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests;

/// <summary>Writes pictures of the window to artifacts/pictures, for people to look at.</summary>
public sealed class PictureTests
{
    [AvaloniaTheory]
    [InlineData("details-light", FolderViewMode.Details, false)]
    [InlineData("details-dark", FolderViewMode.Details, true)]
    [InlineData("large-icons", FolderViewMode.LargeIcons, false)]
    [InlineData("tiles", FolderViewMode.Tiles, false)]
    [InlineData("list", FolderViewMode.List, true)]
    public async Task Window(string name, FolderViewMode mode, bool dark)
    {
        using var shell = new TestShell();
        foreach (var folder in new[] { "Projects", "Photos 2026", "Invoices" })
            shell.Temp.Folder(folder);
        foreach (var file in new[] { "file10.txt", "file2.txt", "Report.docx", "budget.xlsx", "setup.exe", "notes.md", "archive.zip", "page.html" })
            shell.Temp.File(file, new string('x', file.Length * 700));
        Palette.Current.Apply(new PlatformColorValues { ThemeVariant = dark ? PlatformThemeVariant.Dark : PlatformThemeVariant.Light });

        var window = await shell.Open();
        window.Tabs.Add(shell.Services.OpenTab(Location.ThisPc), activate: false);
        window.Tabs.Active!.SetMode(mode);
        window.Tabs.Active.Selection.SelectOnly(1);
        await Save(window, name);

        window.Tabs.ActivateNeighbour(1);
        window.Tabs.Active!.SetMode(FolderViewMode.Tiles);
        await Save(window, name + "-pc");
        Palette.Current.Apply(new PlatformColorValues());
    }

    [AvaloniaFact]
    public async Task Preview()
    {
        using var shell = new TestShell();
        shell.Temp.File("notes.md", "# Notes\n\nGrüße aus der Vorschau.\n\n- one\n- two\n");
        shell.Temp.File("other.txt", "x");
        shell.Services.Settings.Update(s => s with { ShowPreviewPane = true });
        var window = await shell.Open();
        window.Click("notes.md");
        await TestShell.WaitFor(() => window.Preview.Message is null && window.Preview.Shown is not null);
        await Save(window, "preview");
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("contrast")]
    public async Task SourceCode(string theme)
    {
        using var shell = new TestShell();
        shell.Temp.File("Counter.cs", """
            using System.Collections.Generic;

            /// <summary>Counts things.</summary>
            [Obsolete("Use another one")]
            public sealed class Counter<T>(string name, int start = 42) : IDisposable where T : struct
            {
            	private readonly Dictionary<string, List<T?>> _items = new(StringComparer.Ordinal);

                public async Task<int> Count(IEnumerable<T> items)
                {
                    // A comment
                    foreach (var item in items.Where(i => !i.Equals(default(T))))
                        if (_items.TryGetValue($"{name}: {item}\n", out var list) && list.Count > 0x1F)
                            return await Task.FromResult(start + 1.5e3 > 7 ? 'x' : 0);
                    return 0;
                }
            }
            """);
        shell.Services.Settings.Update(s => s with { ShowPreviewPane = true, PreviewPaneWidth = 600 });
        Palette.Current.Apply(Theme(theme));
        var window = await shell.Open();
        window.Click("Counter.cs");
        await TestShell.WaitFor(() => window.Preview.Message is null && window.Preview.Shown is not null);
        var view = (Fex.App.Previews.CodeView)((Avalonia.Controls.ScrollViewer)window.Preview.Shown!).Content!;
        window.UpdateLayout();
        window.Drag(view.TranslatePoint(view.PointAt(100), window)!.Value, view.TranslatePoint(view.PointAt(230), window)!.Value);
        await Save(window, "code-" + theme);
        Palette.Current.Apply(new PlatformColorValues());
    }

    [AvaloniaTheory]
    [InlineData("light", 1)]
    [InlineData("dark", 1)]
    [InlineData("contrast", 1)]
    [InlineData("light", 1.5)]
    [InlineData("dark", 1.5)]
    [InlineData("contrast", 1.5)]
    public async Task StatusBar(string theme, double scaling)
    {
        using var shell = new TestShell();
        Palette.Current.Apply(Theme(theme));
        var window = await shell.Open();
        var head = new GitHead("feature/cart", "f9951e4aaaa", "refs/remotes/origin/feature/cart", Ahead: 2, Behind: 1);
        var changes = Enumerable.Range(0, 4).Select(i => new GitChange($"{i}", i < 2 ? GitChangeKind.Conflict : GitChangeKind.Changed)).ToList();
        var cart = new RepositoryState(@"F:\webshop") { Head = head, Remotes = ["origin"], Changes = changes };
        var state = new StatusBarState(7, 0, null, null, cart, [], "412 GB", "1.81 TB", "F:");
        StatusBarState[] states =
        [
            state with { Repository = null },
            state with { Sessions = new(1, 1, 2) },
            state with { Sessions = new(0, 1, 2) },
            state with { Sessions = new(0, 0, 2), Repository = null },
            state with { Selected = 3, SelectedSize = "48.2 KB", Repository = cart with { Changes = [.. changes.Skip(2)] } },
            state with { Repository = cart with { Operation = GitOperation.Merge } },
            state with { Activities = [new Activity("Pulling", "Receiving objects:  55% (11/20)", null)] },
            state with { Activities = [new Activity("Fetching", "", null)] },
            state with { Repository = cart with { Head = new GitHead(null, "f9951e4aaaa"), Changes = [] } },
            state with { Repository = cart with { Head = head with { Ahead = 0, Behind = 0 }, Changes = [] } },
        ];
        var rows = new StackPanel { Spacing = 8, Width = 900 };
        foreach (var look in theme == "contrast" ? new[] { SegmentLook.Boxes } : [SegmentLook.Arrows, SegmentLook.Plain])
        {
            foreach (var shown in states)
            {
                var panel = new SegmentPanel();
                foreach (var segment in Segments.Of(shown, new StatusBarOptions()))
                    (panel[segment.Kind].Look, panel[segment.Kind].Segment) = (look, segment);
                rows.Children.Add(new Border { Height = SegmentButton.BarHeight, Child = panel }.Themed(Border.BackgroundProperty, "Bar"));
            }
        }

        window.Content = rows;
        window.SetRenderScaling(scaling);
        await Save(window, $"status-bar-{theme}-{scaling * 100}");
        Palette.Current.Apply(new PlatformColorValues());
    }

    private static PlatformColorValues Theme(string name) => new()
    {
        ThemeVariant = name == "dark" ? PlatformThemeVariant.Dark : PlatformThemeVariant.Light,
        ContrastPreference = name == "contrast" ? ColorContrastPreference.High : ColorContrastPreference.NoPreference,
    };

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("contrast")]
    public async Task Page(string theme)
    {
        using var shell = new TestShell();
        shell.Temp.File("logo.svg", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "logo", "fex-wordmark-light.svg")));
        shell.Temp.File("README.md", """
            <p align="center"><img src="logo.svg" width="200" alt="fex"></p>

            # A project

            [![Build](https://example.com/badge.svg)](https://example.com) Some **bold**, *italic* and ~~old~~ text with `code` and
            [a link](https://example.com) that is long enough to wrap in the pane.

            ## Lists

            - [x] done
            - [ ] open
              - nested
            1. first
            2. second

            > A quote with **bold** text.

            ```csharp
            public int Answer => 42; // comment
            ```

            | Name  | Size | Notes          |
            |-------|-----:|:--------------:|
            | One   | 1    | some `code`    |
            | Three | 300  | [link](#lists) |

            ---

            The end.
            """);
        shell.Services.Settings.Update(s => s with { ShowPreviewPane = true, PreviewPaneWidth = 480, WindowHeight = 900 });
        Palette.Current.Apply(Theme(theme));
        var window = await shell.Open();
        window.Click("README.md");
        await TestShell.WaitFor(() => window.Preview.Shown is Fex.App.Previews.DocumentView { IsComplete: true });
        await Save(window, "page-" + theme);
        Palette.Current.Apply(new PlatformColorValues());
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Drawings(bool dark)
    {
        using var shell = new TestShell();
        var logos = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "logo");
        foreach (var file in Directory.GetFiles(logos, "*.svg"))
            shell.Temp.File(Path.GetFileName(file), File.ReadAllText(file));
        shell.Services.Settings.Update(s => s with { ShowPreviewPane = true });
        Palette.Current.Apply(new PlatformColorValues { ThemeVariant = dark ? PlatformThemeVariant.Dark : PlatformThemeVariant.Light });
        var window = await shell.Open();
        foreach (var name in Directory.GetFiles(logos, "*.svg").Select(f => Path.GetFileName(f)!))
        {
            window.Click(name);
            await TestShell.WaitFor(() => window.Preview.Shown is Avalonia.Controls.Image, name);
            await Save(window, $"{Path.GetFileNameWithoutExtension(name)}-{(dark ? "dark" : "light")}");
        }

        Palette.Current.Apply(new PlatformColorValues());
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("contrast")]
    public async Task Settings(string theme)
    {
        using var shell = new TestShell();
        shell.Services.Settings.ApproveHooks(@"C:\Projects\fex", true);
        Palette.Current.Apply(Theme(theme));
        var window = await shell.Open();
        await Save(window, "settings-button-" + theme);
        window.Execute(AppCommand.Settings);
        await Save(window, "settings-" + theme);
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        await Save(window, "settings-small-" + theme);
        Palette.Current.Apply(new PlatformColorValues());
    }

    [AvaloniaTheory]
    [InlineData("light", 1100)]
    [InlineData("dark", 1100)]
    [InlineData("contrast", 1100)]
    [InlineData("light", 480)]
    public async Task Script(string theme, double width)
    {
        using var shell = new TestShell();
        shell.EditorProgram = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        var claude = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".local\bin\claude.exe");
        shell.Programs = new("powershell.exe", File.Exists(claude) ? claude : @"C:\npm\claude.cmd");
        shell.Temp.File("build.ps1", "param([string]$Name = 'fex')\n\n# Builds it\nWrite-Host \"Building $Name\"\nexit 0\n");
        shell.Services.Settings.Update(s => s with { ShowPreviewPane = true, PreviewPaneWidth = width > 500 ? 420 : 160 });
        Palette.Current.Apply(Theme(theme));
        var window = await shell.Open();
        window.Width = width;
        window.Click("build.ps1");
        await TestShell.WaitFor(() => window.Preview.CanRun);
        await Save(window, $"script-{theme}-{width}");
        Palette.Current.Apply(new PlatformColorValues());
    }

    /// <summary>The solution of fex itself, which changes nothing in it.</summary>
    [AvaloniaTheory]
    [InlineData("light", 430)]
    [InlineData("dark", 430)]
    [InlineData("contrast", 430)]
    [InlineData("light", 160)]
    [InlineData("dark", 160)]
    [InlineData("contrast", 160)]
    public async Task Solution(string theme, double width)
    {
        using var shell = new TestShell();
        shell.Services.Settings.Update(s => s with { ShowPreviewPane = true, PreviewPaneWidth = width, PrefersSolution = true });
        Palette.Current.Apply(Theme(theme));
        var project = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Fex.Core"));
        var window = await shell.Open(Fex.Core.Navigation.LocationParser.FromPath(project));
        await TestShell.WaitFor(() => window.Solutions.State?.Solution is not null && window.Repository.State?.Changes is not null);
        var tree = window.Pane.Solution.Tree;
        var row = tree.Rows.First(r => r.Text.Title == "Fex.Core");
        tree.Select(tree.Rows.ToList().IndexOf(row));
        tree.ContainerFromItem(row)!.Focus();
        window.Press(Avalonia.Input.Key.Right);
        await Save(window, $"solution-{theme}-{width}");
        window.Pane.Solution.Search.Text = "avalonia";
        await Save(window, $"solution-search-{theme}-{width}");
        Palette.Current.Apply(new PlatformColorValues());
    }

    [AvaloniaTheory]
    [InlineData("light", 1100)]
    [InlineData("dark", 1100)]
    [InlineData("contrast", 1100)]
    [InlineData("light", 480)]
    public async Task ClaudeSessions(string theme, double width)
    {
        using var shell = new TestShell { Programs = new("powershell.exe", @"C:\npm\claude.cmd") };
        var sub = shell.Temp.Folder("webshop");
        var here = System.Text.Json.JsonSerializer.Serialize(shell.Temp.Path);
        shell.ClaudeList = $$"""
            [{"pid":1,"id":"a1","cwd":{{here}},"kind":"background","name":"Fix the failing cart tests","status":"waiting","state":"blocked","waitingFor":"permission prompt"},
             {"pid":1,"id":"a2","cwd":{{here}},"kind":"background","name":"Update the docs for the release","status":"busy","state":"working"},
             {"pid":1,"id":"a3","cwd":{{System.Text.Json.JsonSerializer.Serialize(sub.Path)}},"kind":"background","name":"Rename the columns","status":"idle","state":"done"},
             {"pid":1,"sessionId":"s4","cwd":"Q:\\other","kind":"interactive","name":"Look into the slow start of the application","status":"idle"},
             {"id":"a5","cwd":"Q:\\other","kind":"background","name":"Old","state":"stopped"}]
            """;
        Palette.Current.Apply(Theme(theme));
        var window = await shell.Open();
        (window.Width, window.Height) = (width, 640);
        window.Tabs.Add(shell.Services.OpenTab(sub), activate: false);
        window.Activate();
        await TestShell.WaitFor(() => window.CommandBar.Sessions.IsVisible, "the sessions");
        window.UpdateLayout();
        window.Click(window.CenterOf(window.CommandBar.Sessions));
        await TestShell.WaitFor(() => window.Claude.List is not null, "the list");
        await Save(window, $"claude-{theme}-{width}");
        Palette.Current.Apply(new PlatformColorValues());
    }

    private static async Task Save(ExplorerWindow window, string name)
    {
        // Icons arrive in the background.
        for (var i = 0; i < 40; i++)
            await TestShell.WaitFor(() => true);
        await Task.Delay(300);
        await TestShell.WaitFor(() => true);

        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "pictures");
        Directory.CreateDirectory(folder);
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
