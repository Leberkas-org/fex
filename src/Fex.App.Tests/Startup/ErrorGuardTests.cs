using Avalonia.Headless.XUnit;
using Fex.App.Startup;
using Fex.Core.Tests;

namespace Fex.App.Tests.Startup;

public sealed class ErrorGuardTests
{
    [AvaloniaFact]
    public void Errors_are_shown_and_written_until_there_are_too_many()
    {
        using var temp = new TempFolder();
        var shown = new List<string>();
        var guard = new ErrorGuard(Path.Combine(temp.Path, "new"), shown.Add);

        Assert.True(guard.Handle(new InvalidOperationException("Bad luck")));
        Assert.True(guard.Handle(new InvalidOperationException("More")));

        // One message is enough for errors that follow each other.
        Assert.Contains("Bad luck", Assert.Single(shown));
        Assert.Contains("InvalidOperationException: More", File.ReadAllText(guard.File));
        Assert.False(Enumerable.Range(0, 30).All(_ => guard.Handle(new InvalidOperationException())));
    }
}
