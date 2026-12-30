using Fex.Core.Sessions;
using Fex.Core.Settings;
using Fex.Core.Tabs;

namespace Fex.App.Tabs;

/// <summary>Creates tabs that are remembered for the next start.</summary>
public sealed class TabOpener(ITabService tabs, SettingsStore settings, SessionStore session, Action<Action> post)
{
    /// <param name="isRestored">The tab opens its folder when it is first shown.</param>
    public TabViewModel Open(Location location, bool isRestored = false)
    {
        var tab = new TabViewModel(tabs, settings, location, post, isRestored);
        tab.StateChanged += () =>
        {
            if (tab.Location.Equals(location))
                return;
            location = tab.Location;
            session.SaveSoon();
        };
        return tab;
    }
}
