namespace Fex.App.Tabs;

/// <summary>The tabs of one window and which of them is active.</summary>
public sealed class TabCollection
{
    private readonly List<TabViewModel> _tabs = [];

    public IReadOnlyList<TabViewModel> All => _tabs;

    public TabViewModel? Active { get; private set; }

    /// <summary>Tabs were added, removed or moved.</summary>
    public event Action? Changed;

    public event Action? ActiveChanged;

    public int IndexOf(TabViewModel tab) => _tabs.IndexOf(tab);

    /// <param name="index">Position, or null for right after the active tab's last neighbour, at the end.</param>
    public void Add(TabViewModel tab, int? index = null, bool activate = true)
    {
        _tabs.Insert(Math.Clamp(index ?? _tabs.Count, 0, _tabs.Count), tab);
        Changed?.Invoke();
        if (activate || Active is null)
            Activate(tab);
    }

    /// <summary>Takes a tab out without ending it. The caller moves or disposes it.</summary>
    public void Remove(TabViewModel tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0)
            return;
        _tabs.RemoveAt(index);
        if (Active == tab)
        {
            Active = _tabs.Count == 0 ? null : _tabs[Math.Min(index, _tabs.Count - 1)];
            Active?.Start();
            ActiveChanged?.Invoke();
        }

        Changed?.Invoke();
    }

    public void Move(TabViewModel tab, int index)
    {
        index = Math.Clamp(index, 0, _tabs.Count - 1);
        if (_tabs.IndexOf(tab) == index)
            return;
        _tabs.Remove(tab);
        _tabs.Insert(index, tab);
        Changed?.Invoke();
    }

    public void Activate(TabViewModel tab)
    {
        if (Active == tab)
            return;
        Active = tab;
        tab.Start();
        ActiveChanged?.Invoke();
    }

    /// <param name="step">1 for the next tab, -1 for the previous one; wraps around.</param>
    public void ActivateNeighbour(int step)
    {
        if (Active is not null)
            Activate(_tabs[(_tabs.IndexOf(Active) + step + _tabs.Count) % _tabs.Count]);
    }

    /// <param name="number">1 to 8 for that tab, 9 for the last one.</param>
    public void ActivateNumber(int number)
    {
        if (number == 9)
            Activate(_tabs[^1]);
        else if (number <= _tabs.Count)
            Activate(_tabs[number - 1]);
    }
}
