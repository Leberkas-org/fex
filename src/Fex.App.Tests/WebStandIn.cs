using System.Net;

namespace Fex.App.Tests;

/// <summary>Answers requests that would otherwise go to the internet, and remembers them.</summary>
public sealed class WebStandIn : HttpMessageHandler
{
    private readonly List<string> _asked = [];

    public IReadOnlyList<string> Asked
    {
        get
        {
            lock (_asked)
                return [.. _asked];
        }
    }

    /// <summary>Null if there is no picture.</summary>
    public byte[]? Picture { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        lock (_asked)
            _asked.Add(request.RequestUri!.ToString());
        return Task.FromResult(Picture is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Picture) });
    }

    /// <summary>The app closes its connection when it ends, but a test may start it again.</summary>
    protected override void Dispose(bool disposing) { }
}
