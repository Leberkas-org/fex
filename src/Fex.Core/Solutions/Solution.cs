using Fex.Core.Git;

namespace Fex.Core.Solutions;

public enum ProjectKind
{
    App,
    Console,
    Web,
    Library,
    Tests,
}

public enum ProjectState
{
    Read,

    /// <summary>The file does not exist.</summary>
    Missing,

    /// <summary>The file cannot be read. <see cref="SolutionProject.Problem"/> says why.</summary>
    Damaged,

    /// <summary>The path leads to where nothing is read, such as another computer.</summary>
    Elsewhere,

    /// <summary>A type of project whose content fex does not know.</summary>
    Other,
}

/// <param name="Path">Key in <see cref="Solution.Projects"/>.</param>
/// <param name="IsConditional">Not for every framework, or under a condition that fex cannot evaluate.</param>
public sealed record ProjectUse(string Path, bool IsConditional = false);

/// <param name="Version">Null if none is given.</param>
/// <param name="IsVersionUnknown">There is one, but fex cannot evaluate it.</param>
public sealed record PackageUse(string Name, string? Version, bool IsVersionUnknown = false, bool IsConditional = false);

/// <param name="Path">The full path, or what the solution says if nothing is read from there.</param>
public sealed record SolutionProject(string Path, ProjectState State = ProjectState.Read)
{
    public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(Path.Replace('/', '\\'));

    /// <summary>Null if it is unknown.</summary>
    public ProjectKind? Kind { get; init; }

    /// <summary>Such as "net10.0-windows10.0.22000.0". Empty if they are unknown.</summary>
    public IReadOnlyList<string> Frameworks { get; init; } = [];

    /// <summary>Sorted by name.</summary>
    public IReadOnlyList<ProjectUse> Projects { get; init; } = [];

    /// <summary>Sorted by name.</summary>
    public IReadOnlyList<PackageUse> Packages { get; init; } = [];

    /// <summary>Why the project could not be read.</summary>
    public string? Problem { get; init; }

    /// <summary>Null for projects whose path is not used.</summary>
    public string? Folder => State == ProjectState.Elsewhere ? null : System.IO.Path.GetDirectoryName(Path);
}

/// <param name="Path">Such as "/src/Tools/". The solution itself is "/".</param>
/// <param name="Projects">Keys in <see cref="Solution.Projects"/>, sorted by name.</param>
public sealed record SolutionFolder(string Path, IReadOnlyList<SolutionFolder> Folders, IReadOnlyList<string> Projects)
{
    public string Name { get; } = Path.TrimEnd('/').Split('/')[^1];

    /// <summary>With those in folders below.</summary>
    public int Count { get; } = Projects.Count + Folders.Sum(f => f.Count);
}

/// <summary>What fex knows about a solution. Never changes; a new one is read instead.</summary>
/// <param name="Path">The .slnx file.</param>
public sealed record Solution(string Path)
{
    public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(Path);

    /// <summary>What global.json asks for.</summary>
    public string? SdkVersion { get; init; }

    public SolutionFolder Root { get; init; } = new("/", [], []);

    /// <summary>Those of the solution, and those that they use, by path.</summary>
    public IReadOnlyDictionary<string, SolutionProject> Projects { get; init; } = new Dictionary<string, SolutionProject>();

    /// <summary>Why the solution could not be read.</summary>
    public string? Problem { get; init; }

    /// <summary>Everything that was read or looked for. The view is out of date if one of them changes.</summary>
    public IReadOnlySet<string> Files { get; init; } = new HashSet<string>();

    /// <summary>The projects that are listed in the solution.</summary>
    public IEnumerable<SolutionProject> Listed => ListedIn(Root).Select(p => Projects[p]);

    private static IEnumerable<string> ListedIn(SolutionFolder folder) => folder.Folders.SelectMany(ListedIn).Concat(folder.Projects);

    /// <summary>The projects of the solution that name this one, sorted by name.</summary>
    public IReadOnlyList<SolutionProject> UsersOf(SolutionProject project) =>
        [.. Listed.Where(p => p.Projects.Any(u => string.Equals(u.Path, project.Path, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(p => p.Path, StringComparer.OrdinalIgnoreCase).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>The project a folder belongs to, the deepest if there are several.</summary>
    public SolutionProject? ProjectOf(string folder) => Listed
        .Where(p => p.Folder is { } own && Paths.IsSameOrInside(folder, own))
        .MaxBy(p => p.Folder!.Length);
}
