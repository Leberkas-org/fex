using System.Xml.Linq;
using Fex.Previews;

namespace Fex.Core.Solutions;

/// <summary>Something a project names, such as a package.</summary>
internal sealed class ProjectItem(string name, bool isConditional)
{
    public string Name => name;

    public bool IsConditional { get; set; } = isConditional;

    /// <summary>A null value is unknown.</summary>
    public Dictionary<string, string?> Metadata { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public ProjectItem Copy() => new(name, IsConditional) { Metadata = new(Metadata, StringComparer.OrdinalIgnoreCase) };
}

/// <summary>
/// Evaluates a project and the files it shares with others, for one framework. First all properties and then all items, as
/// MSBuild does. The files of the SDK are never read.
/// </summary>
internal sealed class ProjectEvaluation : IMsBuildScope
{
    private const int MaxDepth = 32, MaxImports = 1000, MaxItems = 20_000;

    /// <summary>The SDK sets these after the project. While items are evaluated, they would no longer be empty.</summary>
    private static readonly HashSet<string> SetLater = new(StringComparer.OrdinalIgnoreCase)
    {
        "TargetFrameworkIdentifier", "TargetFrameworkVersion", "TargetFrameworkMoniker", "TargetPlatformIdentifier", "TargetPlatformVersion",
        "AssemblyName", "RootNamespace", "OutputType", "RuntimeIdentifier", "PackageId", "Version", "Language", "LangVersion", "OutputPath",
        "BaseOutputPath", "IntermediateOutputPath", "BaseIntermediateOutputPath", "IsTestProject", "IsPackable", "Nullable", "ImplicitUsings",
    };

    /// <summary>The SDK sets these before the project.</summary>
    private static readonly HashSet<string> SetBefore = new(StringComparer.OrdinalIgnoreCase)
    {
        "BundledNETCoreAppTargetFrameworkVersion", "BundledNETCoreAppPackageVersion", "NETCoreSdkVersion", "NETCoreSdkRuntimeIdentifier",
        "NETCoreAppMaximumVersion", "NuGetPackageRoot", "VisualStudioVersion", "DevEnvDir", "VSToolsPath",
    };

    private readonly SolutionFiles _files;
    private readonly string _project, _solution;
    private readonly string? _framework;
    private readonly Dictionary<string, string?> _properties = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ProjectItem>> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(XElement Group, string File, bool? Applies)> _itemGroups = [];
    private readonly HashSet<string> _imported = new(StringComparer.OrdinalIgnoreCase), _found = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _sdks = [];
    private string _file;
    private bool _hasAllProperties;
    private int _itemCount;

    /// <param name="framework">Null for what does not depend on it.</param>
    /// <exception cref="SolutionFileException">A file is damaged or asks for too much work.</exception>
    public ProjectEvaluation(SolutionFiles files, string project, string solution, string? framework)
    {
        (_files, _project, _solution, _framework, _file) = (files, project, solution, framework, project);
        _properties["Configuration"] = "Debug";
        _properties["Platform"] = "AnyCPU";
        _properties["OS"] = "Windows_NT";
        _properties["SolutionDir"] = Path.GetDirectoryName(solution)!.TrimEnd('\\') + "\\";
        if (framework is not null)
            _properties["TargetFramework"] = framework;

        var folder = Path.GetDirectoryName(project)!;
        ReadAbove("Directory.Build.props");
        ReadAbove("Directory.Packages.props");
        Read(project, true, 0);
        ReadAbove("Directory.Build.targets");
        _hasAllProperties = true;
        foreach (var (group, file, applies) in _itemGroups)
        {
            _file = file;
            ReadItems(group, applies, 0);
        }

        void ReadAbove(string name)
        {
            if (files.FindAbove(folder, name) is { } path && !_imported.Contains(path))
                Read(path, true, 0);
        }
    }

    /// <summary>Such as "Microsoft.NET.Sdk".</summary>
    public IReadOnlyList<string> Sdks => _sdks;

    public IReadOnlyList<ProjectItem> Items(string type) => _items.GetValueOrDefault(type) ?? [];

    /// <summary>Null if the value is unknown, empty if nobody has set it.</summary>
    public string? this[string property] => _properties.TryGetValue(property, out var value) ? value is null ? null : MsBuildExpression.Unescape(value).Trim() : "";

    // Files and properties

    private void Read(string path, bool? applies, int depth)
    {
        if (depth > MaxDepth || _imported.Count > MaxImports)
            throw new SolutionFileException("Too many files import each other.");
        _imported.Add(path);
        var root = _files.ReadXml(path);
        AddSdks(root.Attribute("Sdk")?.Value);
        Within(path, () => ReadProperties(root, applies, depth));
    }

    private void Within(string file, Action read)
    {
        var before = _file;
        _file = file;
        read();
        _file = before;
    }

    private void AddSdks(string? names)
    {
        foreach (var name in names?.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [])
            _sdks.Add(name.Split('/')[0]);
    }

    private void ReadProperties(XElement parent, bool? applies, int depth)
    {
        foreach (var element in parent.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "PropertyGroup" when Met(element, applies) is not false and var state:
                    foreach (var property in element.Elements())
                        SetProperty(property, state);
                    break;
                case "ImportGroup" when Met(element, applies) is not false and var state:
                    ReadProperties(element, state, depth);
                    break;
                case "Import":
                    Import(element, applies, depth);
                    break;
                case "Sdk":
                    AddSdks(element.Attribute("Name")?.Value);
                    break;
                case "Choose":
                    if (depth > MaxDepth)
                        throw new SolutionFileException("The conditions are nested too deep.");
                    foreach (var (branch, state) in Branches(element, applies))
                        ReadProperties(branch, state, depth + 1);

                    // Its items come later, and only from the whole.
                    if (parent.Name.LocalName is not ("When" or "Otherwise"))
                        _itemGroups.Add((element, _file, applies));
                    break;
                case "ItemGroup" when parent.Name.LocalName is not ("When" or "Otherwise"):
                    _itemGroups.Add((element, _file, applies));
                    break;
            }
        }
    }

    private void SetProperty(XElement element, bool? applies)
    {
        var name = element.Name.LocalName;
        applies = Met(element, applies);
        if (applies == false || _framework is not null && name.Equals("TargetFramework", StringComparison.OrdinalIgnoreCase))
            return;
        var value = element.HasElements ? null : MsBuildExpression.Expand(element.Value, this);

        // It is known nevertheless if it stays the same either way.
        if (applies is null && value != (_properties.TryGetValue(name, out var before) ? before : ""))
            value = null;
        _properties[name] = value;
    }

    private void Import(XElement element, bool? applies, int depth)
    {
        if (element.Attribute("Sdk")?.Value is { } sdk)
        {
            AddSdks(sdk);
            return;
        }

        // What cannot be read here belongs to the SDK or to packages in nearly all projects.
        applies = Met(element, applies, Path.GetDirectoryName(_file));
        if (applies != false && element.Attribute("Project")?.Value is { } text && MsBuildExpression.Expand(text, this) is { } path
            && Resolve(path, _file) is { } file && !_imported.Contains(file) && _files.Exists(file))
            Read(file, applies, depth + 1);
    }

    private IEnumerable<(XElement Branch, bool? Applies)> Branches(XElement choose, bool? applies)
    {
        foreach (var branch in choose.Elements())
        {
            if (applies == false)
                yield break;
            var isMet = branch.Name.LocalName == "Otherwise" ? true : MsBuildExpression.Evaluate(branch.Attribute("Condition")?.Value, this);
            if (isMet != false)
                yield return (branch, MsBuildExpression.And(applies, isMet));
            applies = MsBuildExpression.And(applies, MsBuildExpression.Not(isMet));
        }
    }

    /// <summary>The folder that relative paths in conditions start from. Null is that of the project.</summary>
    private string? _conditionFolder;

    private bool? Met(XElement element, bool? applies, string? folder = null)
    {
        _conditionFolder = folder;
        var isMet = MsBuildExpression.Evaluate(element.Attribute("Condition")?.Value, this);
        _conditionFolder = null;
        return MsBuildExpression.And(applies, isMet);
    }

    string? IMsBuildScope.Property(string name)
    {
        if (_properties.TryGetValue(name, out var value))
            return value;
        string? Folder(string path) => Path.GetDirectoryName(path)!.TrimEnd('\\');
        return name.ToUpperInvariant() switch
        {
            "MSBUILDPROJECTNAME" => Path.GetFileNameWithoutExtension(_project),
            "MSBUILDPROJECTFILE" => Path.GetFileName(_project),
            "MSBUILDPROJECTEXTENSION" => Path.GetExtension(_project),
            "MSBUILDPROJECTFULLPATH" => _project,
            "MSBUILDPROJECTDIRECTORY" => Folder(_project),
            "MSBUILDTHISFILENAME" => Path.GetFileNameWithoutExtension(_file),
            "MSBUILDTHISFILE" => Path.GetFileName(_file),
            "MSBUILDTHISFILEEXTENSION" => Path.GetExtension(_file),
            "MSBUILDTHISFILEFULLPATH" => _file,
            "MSBUILDTHISFILEDIRECTORY" => Folder(_file) + "\\",
            "SOLUTIONNAME" => Path.GetFileNameWithoutExtension(_solution),
            "SOLUTIONFILENAME" => Path.GetFileName(_solution),
            "SOLUTIONPATH" => _solution,
            var upper when upper.StartsWith("MSBUILD", StringComparison.Ordinal) => null,
            _ => SetBefore.Contains(name) || _hasAllProperties && SetLater.Contains(name) ? null : "",
        };
    }

    bool? IMsBuildScope.Exists(string path) =>
        path.Length == 0 ? false : Resolve(path, Path.Combine(_conditionFolder ?? Path.GetDirectoryName(_project)!, "x")) is { } file
            ? _files.Exists(file) || Directory.Exists(file)
            : null;

    string? IMsBuildScope.PathOfFileAbove(string name, string? folder)
    {
        // A name with folders could lead anywhere.
        if (name.Length == 0 || name.AsSpan().IndexOfAny("\\/:*?") >= 0)
            return null;
        var start = folder is null ? Path.GetDirectoryName(_file) : Resolve(folder.TrimEnd('\\', '/') + "\\.", _file);
        if (start is null)
            return null;
        var path = _files.FindAbove(start, name) ?? "";
        _found.Add(path);
        return path;
    }

    /// <summary>
    /// The full path of what a file names. Null if it may not be touched. Absolute paths are only accepted if they come from
    /// one of the properties for the files' own folders.
    /// </summary>
    private string? Resolve(string path, string from)
    {
        path = MsBuildExpression.Unescape(path).Trim().Replace('/', '\\');
        if (_found.Contains(path))
            return path;
        foreach (var file in new[] { from, _file, _project, _solution })
        {
            var folder = Path.GetDirectoryName(file)!.TrimEnd('\\') + "\\";
            if (path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                return path.Length == folder.Length ? folder : RelativeReference.ResolvePath(file, path[folder.Length..].TrimStart('\\'));
        }

        return RelativeReference.ResolvePath(from, path);
    }

    /// <summary>The path of another project as this one names it. Null if nothing may be read from there.</summary>
    public string? ResolveProject(string path) => Resolve(path, _project);

    // Items

    private void ReadItems(XElement element, bool? applies, int depth)
    {
        if (element.Name.LocalName == "Choose")
        {
            foreach (var (branch, state) in Branches(element, applies))
            {
                foreach (var child in branch.Elements().Where(c => c.Name.LocalName is "Choose" or "ItemGroup"))
                    ReadItems(child, state, depth + 1);
            }

            return;
        }

        if (Met(element, applies) is false)
            return;
        applies = Met(element, applies);
        foreach (var item in element.Elements())
        {
            if (item.Name.LocalName is "ProjectReference" or "PackageReference" or "PackageVersion" or "GlobalPackageReference")
                ReadItem(item, Met(item, applies));
        }
    }

    private void ReadItem(XElement element, bool? applies)
    {
        if (applies == false)
            return;
        if (!_items.TryGetValue(element.Name.LocalName, out var items))
            _items[element.Name.LocalName] = items = [];

        if (element.Attribute("Remove")?.Value is { } removed)
        {
            // What is removed only perhaps, or perhaps something else, is there only perhaps.
            var names = NamesIn(removed, out var isKnown);
            if (applies == true)
                items.RemoveAll(i => names.Contains(i.Name));
            foreach (var item in items.Where(i => !isKnown || names.Contains(i.Name)))
                item.IsConditional = true;
        }
        else if (element.Attribute("Update")?.Value is { } updated)
        {
            var names = NamesIn(updated, out _);
            foreach (var item in items.Where(i => names.Contains(i.Name)))
                SetMetadata(item, element, applies);
        }
        else if (element.Attribute("Include")?.Value is { } included)
        {
            var excluded = NamesIn(element.Attribute("Exclude")?.Value ?? "", out var isExcludeKnown);
            foreach (var name in NamesIn(included, out _).Where(n => !excluded.Contains(n)))
            {
                if (++_itemCount > MaxItems)
                    throw new SolutionFileException("The project names too many others.");
                var item = new ProjectItem(name, applies is null || !isExcludeKnown);
                SetMetadata(item, element, true);
                items.Add(item);
            }
        }
    }

    /// <summary>Parts that cannot be evaluated stay as they are in the file, so that the user sees that there is something.</summary>
    private HashSet<string> NamesIn(string text, out bool isKnown)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        isKnown = true;
        foreach (var part in (MsBuildExpression.Expand(text, this) ?? text).Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            isKnown &= !IsUnknown(part);
            names.Add(MsBuildExpression.Unescape(part));
        }

        return names;
    }

    /// <summary>The name still contains an expression or a pattern for several files.</summary>
    public static bool IsUnknown(string name) => name.AsSpan().IndexOfAny("$@*?") >= 0;

    private void SetMetadata(ProjectItem item, XElement element, bool? applies)
    {
        foreach (var attribute in element.Attributes().Where(a => a.Name.LocalName is "Version" or "VersionOverride"))
            item.Metadata[attribute.Name.LocalName] = applies is null ? null : MsBuildExpression.Expand(attribute.Value, this);
        foreach (var child in element.Elements().Where(c => c.Name.LocalName is "Version" or "VersionOverride"))
        {
            var isMet = Met(child, applies);
            if (isMet != false)
                item.Metadata[child.Name.LocalName] = isMet is null ? null : MsBuildExpression.Expand(child.Value, this);
        }
    }
}
