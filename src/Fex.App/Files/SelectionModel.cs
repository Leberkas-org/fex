using Fex.Core.Folders;

namespace Fex.App.Files;

/// <summary>
/// Which items are selected. Remembers names instead of positions, so the selection survives sorting, filtering and
/// changes made by other programs.
/// </summary>
public sealed class SelectionModel
{
    private static readonly TimeSpan AwaitTime = TimeSpan.FromSeconds(10);

    private HashSet<string> _selected = new(StringComparer.Ordinal);
    private Dictionary<string, int>? _indexes;
    private HashSet<string>? _awaited;
    private long _awaitedUntil;
    private string? _anchor;

    public IReadOnlyList<FolderItem> Items { get; private set; } = [];

    /// <summary>The item keyboard commands start from. It does not have to be selected.</summary>
    public string? Focused { get; private set; }

    public int FocusedIndex => Focused is null ? -1 : IndexOf(Focused);

    public int Count => _selected.Count;

    public event Action? Changed;

    public bool IsSelected(FolderItem item) => _selected.Contains(item.Name);

    public IReadOnlyList<FolderItem> Selected => _selected.Count == 0
        ? []
        : [.. _selected.Select(IndexOf).Where(i => i >= 0).Order().Select(i => Items[i])];

    public IReadOnlyList<string> SelectedNames => [.. _selected];

    public int IndexOf(string name)
    {
        // Built only when needed: most snapshots of a loading folder are replaced before anyone asks.
        if (_indexes is null)
        {
            _indexes = new(Items.Count, StringComparer.Ordinal);
            for (var i = 0; i < Items.Count; i++)
                _indexes[Items[i].Name] = i;
        }

        return _indexes.GetValueOrDefault(name, -1);
    }

    /// <param name="isComplete">False while the folder is read, when selected items may simply not have arrived yet.</param>
    public void SetItems(IReadOnlyList<FolderItem> items, IReadOnlyDictionary<string, string> renamed, bool isComplete)
    {
        Items = items;
        _indexes = null;

        foreach (var (from, to) in renamed)
        {
            if (_selected.Remove(from))
                _selected.Add(to);
            if (Focused == from)
                Focused = to;
            if (_anchor == from)
                _anchor = to;
        }

        if (isComplete && _selected.Count > 0)
            _selected.RemoveWhere(n => IndexOf(n) < 0);
        if (isComplete && Focused is not null && IndexOf(Focused) < 0)
            Focused = null;

        ApplyAwaited();
        Changed?.Invoke();
    }

    /// <summary>Selects items by name, now or as soon as they appear.</summary>
    public void SelectWhenPresent(IEnumerable<string> names)
    {
        _awaited = new(names, StringComparer.Ordinal);
        _awaitedUntil = Environment.TickCount64 + (long)AwaitTime.TotalMilliseconds;
        if (ApplyAwaited())
            Changed?.Invoke();
    }

    /// <summary>For a location just opened: its items follow later.</summary>
    public void Reset(IEnumerable<string> selected, string? focused)
    {
        Items = [];
        _indexes = null;
        _awaited = null;
        _selected = new(selected, StringComparer.Ordinal);
        Focused = _anchor = focused;
        Changed?.Invoke();
    }

    public void SelectOnly(int index)
    {
        _selected.Clear();
        _selected.Add(Items[index].Name);
        Finish(index, moveAnchor: true);
    }

    public void Toggle(int index)
    {
        var name = Items[index].Name;
        if (!_selected.Remove(name))
            _selected.Add(name);
        Finish(index, moveAnchor: true);
    }

    /// <summary>Selects everything between the anchor and an item.</summary>
    /// <param name="keep">Add to the selection instead of replacing it.</param>
    public void SelectRange(int index, bool keep)
    {
        var anchor = _anchor is null ? -1 : IndexOf(_anchor);
        if (anchor < 0)
        {
            anchor = 0;
            _anchor = Items[0].Name;
        }

        if (!keep)
            _selected.Clear();
        for (var i = Math.Min(anchor, index); i <= Math.Max(anchor, index); i++)
            _selected.Add(Items[i].Name);
        Finish(index, moveAnchor: false);
    }

    /// <summary>Moves the focus without selecting, as Ctrl with an arrow key does.</summary>
    public void Focus(int index) => Finish(index, moveAnchor: false);

    public void SelectAll()
    {
        _selected = new(Items.Select(i => i.Name), StringComparer.Ordinal);
        Finish(null, false);
    }

    public void Clear()
    {
        if (_selected.Count == 0)
            return;
        _selected.Clear();
        Finish(null, false);
    }

    /// <param name="before">Selection at the start of the rectangle, with Ctrl held; otherwise empty.</param>
    public void SelectRectangle(IEnumerable<int> inside, IReadOnlyCollection<string> before)
    {
        var selected = new HashSet<string>(before, StringComparer.Ordinal);
        foreach (var index in inside)
        {
            // Items selected before are deselected by the rectangle.
            if (!selected.Remove(Items[index].Name))
                selected.Add(Items[index].Name);
        }

        if (selected.SetEquals(_selected))
            return;
        _selected = selected;
        Finish(null, false);
    }

    /// <summary>The next item that starts with the text, beginning after the focused one and wrapping around.</summary>
    /// <param name="stay">Keep the focused item if it still matches, while more letters are typed.</param>
    public int FindByPrefix(string text, bool stay)
    {
        var start = Math.Max(0, FocusedIndex + (stay || FocusedIndex < 0 ? 0 : 1));
        for (var i = 0; i < Items.Count; i++)
        {
            var index = (start + i) % Items.Count;
            if (Items[index].Name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
                return index;
        }

        return -1;
    }

    private bool ApplyAwaited()
    {
        if (_awaited is null)
            return false;
        if (Environment.TickCount64 > _awaitedUntil)
        {
            _awaited = null;
            return false;
        }

        var present = _awaited.Where(n => IndexOf(n) >= 0).ToList();
        if (present.Count == 0)
            return false;
        _selected = new(present, StringComparer.Ordinal);
        Focused = _anchor = present.MinBy(IndexOf);
        if (present.Count == _awaited.Count)
            _awaited = null;
        return true;
    }

    private void Finish(int? focus, bool moveAnchor)
    {
        // A choice made by the user wins over results that are still on their way.
        _awaited = null;
        if (focus is { } index)
        {
            Focused = Items[index].Name;
            if (moveAnchor)
                _anchor = Focused;
        }

        Changed?.Invoke();
    }
}
