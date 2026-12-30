"""Creates a .NET solution with many projects for measuring: python scripts/make-big-solution.py <new folder> [projects]"""
import os
import sys

folder, count = sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 300
os.makedirs(folder)
packages = [f"Example.Package{i:02}" for i in range(80)]


def write(name, text):
    path = os.path.join(folder, name)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as file:
        file.write(text)


write("global.json", '{ "sdk": { "version": "10.0.100" } }\n')
write("Directory.Build.props", """<Project>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <IsTests Condition="$(MSBuildProjectName.EndsWith('.Tests'))">true</IsTests>
  </PropertyGroup>
  <ItemGroup Condition="'$(IsTests)' == 'true'">
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
  </ItemGroup>
</Project>
""")
versions = "".join(f'    <PackageVersion Include="{p}" Version="1.{i}.0" />\n' for i, p in enumerate(packages))
write("Directory.Packages.props", f"""<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="18.0.0" />
{versions}  </ItemGroup>
</Project>
""")

# Every fifth project has tests. Each uses up to four earlier ones and ten packages, and a third is built for two frameworks.
folders = {}
for i in range(count):
    name = f"Example.Area{i % 12:02}.Part{i:03}" + (".Tests" if i % 5 == 4 else "")
    uses = sorted({i - 1 - i * step % 37 for step in range(1, 5)})
    items = "".join(f'    <ProjectReference Include="..\\P{u:03}\\P{u:03}.csproj" />\n' for u in uses if u >= 0)
    items += "".join(f'    <PackageReference Include="{packages[(i * 7 + n * 3) % 80]}" />\n' for n in range(10))
    several = "  <PropertyGroup>\n    <TargetFramework />\n    <TargetFrameworks>net8.0;net10.0</TargetFrameworks>\n  </PropertyGroup>\n" if i % 3 == 0 else ""
    write(f"src/P{i:03}/P{i:03}.csproj", f'<Project Sdk="Microsoft.NET.Sdk">\n{several}  <ItemGroup>\n{items}  </ItemGroup>\n</Project>\n')
    write(f"src/P{i:03}/Class1.cs", f"namespace {name};\n\npublic sealed class Class1;\n")
    folders.setdefault(f"/Area {i % 12:02}/" + ("Tests/" if i % 5 == 4 else ""), []).append(f"src/P{i:03}/P{i:03}.csproj")
lines = ["<Solution>"]
for name, projects in sorted(folders.items()):
    lines += [f'  <Folder Name="{name}">', *(f'    <Project Path="{p}" />' for p in projects), "  </Folder>"]
write("Big.slnx", "\n".join([*lines, "</Solution>"]) + "\n")
