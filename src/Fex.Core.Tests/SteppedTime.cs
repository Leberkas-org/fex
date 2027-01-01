namespace Fex.Core.Tests;

/// <summary>A clock that only moves when a test says so. Timers ring once, in the test's thread.</summary>
internal sealed class SteppedTime : TimeProvider
{
    private readonly Lock _lock = new();
    private readonly List<Entry> _entries = [];
    private TimeSpan _now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (_lock)
        {
            var entry = new Entry(this, _now + dueTime, () => callback(state));
            _entries.Add(entry);
            return entry;
        }
    }

    public void Advance(TimeSpan time)
    {
        List<Entry> due;
        lock (_lock)
        {
            _now += time;
            due = [.. _entries.Where(e => e.Due <= _now)];
            _entries.RemoveAll(due.Contains);
        }

        foreach (var entry in due)
            entry.Tick();
    }

    private sealed class Entry(SteppedTime time, TimeSpan due, Action tick) : ITimer
    {
        public TimeSpan Due => due;

        public void Tick() => tick();

        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        public void Dispose()
        {
            lock (time._lock)
                time._entries.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return default;
        }
    }
}
