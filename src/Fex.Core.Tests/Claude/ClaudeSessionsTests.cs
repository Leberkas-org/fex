using System.Collections.Concurrent;
using Fex.Core.Claude;

namespace Fex.Core.Tests.Claude;

public sealed class ClaudeSessionsTests : IDisposable
{
    private sealed class FakeClaude : IClaudeCode
    {
        public ConcurrentQueue<TaskCompletionSource<string?>> Requests { get; } = new();
        public int Count;
        public CancellationToken Cancel;
        public List<string> Stopped { get; } = [];

        public Task<string?> List(string program, CancellationToken cancel)
        {
            Cancel = cancel;
            var request = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            cancel.Register(() => request.TrySetCanceled());
            Requests.Enqueue(request);
            Interlocked.Increment(ref Count);
            return request.Task;
        }

        public Task<string?> Stop(string program, string id)
        {
            Stopped.Add(id);
            return Task.FromResult<string?>("no");
        }
    }

    private const string Busy = """[{"pid":1,"id":"a","cwd":"D:\\a","kind":"background","sessionId":"a","status":"busy"}]""";

    private readonly BlockingCollection<Action> _posted = [];
    private readonly FakeClaude _claude = new();
    private readonly SteppedTime _time = new();
    private readonly ClaudeSessions _sessions;
    private int _changes;

    public ClaudeSessionsTests()
    {
        _sessions = new(_claude, _time, _posted.Add);
        _sessions.Changed += () => _changes++;
    }

    public void Dispose() => _sessions.Dispose();

    private void Step()
    {
        Assert.True(_posted.TryTake(out var action, TimeSpan.FromSeconds(10)), "Nothing was posted");
        action();
    }

    private void Answer(string? output)
    {
        TaskCompletionSource<string?>? request = null;
        Assert.True(SpinWait.SpinUntil(() => _claude.Requests.TryDequeue(out request), TimeSpan.FromSeconds(10)), "Nothing was asked");
        request!.TrySetResult(output);
        Step();
    }

    private void Start()
    {
        _sessions.SetActive(true);
        _sessions.Use("claude");
        Answer(Busy);
    }

    private void AssertQuiet(int count)
    {
        Thread.Sleep(50);
        Assert.Empty(_posted);
        Assert.Equal(count, _claude.Count);
    }

    [Fact]
    public void Asks_at_once_and_then_every_thirty_seconds()
    {
        Start();
        Assert.True(_sessions.IsAvailable);
        Assert.Equal(ClaudeState.Working, Assert.Single(_sessions.Sessions).State);
        _time.Advance(ClaudeSessions.Interval - TimeSpan.FromMilliseconds(1));
        AssertQuiet(1);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Step();
        Answer(Busy);
        Assert.Equal((2, 1), (_claude.Count, _changes));
    }

    [Fact]
    public void Asks_nothing_without_an_active_window_or_without_claude_code()
    {
        _sessions.Use("claude");
        _sessions.Refresh();
        _sessions.Signal();
        AssertQuiet(0);
        _sessions.SetActive(true);
        Answer(Busy);
        _sessions.SetActive(false);
        _sessions.Signal();
        _time.Advance(TimeSpan.FromHours(1));
        AssertQuiet(1);
        _sessions.SetActive(true);
        Answer(Busy);

        _sessions.Use(null);
        Assert.False(_sessions.IsAvailable);
        Assert.Empty(_sessions.Sessions);
        _time.Advance(TimeSpan.FromHours(1));
        AssertQuiet(2);
    }

    [Fact]
    public void Signals_close_together_lead_to_one_request_soon()
    {
        Start();
        _sessions.Signal();
        _time.Advance(TimeSpan.FromMilliseconds(600));
        _sessions.Signal();
        _time.Advance(TimeSpan.FromMilliseconds(400));
        Step();
        Answer(Busy);
        AssertQuiet(2);
    }

    [Fact]
    public void Everything_during_a_request_leads_to_one_more()
    {
        _sessions.SetActive(true);
        _sessions.Use("claude");
        _sessions.Signal();
        _sessions.Refresh();
        _sessions.Refresh();
        Answer(Busy);
        Answer(Busy);
        AssertQuiet(2);
    }

    [Fact]
    public void Slow_request_is_ended()
    {
        Start();
        _sessions.Refresh();
        Assert.True(SpinWait.SpinUntil(() => _claude.Count == 2, TimeSpan.FromSeconds(10)));
        _time.Advance(ClaudeSessions.Limit);
        Step();
        Assert.True(_claude.Cancel.IsCancellationRequested);
        Assert.Single(_sessions.Sessions);
    }

    [Fact]
    public void Single_failures_keep_what_is_known()
    {
        Start();
        for (var i = 1; i <= 3; i++)
        {
            Assert.Single(_sessions.Sessions);
            _sessions.Refresh();
            Answer(i == 2 ? "disabled" : null);
        }

        Assert.False(_sessions.IsAvailable);
        Assert.Empty(_sessions.Sessions);
        _sessions.Refresh();
        Answer(Busy);
        Assert.True(_sessions.IsAvailable);
    }

    [Fact]
    public async Task Waits_for_the_first_answer()
    {
        Assert.False(await _sessions.WhenKnown());
        _sessions.Use("claude");
        var known = _sessions.WhenKnown();
        Assert.False(known.IsCompleted);
        Answer("disabled");
        Assert.False(await known);
        _sessions.Use("other");
        known = _sessions.WhenKnown();
        Answer(Busy);
        Assert.True(await known);
    }

    [Fact]
    public async Task Asks_again_after_stopping()
    {
        Start();
        Assert.Equal("no", await _sessions.Stop(_sessions.Sessions[0]));
        Assert.Equal(["a"], _claude.Stopped);
        Step();
        Answer("[]");
        Assert.Empty(_sessions.Sessions);
        Assert.NotNull(await _sessions.Stop(new ClaudeSession("b", null, "b", @"D:\", ClaudeState.Working)));
        Assert.Single(_claude.Stopped);
    }

    [Fact]
    public void Answer_for_another_program_is_dropped()
    {
        _sessions.SetActive(true);
        _sessions.Use("claude");
        Assert.True(SpinWait.SpinUntil(() => _claude.Count == 1, TimeSpan.FromSeconds(10)));
        _claude.Requests.TryDequeue(out var old);
        _sessions.Use("other");
        old!.SetResult(Busy);
        Step();
        Assert.Empty(_sessions.Sessions);
        Answer(Busy);
        Assert.Single(_sessions.Sessions);
    }

    [Fact]
    public async Task Signal_file_reports_each_write()
    {
        using var temp = new TempFolder();
        var path = Path.Combine(temp.Path, "new", "signal");
        using var signaled = new SemaphoreSlim(0);
        using var file = new SignalFile(path, () => signaled.Release());
        await File.WriteAllTextAsync(path, "\r\n");
        Assert.True(await signaled.WaitAsync(TimeSpan.FromSeconds(10)));
        await Task.Delay(300);
        while (signaled.Wait(0))
        {
        }

        await File.WriteAllTextAsync(path, "\r\n");
        Assert.True(await signaled.WaitAsync(TimeSpan.FromSeconds(10)));
    }
}
