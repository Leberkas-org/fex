# Proposal

## Why

To see which projects a .NET solution has, what they depend on and which .NET version they use, a developer has to open a big IDE today. fex shows a `.slnx` file only as text, although it already shows the repository beside the files and could show the solution in the same place.

## What Changes

- The side pane gets a view "Solution" beside History and Changes. It appears if the open folder belongs to a `.slnx` solution, also outside of Git repositories.
- The view shows the solution folders and projects as a tree, with the kind and .NET version of each project, and the .NET SDK version that the solution asks for.
- A project unfolds into the projects and packages it uses, with package versions. A used project unfolds again.
- A search finds projects by their name or by a package they use.
- Clicking a project opens its folder in the active tab. A box below the tree shows its full target framework and which projects use it.

Out of scope for this change:

- Building, running, testing or changing projects, and updating packages.
- Packages that are only brought along by other packages.
- Source files in the tree. The file list shows them.
- Old `.sln` files, and folders with projects but without a solution.
- A formatted preview of `.slnx` and project files. They are still shown as text.

## Capabilities

### New Capabilities

- `solution-overview`: finding the solution of a folder, showing its projects with their dependencies and .NET versions, and what reading a solution may touch.

### Modified Capabilities

- `git-history`: the pane shows the view Solution beside History and Changes if there is a solution.
- `file-preview`: without a single selected file, the pane shows the solution also outside of a repository.

## Impact

- **Code:** a new slice `Solutions` in `Fex.Core` and `Fex.App`. `ExplorerWindow` and `RepositoryPane` change, because the row with the views no longer belongs to Git alone. `AppSettings` remembers the view.
- **Plugin contract:** `RelativeReference` moves from `Fex.Previews.BuiltIn` to `Fex.Previews.Abstractions`, so that the core can use its checks.
- **Dependencies:** none added. The .NET SDK is not needed.
- **Security:** fex reads project files of unknown origin on its own. It never runs anything from them.
- **Overlap:** `restructure-into-slices` changes how the parts of the app are created and must be finished first.
