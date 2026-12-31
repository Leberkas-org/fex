using System.Diagnostics;
using Fex.Windows.ContextMenu;

namespace Fex.Windows.Tests.ContextMenu;

public sealed class MenuThreadTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200), Long = TimeSpan.FromSeconds(60);

    private readonly MenuThread _thread = new();

    [Fact]
    public async Task Work_that_hangs_is_given_up_and_later_work_does_not_wait_for_it()
    {
        using var hang = new ManualResetEventSlim();
        var discarded = new TaskCompletionSource<int>();

        var first = await _thread.TryRun(() => { hang.Wait(); return 1; }, Short, discarded.SetResult);
        Assert.False(first.InTime);
        Assert.True(_thread.IsStuck);

        var watch = Stopwatch.StartNew();
        Assert.False((await _thread.TryRun(() => 2, Long)).InTime);
        Assert.False(_thread.TryRunBlocking(() => { }, Long));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30));

        hang.Set();
        Assert.Equal(1, await discarded.Task.WaitAsync(Long, TestContext.Current.CancellationToken));
        while (_thread.IsStuck)
            await Task.Delay(5, TestContext.Current.CancellationToken);
        Assert.Equal((true, 3), await _thread.TryRun(() => 3, Long));
    }

    [Fact]
    public void Blocking_callers_give_up_too()
    {
        using var hang = new ManualResetEventSlim();

        Assert.True(_thread.TryRunBlocking(() => { }, Long));
        Assert.False(_thread.TryRunBlocking(() => hang.Wait(), Short));
        Assert.True(_thread.IsStuck);
        hang.Set();
    }

    [Fact]
    public async Task Errors_reach_the_caller()
    {
        await Assert.ThrowsAsync<IOException>(() => _thread.TryRun<int>(() => throw new IOException(), Long));

        Assert.False(_thread.IsStuck);
    }
}
