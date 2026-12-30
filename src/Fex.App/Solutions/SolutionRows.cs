using System.ComponentModel;
using System.Globalization;
using Fex.Core.Solutions;

namespace Fex.App.Solutions;

public enum SolutionRowKind
{
    Folder,
    Project,
    Projects,
    Packages,
    Package,
}

/// <summary>What a row shows.</summary>
/// <param name="Version">On the right: the .NET version, the version of a package, or a number.</param>
/// <param name="Type">Beside it, if there is room.</param>
/// <param name="Hint">Why something is as it is.</param>
/// <param name="IsProblem">The project cannot be read.</param>
/// <param name="IsCurrent">The project of the open folder.</param>
public sealed record SolutionRowText(
    string Title, string Version = "", string Type = "", string? Hint = null, bool IsProblem = false, bool IsConditional = false,
    bool CanExpand = false, bool IsExpanded = false, bool IsCurrent = false);

/// <summary>One visible row of the tree, which is kept as a flat list so that the stock list box can virtualize it.</summary>
/// <param name="key">Stays the same when the solution is read again.</param>
public sealed class SolutionRow(string key, SolutionRowKind kind, int depth, SolutionProject? project, SolutionRowText text) : INotifyPropertyChanged
{
    public string Key { get; } = key;

    public SolutionRowKind Kind { get; } = kind;

    public int Depth { get; } = depth;

    /// <summary>The project of the row itself, not the one around it.</summary>
    public SolutionProject? Project { get; private set; } = project;

    public SolutionRowText Text { get; private set; } = text;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Keeps the row, with its focus and its place.</summary>
    public void Take(SolutionRow other)
    {
        Project = other.Project;
        if (Text == other.Text)
            return;
        Text = other.Text;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
    }
}

/// <summary>Decides which rows of a solution are visible.</summary>
internal static class SolutionRows
{
    /// <param name="draft">What is unfolded.</param>
    /// <param name="search">Only projects that match by their name or a package. Empty for all.</param>
    public static List<SolutionRow> Of(Solution solution, SolutionDraft draft, SolutionProject? current, string search)
    {
        var rows = new List<SolutionRow>();
        AddFolder(solution.Root, 0);
        return rows;

        bool IsOpen(string key, bool isOpenAtFirst) => isOpenAtFirst ? !draft.Folded.Contains(key) : draft.Unfolded.Contains(key);

        bool Matches(string name) => name.Contains(search, StringComparison.CurrentCultureIgnoreCase);

        bool IsWanted(string path) => search.Length == 0 || Matches(solution.Projects[path].Name) || solution.Projects[path].Packages.Any(p => Matches(p.Name));

        int Count(SolutionFolder folder) => search.Length == 0 ? folder.Count : folder.Projects.Count(IsWanted) + folder.Folders.Sum(Count);

        void AddFolder(SolutionFolder folder, int depth)
        {
            foreach (var inner in folder.Folders)
            {
                var count = Count(inner);
                if (count == 0 && search.Length > 0)
                    continue;
                var isOpen = count > 0 && IsOpen(inner.Path, true);
                rows.Add(new(inner.Path, SolutionRowKind.Folder, depth, null, new(inner.Name, Number(count), CanExpand: count > 0, IsExpanded: isOpen)));
                if (isOpen)
                    AddFolder(inner, depth + 1);
            }

            foreach (var path in folder.Projects.Where(IsWanted))
                AddProject(folder.Path, new ProjectUse(path), depth, search);
        }

        void AddProject(string parent, ProjectUse use, int depth, string filter)
        {
            var project = solution.Projects[use.Path];
            var key = $"{parent}|{use.Path}";

            // A search shows why a project was found.
            var packages = filter.Length == 0 ? [] : project.Packages.Where(p => Matches(p.Name)).ToList();
            var isFound = packages.Count > 0;
            var canExpand = project.Projects.Count + project.Packages.Count > 0;
            var isOpen = canExpand && IsOpen(key, isFound);
            rows.Add(new(key, SolutionRowKind.Project, depth, project, SolutionTexts.Of(project) with
            {
                CanExpand = canExpand, IsExpanded = isOpen, IsConditional = use.IsConditional,
                IsCurrent = current is not null && current.Path.Equals(project.Path, StringComparison.OrdinalIgnoreCase),
            }));
            if (!isOpen)
                return;
            if (!isFound && AddGroup(key + "|projects", SolutionRowKind.Projects, "Projects", project.Projects.Count, depth + 1))
            {
                foreach (var used in project.Projects)
                    AddProject(key, used, depth + 2, "");
            }

            IReadOnlyList<PackageUse> shown = isFound ? packages : project.Packages;
            if (AddGroup(key + "|packages", SolutionRowKind.Packages, "Packages", shown.Count, depth + 1))
                rows.AddRange(shown.Select(p => new SolutionRow($"{key}|package {p.Name}", SolutionRowKind.Package, depth + 2, null, SolutionTexts.Of(p))));
        }

        bool AddGroup(string key, SolutionRowKind kind, string title, int count, int depth)
        {
            if (count == 0)
                return false;
            var isOpen = IsOpen(key, true);
            rows.Add(new(key, kind, depth, null, new(title, Number(count), CanExpand: true, IsExpanded: isOpen)));
            return isOpen;
        }
    }

    private static string Number(int count) => count.ToString("N0", CultureInfo.CurrentCulture);
}

internal static class SolutionTexts
{
    public const string Conditional = "Only for some frameworks, or under a condition";

    public static SolutionRowText Of(SolutionProject project) => project.State switch
    {
        ProjectState.Missing => new(project.Name, "missing", Hint: $"{project.Path} does not exist.", IsProblem: true),
        ProjectState.Damaged => new(project.Name, "damaged", Hint: project.Problem, IsProblem: true),
        ProjectState.Elsewhere => new(project.Name, "not read", Hint: $"fex reads nothing from {project.Path}, because it does not lie beside the solution."),
        ProjectState.Other => new(project.Name, Hint: project.Path),
        _ => new(project.Name, project.Frameworks.Count == 0 ? "unknown" : string.Join(", ", project.Frameworks.Select(Short)), NameOf(project.Kind), project.Path),
    };

    public static SolutionRowText Of(PackageUse package) => new(
        package.Name, package.IsVersionUnknown ? "unknown" : package.Version ?? "", IsConditional: package.IsConditional);

    public static string NameOf(ProjectKind? kind) => kind?.ToString().ToLowerInvariant() ?? "unknown";

    /// <summary>Without the version of Windows or of another platform.</summary>
    private static string Short(string framework)
    {
        var platform = framework.IndexOf('-');
        if (platform < 0)
            return framework;
        var end = platform + 1;
        while (end < framework.Length && char.IsLetter(framework[end]))
            end++;
        return framework[..end];
    }
}
