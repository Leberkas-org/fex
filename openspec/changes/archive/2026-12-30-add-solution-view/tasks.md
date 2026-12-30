# Tasks

Finish `restructure-into-slices` first. Tests run headless or on an invisible desktop.

## 1. Reading projects

- [x] 1.1 Try the evaluation of design decision 1 in a throwaway program with fex and at least three other real solutions on this computer; verify frameworks and packages against `dotnet msbuild -getProperty` and `-getItem`, record the share of unknown values in `design.md`, and stop for a decision if more than one in ten projects has an unknown framework
- [x] 1.2 Move `RelativeReference` to `Fex.Previews.Abstractions` and add the entry for plain paths; verify its existing tests pass unchanged, new ones cover `C#` and `%20` in names, network paths, devices and links, and `docs/preview-plugins.md` is still right
- [x] 1.3 Add the evaluation of properties, functions, conditions, imports and items to the slice `Solutions` of the core; verify tests cover every row of the table in design decision 1, unknown values, several frameworks, and imports in a circle
- [x] 1.4 Read a project into its kind, frameworks, used projects and packages with versions; verify tests cover every kind, central versions, overrides, and a damaged, missing and too large file
- [x] 1.5 Read `.slnx` and `global.json` into one immutable solution; verify tests cover nested folders, a damaged file, a document type definition, and that fex's own solution gives the same as `dotnet msbuild`

## 2. Finding and staying current

- [x] 2.1 Add the search for solutions; verify tests cover subfolders, the root of a repository, a worktree, no repository, and two solutions in one folder
- [x] 2.2 Read on the device threads and watch for changes; verify tests cover a changed project and shared file, a build that writes to `obj`, cancelling, a late result, and renaming the folder of a shown solution
- [x] 2.3 Verify with a test that a solution full of network paths, links and code to run causes no access outside of its folder and starts no process

## 3. The pane

- [x] 3.1 Add `FolderPane` with the row of views and move the row out of `RepositoryPane`; verify the existing tests of the pane pass, and new ones cover a solution without a repository, a repository without a solution, both, a refused repository, and git being slow or missing
- [x] 3.2 Remember the view with `PrefersSolution`; verify tests cover both scenarios about the view used last, a restart, a second window, and an old settings file
- [x] 3.3 Search and read solutions only while the pane is visible; verify with a test that nothing is searched while it is hidden, and that showing it starts the search

## 4. The tree

- [x] 4.1 Show the solution, folders, projects, groups and packages with .NET versions and kinds; verify headless tests cover unfolding, a chain of used projects, projects that use each other, unknown and conditional values, missing and damaged projects
- [x] 4.2 Add the search; verify tests cover project names, packages, no result, and that clearing it restores the tree
- [x] 4.3 Open projects from the tree and "Used by", mark the current one and show the box; verify tests cover the arrow, Back, a folder inside a project, a project outside the folder of the solution, and one with a solution of its own
- [x] 4.4 Add the choice between several solutions; verify a test covers choosing one and returning to the folder later
- [x] 4.5 Add keyboard and screen reader support; verify tests cover all keys and that name, kind, version, level and state are reported
- [x] 4.6 Look at screenshots in light, dark and high contrast at the smallest pane size and at normal size; verify names are shortened before versions are, versions give way only where too little of a name would be left, and nothing overlaps
- [x] 4.7 Mention the view in one line of the README; verify nothing else in it changes

## 5. Integration checks

- [x] 5.1 Create a solution with 300 projects with a script, and measure the published app with it; verify the window never stalls for more than 50 ms and the start stays below 500 ms, and record both and the time until the tree appears in `docs/performance.md`
- [x] 5.2 Walk through every scenario of this change with the published app on the invisible desktop; verify results are recorded in `docs/scenarios.md`
