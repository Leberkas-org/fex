using Akka.TestKit.Xunit;
using Fex.Core.Previews;
using Fex.Previews;

namespace Fex.Core.Tests.Previews;

public sealed class PreviewTests : TestKit
{
    private static readonly PreviewLimits Limits = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(300), 2);

    private readonly PreviewRegistry _registry = new();
    private readonly IPreviewSession _session;

    public PreviewTests()
        : base("akka.loglevel = WARNING") =>
        _session = new PreviewService(Sys, _registry, Limits).Open(u => TestActor.Tell(u, TestActor));

    private static PreviewRequest File(string name) => new(@"C:\" + name, 100, 100, 1, false);

    private Task<PreviewUpdate> Next() => ExpectMsgAsync<PreviewUpdate>(TimeSpan.FromSeconds(5)).AsTask();

    private async Task<string> TextOf(PreviewRequest request)
    {
        _session.Show(request);
        var update = await Next();
        Assert.Same(request, update.Request);
        return Assert.IsType<PreviewResult.Text>(update.Result).Content;
    }

    private Plugin Add(string id, int priority, Func<PreviewRequest, CancellationToken, Task<PreviewResult>> create)
    {
        var plugin = new Plugin(new PreviewPluginInfo(id, id, [".x"], priority), create);
        plugin.Registration = _registry.Add(plugin);
        return plugin;
    }

    private Plugin AddText(string id, int priority = 0) =>
        Add(id, priority, (_, _) => Task.FromResult<PreviewResult>(new PreviewResult.Text(id)));

    [Fact]
    public async Task Highest_priority_is_used_until_it_declines()
    {
        AddText("low", 1);
        var high = Add("high", 2, (r, _) => Task.FromResult<PreviewResult>(
            r.Path.Contains("odd") ? new PreviewResult.NotSupported() : new PreviewResult.Text("high")));

        Assert.Equal("high", await TextOf(File("a.X")));
        Assert.Equal("low", await TextOf(File("odd.x")));
        high.Registration!.Dispose();
        Assert.Equal("low", await TextOf(File("a.x")));
    }

    [Fact]
    public async Task Added_plugin_is_used_for_the_next_file()
    {
        _session.Show(File("a.x"));
        Assert.Equal(PreviewStatus.Unsupported, (await Next()).Status);

        AddText("new");

        Assert.Equal("new", await TextOf(File("b.x")));
    }

    [Fact]
    public void Identifiers_are_unique()
    {
        AddText("a");
        Assert.Throws<ArgumentException>(() => AddText("a"));
    }

    [Fact]
    public async Task Moving_quickly_previews_only_the_last_file()
    {
        var plugin = Add("a", 0, (r, _) => Task.FromResult<PreviewResult>(new PreviewResult.Text(r.Path)));

        for (var i = 0; i < 50; i++)
            _session.Show(File($"{i}.x"));

        Assert.EndsWith("50.x", await TextOf(File("50.x")));
        Assert.Equal(1, plugin.Calls);
        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task Late_result_is_discarded()
    {
        var finish = new TaskCompletionSource<PreviewResult>();
        var plugin = Add("a", 0, (r, _) =>
            r.Path.Contains("slow") ? finish.Task : Task.FromResult<PreviewResult>(new PreviewResult.Text("fast")));
        _session.Show(File("slow.x"));
        await AwaitAssertAsync(() => Assert.Equal(1, plugin.Calls));

        Assert.Equal("fast", await TextOf(File("b.x")));
        finish.SetResult(new PreviewResult.Text("late"));

        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task Clearing_the_request_cancels_the_plugin()
    {
        var cancelled = new TaskCompletionSource();
        var plugin = Add("a", 0, async (_, token) =>
        {
            token.Register(cancelled.SetResult);
            await Task.Delay(Timeout.Infinite, token);
            return new PreviewResult.NotSupported();
        });
        _session.Show(File("a.x"));
        await AwaitAssertAsync(() => Assert.Equal(1, plugin.Calls));

        _session.Show(null);

        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(400));
    }

    [Fact]
    public async Task Exception_of_a_plugin_becomes_a_message()
    {
        Add("a", 0, (_, _) => throw new InvalidOperationException("internal detail"));
        _session.Show(File("a.x"));

        Assert.DoesNotContain("internal", Assert.IsType<PreviewResult.Failed>((await Next()).Result).Message);
    }

    [Fact]
    public async Task Slow_plugin_that_can_be_cancelled_stays_available()
    {
        Add("a", 0, async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new PreviewResult.NotSupported();
        });

        for (var i = 0; i < 4; i++)
        {
            _session.Show(File($"{i}.x"));
            Assert.Equal(PreviewStatus.TimedOut, (await Next()).Status);
        }

        Assert.Single(_registry.Plugins);
    }

    [Fact]
    public async Task Plugin_that_ignores_cancellation_is_removed()
    {
        var never = new TaskCompletionSource<PreviewResult>();
        var plugin = Add("stuck", 1, (_, _) => never.Task);
        AddText("other");

        for (var i = 0; i < Limits.MaxCalls; i++)
        {
            _session.Show(File($"{i}.x"));
            Assert.Equal(PreviewStatus.TimedOut, (await Next()).Status);
        }

        Assert.Equal("other", await TextOf(File("c.x")));
        Assert.Equal(Limits.MaxCalls, plugin.Calls);
    }

    [Fact]
    public async Task Request_waits_while_a_plugin_has_too_many_unfinished_calls()
    {
        var finish = new TaskCompletionSource<PreviewResult>();
        var plugin = Add("a", 0, (r, _) =>
            r.Path.Contains("slow") ? finish.Task : Task.FromResult<PreviewResult>(new PreviewResult.Text("ok")));
        for (var i = 1; i <= Limits.MaxCalls; i++)
        {
            _session.Show(File($"slow{i}.x"));
            await AwaitAssertAsync(() => Assert.Equal(i, plugin.Calls), interval: TimeSpan.FromMilliseconds(5));
        }

        _session.Show(File("b.x"));
        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(80));
        finish.SetResult(new PreviewResult.NotSupported());

        Assert.Equal("ok", Assert.IsType<PreviewResult.Text>((await Next()).Result).Content);
    }

    [Fact]
    public async Task Removing_the_busy_plugin_cancels_it_and_asks_the_next()
    {
        var cancelled = new TaskCompletionSource();
        AddText("other");
        var busy = Add("busy", 1, async (_, token) =>
        {
            token.Register(cancelled.SetResult);
            await Task.Delay(Timeout.Infinite, token);
            return new PreviewResult.NotSupported();
        });
        _session.Show(File("a.x"));
        await AwaitAssertAsync(() => Assert.Equal(1, busy.Calls));

        busy.Registration!.Dispose();

        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("other", Assert.IsType<PreviewResult.Text>((await Next()).Result).Content);
    }

    private sealed class Plugin(PreviewPluginInfo info, Func<PreviewRequest, CancellationToken, Task<PreviewResult>> create)
        : IPreviewPlugin
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public IDisposable? Registration { get; set; }

        public PreviewPluginInfo Info => info;

        public Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return create(request, cancellationToken);
        }
    }
}
