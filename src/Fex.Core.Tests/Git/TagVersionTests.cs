using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

public sealed class TagVersionTests
{
    [Theory]
    [InlineData("0.1.0", "v0.1.0")]
    [InlineData(" v0.1.0 ", "v0.1.0")]
    [InlineData("1.2.3-beta.1", "v1.2.3-beta.1")]
    [InlineData("1.2.3-0a.x-y", "v1.2.3-0a.x-y")]
    [InlineData("99999999999999999999999.0.1", "v99999999999999999999999.0.1")]
    [InlineData("vv0.1.0", null)]
    [InlineData("0.1", null)]
    [InlineData("0.1.0.0", null)]
    [InlineData("01.1.0", null)]
    [InlineData("0.1.0-01", null)]
    [InlineData("0.1.0-", null)]
    [InlineData("0.1.0-a..b", null)]
    [InlineData("0.1.0+build", null)]
    [InlineData("0.1.0 beta", null)]
    [InlineData("\u0661.0.0", null)]
    [InlineData("next", null)]
    [InlineData("", null)]
    public void Versions_are_recognized(string text, string? tag) => Assert.Equal(tag, TagVersion.Parse(text)?.TagName);

    /// <summary>The example of semver.org, with more around it.</summary>
    [Fact]
    public void Order_follows_the_rules()
    {
        string[] expected =
        [
            "0.9.0", "0.10.0", "1.0.0-1", "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2",
            "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0", "1.0.1",
        ];
        Assert.Equal(expected, expected.Reverse().Select(t => TagVersion.Parse(t)!).Order().Select(v => v.ToString()));
    }

    [Theory]
    [InlineData("v0.9.0 v0.10.0-beta.1 v0.10.0", "v0.10.0", "0.10.1")]
    [InlineData("v0.1.0 v0.2.0-beta.1", "v0.2.0-beta.1", "0.2.0")]
    [InlineData("v0.1.0 9.0.0 v10 vnext release-3.0.0", "v0.1.0", "0.1.1")]
    [InlineData("other", null, "0.1.0")]
    public void Next_version_follows_the_latest(string tags, string? latest, string next)
    {
        var version = TagVersion.Latest(tags.Split(' '));
        Assert.Equal(latest, version?.TagName);
        Assert.Equal(next, (version?.Next ?? TagVersion.First).ToString());
    }
}
