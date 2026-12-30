# Design

## Context

See `proposal.md` for motivation and `specs/` for behavior. Facts that shape the approach, checked on 2026-12-30:

- `RepositoryPane` has the buttons for History and Changes, and `ExplorerWindow.UpdateSelection` shows either it or the preview. `RepositoryModel` follows the active tab and tells what is visible, so that hidden parts are not read.
- `NavigationPane` shows a tree as a flat, virtualized list, because the stock tree does not scale.
- Files of fex itself show what is common in practice. `src/Directory.Build.props` imports the one above it with `$([MSBuild]::GetPathOfFileAbove(...))`, and sets the framework and packages of tests under `$(MSBuildProjectName.EndsWith('.Tests'))`. Versions come from `Directory.Packages.props`, partly through properties. Reading only the project files would show neither the framework nor the packages of most projects.
- MSBuild itself cannot be used: it does not work with Native AOT, and evaluating a project can run code from it.
- `RelativeReference` in `Fex.Previews.BuiltIn` already refuses paths that lead to other computers, devices or through links. The core may not refer to that project, but to `Fex.Previews.Abstractions`.

## Goals / Non-Goals

**Goals:**

- The common ways to write .NET projects give the same result as MSBuild. Everything else is recognized as not understood.
- Reading a solution knows nothing of the UI, so that a preview of project files can use it later.

**Non-Goals:**

- A complete MSBuild. Targets, tasks, item transformations and the files of the SDK are never read.
- Asking `dotnet` for exact values, not even with a button.

## Decisions

### 1. Read the XML and evaluate a small part of MSBuild

For each project, these files are read in the order of MSBuild: the nearest `Directory.Build.props` above the project, the project, the nearest `Directory.Build.targets`, and for versions the nearest `Directory.Packages.props`. "Above" goes up to the root of the drive or share, as in MSBuild. Imports in these files are followed.

| Understood | Details |
|---|---|
| Properties | In document order, `$(Name)`, and `MSBuildProjectName`, `MSBuildThisFileDirectory` and their siblings. `Configuration` is `Debug`. A property nobody has set is empty. |
| Functions | `EndsWith`, `StartsWith` and `Contains` on a property, and `GetPathOfFileAbove` |
| Conditions | `==`, `!=`, `and`, `or`, `!`, parentheses and `Exists`; also `Choose` |
| Items | `Include`, `Update` and `Remove` of `ProjectReference`, `PackageReference`, `PackageVersion` and `GlobalPackageReference`, with `Version` and `VersionOverride` as attribute or element |

Everything else gives the value "unknown", which spreads: a text with an unknown part is unknown, and a condition can be true, false or unknown. A property set under an unknown condition is unknown afterwards. An item under one is kept and marked as conditional. For several target frameworks, items are evaluated once per framework; what does not apply to all of them is marked as conditional as well.

Rejected: calling `dotnet msbuild -getProperty`, which is slow, needs the SDK and can run code from a folder that was only opened. Also rejected: searching for tags without evaluating them, which would be wrong for fex itself.

Tried on 2026-12-30 with 23 solutions on this computer, and compared with the answers of `dotnet msbuild`. Of 170 projects with 711 packages and 197 used projects, no framework, kind, package, version or used project was unknown or different. MSBuild itself refused 4 more projects.

### 2. The kind of a project

The first match counts: `IsTestProject` is true or `Microsoft.NET.Test.Sdk` is used: tests. SDK `Microsoft.NET.Sdk.Web`: web. `OutputType` is `WinExe`: app. `Exe`: console. Otherwise library. Tests come first, because test projects are often programs. SDKs with a default of their own are respected: `Microsoft.NET.Sdk.Worker` is console, `Microsoft.NET.Sdk.BlazorWebAssembly` web and `MSTest.Sdk` tests. With any other SDK and no `OutputType`, the kind is unknown. Project types without this structure, such as `.sqlproj`, are shown by name only.

### 3. Only files beside the solution

- Paths from a solution or project are checked before Windows is asked about them, because merely looking for a file on another computer sends it the user's sign-in data. The checks of `RelativeReference` are used for this.
- `RelativeReference` moves to `Fex.Previews.Abstractions`, where `docs/preview-plugins.md` already promises it to plugins. It gets a second entry for plain paths, because `%20` and `#` have no special meaning in a solution: a folder can be named `C#`.
- `DTD`s are refused. A file above 4 MB, imports nested more than 32 deep, and more than 5,000 projects give an error for that file instead of endless work.

A copy of the checks in the core was rejected: it would have to be kept safe twice.

### 4. Finding, reading and watching

- `SolutionFinder` looks upwards on the `DeviceThreads` of the folder. The upper end is the root found by `GitFolders`, or the root of the drive or share.
- Reading runs there too, with each shared file read once per solution. The result is one immutable `Solution`, so a window never shows half of an update.
- One `FileSystemWatcher` on the folder of the solution, with everything below it. It filters by the paths that were read, plus new `.slnx`, `Directory.*` and `global.json` files, and merges changes for 150 ms. As with `RepositoryWatcher`, watching deeper folders separately would keep Windows from renaming the root. Files outside this folder are only read again with F5.
- Each window reads for itself, with a plain class instead of an actor. Actors are worth it for repositories because commands must run one after the other. Here nothing is changed, and a cancelled read has no effect.

### 5. A pane for the views of a folder

- A `FolderPane` in the slice `Windows` has the row Solution, History, Changes and below it either `SolutionPane` or the content of `RepositoryPane`, which loses its own row. It belongs there because the window decides what is shown for the selection.
- Buttons appear for what exists. Solution comes first, as in the mockup the user approved.
- `AppSettings` gets `PrefersSolution`. It is set when the user clicks a view, never when the app falls back to another one. `RepositoryView` keeps its meaning.
- A solution is usually found before git has answered. Until both are known, the pane shows no view instead of switching from one to the other. If git takes longer than 300 ms, the solution is shown, and only the buttons are added later. If the user prefers the views of a repository and the folder lies in one, the pane waits up to 3 seconds instead: starting git often takes longer than 300 ms, and the solution would then stay in place of the view that was used last.

Making Solution a third value of `RepositoryView` was rejected: in a repository without a solution, it would no longer be known whether History or Changes was used last.

### 6. The tree

- A flat list like that of `NavigationPane`, with one row per visible node. Children are created when a node is unfolded, so projects that use each other are no problem.
- Row: arrow, icon, name, and on the right the .NET version and the kind. For packages the version, for groups the number.
- In a narrow pane, the kind is left out first and then the version, so that something of the name can be read. The icon still shows the kind, and the tooltip and the box below the tree have the version.
- Solution folders start unfolded and projects folded. What is unfolded, the scroll position and the chosen solution are kept per solution while the app runs, like a `RepositoryDraft`.
- A search unfolds only for its result and does not change what is remembered.
- The box below the tree belongs to the project whose folder contains the open folder, the deepest if there are several. It shows the kind, full framework and "Used by". What the project uses is in the tree and is not repeated.
- Choosing a project opens its folder with nothing selected. Selecting the project file was rejected: the pane would then show its preview instead of the tree.
- The solution stays the same while the open folder lies in the folder of one of its projects. Otherwise a click in the tree could replace the tree.

## Risks / Trade-offs

- [A value is wrong because the SDK or a package would change it] → Accepted for rare cases. A test compares fex's own solution, and one written with every supported feature, with the answers of `dotnet msbuild`.
- [Too much is unknown in real solutions] → Task 1.1 tries it with real solutions before the UI is built, and stops for a decision if more than one in ten projects has an unknown framework.
- [Many changes below the solution folder, for example during a build] → `bin` and `obj` are filtered by path without touching the disk. If the buffer overflows, everything is read again once.
- [The search upwards finds an unrelated solution in a parent folder outside of repositories] → Accepted. The row of the solution shows its name, and its tooltip the path.
- [`RepositoryPane` changes its structure] → Its tests stay and are only adjusted in how they reach the buttons.

## Migration Plan

An existing settings file has no `PrefersSolution`. It is then false, so that nobody loses the view they are used to.
