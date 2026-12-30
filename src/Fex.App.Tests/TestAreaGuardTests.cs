using Fex.Core.Shell;

namespace Fex.App.Tests;

/// <summary>Only checks the rule. Nothing here runs a file operation.</summary>
public sealed class TestAreaGuardTests
{
    private const string Root = @"C:\t\area";
    private static readonly HashSet<string> Recycled = [@"C:\$Recycle.Bin\own"];

    private static bool Allowed(FileStepKind kind, string source, string? target = null, string? name = null) =>
        TestAreaGuard.IsAllowed(new FileStep(kind, source, target, name), Root, Recycled);

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:")]
    [InlineData(@"C:\t")]
    [InlineData(@"C:\t\area")]
    [InlineData(@"C:\t\area\")]
    [InlineData(@"C:\t\area2\a")]
    [InlineData(@"C:\t\area\..\other")]
    [InlineData(@"C:\$Recycle.Bin\own")]
    [InlineData("a")]
    [InlineData("")]
    public void Nothing_outside_can_be_deleted_or_renamed(string path)
    {
        Assert.False(Allowed(FileStepKind.Delete, path));
        Assert.False(Allowed(FileStepKind.Rename, path, name: "x"));
    }

    [Fact]
    public void Targets_and_names_cannot_lead_outside()
    {
        Assert.False(Allowed(FileStepKind.Move, Root + @"\a"));
        Assert.False(Allowed(FileStepKind.Move, Root + @"\a", @"C:\t"));
        Assert.False(Allowed(FileStepKind.Move, @"C:\$Recycle.Bin\foreign", Root));
        Assert.False(Allowed(FileStepKind.Copy, @"C:\t\a", Root));
        Assert.False(Allowed(FileStepKind.Rename, Root + @"\a", name: @"..\b"));
        Assert.False(Allowed(FileStepKind.CreateFolder, @"C:\t", name: "x"));
    }

    [Fact]
    public void Work_inside_is_allowed()
    {
        Assert.True(Allowed(FileStepKind.Delete, Root + @"\a"));
        Assert.True(Allowed(FileStepKind.Rename, Root + @"\a", name: "b"));
        Assert.True(Allowed(FileStepKind.Copy, Root + @"\a", Root + @"\sub"));
        Assert.True(Allowed(FileStepKind.CreateFolder, Root, name: "x"));
        Assert.True(Allowed(FileStepKind.Move, @"C:\$Recycle.Bin\own", Root, "a"));
    }
}
