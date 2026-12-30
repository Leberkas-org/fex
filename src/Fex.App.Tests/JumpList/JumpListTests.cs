using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Fex.App.Settings;
using Fex.App.Startup;
using Fex.App.Windows;
using Fex.Core.JumpList;
using Fex.Core.Navigation;
using Fex.Windows.JumpList;
using Microsoft.Extensions.DependencyInjection;
using Velopack.Locators;

namespace Fex.App.Tests.JumpList;

public sealed class JumpListTests : IDisposable
{
    private const string Off = "Not available";
    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    /// <summary>What the app does shortly after its first window has appeared.</summary>
    private void Start() => _shell.Services.Provider.GetRequiredService<JumpListUpdates>().Start();

    private IEnumerable<string> Shown => _shell.JumpList!.Shown.Select(f => f.Path);

    private static SettingsPage OpenPage(ExplorerWindow window)
    {
        window.Press(Key.F12);
        window.UpdateLayout();
        return window.SettingsPage!;
    }

    [AvaloniaFact]
    public async Task Pins_and_the_option_reach_the_menu()
    {
        var other = _shell.Temp.Folder("other").Path;
        var window = await _shell.Open();
        Assert.Empty(Shown);
        Start();
        Assert.Equal([_shell.Temp.Path], Shown);
        window.TogglePin((FolderLocation)LocationParser.FromPath(other));
        Assert.Equal([_shell.Temp.Path, other], Shown);

        var page = OpenPage(window);
        var second = OpenPage(await _shell.Open());
        Assert.True(page.JumpList is { IsEnabled: true, IsChecked: true });
        var peer = ControlAutomationPeer.CreatePeerForElement(page.JumpList);
        Assert.Equal("Quick access in the taskbar menu", peer.GetName());
        Assert.Contains("pinned folder", peer.GetHelpText());
        Assert.Equal(ToggleState.On, peer.GetProvider<IToggleProvider>()!.ToggleState);

        window.Activate();
        Assert.True(page.JumpList.Focus());
        window.Press(Key.Space);
        Assert.Empty(Shown);
        Assert.Equal((false, false), (page.JumpList.IsChecked, second.JumpList.IsChecked));
        Assert.Equal(ToggleState.Off, peer.GetProvider<IToggleProvider>()!.ToggleState);
        Assert.Equal(2, _shell.Services.Settings.Pins.Count);

        second.JumpList.IsChecked = true;
        Assert.Equal([_shell.Temp.Path, other], Shown);
        Assert.True(page.JumpList.IsChecked);
    }

    [AvaloniaFact]
    public async Task Copy_for_testing_changes_nothing()
    {
        var list = _shell.JumpList!;
        _shell.JumpList = null;
        _shell.Restart();
        Assert.Null(_shell.Services.Provider.GetService<JumpListUpdates>());
        var page = OpenPage(await _shell.Open());
        Assert.True(page.JumpList is { IsVisible: true, IsEnabled: false, IsChecked: false });
        Assert.Contains(Off, ControlAutomationPeer.CreatePeerForElement(page.JumpList).GetHelpText());
        Assert.True(_shell.Services.Settings.Current.ShowJumpList);
        Assert.Equal(0, list.Updates);
    }

    [AvaloniaFact]
    public void Last_change_is_written_before_the_app_ends()
    {
        Start();
        var folder = (FolderLocation)LocationParser.FromPath(_shell.Temp.Folder("last").Path);
        _shell.Services.Settings.Pin(folder);
        _shell.Restart();
        Assert.Contains(folder.Path, Shown);

        // Nothing listens any more.
        var before = _shell.JumpList!.Updates;
        _shell.Services.Settings.Unpin(folder);
        Assert.Equal(before, _shell.JumpList.Updates);
    }

    [Fact]
    public void Only_a_test_profile_has_none()
    {
        var locator = new TestVelopackLocator("fex", "1.0.0", Path.GetTempPath());
        Assert.IsType<TaskbarJumpList>(new AppProfile(null).JumpList(locator));
        Assert.Null(new AppProfile("test").JumpList(locator));
    }

    [Fact]
    public void Uninstalling_runs_every_step()
    {
        var done = "";
        Uninstalling.Run(() => throw new InvalidOperationException(), () => done += "a", () => throw new IOException(), () => done += "b");
        Assert.Equal("ab", done);
    }
}
