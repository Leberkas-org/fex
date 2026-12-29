using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;

namespace Fex.App.Git;

/// <summary>Describes the drawn commits to screen readers. Only the visible ones and the selected one are listed.</summary>
internal sealed class HistoryAutomationPeer : ControlAutomationPeer, ISelectionProvider
{
    private readonly Dictionary<string, CommitPeer> _peers = new(StringComparer.Ordinal);
    private readonly Stack<CommitPeer> _unused = new();

    public HistoryAutomationPeer(HistoryList owner)
        : base(owner)
    {
        owner.RowsChanged += InvalidateChildren;
        owner.SelectionChanged += () =>
        {
            InvalidateChildren();
            foreach (var peer in _peers.Values)
                peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !peer.IsSelected, peer.IsSelected);
            SelectedCommitChanged?.Invoke();
        };
    }

    private HistoryList List => (HistoryList)Owner;

    public event Action? SelectedCommitChanged;

    public AutomationPeer? SelectedCommit => List.SelectedIndex is >= 0 and var index ? PeerFor(index) : null;

    public bool CanSelectMultiple => false;

    public bool IsSelectionRequired => false;

    public IReadOnlyList<AutomationPeer> GetSelection() => SelectedCommit is { } commit ? [commit] : [];

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

    protected override string GetNameCore() => "Commits";

    protected override IReadOnlyList<AutomationPeer> GetChildrenCore()
    {
        var indexes = List.VisibleIndexes.ToList();
        if (List.SelectedIndex is >= 0 and var selected && !indexes.Contains(selected))
            indexes.Add(selected);
        var ids = indexes.Select(i => List.History.Commits[i].Id).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in _peers.Keys.Where(k => !ids.Contains(k)).ToList())
        {
            _peers.Remove(gone, out var peer);
            _unused.Push(peer!);
        }

        return [.. indexes.Select(PeerFor)];
    }

    private CommitPeer PeerFor(int index)
    {
        var id = List.History.Commits[index].Id;
        if (!_peers.TryGetValue(id, out var peer))
            _peers[id] = peer = _unused.TryPop(out var unused) ? unused : new CommitPeer(this);
        (peer.Id, peer.Index) = (id, index);
        return peer;
    }

    /// <remarks>Has the list as its owner, because Avalonia knows positions on the screen only for controls.</remarks>
    private sealed class CommitPeer(HistoryAutomationPeer list) : ControlAutomationPeer(list.List), ISelectionItemProvider
    {
        public string Id { get; set; } = "";

        public int Index { get; set; }

        /// <summary>A screen reader may hold on to a commit that is not there any more.</summary>
        private bool Exists => Index < list.List.History.Commits.Count && list.List.History.Commits[Index].Id == Id;

        public bool IsSelected => list.List.SelectedId == Id;

        public ISelectionProvider SelectionContainer => list;

        public void Select()
        {
            if (Exists)
                list.List.Select(Index);
        }

        public void AddToSelection() => Select();

        public void RemoveFromSelection() { }

        protected override string GetNameCore() => Exists ? list.List.NameOf(Index) : "";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
        protected override string GetClassNameCore() => "Commit";
        protected override string? GetAutomationIdCore() => Id;
        protected override int GetPositionInSetCore() => Index + 1;
        protected override int GetSizeOfSetCore() => list.List.History.Commits.Count;
        protected override string? GetAcceleratorKeyCore() => null;
        protected override string? GetAccessKeyCore() => null;
        protected override AutomationPeer? GetLabeledByCore() => null;
        protected override AutomationPeer GetParentCore() => list;
        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => [];
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
        protected override bool IsEnabledCore() => true;
        protected override bool IsKeyboardFocusableCore() => true;
        protected override bool HasKeyboardFocusCore() => list.List.IsFocused && IsSelected;
        protected override bool IsOffscreenCore() => !list.List.VisibleIndexes.Contains(Index);

        protected override Rect GetBoundingRectangleCore() =>
            Exists && TopLevel.GetTopLevel(list.List) is { } root && list.List.TransformToVisual(root) is { } matrix
                ? list.List.BoundsOf(Index).TransformToAABB(matrix)
                : default;

        protected override void BringIntoViewCore()
        {
            if (Exists)
                list.List.BringIntoView(list.List.BoundsOf(Index));
        }

        protected override void SetFocusCore()
        {
            list.List.Focus();
            Select();
        }

        protected override bool ShowContextMenuCore() => false;

        protected override bool TrySetParent(AutomationPeer? parent) => false;
    }
}
