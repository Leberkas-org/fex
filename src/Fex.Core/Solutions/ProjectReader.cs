namespace Fex.Core.Solutions;

/// <summary>Turns the evaluation of a project into what the user sees.</summary>
internal static class ProjectReader
{
    private const int MaxFrameworks = 20;

    /// <param name="path">A project that may be read.</param>
    public static SolutionProject Read(SolutionFiles files, string path, string solution)
    {
        if (!files.Exists(path))
            return new SolutionProject(path, ProjectState.Missing);
        if (Path.GetExtension(path).ToLowerInvariant() is not (".csproj" or ".fsproj" or ".vbproj"))
            return new SolutionProject(path, ProjectState.Other);
        try
        {
            var common = new ProjectEvaluation(files, path, solution, null);
            var frameworks = FrameworksOf(common);
            if (frameworks.Count > MaxFrameworks)
                throw new SolutionFileException("The project has too many target frameworks.");

            // One that was already named by itself changes nothing.
            IReadOnlyList<ProjectEvaluation> all = common["TargetFramework"] is not "" || frameworks.Count == 0
                ? [common]
                : [.. frameworks.Select(f => new ProjectEvaluation(files, path, solution, f))];
            return new SolutionProject(path)
            {
                Kind = KindOf(all[0]),
                Frameworks = frameworks,
                Projects = [.. Merge(all.Select(p => ProjectsOf(files, p))).Select(p => new ProjectUse(p.Name, p.IsConditional))
                    .OrderBy(p => Path.GetFileNameWithoutExtension(p.Path), StringComparer.CurrentCultureIgnoreCase)],
                Packages = [.. Merge(all.Select(PackagesOf)).Select(ToPackage).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)],
            };
        }
        catch (Exception e) when (e is SolutionFileException or IOException or UnauthorizedAccessException)
        {
            return new SolutionProject(path, ProjectState.Damaged) { Problem = e.Message };
        }
    }

    /// <summary>Empty if they are unknown.</summary>
    private static IReadOnlyList<string> FrameworksOf(ProjectEvaluation project)
    {
        if (project["TargetFramework"] is not "" and var single)
            return single is null ? [] : [single];
        return project["TargetFrameworks"] is { } several
            ? [.. several.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];
    }

    private static ProjectKind? KindOf(ProjectEvaluation project)
    {
        bool HasSdk(string name) => project.Sdks.Any(s => s.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (IsTrue(project["IsTestProject"]) || HasSdk("MSTest.Sdk")
            || project.Items("PackageReference").Any(p => p.Name.Equals("Microsoft.NET.Test.Sdk", StringComparison.OrdinalIgnoreCase)))
            return ProjectKind.Tests;
        if (HasSdk("Microsoft.NET.Sdk.Web") || HasSdk("Microsoft.NET.Sdk.BlazorWebAssembly"))
            return ProjectKind.Web;
        return project["OutputType"]?.ToLowerInvariant() switch
        {
            "winexe" => ProjectKind.App,
            "exe" => ProjectKind.Console,
            "library" => ProjectKind.Library,

            // Other SDKs have their own default.
            "" when HasSdk("Microsoft.NET.Sdk.Worker") => ProjectKind.Console,
            "" when project.Sdks.All(s => s is "Microsoft.NET.Sdk" or "Microsoft.NET.Sdk.Razor" or "Microsoft.NET.Sdk.WindowsDesktop") => ProjectKind.Library,
            _ => null,
        };
    }

    private static bool IsTrue(string? value) => "true".Equals(value, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<ProjectItem> ProjectsOf(SolutionFiles files, ProjectEvaluation project) => project.Items("ProjectReference").Select(p =>
        ProjectEvaluation.IsUnknown(p.Name) ? p : new ProjectItem(files.Allow(project.ResolveProject(p.Name), p.Name), p.IsConditional));

    private static IEnumerable<ProjectItem> PackagesOf(ProjectEvaluation project)
    {
        var central = project["ManagePackageVersionsCentrally"];
        var versions = new Dictionary<string, ProjectItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var version in project.Items("PackageVersion"))
            versions[version.Name] = version;
        foreach (var package in project.Items("PackageReference"))
        {
            var item = package.Copy();
            if (item.Metadata.TryGetValue("VersionOverride", out var own))
                item.Metadata["Version"] = own;
            else if (!item.Metadata.ContainsKey("Version") && versions.TryGetValue(item.Name, out var version) && !"false".Equals(central, StringComparison.OrdinalIgnoreCase)
                && central is not "" && version.Metadata.TryGetValue("Version", out var text))
                item.Metadata["Version"] = version.IsConditional || central is null ? null : text;
            yield return item;
        }

        // They count for every project.
        if (!IsTrue(central))
            yield break;
        foreach (var package in project.Items("GlobalPackageReference"))
            yield return package;
    }

    /// <summary>One entry for each name. What is not in every framework is conditional.</summary>
    private static IEnumerable<ProjectItem> Merge(IEnumerable<IEnumerable<ProjectItem>> frameworks)
    {
        var all = frameworks.Select(f => f.GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()).ToList()).ToList();
        foreach (var group in all.SelectMany(f => f).GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
        {
            var items = group.ToList();
            var merged = items[0].Copy();
            merged.IsConditional = items.Count < all.Count || items.Any(i => i.IsConditional);
            var versions = items.Where(i => i.Metadata.ContainsKey("Version")).Select(i => i.Metadata["Version"]).Distinct().ToList();
            if (versions.Count > 1)
                merged.Metadata["Version"] = versions.Contains(null) ? null : string.Join(", ", versions);
            yield return merged;
        }
    }

    private static PackageUse ToPackage(ProjectItem item) => item.Metadata.TryGetValue("Version", out var version)
        ? new PackageUse(item.Name, version is null or "" ? null : MsBuildExpression.Unescape(version).Trim(), version is null, item.IsConditional)
        : new PackageUse(item.Name, null, false, item.IsConditional);
}
