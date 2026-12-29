using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Fex.Core.Folders;

namespace Fex.App.Files;

/// <summary>Describes the drawn items to screen readers. Only the visible ones and the focused one are listed.</summary>
internal sealed class FileListAutomationPeer : ControlAutomationPeer, ISelectionProvider
{
    private readonly Dictionary<string, ItemPeer> _peers = new(StringComparer.Ordinal);
    private readonly Stack<ItemPeer> _unused = new();
    private string? _focused;
    private HashSet<string> _selected = [];

    public FileListAutomationPeer(FileListView owner)
        : base(owner)
    {
        owner.ScrollChanged += OnChanged;
        owner.SelectionShown += OnSelectionShown;
    }

    private FileListView List => (FileListView)Owner;

    /// <summary>The user has moved to another item.</summary>
    public event Action? FocusedItemChanged;

    public AutomationPeer? FocusedItem =>
        List.Tab?.Selection.FocusedIndex is >= 0 and var index && index < List.ShownItems.Count ? PeerFor(List.ShownItems[index]) : null;

    public bool CanSelectMultiple => true;

    public bool IsSelectionRequired => false;

    public IReadOnlyList<AutomationPeer> GetSelection() =>
        List.Tab is { } tab ? [.. tab.Selection.Selected.Take(200).Select(PeerFor)] : [];

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

    protected override string GetNameCore() => List.Tab is { } tab ? $"Items in {tab.Location.DisplayName}" : "Items";

    protected override IReadOnlyList<AutomationPeer> GetChildrenCore()
    {
        var items = List.ShownItems;
        var children = List.VisibleIndexes.Select(i => items[i]).ToList();
        if (List.Tab?.Selection.FocusedIndex is >= 0 and var focused && !children.Contains(items[focused]))
            children.Add(items[focused]);

        // Peers are kept while an item stays visible, because screen readers hold on to them.
        var names = children.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in _peers.Keys.Where(k => !names.Contains(k)).ToList())
        {
            _peers.Remove(gone, out var peer);
            _unused.Push(peer!);
        }

        IEnumerable<AutomationPeer> peers = children.Select(PeerFor);
        return List.Editor is { } editor ? [.. peers, CreatePeerForElement(editor)] : [.. peers];
    }

    private ItemPeer PeerFor(FolderItem item)
    {
        if (!_peers.TryGetValue(item.Name, out var peer))
            _peers[item.Name] = peer = _unused.TryPop(out var unused) ? unused : new ItemPeer(this);
        peer.Item = item;
        return peer;
    }

    private void OnChanged() => InvalidateChildren();

    private void OnSelectionShown()
    {
        if (List.Tab?.Selection is not { } selection)
            return;

        // Selecting thousands of files at once must not flood the screen reader.
        var selected = selection.Selected.Take(200).Select(i => i.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, peer) in _peers)
        {
            var (was, now) = (_selected.Contains(name), selected.Contains(name));
            if (was != now)
                peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, was, now);
        }

        _selected = selected;

        if (selection.Focused == _focused)
            return;
        _focused = selection.Focused;
        InvalidateChildren();
        FocusedItemChanged?.Invoke();
    }

    /// <remarks>
    /// Has the list as its owner, because Avalonia knows positions on the screen only for controls. The owner keeps its
    /// peers alive, so they are used again for other items.
    /// </remarks>
    private sealed class ItemPeer(FileListAutomationPeer list) : ControlAutomationPeer(list.List), ISelectionItemProvider
    {
        public FolderItem Item { get; set; } = null!;

        private int Index => list.List.Tab?.Selection.IndexOf(Item.Name) ?? -1;

        public bool IsSelected => list.List.Tab?.Selection.IsSelected(Item) ?? false;

        public ISelectionProvider SelectionContainer => list;

        public void Select() => Do(i => list.List.Tab!.Selection.SelectOnly(i));

        public void AddToSelection()
        {
            if (!IsSelected)
                Do(i => list.List.Tab!.Selection.Toggle(i));
        }

        public void RemoveFromSelection()
        {
            if (IsSelected)
                Do(i => list.List.Tab!.Selection.Toggle(i));
        }

        protected override string GetNameCore() => list.List.NameOf(Item);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
        protected override string GetClassNameCore() => "FileListItem";
        protected override string? GetAutomationIdCore() => Item.Name;
        protected override int GetPositionInSetCore() => Index + 1;
        protected override int GetSizeOfSetCore() => list.List.ShownItems.Count;
        protected override string GetItemTypeCore() => Item.IsFolder ? "Folder" : "File";
        protected override string? GetAcceleratorKeyCore() => null;
        protected override string? GetAccessKeyCore() => null;
        protected override AutomationPeer? GetLabeledByCore() => null;
        protected override AutomationPeer GetParentCore() => list;
        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => [];
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
        protected override bool IsEnabledCore() => true;
        protected override bool IsKeyboardFocusableCore() => true;
        protected override bool HasKeyboardFocusCore() =>
            list.List.IsFocused && list.List.Tab?.Selection.Focused == Item.Name;

        protected override bool IsOffscreenCore() =>
            Index is var i && (i < 0 || !new Rect(list.List.Bounds.Size).Intersects(list.List.BoundsOf(i)));

        protected override Rect GetBoundingRectangleCore()
        {
            if (Index is not (>= 0 and var index) || TopLevel.GetTopLevel(list.List) is not { } root)
                return default;
            return list.List.TransformToVisual(root) is { } matrix ? list.List.BoundsOf(index).TransformToAABB(matrix) : default;
        }

        protected override void BringIntoViewCore() => Do(list.List.ScrollIntoView);

        protected override void SetFocusCore() => Do(i =>
        {
            list.List.Focus();
            list.List.Tab!.Selection.Focus(i);
        });

        protected override bool ShowContextMenuCore() => false;

        protected override bool TrySetParent(AutomationPeer? parent) => false;

        private void Do(Action<int> action)
        {
            if (Index is >= 0 and var index)
                action(index);
        }
    }
}
