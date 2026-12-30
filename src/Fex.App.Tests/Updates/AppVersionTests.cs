using Fex.App.Updates;

namespace Fex.App.Tests.Updates;

public sealed class AppVersionTests
{
    [Theory]
    [InlineData("0.1.0", "Version 0.1.0")]
    [InlineData("0.1.0+891b50a5ce9b", "Version 0.1.0")]
    [InlineData("0.0.0-dev+891b50a5ce9b", "Development build 891b50a")]
    [InlineData("0.0.0-dev+891", "Development build 891")]
    [InlineData("0.0.0-dev", "Development build")]
    [InlineData(null, "Development build")]
    public void Version_is_named_for_users(string? version, string expected) => Assert.Equal(expected, AppVersion.Describe(version));

    [Fact]
    public void Build_without_a_version_does_not_pretend_to_be_a_release() => Assert.StartsWith("Development build", AppVersion.Text);
}
