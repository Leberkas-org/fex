using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Fex.Core.Git;

/// <summary>The address of a repository on a server, as sites such as GitHub offer it for copying.</summary>
public sealed partial record GitAddress
{
    private GitAddress(string text, string name) => (Text, Name) = (text, name);

    public string Text { get; }

    /// <summary>The name of the folder that git would create for it.</summary>
    public string Name { get; }

    /// <summary>The address without a password, for showing it.</summary>
    public string DisplayText => GitMessages.WithoutPasswords(Text);

    /// <summary>
    /// Accepts "git@server:path", "ssh://..." and web addresses that end with ".git". Others could be any website. Local
    /// paths and git's addresses that name programs are not accepted.
    /// </summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out GitAddress? address)
    {
        address = null;
        text = text?.Trim() ?? "";
        if (text.Length > 2000 || !(Web().IsMatch(text) || Ssh().IsMatch(text) || Short().IsMatch(text)))
            return false;
        var name = text.TrimEnd('/').Split('/', ':')[^1];
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        if (name.Length == 0 || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;
        address = new GitAddress(text, name);
        return true;
    }

    [GeneratedRegex(@"^https?://[^\s/-][^\s/]*/[^\s?#]+\.git/?$", RegexOptions.IgnoreCase)]
    private static partial Regex Web();

    [GeneratedRegex(@"^ssh://[^\s/-][^\s/]*/[^\s?#]+$", RegexOptions.IgnoreCase)]
    private static partial Regex Ssh();

    [GeneratedRegex(@"^[A-Za-z0-9_][\w.-]*@[A-Za-z0-9][\w.-]*:[^\s:?#-][^\s:?#]*$")]
    private static partial Regex Short();
}
