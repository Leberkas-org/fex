using Fex.Core.Navigation;

namespace Fex.Core.Tests.Navigation;

public sealed class LocationTests
{
    private static Location Parse(string text)
    {
        Assert.True(LocationParser.TryParse(text, out var location, out var error), error);
        return location;
    }

    [Theory]
    [InlineData(@"C:\Windows", @"C:\Windows")]
    [InlineData(@"c:\Windows\", @"C:\Windows")]
    [InlineData("C:", @"C:\")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData("C:/Windows/System32", @"C:\Windows\System32")]
    [InlineData(@"C:\Windows\..\Users", @"C:\Users")]
    [InlineData("  \"C:\\Program Files\"  ", @"C:\Program Files")]
    [InlineData(@"\\server\share", @"\\server\share")]
    [InlineData(@"\\server\share\", @"\\server\share")]
    [InlineData(@"\\server\share\folder\", @"\\server\share\folder")]
    [InlineData(@"\\?\C:\Windows", @"C:\Windows")]
    [InlineData(@"\\?\UNC\server\share\a", @"\\server\share\a")]
    [InlineData("this pc", "This PC")]
    [InlineData("Quick Access", "Quick access")]
    public void Parses_and_normalizes(string text, string address)
    {
        var location = Parse(text);

        Assert.Equal(address, location.Address);
        Assert.Equal(location, Parse(location.Address));
    }

    [Fact]
    public void Expands_environment_variables() =>
        Assert.Equal(Environment.GetEnvironmentVariable("USERPROFILE"), Parse("%USERPROFILE%").Address);

    [Theory]
    [InlineData("shell:RecycleBinFolder", "not supported")]
    [InlineData("::{645FF040-5081-101B-9F08-00AA002F954E}", "not supported")]
    [InlineData("https://example.com", "not supported")]
    [InlineData(@"\\server", "not supported")]
    [InlineData(@"\\.\C:", "not supported")]
    [InlineData(@"\\?\Volume{x}\a", "not a valid")]
    [InlineData("folder", "not a valid")]
    [InlineData(@"C:folder", "not a valid")]
    [InlineData(@"C:\a|b", "not a valid")]
    [InlineData(@"C:\file.txt:stream", "not a valid")]
    [InlineData("%NOT_DEFINED_ANYWHERE%", "not a valid")]
    [InlineData("  ", "Enter")]
    [InlineData(null, "Enter")]
    public void Rejects_what_the_app_cannot_show(string? text, string message)
    {
        Assert.False(LocationParser.TryParse(text, out var location, out var error));
        Assert.Null(location);
        Assert.Contains(message, error);
    }

    [Theory]
    [InlineData(@"C:\Users\Me", @"C:\Users")]
    [InlineData(@"C:\Users", @"C:\")]
    [InlineData(@"C:\", "This PC")]
    [InlineData(@"\\server\share\a", @"\\server\share")]
    [InlineData(@"\\server\share", "This PC")]
    public void Parent(string path, string parent) => Assert.Equal(parent, Parse(path).Parent?.Address);

    [Fact]
    public void Own_pages_have_no_parent()
    {
        Assert.Null(Location.ThisPc.Parent);
        Assert.Null(Location.QuickAccess.Parent);
    }

    [Theory]
    [InlineData(@"C:\Users\Me", "Me")]
    [InlineData(@"C:\", "C:")]
    [InlineData(@"\\server\share\a.b", "a.b")]
    [InlineData(@"\\server\share", @"share (\\server)")]
    public void Display_name(string path, string name) => Assert.Equal(name, Parse(path).DisplayName);

    [Fact]
    public void Segments_run_from_this_pc_to_the_folder() =>
        Assert.Equal(["This PC", "C:", "Users", "Me"], Parse(@"C:\Users\Me").Segments().Select(s => s.DisplayName));

    [Fact]
    public void Paths_differing_only_in_case_are_equal()
    {
        Assert.Equal(Parse(@"C:\Users"), Parse(@"c:\USERS"));
        Assert.Equal(Parse(@"C:\Users").GetHashCode(), Parse(@"c:\USERS").GetHashCode());
    }

    [Theory]
    [InlineData(@"C:\a\b", @"C:\")]
    [InlineData(@"\\server\share\a", @"\\server")]
    public void Device(string path, string device) => Assert.Equal(device, ((FolderLocation)Parse(path)).Device);
}
