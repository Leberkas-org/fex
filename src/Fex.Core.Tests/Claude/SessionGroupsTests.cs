using Fex.Core.Claude;

namespace Fex.Core.Tests.Claude;

public sealed class SessionGroupsTests
{
    private static ClaudeSession At(string folder, ClaudeState state = ClaudeState.Working, string name = "a") => new(name, name, name, folder, state);

    [Theory]
    [InlineData(@"D:\shop", @"D:\shop\src", @"D:\shop", true)]
    [InlineData(@"d:\SHOP\docs", @"D:\shop\src", @"D:\shop", true)]
    [InlineData(@"D:\shop\.claude\worktrees\a", @"D:\shop", @"D:\shop", true)]
    [InlineData(@"D:\shop-old", @"D:\shop", @"D:\shop", false)]
    [InlineData(@"D:\notes", @"D:\", null, false)]
    [InlineData(@"D:\notes", @"D:\notes\2026", null, false)]
    [InlineData(@"D:\notes\", @"D:\NOTES", null, true)]
    [InlineData(@"D:\", @"D:\", null, true)]
    [InlineData(@"\\server\share\a", @"\\server\share\a", null, true)]
    [InlineData(@"D:\notes", null, null, false)]
    public void Sessions_that_belong_to_a_folder(string session, string? folder, string? root, bool expected) =>
        Assert.Equal(expected, SessionGroups.BelongsTo(At(session), folder, root));

    [Fact]
    public void Order_of_the_list()
    {
        const string here = @"D:\shop", other = @"D:\api";
        var groups = SessionGroups.Of(
            [
                At(here, ClaudeState.Ready, "1"), At(other, ClaudeState.NeedsUser, "2"), At(here, ClaudeState.Working, "3"), At(other, ClaudeState.Finished, "4"),
                At(here, ClaudeState.NotRunning, "5"), At(here, ClaudeState.NeedsUser, "6"), At(other, ClaudeState.Working, "7"),
            ], here, here);
        Assert.Equal(["6", "2"], groups.NeedUser.Select(s => s.Name));
        Assert.Equal(["3", "1"], groups.Here.Select(s => s.Name));
        Assert.Equal(["7", "4"], groups.Elsewhere.Select(s => s.Name));
        Assert.Equal(["5"], groups.NotRunning.Select(s => s.Name));
    }

    [Fact]
    public void Most_urgent_state_of_a_folder()
    {
        const string here = @"D:\shop";
        ClaudeState? Of(params ClaudeSession[] sessions) => SessionGroups.MostUrgent(sessions, here, null);
        Assert.Null(Of());
        Assert.Null(Of(At(here, ClaudeState.NotRunning), At(@"D:\api", ClaudeState.NeedsUser)));
        Assert.Equal(ClaudeState.NeedsUser, Of(At(here), At(here, ClaudeState.NeedsUser)));
        Assert.Equal(ClaudeState.Finished, Of(At(here, ClaudeState.Ready), At(here, ClaudeState.Finished)));
    }
}
