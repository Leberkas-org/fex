using System.Reflection;

namespace Fex.App.Updates;

/// <summary>Which version of the app is running.</summary>
public static class AppVersion
{
    public static string Text { get; } = Describe(
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <param name="version">Such as "0.1.0+commit". A build without a version of its own has "0.0.0-dev".</param>
    internal static string Describe(string? version)
    {
        var parts = (version ?? "").Split('+', 2);
        if (parts[0].Length > 0 && !parts[0].EndsWith("-dev", StringComparison.Ordinal))
            return $"Version {parts[0]}";
        return parts.Length > 1 && parts[1].Length > 0 ? $"Development build {parts[1][..Math.Min(7, parts[1].Length)]}" : "Development build";
    }
}
