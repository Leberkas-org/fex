using Fex.Core.Solutions;

namespace Fex.Core.Tests.Solutions;

public sealed class ProjectTests : SolutionTestBase
{
    private const string Net10 = "<TargetFramework>net10.0</TargetFramework>";

    [Theory]
    [InlineData("", "Microsoft.NET.Sdk", ProjectKind.Library)]
    [InlineData("<OutputType>Library</OutputType>", "Microsoft.NET.Sdk", ProjectKind.Library)]
    [InlineData("<OutputType>Exe</OutputType>", "Microsoft.NET.Sdk", ProjectKind.Console)]
    [InlineData("<OutputType>winexe</OutputType>", "Microsoft.NET.Sdk", ProjectKind.App)]
    [InlineData("", "Microsoft.NET.Sdk.Web", ProjectKind.Web)]
    [InlineData("<OutputType>Exe</OutputType>", "Microsoft.NET.Sdk.Web/10.0.1", ProjectKind.Web)]
    [InlineData("<OutputType>Exe</OutputType><IsTestProject>true</IsTestProject>", "Microsoft.NET.Sdk", ProjectKind.Tests)]
    [InlineData("", "Microsoft.NET.Sdk.Worker", ProjectKind.Console)]
    [InlineData("", "Someone.Sdk", null)]
    [InlineData("<OutputType>$([X]::Y())</OutputType>", "Microsoft.NET.Sdk", null)]
    public void Kinds(string properties, string sdk, ProjectKind? kind) =>
        Assert.Equal(kind, Read(Sdk(Properties(Net10 + properties), sdk)).Kind);

    [Fact]
    public void Package_for_tests_makes_a_test_project()
    {
        Write("Directory.Build.props", "<Project>" + Properties("<IsTest Condition=\"$(MSBuildProjectName.EndsWith('.Tests'))\">true</IsTest>")
            + "<ItemGroup Condition=\"'$(IsTest)' == 'true'\"><PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"18.0.0\" /></ItemGroup></Project>");
        Assert.Equal(ProjectKind.Tests, Read(Sdk(), "App.Tests").Kind);
        Assert.Equal(ProjectKind.Library, Read(Sdk(), "App").Kind);
    }

    [Theory]
    [InlineData("<TargetFramework>net10.0-windows10.0.22000.0</TargetFramework>", "net10.0-windows10.0.22000.0")]
    [InlineData("<TargetFrameworks>net8.0; net10.0;</TargetFrameworks>", "net8.0 net10.0")]
    [InlineData("<V>10</V><TargetFramework>net$(V).0</TargetFramework>", "net10.0")]
    [InlineData("<TargetFramework Condition=\"'$(X)' == ''\">net9.0</TargetFramework><TargetFramework Condition=\"'$(X)' != ''\">net8.0</TargetFramework>", "net9.0")]

    // Unknown instead of wrong.
    [InlineData("", "")]
    [InlineData("<TargetFramework>net$(BundledNETCoreAppTargetFrameworkVersion)</TargetFramework>", "")]
    [InlineData("<TargetFramework>net9.0</TargetFramework><TargetFramework Condition=\"$([X]::Y())\">net8.0</TargetFramework>", "")]
    [InlineData("<TargetFramework>net9.0</TargetFramework><TargetFramework Condition=\"$([X]::Y())\">net9.0</TargetFramework>", "net9.0")]
    [InlineData("<TargetFramework><Nested /></TargetFramework>", "")]
    public void Frameworks(string properties, string expected) => Assert.Equal(expected, string.Join(' ', Read(Sdk(Properties(properties))).Frameworks));

    [Fact]
    public void Shared_settings_and_their_imports()
    {
        Write("Directory.Build.props", "<Project>" + Properties("<Shared>one</Shared>" + Net10)
            + "<Import Project=\"build\\more.props\" /><Import Project=\"missing.props\" Condition=\"Exists('missing.props')\" /></Project>");
        Write("build/more.props", "<Project>" + Properties("<More>$(Shared)-$(MSBuildThisFileName)</More>") + "<Import Project=\"$(MSBuildThisFileDirectory)last.props\" /></Project>");
        Write("build/last.props", "<Project>" + Items("<PackageReference Include=\"$(More)\" Version=\"1\" />") + "</Project>");
        Write("src/Directory.Build.props", "<Project><Import Project=\"$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))\" /></Project>");
        Write("Directory.Build.targets", "<Project>" + Items("<PackageReference Update=\"one-more\" Version=\"2\" />") + "</Project>");
        Write("src/A/A.csproj", Sdk());
        var project = ReadAll("<Project Path=\"src/A/A.csproj\" />").Listed.Single();
        Assert.Equal("net10.0", project.Frameworks.Single());
        Assert.Equal("one-more 2", Packages(project));
    }

    [Fact]
    public void Imports_in_a_circle_and_endless_ones()
    {
        Write("a.props", "<Project><Import Project=\"b.props\" />" + Properties("<A>1</A>") + "</Project>");
        Write("b.props", "<Project><Import Project=\"a.props\" />" + Properties("<TargetFramework>net10.0</TargetFramework>") + "</Project>");
        Assert.Equal("net10.0", Read(Sdk("<Import Project=\"../a.props\" />")).Frameworks.Single());

        for (var i = 0; i < 40; i++)
            Write($"n{i}.props", $"<Project><Import Project=\"n{i + 1}.props\" /></Project>");
        var deep = Read(Sdk("<Import Project=\"../n0.props\" />"));
        Assert.Equal((ProjectState.Damaged, "Too many files import each other."), (deep.State, deep.Problem));
    }

    [Fact]
    public void Items_are_evaluated_after_all_properties()
    {
        Write("Directory.Build.props", "<Project>" + Items("<PackageReference Include=\"A\" Version=\"$(Later)\" />") + "</Project>");
        Assert.Equal("A 3", Packages(Read(Sdk(Properties(Net10 + "<Later>3</Later>")))));
    }

    [Fact]
    public void Versions_of_packages()
    {
        Write("Directory.Packages.props", "<Project>" + Properties("<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally><Akka>1.6.0</Akka>")
            + Items("<PackageVersion Include=\"Akka\" Version=\"$(Akka)\" /><PackageVersion Include=\"B\"><Version>2.0</Version></PackageVersion>"
                + "<PackageVersion Include=\"C\" Version=\"3.0\" /><PackageVersion Update=\"C\" Version=\"3.1\" /><PackageVersion Include=\"D\" Version=\"$([X]::Y())\" />"
                + "<PackageVersion Include=\"Unused\" Version=\"9\" /><GlobalPackageReference Include=\"Everywhere\" Version=\"7\" />") + "</Project>");
        var project = Read(Sdk(Properties(Net10) + Items(
            "<PackageReference Include=\"Akka;B\" /><PackageReference Include=\"C\" VersionOverride=\"4.0\" /><PackageReference Include=\"D\" /><PackageReference Include=\"E\" />")));
        Assert.Equal("Akka 1.6.0, B 2.0, C 4.0, D unknown, E, Everywhere 7", Packages(project));
    }

    [Fact]
    public void Removed_updated_and_conditional_packages()
    {
        const string unknown = "Condition=\"'$([X]::Y())' == 'a'\"";
        var project = Read(Sdk(Properties(Net10) + Items(
            "<PackageReference Include=\"A;B;C;D\" Version=\"1\" /><PackageReference Remove=\"A\" /><PackageReference Update=\"B\" Version=\"2\" />"
            + $"<PackageReference Remove=\"C\" {unknown} /><PackageReference Update=\"D\" Version=\"5\" {unknown} />"
            + $"<PackageReference Include=\"E\" Version=\"1\" {unknown} /><PackageReference Include=\"F\" Version=\"1\" Condition=\"'a' == 'b'\" />"
            + "<PackageReference Include=\"G;H\" Exclude=\"H\" Version=\"1\" /><PackageReference Include=\"$([X]::Y())\" />")));
        Assert.Equal("$([X]::Y()), B 2, C 1?, D unknown, E 1?, G 1", Packages(project));
    }

    [Fact]
    public void Choose_takes_the_first_that_applies()
    {
        static string Branch(string name, string condition) =>
            $"<{(condition.Length > 0 ? "When" : "Otherwise")}{(condition.Length > 0 ? $" Condition=\"{condition}\"" : "")}>"
            + Properties($"<Chosen>{name}</Chosen>") + Items($"<PackageReference Include=\"{name}\" Version=\"$(Chosen)\" />") + (condition.Length > 0 ? "</When>" : "</Otherwise>");
        Assert.Equal("B B", Packages(Read(Sdk(Properties(Net10) + "<Choose>" + Branch("A", "false") + Branch("B", "true") + Branch("C", "true") + Branch("D", "") + "</Choose>"))));
        Assert.Equal("D D", Packages(Read(Sdk(Properties(Net10) + "<Choose>" + Branch("A", "false") + Branch("D", "") + "</Choose>"))));
        Assert.Equal("A unknown?, D unknown?", Packages(Read(Sdk(Properties(Net10) + "<Choose>" + Branch("A", "$([X]::Y())") + Branch("D", "") + "</Choose>"))));
    }

    [Fact]
    public void Several_frameworks()
    {
        Write("L/L.csproj", Sdk(Properties(Net10)));
        var project = Read(Sdk(Properties("<TargetFrameworks>net8.0;net10.0</TargetFrameworks>")
            + Items("<PackageReference Include=\"Both\" Version=\"1\" /><PackageReference Include=\"Old\" Version=\"2\" Condition=\"'$(TargetFramework)' == 'net8.0'\" />")
            + "<ItemGroup Condition=\"'$(TargetFramework)' == 'net8.0'\"><PackageReference Include=\"Varies\" Version=\"8\" /></ItemGroup>"
            + "<ItemGroup Condition=\"'$(TargetFramework)' == 'net10.0'\"><PackageReference Include=\"Varies\" Version=\"10\" /><ProjectReference Include=\"../L/L.csproj\" /></ItemGroup>"));
        Assert.Equal("Both 1, Old 2?, Varies 8, 10", Packages(project));
        Assert.Equal("L?", Uses(project));
    }

    [Fact]
    public void Damaged_missing_too_large_and_other_files()
    {
        Write("Good/Good.csproj", Sdk(Properties(Net10)));
        Write("Damaged/Damaged.csproj", "<Project><Oops></Project>");
        Write("Dtd/Dtd.csproj", "<!DOCTYPE p [<!ENTITY a \"aaaa\">]><Project Sdk=\"Microsoft.NET.Sdk\">&a;</Project>");
        Write("Large/Large.csproj", "<Project>" + new string(' ', 4 * 1024 * 1024) + "</Project>");
        Write("Db/Db.sqlproj", "<Project />");
        string[] names = ["Good/Good.csproj", "Damaged/Damaged.csproj", "Dtd/Dtd.csproj", "Large/Large.csproj", "Db/Db.sqlproj", "Missing/Missing.csproj"];
        var solution = ReadAll(string.Concat(names.Select(n => $"<Project Path=\"{n}\" />")));
        Assert.Null(solution.Problem);
        string StateOf(string name) => $"{solution.Projects[PathOf(name)].State}";
        Assert.Equal(["Read", "Damaged", "Damaged", "Damaged", "Other", "Missing"], names.Select(StateOf));
        Assert.StartsWith("Damaged.csproj: ", solution.Projects[PathOf(names[1])].Problem);
        Assert.Equal("Large.csproj: The file is too large.", solution.Projects[PathOf(names[3])].Problem);
    }

    [Fact]
    public void Properties_that_double_in_size_end_early()
    {
        var doubling = string.Concat(Enumerable.Range(1, 60).Select(i => $"<A{i}>$(A{i - 1})$(A{i - 1})</A{i}>"));
        var project = Read(Sdk(Properties($"<A0>xxxxxxxx</A0>{doubling}{Net10}") + Items("<PackageReference Include=\"P\" Version=\"$(A60)\" />")));
        Assert.Equal(("net10.0", "P unknown"), (project.Frameworks.Single(), Packages(project)));
    }
}
