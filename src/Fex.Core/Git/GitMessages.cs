using System.Text.RegularExpressions;

namespace Fex.Core.Git;

/// <summary>Prepares what git writes for people.</summary>
internal static partial class GitMessages
{
    private const int MaxLength = 4000;

    /// <summary>Removes passwords from addresses, and lines that were overwritten while git was working.</summary>
    public static string Clean(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n')
            .Select(l => l[(l.TrimEnd('\r').LastIndexOf('\r') + 1)..].TrimEnd())
            .Where(l => l.Length > 0);
        text = WithoutPasswords(string.Join('\n', lines));
        return text.Length <= MaxLength ? text : "..." + text[^MaxLength..];
    }

    public static string WithoutPasswords(string text) => Password().Replace(text, "://");

    /// <summary>Up to the last "@" before the path, because a password can contain one itself.</summary>
    [GeneratedRegex(@"://[^/\s]*@")]
    private static partial Regex Password();
}
