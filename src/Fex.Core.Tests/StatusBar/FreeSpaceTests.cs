using System.Collections.Concurrent;
using Fex.Core.Navigation;
using Fex.Core.StatusBar;

namespace Fex.Core.Tests.StatusBar;

public sealed class FreeSpaceTests : IDisposable
{
    private readonly BlockingCollection<Action> _posted = [];
    private readonly ConcurrentQueue<string> _reads = new();
    private readonly ConcurrentDictionary<string, ManualResetEventSlim> _gates = new();
    private readonly SteppedTime _time = new();
    private readonly FreeSpace _space;
    private long _free = 100;

    public FreeSpaceTests() => _space = new(root =>
    {
        _reads.Enqueue(root);
        if (_gates.TryGetValue(root, out var gate))
            gate.Wait(TimeSpan.FromSeconds(10));
        return new DriveSpace(Interlocked.Read(ref _free), 1000);
    }, _time, _posted.Add);

    public void Dispose()
    {
        foreach (var gate in _gates.Values)
            gate.Set();
        _space.Dispose();
    }

    /// <summary>Runs one action that was meant for the UI thread.</summary>
    private void Step()
    {
        Assert.True(_posted.TryTake(out var action, TimeSpan.FromSeconds(10)), "Nothing was posted");
        action();
    }

    private static Location At(string path) => LocationParser.FromPath(path);

    [Fact]
    public void Only_places_with_a_drive_letter_have_free_space()
    {
        foreach (var location in new[] { Location.ThisPc, Location.QuickAccess, At(@"\\server\share\folder"), null })
        {
            _space.Follow(location);
            _space.Touch();
            Assert.Null(_space.Root);
        }

        Assert.Empty(_reads);
        _space.Follow(At(@"C:\Users"));
        Step();
        Assert.Equal((@"C:\", 100), (_space.Root, _space.Current!.Free));

        _space.Follow(Location.ThisPc);
        Assert.Null(_space.Current);
    }

    [Fact]
    public void Late_result_of_another_drive_is_dropped()
    {
        var gate = _gates[@"C:\"] = new ManualResetEventSlim();
        _space.Follow(At(@"C:\Users"));
        _space.Follow(At(@"D:\Data"));
        Step();
        Assert.Equal(100, _space.Current!.Free);

        _free = 5;
        gate.Set();
        Step();
        Assert.Equal((@"D:\", 100), (_space.Root, _space.Current.Free));
    }

    [Fact]
    public void Drive_is_read_once_in_five_seconds_and_after_the_last_change()
    {
        _space.Follow(At(@"C:\Users"));
        Step();
        _free = 50;
        for (var i = 0; i < 20; i++)
            _space.Touch();
        _space.Follow(At(@"C:\Windows"));
        Assert.Single(_reads);
        Assert.Equal(100, _space.Current!.Free);

        _time.Advance(FreeSpace.Interval - TimeSpan.FromMilliseconds(1));
        Assert.Empty(_posted);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Step();
        Step();
        Assert.Equal(2, _reads.Count);
        Assert.Equal(50, _space.Current.Free);

        // Without changes, nobody looks again.
        _time.Advance(FreeSpace.Interval * 3);
        while (_posted.TryTake(out var action))
            action();
        Assert.Equal(2, _reads.Count);

        _space.Touch();
        Step();
        Assert.Equal(3, _reads.Count);
    }

    [Fact]
    public void Slow_drive_is_not_asked_again_meanwhile()
    {
        var gate = _gates[@"C:\"] = new ManualResetEventSlim();
        _space.Follow(At(@"C:\Users"));
        _time.Advance(FreeSpace.Interval);
        Step();
        _space.Touch();
        SpinWait.SpinUntil(() => _reads.Count > 0, 5000);
        Assert.Single(_reads);
        gate.Set();
        Step();
        Step();
        Assert.Equal(2, _reads.Count);
    }

    private sealed class SteppedTime : TimeProvider
    {
        private readonly List<Entry> _entries = [];
        private TimeSpan _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var entry = new Entry(this, _now + dueTime, () => callback(state));
            _entries.Add(entry);
            return entry;
        }

        public void Advance(TimeSpan time)
        {
            _now += time;
            foreach (var entry in _entries.Where(e => e.Due <= _now).ToList())
            {
                _entries.Remove(entry);
                entry.Tick();
            }
        }

        private sealed record Entry(SteppedTime Time, TimeSpan Due, Action Tick) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

            public void Dispose() => Time._entries.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return default;
            }
        }
    }
}
