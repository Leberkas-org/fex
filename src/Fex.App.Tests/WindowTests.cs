using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Fex.App.Services;
using Fex.App.Windows;
using Fex.Core.Shell;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests;

public sealed class WindowTests : IDisposable
{
    private readonly TestShell _shell = new();

    public void Dispose()
    {
        Palette.Current.Apply(new PlatformColorValues());
        _shell.Dispose();
    }

    private static Button Named(ExplorerWindow window, string name) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == name);

    [AvaloniaFact]
    public async Task Windows_have_the_app_icon()
    {
        Assert.NotNull((await _shell.Open()).Icon);
    }

    [AvaloniaFact]
    public async Task Open_windows_follow_the_theme()
    {
        var window = await _shell.Open();
        Color Back() => ((ISolidColorBrush)window.Background!).Color;
        Color Fore() => ((ISolidColorBrush)window.Foreground!).Color;
        static double Contrast(Color a, Color b)
        {
            static double Light(byte c) => c / 255.0 <= 0.03928 ? c / 255.0 / 12.92 : Math.Pow((c / 255.0 + 0.055) / 1.055, 2.4);
            static double Luminance(Color c) => 0.2126 * Light(c.R) + 0.7152 * Light(c.G) + 0.0722 * Light(c.B);
            var (x, y) = (Luminance(a), Luminance(b));
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        var accent = Color.FromRgb(200, 30, 90);
        Palette.Current.Apply(new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Light, AccentColor1 = accent });
        var light = Back();
        Assert.True(Contrast(light, Fore()) > 7);
        Assert.Equal(accent, ((ISolidColorBrush)Palette.Current.Accent).Color);

        Palette.Current.Apply(new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Dark, AccentColor1 = accent });
        Assert.NotEqual(light, Back());
        Assert.True(Contrast(Back(), Fore()) > 7);

        Palette.Current.Apply(new PlatformColorValues { ContrastPreference = ColorContrastPreference.High });
        Assert.True(Palette.Current.IsContrast);
        Assert.True(Contrast(Back(), Fore()) > 7);
    }

    [AvaloniaFact]
    public async Task Window_size_is_remembered()
    {
        var first = await _shell.Open();
        (first.Width, first.Height) = (913, 587);
        await WaitFor(() => first.Bounds.Width == 913);
        first.Close();

        var second = await _shell.Open();

        Assert.Equal(new Size(913, 587), second.Bounds.Size);
    }

    [AvaloniaFact]
    public async Task Slow_folder_can_be_cancelled_and_does_not_block_others()
    {
        var slow = _shell.Temp.Folder("slow");
        var other = _shell.Temp.Folder("other");
        var window = await _shell.Open();
        var tab = window.Tabs.Active!;
        window.Tabs.Add(_shell.Services.OpenTab(_shell.Folder), activate: false);
        _shell.Reader.Close(slow, afterFirstBatch: false);

        tab.Navigate(slow);
        await WaitFor(() => tab.Pending is not null, "loading");
        Assert.StartsWith("Opening slow", window.Status);

        window.Tabs.Activate(window.Tabs.All[1]);
        window.Tabs.Active!.Navigate(other);
        await Loaded(window.Tabs.Active, other);

        window.Tabs.Activate(tab);
        await WaitFor(() => true);
        window.Click(window.CenterOf(Named(window, "Stop loading (Esc)")));
        await WaitFor(() => tab.Pending is null, "cancelled");
        Assert.Equal(_shell.Folder, tab.Location);
        Assert.NotNull(Named(window, "Refresh (F5)"));
    }

    [AvaloniaFact]
    public async Task Moving_a_loading_tab_does_not_start_over()
    {
        var slow = _shell.Temp.Folder("slow");
        for (var i = 0; i < 1000; i++)
            _shell.Temp.File($@"slow\{i:0000}");
        var window = await _shell.Open();
        window.Tabs.Add(_shell.Services.OpenTab(_shell.Folder), activate: false);
        var tab = window.Tabs.Active!;
        _shell.Reader.Close(slow, afterFirstBatch: true);
        tab.Navigate(slow);
        await WaitFor(() => tab.Location.Equals(slow) && tab.Items.Count > 0, "first items");
        Assert.True(tab.IsLoading);
        var before = tab.Items.Count;
        Assert.InRange(before, 1, 999);

        window.Tabs.Remove(tab);
        var other = await _shell.Open();
        other.Tabs.Add(tab);
        Assert.True(tab.IsLoading);
        Assert.Equal(before, tab.Items.Count);
        _shell.Reader.Open();

        await WaitFor(() => tab.Items.Count == 1000 && !tab.IsLoading, "all items");
        Assert.Equal(1, _shell.Reader.Reads);
        Assert.Same(tab, other.Tabs.Active);
    }

    [AvaloniaFact]
    public async Task Operations_finish_after_the_last_window_is_closed()
    {
        var source = _shell.Temp.File("a", "content");
        var target = _shell.Temp.Folder("target");
        var window = await _shell.Open();
        var copy = _shell.Services.Operations.Run(new FileOperationRequest([new FileStep(FileStepKind.Copy, source, target.Path)]));

        window.Close();

        Assert.Empty(_shell.Services.Windows.All);
        Assert.False((await copy).Aborted);
        Assert.Equal("content", File.ReadAllText(Path.Combine(target.Path, "a")));
    }

    [AvaloniaFact]
    public async Task Commands_that_need_a_selection_are_disabled_without_one()
    {
        _shell.Temp.File("a");
        var window = await _shell.Open();
        var names = new[] { "Cut", "Copy", "Rename", "Delete" };
        bool Enabled(string name) => window.GetVisualDescendants().OfType<Button>()
            .Single(b => (AutomationProperties.GetName(b) ?? "").StartsWith(name, StringComparison.Ordinal)).IsEffectivelyEnabled;

        Assert.All(names, n => Assert.False(Enabled(n), n));
        window.Click("a");
        Assert.All(names, n => Assert.True(Enabled(n), n));
    }
}
