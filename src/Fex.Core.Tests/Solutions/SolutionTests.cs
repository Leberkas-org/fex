using System.Diagnostics;
using System.Text.Json;
using Fex.Core.Solutions;
using Fex.Core.Tests.Git;

namespace Fex.Core.Tests.Solutions;

public sealed class SolutionTests : SolutionTestBase
{
    private const string Net10 = "<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>";

    private static string Describe(SolutionFolder folder) =>
        $"{folder.Name}[{string.Join(' ', folder.Folders.Select(Describe).Concat(folder.Projects.Select(p => Path.GetFileNameWithoutExtension(p))))}]{folder.Count}";

    [Fact]
    public void Folders_and_projects()
    {
        foreach (var name in new[] { "Zebra", "app", "Tool", "Deep" })
            Write($"{name}/{name}.csproj", Sdk(Net10));
        var solution = ReadAll("""
            <Folder Name="/Tools/"><File Path="x.txt" /><Project Path="Tool/Tool.csproj" /></Folder>
            <Folder Name="/Tools/Inner/Most/"><Project Path="Deep\Deep.csproj" /></Folder>
            <Folder Name="/Empty/" />
            <Project Path="Zebra/Zebra.csproj" Type="C#" /><Project Path="app/app.csproj" />
            """);
        Assert.Null(solution.Problem);
        Assert.Equal("[Tools[Inner[Most[Deep]1]1 Tool]2 app Zebra]4", Describe(solution.Root));
        Assert.All(solution.Projects.Values, p => Assert.Equal(ProjectState.Read, p.State));
    }

    [Theory]
    [InlineData("<Solution><Project")]
    [InlineData("<!DOCTYPE s SYSTEM \"http://localhost/x\"><Solution />")]
    public void Damaged_solution(string text)
    {
        var solution = SolutionReader.Read(Write("Bad.slnx", text), TestContext.Current.CancellationToken);
        Assert.StartsWith("Bad.slnx: ", solution.Problem);
        Assert.Contains(PathOf("Bad.slnx"), solution.Files);
        Assert.Empty(solution.Listed);
    }

    [Fact]
    public void Too_many_projects() =>
        Assert.Contains("more than 5000", ReadAll(string.Concat(Enumerable.Range(0, 5001).Select(i => $"<Project Path=\"{i}.csproj\" />"))).Problem);

    [Fact]
    public void Cancelled_reading_ends()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => SolutionReader.Read(Write("All.slnx", "<Solution />"), cancelled.Token));
        Assert.Throws<OperationCanceledException>(() => SolutionFinder.Find(Temp.Path, cancelled.Token));
    }

    [Theory]
    [InlineData("{ \"sdk\": { \"version\": \"10.0.405\", }, /* why */ }", "10.0.405")]
    [InlineData("{ \"sdk\": { \"rollForward\": \"latestMajor\" } }", null)]
    [InlineData("{ \"sdk\": 5 }", null)]
    [InlineData("[]", null)]
    [InlineData("{", null)]
    public void Version_of_the_sdk(string json, string? version)
    {
        Write("global.json", json);
        Assert.Equal(version, ReadAll("").SdkVersion);
    }

    [Fact]
    public void Used_projects_and_their_users()
    {
        Write("A/A.csproj", Sdk(Net10 + Items("<ProjectReference Include=\"..\\B\\B.csproj\" /><ProjectReference Include=\"..\\Outside\\Outside.csproj\" />")));
        Write("B/B.csproj", Sdk(Net10 + Items("<ProjectReference Include=\"..\\A\\A.csproj\" />")));
        Write("Outside/Outside.csproj", Sdk(Net10 + Items("<ProjectReference Include=\"..\\B\\B.csproj\" />")));
        Write("B/sub/Inner/Inner.csproj", Sdk(Net10));
        var solution = ReadAll("<Project Path=\"A/A.csproj\" /><Project Path=\"B/B.csproj\" /><Project Path=\"B/sub/Inner/Inner.csproj\" />");
        Assert.Equal(["A", "B", "Inner", "Outside"], solution.Projects.Values.Select(p => p.Name).Order());
        Assert.Equal("B, Outside", Uses(solution.Projects[PathOf("A/A.csproj")]));

        // Only those of the solution count.
        Assert.Equal(["A"], solution.UsersOf(solution.Projects[PathOf("B/B.csproj")]).Select(p => p.Name));
        Assert.Equal("Inner", solution.ProjectOf(PathOf("B/sub/Inner/x"))?.Name);
        Assert.Equal("B", solution.ProjectOf(PathOf("B/sub"))?.Name);
        Assert.Null(solution.ProjectOf(PathOf("Bx")));
        Assert.Null(solution.ProjectOf(Temp.Path));
    }

    // Security

    [Fact]
    public void Nothing_is_touched_outside_and_nothing_runs()
    {
        using var other = new TempFolder();
        var secret = Path.Combine(other.Path, "Secret.csproj");
        File.WriteAllText(secret, Sdk(Net10));
        File.WriteAllText(Path.Combine(other.Path, "evil.props"), "<Project>" + Properties("<TargetFramework>net1.0</TargetFramework>") + "</Project>");
        var marker = PathOf("marker.txt");

        // Nobody answers there. Windows remembers that for a while, so every run asks another one.
        var server = $"198.51.100.{Random.Shared.Next(1, 255)}";

        // Unlike symbolic links, these can be made by every user.
        using (var link = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", PathOf("Linked"), other.Path]) { CreateNoWindow = true, RedirectStandardOutput = true })!)
            link.WaitForExit();
        Assert.True(File.Exists(PathOf("Linked/Secret.csproj")));
        Write("Evil/Evil.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk" InitialTargets="Run">
              <Import Project="{other.Path}\evil.props" />
              <Import Project="..\Linked\evil.props" />
              <Import Project="\\{server}\share\evil.props" />
              <Import Project="$([System.IO.Path]::Combine('\\{server}', 'share'))" />
              <PropertyGroup Condition="Exists('\\{server}\share')"><A>$([System.IO.File]::WriteAllText('{marker}', 'x'))</A></PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="\\{server}\share\Net.csproj" />
                <ProjectReference Include="{secret}" />
                <ProjectReference Include="..\Linked\Secret.csproj" />
                <ProjectReference Include="nul\CON.csproj" />
              </ItemGroup>
              <UsingTask TaskName="T" TaskFactory="RoslynCodeTaskFactory" AssemblyFile="x.dll"><Task><Code>System.IO.File.WriteAllText("{marker}", "x");</Code></Task></UsingTask>
              <Target Name="Run"><Exec Command="cmd /c echo x &gt; {marker}" /></Target>
            </Project>
            """);
        var watch = Stopwatch.StartNew();
        var solution = ReadAll($"<Project Path=\"Evil/Evil.csproj\" /><Project Path=\"\\\\{server}\\share\\Direct.csproj\" /><Project Path=\"{secret}\" /><Project Path=\"Linked/Secret.csproj\" />");

        // Waiting for the server would take 21 seconds.
        Assert.True(watch.ElapsedMilliseconds < 15_000, $"{watch.ElapsedMilliseconds} ms");
        Assert.Null(solution.Problem);
        Assert.Equal(ProjectState.Read, solution.Projects[PathOf("Evil/Evil.csproj")].State);
        Assert.Empty(solution.Projects[PathOf("Evil/Evil.csproj")].Frameworks);
        Assert.All(solution.Projects.Values.Where(p => p.Name != "Evil"), p => Assert.Equal((ProjectState.Elsewhere, null), (p.State, p.Folder)));
        Assert.All(solution.Files, f => Assert.False(f.StartsWith(@"\\", StringComparison.Ordinal) || f.StartsWith(other.Path, StringComparison.OrdinalIgnoreCase) || f.Contains(@"\Linked\"), f));
        Assert.False(File.Exists(marker));

        // Only the link, before the folder is deleted with everything in it.
        Directory.Delete(PathOf("Linked"));
    }

    [Fact]
    public void Linked_solution_is_not_read()
    {
        using var other = new TempFolder();
        File.WriteAllText(Path.Combine(other.Path, "Real.slnx"), "<Solution />");
        try
        {
            File.CreateSymbolicLink(PathOf("Link.slnx"), Path.Combine(other.Path, "Real.slnx"));
        }
        catch (IOException)
        {
            Assert.Skip("Windows only allows this for administrators and in its developer mode.");
        }

        Assert.Contains("link", SolutionReader.Read(PathOf("Link.slnx"), TestContext.Current.CancellationToken).Problem);
    }

    // Finding

    [Fact]
    public void Solutions_are_found_upwards_until_the_root_of_the_repository()
    {
        using var git = new GitSandbox();
        void Solution(string name) => File.WriteAllText(Path.Combine(git.Path, name), "<Solution />");
        string[] Found(string folder) => [.. SolutionFinder.Find(folder, TestContext.Current.CancellationToken).Where(f => f.StartsWith(git.Path, StringComparison.OrdinalIgnoreCase)).Select(f => Path.GetRelativePath(git.Path, f))];
        Solution("Above.slnx");
        git.Init().Commit("a");
        var inner = git.Folder(@"repo\src\App");
        Assert.Empty(Found(inner));
        Solution(@"repo\Two.slnx");
        Solution(@"repo\One.slnx");
        Solution(@"repo\Old.sln");
        Assert.Equal([@"repo\One.slnx", @"repo\Two.slnx"], Found(inner));
        Solution(@"repo\src\Near.slnx");
        Assert.Equal([@"repo\src\Near.slnx", @"repo\One.slnx", @"repo\Two.slnx"], Found(inner));

        git.Git(git.Repo, "worktree", "add", "-q", "../tree");
        Assert.Empty(Found(git.Folder(@"tree")));
        Assert.Equal(["Above.slnx"], Found(git.Folder("plain")));
    }

    // Watching

    [Fact]
    public async Task Only_what_was_read_matters()
    {
        Write("App/App.csproj", Sdk(Net10));
        var solution = ReadAll("<Project Path=\"App/App.csproj\" />");
        var reports = 0;
        using var watcher = new SolutionWatcher(solution.Path, () => Interlocked.Increment(ref reports));
        watcher.Watch(solution);
        async Task Expect(string what, Action change)
        {
            Volatile.Write(ref reports, 0);
            var watch = Stopwatch.StartNew();
            change();
            var duration = watch.ElapsedMilliseconds;
            while (Volatile.Read(ref reports) == 0)
            {
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"{what}: no report");
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            // One in 150 ms, however long the changes took.
            await Task.Delay(250, TestContext.Current.CancellationToken);
            Assert.InRange(Volatile.Read(ref reports), 1, (int)(duration / 150) + 2);
        }

        for (var i = 0; i < 300; i++)
            Write($"App/obj/{i}.cs", "x");
        Write("App/bin/Copy.slnx", "x");
        Write("App/Program.cs", "x");
        await Task.Delay(250, TestContext.Current.CancellationToken);
        Assert.Equal(0, Volatile.Read(ref reports));
        await Expect("a changed project", () =>
        {
            for (var i = 0; i < 20; i++)
            {
                Write("App/App.csproj", Sdk(Net10 + $"<!-- {i} -->"));
                Thread.Sleep(5);
            }
        });
        await Expect("a new shared file", () => Write("Directory.Build.props", "<Project />"));
        await Expect("another solution", () => Write("Other.slnx", "<Solution />"));
        await Expect("a renamed folder", () => Directory.Move(PathOf("App"), PathOf("App2")));
    }

    // The same as MSBuild

    private static JsonElement Ask(string project, params string[] more)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(project)! };
        foreach (var argument in new[]
        {
            "msbuild", project, "-nologo", "-getProperty:TargetFramework", "-getProperty:TargetFrameworks", "-getProperty:OutputType",
            "-getItem:PackageReference", "-getItem:PackageVersion", "-getItem:ProjectReference",
        }.Concat(more))
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output);
        return JsonDocument.Parse(output).RootElement;
    }

    private static void CompareWithMsBuild(SolutionProject project)
    {
        static string Text(JsonElement item, string name) => item.TryGetProperty(name, out var value) ? value.GetString()! : "";
        var (packages, projects) = (new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        var first = Ask(project.Path);
        var properties = first.GetProperty("Properties");
        var framework = Text(properties, "TargetFramework") is { Length: > 0 } single ? single : Text(properties, "TargetFrameworks");
        var output = Text(properties, "OutputType");
        Assert.Equal(framework, string.Join(';', project.Frameworks));
        var all = framework.Contains(';') ? framework.Split(';').Select(f => Ask(project.Path, "-p:TargetFramework=" + f)).ToList() : [first];
        foreach (var items in all.Select(a => a.GetProperty("Items")))
        {
            var versions = items.GetProperty("PackageVersion").EnumerateArray().ToDictionary(v => Text(v, "Identity"), v => Text(v, "Version"), StringComparer.OrdinalIgnoreCase);
            foreach (var package in items.GetProperty("PackageReference").EnumerateArray().Where(p => Text(p, "IsImplicitlyDefined") != "true"))
            {
                var version = Text(package, "VersionOverride") is { Length: > 0 } own ? own : Text(package, "Version") is { Length: > 0 } direct ? direct
                    : versions.GetValueOrDefault(Text(package, "Identity"), "");
                packages[Text(package, "Identity")] = version;
            }

            projects.UnionWith(items.GetProperty("ProjectReference").EnumerateArray().Select(p => Text(p, "FullPath")));
        }

        Assert.Equal(packages.OrderBy(p => p.Key, StringComparer.Ordinal), project.Packages.ToDictionary(p => p.Name, p => p.Version ?? "").OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Equal(projects.Order(), project.Projects.Select(p => p.Path).Order());
        if (project.Kind is ProjectKind.App or ProjectKind.Console or ProjectKind.Library)
            Assert.Equal(output, project.Kind switch { ProjectKind.App => "WinExe", ProjectKind.Console => "Exe", _ => "Library" });
    }

    [Fact]
    public void Solution_of_fex_is_the_same_as_for_msbuild()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var solution = SolutionReader.Read(Path.Combine(root, "fex.slnx"), TestContext.Current.CancellationToken);
        Assert.Null(solution.Problem);
        Assert.NotNull(solution.SdkVersion);
        Assert.Contains(solution.Listed, p => p is { Name: "Fex.App", Kind: ProjectKind.App });
        Assert.Contains(solution.Listed, p => p is { Name: "Fex.App.Tests", Kind: ProjectKind.Tests });
        Parallel.ForEach(solution.Listed, new ParallelOptions { MaxDegreeOfParallelism = 4 }, CompareWithMsBuild);
    }

    [Fact]
    public void Everything_supported_is_the_same_as_for_msbuild()
    {
        Write("Directory.Build.targets", "<Project>" + Items("<PackageReference Update=\"FromTargets\" VersionOverride=\"4.4\" />") + "</Project>");
        Write("Directory.Packages.props", "<Project>" + Properties("<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally><AVersion>1.2.3</AVersion>") + Items(
            "<PackageVersion Include=\"A\" Version=\"$(AVersion)\" /><PackageVersion Include=\"B\" Version=\"2\" /><PackageVersion Update=\"B\" Version=\"2.1\" />"
            + "<PackageVersion Include=\"C\" Version=\"3\" /><PackageVersion Include=\"FromTargets\" Version=\"4\" /><PackageVersion Include=\"Old\" Version=\"5\" />"
            + "<PackageVersion Include=\"Chosen\" Version=\"6\" /><PackageVersion Include=\"NotChosen\" Version=\"7\" /><PackageVersion Include=\"Later\" Version=\"8\" />") + "</Project>");
        Write("Directory.Build.props", "<Project>" + Properties("<Root>$(MSBuildThisFileDirectory)</Root><Extra Condition=\"$(MSBuildProjectName.Contains('pp')) and !$(MSBuildProjectName.StartsWith('L'))\">yes</Extra>")
            + "<ItemGroup Condition=\"'$(SetInProject)' == 'on'\"><PackageReference Include=\"Later\" /></ItemGroup><Import Project=\"$(Root)build/a%20b.props\" /></Project>");
        Write("build/a b.props", "<Project><Import Project=\"../Directory.Build.props\" />" + Properties("<Imported>1</Imported>") + "</Project>");
        Write("src/Directory.Build.props", "<Project><Import Project=\"$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))\" /></Project>");
        Write("src/C# Lib/Lib.csproj", Sdk("<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>"));
        Write("src/App/App.csproj", Sdk(
            Properties("<TargetFrameworks>net8.0;net10.0</TargetFrameworks><OutputType>Exe</OutputType><SetInProject>on</SetInProject>")
            + Items("<PackageReference Include=\"A;B;Gone\" /><PackageReference Remove=\"Gone\" /><PackageReference Include=\"C\"><VersionOverride>3.3</VersionOverride></PackageReference>"
                + "<PackageReference Include=\"FromTargets\" Condition=\"'$(Extra)' == 'YES' and Exists('App.csproj')\" /><PackageReference Include=\"Old\" Condition=\"'$(TargetFramework)' == 'net8.0'\" />"
                + "<ProjectReference Include=\"..\\C# Lib\\Lib.csproj\" />")
            + "<Choose><When Condition=\"'$(Imported)' != '1'\">" + Items("<PackageReference Include=\"NotChosen\" />") + "</When><Otherwise>" + Items("<PackageReference Include=\"Chosen\" />") + "</Otherwise></Choose>"));
        var solution = ReadAll("<Project Path=\"src/App/App.csproj\" /><Project Path=\"src/C# Lib/Lib.csproj\" />");
        var app = solution.Projects[PathOf("src/App/App.csproj")];
        Assert.Equal("A 1.2.3, B 2.1, C 3.3, Chosen 6, FromTargets 4.4, Later 8, Old 5?", Packages(app));
        Assert.All(solution.Listed, p => Assert.Equal(ProjectState.Read, p.State));
        Parallel.ForEach(solution.Listed, CompareWithMsBuild);
    }
}
