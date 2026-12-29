using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Fex.App.Files;
using Fex.App.Git;

namespace Fex.App.Windows;

/// <summary>
/// Tells screen readers about the focused item of the file list or the history. The items are drawn and not controls of their own, so
/// Avalonia would only report the list as a whole, and moving through it would stay silent.
/// </summary>
internal sealed class ExplorerWindowAutomationPeer : WindowAutomationPeer, IRootProvider
{
    private EventHandler? _focusChanged;

    public ExplorerWindowAutomationPeer(ExplorerWindow owner)
        : base(owner)
    {
        FocusChanged += (_, e) => _focusChanged?.Invoke(this, e);
        ((FileListAutomationPeer)CreatePeerForElement(owner.List)).FocusedItemChanged += () =>
        {
            if (owner.List.IsFocused)
                _focusChanged?.Invoke(this, EventArgs.Empty);
        };
        ((HistoryAutomationPeer)CreatePeerForElement(owner.RepositoryPane.History)).SelectedCommitChanged += () =>
        {
            if (owner.RepositoryPane.History.IsFocused)
                _focusChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    event EventHandler? IRootProvider.FocusChanged
    {
        add => _focusChanged += value;
        remove => _focusChanged -= value;
    }

    AutomationPeer? IRootProvider.GetFocus() =>
        GetFocus() switch
        {
            FileListAutomationPeer { FocusedItem: { } item } => item,
            HistoryAutomationPeer { SelectedCommit: { } commit } => commit,
            var focus => focus,
        };
}
