namespace Fex.Core.Git;

/// <summary>A piece of a line from the row above to this row, between the middles of both.</summary>
public readonly record struct GraphLine(int From, int To)
{
    /// <summary>The lane that gives the line its color, the same for the whole line of a branch.</summary>
    public int Lane => Math.Max(From, To);
}

/// <param name="Lane">Where the commit is, counted from the left.</param>
/// <param name="Lines">From the row above.</param>
public sealed record GraphRow(int Lane, IReadOnlyList<GraphLine> Lines);

/// <summary>
/// Gives every commit a lane and connects it to its parents. Works through the commits once from the newest to the oldest,
/// so that more can follow later without changing the rows so far.
/// </summary>
public sealed class GraphLayout
{
    /// <summary>The commit that each lane leads to. Null for a free lane.</summary>
    private readonly List<string?> _lanes = [];

    /// <summary>Lines that leave the last commit for other lanes.</summary>
    private readonly List<GraphLine> _leaving = [];

    /// <summary>The lanes that began at the last commit. Their lines come from there.</summary>
    private readonly HashSet<int> _begun = [];
    private int _last = -1;

    /// <summary>With wrong dates, a parent can come before its child. A line to it would never end.</summary>
    private readonly HashSet<string> _seen = [];

    public GraphRow Add(string id, IReadOnlyList<string> parents)
    {
        var lane = _lanes.IndexOf(id);
        var isTip = lane < 0;
        if (isTip)
            lane = FreeLane();

        var lines = new List<GraphLine>();
        for (var i = 0; i < _lanes.Count; i++)
        {
            if (_lanes[i] is not { } target)
                continue;

            // Lanes that lead to the same commit end here.
            lines.Add(new GraphLine(_begun.Contains(i) ? _last : i, target == id ? lane : i));
            if (target == id)
                _lanes[i] = null;
        }

        lines.AddRange(_leaving.Select(l => l with { To = l.To < _lanes.Count && _lanes[l.To] is null ? lane : l.To }));
        _seen.Add(id);
        Continue(lane, [.. parents.Where(p => !_seen.Contains(p))]);
        return new GraphRow(lane, [.. lines.Distinct()]);
    }

    private void Continue(int lane, IReadOnlyList<string> parents)
    {
        _leaving.Clear();
        _begun.Clear();
        _last = lane;
        if (lane == _lanes.Count)
            _lanes.Add(null);
        _lanes[lane] = parents.Count > 0 ? parents[0] : null;
        foreach (var parent in parents.Skip(1).Distinct())
        {
            var other = _lanes.IndexOf(parent);
            if (other == lane)
                continue;
            if (other >= 0)
            {
                _leaving.Add(new GraphLine(lane, other));
                continue;
            }

            other = FreeLane();
            if (other == _lanes.Count)
                _lanes.Add(null);
            _lanes[other] = parent;
            _begun.Add(other);
        }

        while (_lanes.Count > 0 && _lanes[^1] is null)
            _lanes.RemoveAt(_lanes.Count - 1);
    }

    private int FreeLane() => _lanes.IndexOf(null) is >= 0 and var free ? free : _lanes.Count;
}
