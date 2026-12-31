using System.Collections.Concurrent;
using System.Diagnostics;
using Fex.Core.Navigation;
using Fex.Core.Sessions;

namespace Fex.Core.Tests.Sessions;

public sealed class SessionStoreTests : IDisposable
{
    private static readonly WindowPlacement Somewhere = new(-1500, 40, 900.5, 600, true);

    private readonly TempFolder _temp = new();
    private readonly ConcurrentQueue<Action> _posted = new();
    private IReadOnlyList<SessionWindow> _open = [];

    public void Dispose() => _temp.Dispose();

    private string FilePath => Path.Combine(_temp.Path, "session.json");

    private SessionStore Open() => new(_temp.Path, () => _open, _posted.Enqueue);

    private static SessionWindow Window(int active, params string[] tabs) =>
        new([.. tabs.Select(LocationParser.FromPath)], active, Somewhere);

    private static string Describe(IEnumerable<SessionWindow> windows) =>
        string.Join(" | ", windows.Select(w => $"{string.Join(' ', w.Tabs)} @{w.ActiveTab}"));

    private string Remembered()
    {
        using var store = Open();
        return Describe(store.Resume());
    }

    [Fact]
    public void Windows_survive_a_restart()
    {
        using (var store = Open())
        {
            Assert.Empty(store.Resume());
            _open = [new([Location.ThisPc, Location.QuickAccess], 1, Somewhere), Window(0, @"C:\a", @"\\server\share\b")];
            store.SaveSoon();
        }

        using var second = Open();
        var windows = second.Resume();
        Assert.Equal(@"This PC Quick access @1 | C:\a \\server\share\b @0", Describe(windows));
        Assert.Equal(Somewhere, windows[0].Placement);
    }

    [Theory]
    [InlineData("{ \"Windows\": [ { \"Tabs\"", true)]
    [InlineData("{ \"Windows\": null }", false)]
    [InlineData("{ \"Windows\": [ null, { \"Tabs\": null }, { \"Tabs\": [ null ] } ] }", false)]
    public void Damaged_file_counts_as_nothing_remembered(string content, bool isKept)
    {
        _temp.File("session.json", content);

        Assert.Equal("", Remembered());
        Assert.Equal(isKept, File.Exists(FilePath + ".bad"));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(99, 1)]
    [InlineData(-1, 0)]
    public void Unknown_addresses_are_skipped(int saved, int active)
    {
        _temp.File("session.json", $$"""
            { "Windows": [ { "Tabs": ["shell:unknown"] }, { "Tabs": ["C:\\a", "shell:unknown", "C:\\b"], "ActiveTab": {{saved}} } ] }
            """);

        Assert.Equal($@"C:\a C:\b @{active}", Remembered());
    }

    [Fact]
    public async Task Continuous_changes_are_saved_in_time_with_the_state_at_that_moment()
    {
        using var store = Open();
        store.Resume();
        var watch = Stopwatch.StartNew();

        for (var i = 0; !File.Exists(FilePath); i++)
        {
            // Only a save that every change postpones takes this long. A busy computer needs more than the delay.
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "not saved in time");
            _open = [Window(0, $@"C:\{i}")];
            store.SaveSoon();
            while (_posted.TryDequeue(out var action))
                action();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        // Not the first change, which started the delay.
        Assert.DoesNotContain(@"C:\\0""", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Changes_are_ignored_while_frozen()
    {
        _open = [Window(1, @"C:\a", @"C:\b")];
        using (var store = Open())
        {
            store.SaveSoon();
            store.Freeze();
            _open = [];
            store.SaveSoon();
            store.Freeze();
        }

        Assert.Equal(@"C:\a C:\b @1", Remembered());
    }

    [Fact]
    public void Changes_count_again_after_resuming()
    {
        using (var store = Open())
        {
            _open = [Window(0, @"C:\a")];
            store.Freeze();
            _open = [];
            Assert.Equal(@"C:\a @0", Describe(store.Resume()));

            _open = [Window(0, @"C:\b")];
            store.SaveSoon();
            _open = [];
            Assert.Empty(store.Resume());
        }

        Assert.Equal("", Remembered());
    }
}
