using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace Fex.Core.Tests;

/// <summary>Guards the project boundaries. Reads the project files so that unused references are caught too.</summary>
public sealed class ProjectDependencyTests
{
    [Theory]
    [InlineData("Fex.Previews.Abstractions", "")]
    [InlineData("Fex.Previews.BuiltIn", "Fex.Previews.Abstractions,Markdig,SkiaSharp,Svg.Skia,TextMateSharp.Grammars")]
    [InlineData("Fex.Core", "Akka,Fex.Previews.Abstractions")]
    [InlineData("Fex.Windows", "Fex.Core")]
    [InlineData("Fex.App", "Akka,Akka.Hosting,Akka.Streams,Avalonia,Avalonia.Desktop,Avalonia.Themes.Fluent,Fex.Core,Fex.Previews.BuiltIn,Fex.Windows,Servus,Servus.Akka,Velopack")]
    public void Project_references_only_what_the_design_allows(string project, string allowed)
    {
        var file = Path.Combine(SourceRoot(), project, project + ".csproj");

        var references = XDocument.Load(file)
            .Descendants()
            .Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference")
            .Select(e => e.Attribute("Include")!.Value)
            .Select(v => v.EndsWith(".csproj", StringComparison.Ordinal) ? Path.GetFileNameWithoutExtension(v) : v)
            .Order(StringComparer.Ordinal);

        Assert.Equal(allowed, string.Join(',', references));
    }

    private static string SourceRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, ".."));
}
