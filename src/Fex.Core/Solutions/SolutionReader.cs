using System.Text.Json;
using System.Xml.Linq;
using Fex.Previews;

namespace Fex.Core.Solutions;

/// <summary>Reads a solution with everything it uses. Starts nothing and only reads files beside it.</summary>
public static class SolutionReader
{
    private const int MaxProjects = 5000;

    /// <summary>Blocks while the disk is read. What is wrong with files is part of the result.</summary>
    /// <param name="path">Full path of a .slnx file.</param>
    public static Solution Read(string path, CancellationToken cancellation = default)
    {
        var files = new SolutionFiles(cancellation);
        try
        {
            // The file itself could be a link as well.
            if (RelativeReference.ResolvePath(path, Path.GetFileName(path)) is null)
                throw new SolutionFileException("The solution is a link to another file.");
            var root = files.ReadXml(path);
            var listed = new List<(string Folder, string Project)>();
            List(files, root, "/", path, listed);
            var projects = ReadProjects(files, path, listed.Select(l => l.Project));
            return new Solution(path)
            {
                Root = Folder("/", [.. listed]),
                Projects = projects,
                SdkVersion = SdkOf(files, path),
                Files = files.Used,
            };
        }
        catch (Exception e) when (e is SolutionFileException or IOException or UnauthorizedAccessException)
        {
            files.Used.Add(path);
            return new Solution(path) { Problem = e.Message, Files = files.Used };
        }
    }

    private static void List(SolutionFiles files, XElement root, string folder, string solution, List<(string Folder, string Project)> listed)
    {
        foreach (var element in root.Elements())
        {
            if (element.Name.LocalName == "Folder" && folder == "/")
            {
                // Folders are not nested in the file. Their names contain those above.
                var name = "/" + string.Join('/', (element.Attribute("Name")?.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries).Take(32)) + "/";
                List(files, element, name == "//" ? "/" : name, solution, listed);
            }
            else if (element.Name.LocalName == "Project" && element.Attribute("Path")?.Value is { Length: > 0 } path)
            {
                if (listed.Count == MaxProjects)
                    throw new SolutionFileException($"The solution has more than {MaxProjects} projects.");
                listed.Add((folder, files.Allow(RelativeReference.ResolvePath(solution, path), path)));
            }
        }
    }

    private static SolutionFolder Folder(string path, IReadOnlyList<(string Folder, string Project)> listed)
    {
        var inside = listed.Where(l => l.Folder.StartsWith(path, StringComparison.OrdinalIgnoreCase)).ToList();
        var below = inside.Where(l => l.Folder.Length > path.Length).GroupBy(l => l.Folder[path.Length..].Split('/')[0], StringComparer.OrdinalIgnoreCase);
        return new SolutionFolder(
            path,
            [.. below.OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g => Folder($"{path}{g.Key}/", [.. g]))],
            [.. inside.Where(l => l.Folder.Length == path.Length).Select(l => l.Project).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(Path.GetFileNameWithoutExtension, StringComparer.CurrentCultureIgnoreCase)]);
    }

    /// <summary>With those that are only used by others.</summary>
    private static Dictionary<string, SolutionProject> ReadProjects(SolutionFiles files, string solution, IEnumerable<string> listed)
    {
        var projects = new Dictionary<string, SolutionProject>(StringComparer.OrdinalIgnoreCase);
        var waiting = new Queue<string>(listed);
        while (waiting.TryDequeue(out var path))
        {
            if (projects.ContainsKey(path))
                continue;
            if (projects.Count == MaxProjects)
                throw new SolutionFileException($"The projects use more than {MaxProjects} others.");

            var project = files.Allowed.Contains(path) ? ProjectReader.Read(files, path, solution) : new SolutionProject(path, ProjectState.Elsewhere);
            projects.Add(path, project);
            foreach (var used in project.Projects)
                waiting.Enqueue(used.Path);
        }

        return projects;
    }

    private static string? SdkOf(SolutionFiles files, string solution)
    {
        if (files.FindAbove(Path.GetDirectoryName(solution)!, "global.json") is not { } path)
            return null;
        try
        {
            using var json = JsonDocument.Parse(files.ReadText(path), new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("sdk", out var sdk) && sdk.ValueKind == JsonValueKind.Object
                && sdk.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.String
                    ? version.GetString()
                    : null;
        }
        catch (Exception e) when (e is JsonException or SolutionFileException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
