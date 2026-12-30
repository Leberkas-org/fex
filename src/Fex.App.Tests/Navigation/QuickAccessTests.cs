using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Fex.App.Navigation;
using Fex.App.Windows;
using Fex.Core.Navigation;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests.Navigation;

/// <summary>Default folders and own pins in Quick access.</summary>
public sealed class QuickAccessTests : IDisposable
{
    private readonly TestShell _shell = new();
    private readonly FolderLocation _profile, _downloads, _screenshots, _own;

    public QuickAccessTests()
    {
        // As if the user had moved them away from their usual places.
        (_profile, _downloads) = (_shell.Temp.Folder("Sam"), _shell.Temp.Folder("Downloads"));
        (_screenshots, _own) = (_shell.Temp.Folder("Moved shots"), _shell.Temp.Folder("Own"));
        _shell.Defaults = new DefaultPins(_profile.Path, _downloads.Path, null, _screenshots.Path);
        _shell.Restart();
        var settings = _shell.Services.Settings;
        settings.Unpin(settings.Pins);
        settings.Pin([_profile, _downloads, _screenshots, _own]);
    }

    public void Dispose() => _shell.Dispose();

    private static NavigationNode? Node(ExplorerWindow window, Location location) =>
        window.Navigation.Nodes.FirstOrDefault(n => n.Parent?.Location == Location.QuickAccess && n.Location.Equals(location));

    private static async Task<Control> Row(ExplorerWindow window, Location location)
    {
        await WaitFor(() => Node(window, location) is { } n && window.Navigation.ContainerFromItem(n) is { Bounds.Width: > 0 }, "row");
        window.UpdateLayout();
        return window.Navigation.ContainerFromItem(Node(window, location)!)!;
    }

    private static TextBlock? PinOf(Control row) =>
        row.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Text == "\uE840");

    [AvaloniaFact]
    public async Task Only_the_profile_and_screenshots_have_symbols_and_only_in_quick_access()
    {
        var window = await _shell.Open(Location.QuickAccess);
        FolderSymbol[] expected = [FolderSymbol.Person, FolderSymbol.None, FolderSymbol.Picture, FolderSymbol.None];
        await WaitFor(() => Node(window, _own) is not null, "pins");

        Assert.Equal(expected, window.Navigation.Nodes.Skip(1).Take(4).Select(n => n.Icon.Symbol));
        var page = window.Tabs.Active!.Items.ToDictionary(i => i.Path, i => i.Symbol);
        Assert.Equal(expected, new[] { _profile, _downloads, _screenshots, _own }.Select(f => page[f.Path]));

        // The list of the parent folder, and the tree, which reads its folders the same way.
        var list = await _shell.Open(_shell.Folder);
        Assert.All(list.Tabs.Active!.Items, i => Assert.Equal(FolderSymbol.None, i.Symbol));
        Assert.All(await _shell.Services.ReadSubfolders(_shell.Folder), i => Assert.Equal(FolderSymbol.None, i.Symbol));
        Assert.Equal(FolderSymbol.None, AddressBar.IconItem(_profile).Symbol);
    }

    [AvaloniaFact]
    public async Task Only_folders_pinned_by_the_user_show_a_pin()
    {
        var window = await _shell.Open();
        var row = await Row(window, _own);
        Assert.NotNull(PinOf(row));
        Assert.Equal("Pinned", AutomationProperties.GetHelpText(row));
        Assert.Equal("Own", ControlAutomationPeer.CreatePeerForElement(row).GetName());
        Assert.Equal("Pinned", ControlAutomationPeer.CreatePeerForElement(row).GetHelpText());

        foreach (var location in new[] { _profile, _downloads, _screenshots })
        {
            Assert.Null(PinOf(await Row(window, location)));
            Assert.NotEqual("Pinned", AutomationProperties.GetHelpText(await Row(window, location)));
        }

        // A default folder stays one after it was unpinned and pinned again.
        window.TogglePin(_downloads);
        await WaitFor(() => Node(window, _downloads) is null, "unpinned");
        window.TogglePin(_downloads);
        Assert.Null(PinOf(await Row(window, _downloads)));
        Assert.NotNull(PinOf(await Row(window, _own)));
        Assert.DoesNotContain(window.Navigation.Nodes, n => n.IsPinnedByUser && n.Parent?.Location != Location.QuickAccess);
    }

    [AvaloniaFact]
    public async Task Pin_stays_visible_next_to_a_long_name_and_can_be_clicked()
    {
        var folder = _shell.Temp.Folder("A name that is much too long for a pane that is as narrow as this one is here");
        _shell.Services.Settings.Pin([folder]);
        _shell.Services.Settings.Update(s => s with { NavigationPaneWidth = 160 });
        var window = await _shell.Open();
        foreach (var location in new[] { folder, _own })
        {
            var row = await Row(window, location);
            var pin = PinOf(row)!;
            var right = pin.TranslatePoint(new Point(pin.Bounds.Width, 0), window.Navigation)!.Value.X;
            Assert.InRange(right, window.Navigation.Bounds.Width - 30, window.Navigation.Bounds.Width);
            Assert.True(pin.Bounds.Width > 5);
        }

        window.Click(window.CenterOf(PinOf(await Row(window, folder))!));
        await Loaded(window.Tabs.Active!, folder);
    }
}
