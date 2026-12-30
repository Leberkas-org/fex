using Fex.Core.Solutions;

namespace Fex.Core.Tests.Solutions;

/// <summary>Solutions in a temporary folder.</summary>
public abstract class SolutionTestBase : IDisposable
{
    protected TempFolder Temp { get; } = new();

    public virtual void Dispose() => Temp.Dispose();

    protected string PathOf(string name) => Path.Combine(Temp.Path, name.Replace('/', '\\'));

    protected string Write(string name, string text)
    {
        var path = PathOf(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    protected static string Sdk(string content = "", string sdk = "Microsoft.NET.Sdk") => $"<Project Sdk=\"{sdk}\">{content}</Project>";

    protected static string Properties(string content) => $"<PropertyGroup>{content}</PropertyGroup>";

    protected static string Items(string content) => $"<ItemGroup>{content}</ItemGroup>";

    /// <summary>A solution with one project in a folder of its own.</summary>
    protected SolutionProject Read(string project, string name = "App")
    {
        Write($"{name}/{name}.csproj", project);
        return ReadAll($"<Project Path=\"{name}/{name}.csproj\" />").Projects[PathOf($"{name}/{name}.csproj")];
    }

    protected Solution ReadAll(string content) => SolutionReader.Read(Write("All.slnx", $"<Solution>{content}</Solution>"), TestContext.Current.CancellationToken);

    /// <summary>Such as "Akka 1.6.0, Avalonia?" with "?" for conditional ones.</summary>
    protected static string Packages(SolutionProject project) => string.Join(", ", project.Packages.Select(p =>
        p.Name + (p.IsVersionUnknown ? " unknown" : p.Version is null ? "" : " " + p.Version) + (p.IsConditional ? "?" : "")));

    protected static string Uses(SolutionProject project) =>
        string.Join(", ", project.Projects.Select(p => Path.GetFileNameWithoutExtension(p.Path) + (p.IsConditional ? "?" : "")));
}
