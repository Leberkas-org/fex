using Fex.Core.Solutions;

namespace Fex.Core.Tests.Solutions;

public sealed class MsBuildExpressionTests
{
    private sealed class Scope : IMsBuildScope
    {
        public string? Property(string name) => name switch
        {
            "Name" => "Fex.Core.Tests",
            "Framework" => "net10.0",
            "True" => "true",
            "Unknown" => null,
            "Long" => new string('x', 40_000),
            _ => "",
        };

        public bool? Exists(string path) => path switch { "here" => true, @"\\server\share" => null, _ => false };

        public string? PathOfFileAbove(string name, string? folder) => $"[{name}|{folder}]";
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a $(Name) b $(framework2) c", "a Fex.Core.Tests b  c")]
    [InlineData("$(Name.EndsWith('.Tests'))", "True")]
    [InlineData("$(Name.StartsWith(\"Fex\"))", "True")]
    [InlineData("$(Name.Contains(`x`))", "True")]
    [InlineData("$(Name.EndsWith('.tests'))", "False")]
    [InlineData("$(Name.Contains('$(Framework)'))", "False")]
    [InlineData("$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(Framework)/../'))", "[Directory.Build.props|net10.0/../]")]
    [InlineData("$([MSBuild]::GetPathOfFileAbove(a.props))", "[a.props|]")]
    public void Understood_texts(string text, string expected) => Assert.Equal(expected, MsBuildExpression.Expand(text, new Scope()));

    [Theory]
    [InlineData("a$(Unknown)")]
    [InlineData("$(Name.Replace('a', 'b'))")]
    [InlineData("$(Name.Length)")]
    [InlineData("$([System.IO.File]::ReadAllText('C:\\secret'))")]
    [InlineData("$([System.Diagnostics.Process]::Start('calc.exe'))")]
    [InlineData("$(registry:HKEY_LOCAL_MACHINE\\x@y)")]
    [InlineData("@(Compile)")]
    [InlineData("%(Identity)")]
    [InlineData("$(Name")]
    [InlineData("$()")]
    [InlineData("$(Long)$(Long)")]
    public void Everything_else_is_unknown(string text) => Assert.Null(MsBuildExpression.Expand(text, new Scope()));

    [Theory]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("'$(Framework)' == 'NET10.0'", true)]
    [InlineData("'$(Framework)' != 'net10.0'", false)]
    [InlineData("$(True)", true)]
    [InlineData("!$(True)", false)]
    [InlineData("!!$(True)", true)]
    [InlineData("$(True) == true", true)]
    [InlineData("$(Name.EndsWith('.Tests'))", true)]
    [InlineData("'$(Name.EndsWith('.Tests'))' == 'false'", false)]
    [InlineData("'$(Nothing)' == '' And !$(True) or true", true)]
    [InlineData("false and (true or true)", false)]
    [InlineData("Exists('here') and !Exists('there')", true)]
    [InlineData("'a or b' == 'a or b'", true)]
    [InlineData("'%41' == 'A'", true)]

    // What is unknown only counts if it matters.
    [InlineData("'$(Unknown)' == 'a'", null)]
    [InlineData("!('$(Unknown)' == 'a')", null)]
    [InlineData("'$(Unknown)' == 'a' and false", false)]
    [InlineData("'$(Unknown)' == 'a' or true", true)]
    [InlineData("'$(Unknown)' == 'a' and true", null)]
    [InlineData("Exists('\\\\server\\share')", null)]
    [InlineData("HasTrailingSlash('a')", null)]
    [InlineData("$(Framework) >= 8", null)]
    [InlineData("'a' == ", null)]
    [InlineData("('a' == 'a'", null)]
    [InlineData("'a' == 'a' b", null)]
    [InlineData("'$(Nothing)'", null)]
    [InlineData("&", null)]
    public void Conditions(string? condition, bool? expected) => Assert.Equal(expected, MsBuildExpression.Evaluate(condition, new Scope()));

    [Fact]
    public void Deep_nesting_ends_early()
    {
        const int count = 200_000;
        Assert.Null(MsBuildExpression.Evaluate(new string('(', count) + "true" + new string(')', count), new Scope()));
        Assert.True(MsBuildExpression.Evaluate(new string('!', count) + "true", new Scope()));
        Assert.Null(MsBuildExpression.Expand(string.Concat(Enumerable.Repeat("$(Name.Contains('", 5000)) + string.Concat(Enumerable.Repeat("'))", 5000)), new Scope()));
    }
}
