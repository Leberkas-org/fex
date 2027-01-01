using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Fex.Core.Git;

/// <summary>A version by the rules of Semantic Versioning, without build information.</summary>
/// <param name="Suffix">Such as "beta.1". Empty for a finished version.</param>
public sealed partial record TagVersion(BigInteger Major, BigInteger Minor, BigInteger Patch, string Suffix = "") : IComparable<TagVersion>
{
    public static TagVersion First { get; } = new(0, 1, 0);

    public string TagName => $"v{this}";

    /// <summary>The finished version after a preview, or else the next patch.</summary>
    public TagVersion Next => Suffix.Length > 0 ? this with { Suffix = "" } : this with { Patch = Patch + 1 };

    /// <summary>What a user enters, with or without "v". Null if it is not a version.</summary>
    public static TagVersion? Parse(string text)
    {
        if (Format.Match(text.Trim()) is not { Success: true } match)
            return null;
        return new TagVersion(Number("major"), Number("minor"), Number("patch"), match.Groups["suffix"].Value);

        BigInteger Number(string group) => BigInteger.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>The highest version among the names of tags. Only names that start with "v" count.</summary>
    public static TagVersion? Latest(IEnumerable<string> tags) =>
        tags.Where(t => t.StartsWith('v')).Select(Parse).OfType<TagVersion>().Max();

    public int CompareTo(TagVersion? other)
    {
        if (other is null)
            return 1;
        var numbers = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (numbers != 0)
            return numbers;

        // A preview comes before the finished version.
        if (Suffix.Length == 0 || other.Suffix.Length == 0)
            return other.Suffix.Length.CompareTo(Suffix.Length);
        var (own, others) = (Suffix.Split('.'), other.Suffix.Split('.'));
        for (var i = 0; i < Math.Min(own.Length, others.Length); i++)
        {
            if (ComparePart(own[i], others[i]) is not 0 and var part)
                return part;
        }

        return own.Length.CompareTo(others.Length);
    }

    /// <summary>Numbers come before words.</summary>
    private static int ComparePart(string a, string b) => (a.All(char.IsAsciiDigit), b.All(char.IsAsciiDigit)) switch
    {
        (true, true) => BigInteger.Parse(a, CultureInfo.InvariantCulture).CompareTo(BigInteger.Parse(b, CultureInfo.InvariantCulture)),
        (true, false) => -1,
        (false, true) => 1,
        _ => string.CompareOrdinal(a, b),
    };

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}{(Suffix.Length > 0 ? "-" : "")}{Suffix}");

    [GeneratedRegex(
        @"^v?(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)"
        + @"(?:-(?<suffix>(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*))?\z")]
    private static partial Regex Format { get; }
}
