using System.Collections.Concurrent;
using System.Net;
using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

/// <summary>Profile pictures from a stand-in. Nothing here reaches the network.</summary>
public sealed class AvatarTests : IDisposable
{
    private static readonly byte[] Picture = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly TempFolder _temp = new();
    private readonly Server _server = new();
    private readonly Clock _clock = new();

    public void Dispose() => _temp.Dispose();

    private string Folder => Path.Combine(_temp.Path, "avatars");

    private Avatars Open() => new(Folder, _server, _clock);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Server : HttpMessageHandler
    {
        private int _running;

        public ConcurrentQueue<string> Asked { get; } = new();

        public Func<HttpResponseMessage> Answer { get; set; } = () => Ok(Picture);

        public TaskCompletionSource? Gate { get; set; }

        public int MostAtOnce { get; private set; }

        public static HttpResponseMessage Ok(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Asked.Enqueue(request.RequestUri!.ToString());
            Assert.Empty(request.Headers);
            lock (Asked)
                MostAtOnce = Math.Max(MostAtOnce, ++_running);
            try
            {
                if (Gate is { } gate)
                    await gate.Task.WaitAsync(cancellation);
                return Answer();
            }
            finally
            {
                lock (Asked)
                    _running--;
            }
        }
    }

    [Fact]
    public async Task Only_the_hash_and_the_size_are_sent()
    {
        // The example of Gravatar's documentation.
        const string hash = "84059b07d4be67b806386c0aad8070a23f18836bbaae342275dc0a83414c32ee";
        Assert.Equal(hash, Avatars.Hash(" MyEmailAddress@example.com "));

        Assert.Equal(Picture, await Open().Get("MyEmailAddress@example.com", None));

        Assert.Equal([$"https://gravatar.com/avatar/{hash}?s=64&d=404&r=g"], _server.Asked);
    }

    [Fact]
    public async Task Answers_are_remembered_for_a_week_also_after_a_restart()
    {
        await Open().Get("a@x", None);
        _server.Answer = () => new HttpResponseMessage(HttpStatusCode.NotFound);
        Assert.Null(await Open().Get("b@x", None));

        for (var i = 0; i < 2; i++)
        {
            var avatars = Open();
            Assert.Equal(Picture, await avatars.Get("A@x ", None));
            Assert.Null(await avatars.Get("b@x", None));
        }

        Assert.Equal(2, _server.Asked.Count);
        _clock.Now += TimeSpan.FromDays(8);
        await Open().Get("a@x", None);
        Assert.Equal(3, _server.Asked.Count);
    }

    [Fact]
    public async Task One_request_per_author_and_few_at_once()
    {
        _server.Gate = new TaskCompletionSource();
        var avatars = Open();
        var all = Enumerable.Range(0, 60).Select(i => avatars.Get($"{i % 10}@x", None)).ToList();
        await Task.Delay(200);
        _server.Gate.SetResult();
        await Task.WhenAll(all);

        Assert.Equal(10, _server.Asked.Count);
        Assert.Equal(4, _server.MostAtOnce);
    }

    [Theory]
    [InlineData(300 * 1024)]
    [InlineData(0)]
    public async Task Unusable_answers_count_as_no_picture(int size)
    {
        _server.Answer = () => Server.Ok(size == 0 ? "<html>"u8.ToArray() : [.. Picture, .. new byte[size]]);
        Assert.Null(await Open().Get("a@x", None));
        Assert.Null(await Open().Get("a@x", None));
        Assert.Single(_server.Asked);
    }

    [Fact]
    public async Task Offline_is_tried_again_later()
    {
        _server.Answer = () => throw new HttpRequestException("offline");
        var avatars = Open();
        Assert.Null(await avatars.Get("a@x", None));
        Assert.Null(await avatars.Get("a@x", None));
        Assert.Single(_server.Asked);

        _server.Answer = () => Server.Ok(Picture);
        _clock.Now += TimeSpan.FromMinutes(11);
        Assert.Equal(Picture, await avatars.Get("a@x", None));
    }

    [Fact]
    public async Task Server_that_asks_to_wait_is_left_alone()
    {
        _server.Answer = () => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromHours(1)) } };
        var avatars = Open();
        Assert.Null(await avatars.Get("a@x", None));
        _clock.Now += TimeSpan.FromMinutes(30);
        Assert.Null(await avatars.Get("b@x", None));
        Assert.Single(_server.Asked);
    }

    [Fact]
    public async Task Whoever_leaves_does_not_wait_for_a_slow_server()
    {
        _server.Gate = new TaskCompletionSource();
        using var cancellation = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Open().Get("a@x", cancellation.Token));
        _server.Gate.SetResult();
    }

    [Fact]
    public async Task Clearing_deletes_pictures_and_stops_requests()
    {
        var avatars = Open();
        await avatars.Get("a@x", None);
        _server.Gate = new TaskCompletionSource();
        var slow = avatars.Get("b@x", None);
        while (_server.Asked.Count < 2)
            await Task.Delay(10);

        avatars.Clear();
        _server.Gate.SetResult();

        Assert.Null(await slow);
        await Task.Delay(100);
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public async Task Author_without_an_address_is_not_asked_for()
    {
        Assert.Null(await Open().Get(" ", None));
        Assert.Empty(_server.Asked);
    }
}
