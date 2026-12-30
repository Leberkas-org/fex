using System.Collections.Concurrent;
using Fex.App.Startup;

namespace Fex.App.Tests.Startup;

public sealed class SingleInstanceTests
{
    [Fact]
    public async Task Later_starts_pass_their_arguments_to_the_first()
    {
        var name = $"fex-test-{Guid.NewGuid():N}";
        var received = new ConcurrentQueue<string>();
        using var first = SingleInstance.Start(name, []);
        Assert.NotNull(first);
        first.Listen(arguments => received.Enqueue(string.Join('|', arguments)));

        Assert.Null(await Task.Run(() => SingleInstance.Start(name, [@"C:\Grüße", "b"])));
        Assert.Null(await Task.Run(() => SingleInstance.Start(name, [])));

        Assert.Equal([@"C:\Grüße|b", ""], received);
    }

    [Fact]
    public void Next_start_after_the_end_is_the_first_again()
    {
        var name = $"fex-test-{Guid.NewGuid():N}";
        SingleInstance.Start(name, [])!.Dispose();
        using var next = SingleInstance.Start(name, []);
        Assert.NotNull(next);
    }
}
