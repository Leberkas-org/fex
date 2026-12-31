using Fex.Core.JumpList;
using Fex.Core.Navigation;
using Fex.Core.Settings;

namespace Fex.Core.Tests.JumpList;

public sealed class JumpListUpdatesTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly TestJumpList _list = new();
    private SettingsStore _settings;
    private JumpListUpdates _updates;

    public JumpListUpdatesTests() => (_settings, _updates) = Start();

    public void Dispose()
    {
        _updates.Dispose();
        _settings.Dispose();
        _temp.Dispose();
    }

    private (SettingsStore Settings, JumpListUpdates Updates) Start()
    {
        var settings = new SettingsStore(_temp.Path, () => [@"C:\a", @"C:\b", @"C:\c"]);
        var updates = new JumpListUpdates(settings, _list);
        updates.Start();
        return (settings, updates);
    }

    private void Restart()
    {
        _updates.Dispose();
        _settings.Dispose();
        (_settings, _updates) = Start();
    }

    private static FolderLocation Folder(string name) => (FolderLocation)LocationParser.FromPath($@"C:\{name}");

    private void Shows(string names) => Assert.Equal(names, string.Concat(_list.Shown.Select(f => f.DisplayName)));

    [Fact]
    public void Follows_the_pins()
    {
        Shows("abc");
        _settings.Pin(Folder("d"));
        Shows("abcd");
        _settings.Unpin(Folder("b"));
        Shows("acd");
        _settings.PinAt(0, [Folder("d")]);
        Shows("dac");
        _settings.Unpin([Folder("a"), Folder("c"), Folder("d")]);
        Shows("");
    }

    [Fact]
    public void First_ones_are_shown_if_there_are_too_many()
    {
        _list.Slots = 4;
        _settings.Pin([Folder("d"), Folder("e"), Folder("f")]);
        Shows("abcd");

        // The next one takes the place of a removed one.
        _list.Remove(@"C:\b");
        _settings.Pin(Folder("g"));
        Shows("acde");
    }

    [Fact]
    public void Option_turns_it_off_and_on()
    {
        _settings.Update(s => s with { ShowJumpList = false });
        Shows("");
        _settings.Pin(Folder("d"));
        Restart();
        Shows("");
        Assert.Equal(4, _settings.Pins.Count);

        _settings.Update(s => s with { ShowJumpList = true });
        Shows("abcd");

        var before = _list.Updates;
        _settings.Update(s => s with { ShowHiddenItems = true });
        Assert.Equal(before, _list.Updates);
    }

    [Fact]
    public void Removed_folder_stays_away_but_pinned()
    {
        _list.Remove(@"C:\b");
        _settings.Pin(Folder("d"));
        Shows("acd");
        Restart();
        Restart();
        Shows("acd");
        _settings.PinAt(0, [Folder("b")]);
        Shows("acd");
        Assert.Equal([Folder("b"), Folder("a"), Folder("c"), Folder("d")], _settings.Pins);

        _settings.Unpin(Folder("b"));
        _settings.Pin(Folder("b"));
        Shows("acdb");
        Assert.Empty(_settings.Current.JumpListHidden);
    }

    [Fact]
    public void Removal_is_kept_while_the_option_is_off()
    {
        _list.Remove(@"C:\b");
        _settings.Update(s => s with { ShowJumpList = false });
        _settings.Update(s => s with { ShowJumpList = true });
        Shows("ac");
    }

    [Fact]
    public void Removed_and_already_unpinned_folder_is_not_remembered()
    {
        _list.Remove(@"C:\b");
        _settings.Unpin(Folder("b"));
        Assert.Empty(_settings.Current.JumpListHidden);
        _settings.Pin(Folder("b"));
        Shows("acb");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pinning_again_quickly_brings_it_back(bool isNoticedBefore)
    {
        _list.Remove(@"C:\b");
        _list.IsHeld = true;
        if (isNoticedBefore)
            _settings.Pin(Folder("d"));
        _settings.Unpin(Folder("b"));
        _settings.Pin(Folder("b"));
        _list.Release();

        Shows(isNoticedBefore ? "acdb" : "acb");
        Assert.Empty(_settings.Current.JumpListHidden);
    }

    [Fact]
    public void Failure_is_made_up_for_by_the_next_update()
    {
        _list.Remove(@"C:\b");
        _list.IsBroken = true;
        _settings.Pin(Folder("d"));
        Shows("ac");
        _list.IsBroken = false;
        _settings.Pin(Folder("e"));
        Shows("acde");
    }

    [Fact]
    public void Nothing_happens_before_the_start_and_after_the_end()
    {
        _updates.Dispose();
        _settings.Pin(Folder("d"));
        Shows("abc");
        using var never = new JumpListUpdates(_settings, _list);
        _settings.Pin(Folder("e"));
        Shows("abc");
    }

    [Fact]
    public void Update_that_never_ends_does_not_keep_the_app()
    {
        _list.IsHeld = true;
        _settings.Pin(Folder("d"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _updates.Dispose();
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30));
    }
}
