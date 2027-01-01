using Fex.Core.Settings;
using Fex.Core.StatusBar;

namespace Fex.Core.Tests.StatusBar;

public sealed class StatusBarOptionsTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private SettingsStore Open() => new(_temp.Path, () => []);

    [Fact]
    public void Everything_is_on_at_first()
    {
        var options = new AppSettings().StatusBar;
        Assert.Equal((StatusBarStyle.Colorful, BranchPlace.StatusBar), (options.Style, options.BranchPlace));
        Assert.All(typeof(StatusBarOptions).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(bool)), p => Assert.Equal(true, p.GetValue(options)));
    }

    [Theory]
    [InlineData("{ \"WindowWidth\": 900 }")]
    [InlineData("{ \"WindowWidth\": 900, \"StatusBar\": null }")]
    [InlineData("{ \"WindowWidth\": 900, \"StatusBar\": {} }")]
    public void Earlier_settings_get_the_defaults(string json)
    {
        _temp.File("settings.json", json);
        using var store = Open();
        Assert.Equal(900, store.Current.WindowWidth);
        Assert.Equal(new StatusBarOptions(), store.Current.StatusBar);
    }

    [Fact]
    public void Every_option_is_remembered()
    {
        var changed = new StatusBarOptions
        {
            IsPowerline = false, Style = StatusBarStyle.Subtle, BranchPlace = BranchPlace.Both, HasRemoteButtons = false, ShowSelection = false,
            ShowSync = false, ShowChanges = false, ShowOperation = false, ShowProgress = false, ShowFreeSpace = false, ShowSessions = false,
        };

        // A new option must be added above.
        Assert.All(typeof(StatusBarOptions).GetProperties().Where(p => p.CanWrite), p => Assert.NotEqual(p.GetValue(new StatusBarOptions()), p.GetValue(changed)));
        using (var first = Open())
            first.Update(s => s with { StatusBar = changed });
        using var second = Open();
        Assert.Equal(changed, second.Current.StatusBar);
    }

    [Fact]
    public void Nothing_is_in_effect_without_powerline()
    {
        var options = new StatusBarOptions { IsPowerline = false, HasRemoteButtons = false };
        Assert.True(options is { IsBranchInCommandBar: true, AreRemotesInCommandBar: true, NeedsChanges: false, NeedsFreeSpace: false, TakesProgress: false });
        options = options with { IsPowerline = true };
        Assert.True(options is { IsBranchInCommandBar: false, AreRemotesInCommandBar: false, NeedsChanges: true, NeedsFreeSpace: true, TakesProgress: true });
    }
}
