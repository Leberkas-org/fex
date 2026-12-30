# solution-overview Specification

## Purpose

Defines how the app finds the .NET solution of a folder and shows its projects, their dependencies and .NET versions, so that a project can be understood without an IDE and without running anything from it.

## Requirements

### Requirement: Find the solution
The system SHALL find the nearest `.slnx` file in the open folder or a folder above it, without delaying the display of the folder. Inside a git repository it SHALL NOT look above the root of the repository.

#### Scenario: Folder of a project
- **WHEN** the user opens a folder below the one with the solution
- **THEN** the view Solution is offered and shows that solution

#### Scenario: Outside a repository
- **WHEN** the open folder has a solution but is not inside a git repository, or git is not installed
- **THEN** the view Solution is offered without History and Changes

#### Scenario: No solution
- **WHEN** neither the open folder nor a searched folder above it has a `.slnx` file
- **THEN** the view Solution is not offered

#### Scenario: Solution above the repository
- **WHEN** only a folder above the root of the repository has a solution
- **THEN** the view Solution is not offered

### Requirement: Choose between solutions
If several solutions are found in the open folder and the folders above it, the system SHALL let the user choose one of them in the view.

#### Scenario: Two solutions in one folder
- **WHEN** the nearest folder has two `.slnx` files
- **THEN** the first by name is shown and the other one can be chosen

#### Scenario: Open a project from the tree
- **WHEN** the user opens a project from the tree, and its folder has a solution of its own
- **THEN** the view keeps showing the solution in which the user clicked

### Requirement: Show the projects
The view SHALL show the solution folders and projects of the solution as a tree, sorted by name, with the kind of each project: app, console, web, library or tests.

#### Scenario: Nested solution folders
- **WHEN** the solution has a folder inside another one
- **THEN** both can be unfolded and folded, and each shows how many projects it contains

#### Scenario: Missing project
- **WHEN** the solution names a project file that does not exist
- **THEN** the project is shown as missing and all others are shown as usual

#### Scenario: Damaged project
- **WHEN** a project file cannot be read
- **THEN** the project is marked, the reason can be seen, and all others are shown as usual

#### Scenario: Damaged solution
- **WHEN** the `.slnx` file cannot be read
- **THEN** the view states the reason, and the other views stay usable

### Requirement: Show dependencies
A project SHALL unfold into the projects and the packages that it names directly, each with their number. Packages SHALL show their version.

#### Scenario: Follow a dependency
- **WHEN** the user unfolds a project that is listed as used by another one
- **THEN** the projects and packages that it uses itself are shown

#### Scenario: Central versions
- **WHEN** the version of a package is set in `Directory.Packages.props`
- **THEN** that version is shown

#### Scenario: Dependency from shared settings
- **WHEN** a package is added to a project by `Directory.Build.props`
- **THEN** it is shown among the packages of that project

#### Scenario: No dependencies
- **WHEN** a project uses neither projects nor packages
- **THEN** it cannot be unfolded

#### Scenario: Projects that use each other
- **WHEN** two projects name each other
- **THEN** both can be unfolded step by step and the app stays usable

### Requirement: Show .NET versions
Each project SHALL show the .NET version it is built for, and the solution SHALL show the version of the .NET SDK that `global.json` asks for.

#### Scenario: Version from shared settings
- **WHEN** a project does not name a target framework, but `Directory.Build.props` does
- **THEN** the project shows the version from there

#### Scenario: Several versions
- **WHEN** a project is built for `net8.0` and `net10.0`
- **THEN** both are shown

#### Scenario: Windows version
- **WHEN** a project is built for `net10.0-windows10.0.22000.0`
- **THEN** the tree shows `net10.0-windows` and the box below it shows the whole name

#### Scenario: No global.json
- **WHEN** there is no `global.json`, or it names no SDK version
- **THEN** no SDK version is shown

### Requirement: Unknown instead of wrong
The system SHALL show a value as unknown if it depends on something that the app cannot evaluate.

#### Scenario: Framework behind an unknown condition
- **WHEN** the target framework depends on a condition that the app cannot evaluate
- **THEN** the version is shown as unknown

#### Scenario: Package behind an unknown condition
- **WHEN** a package is only used under a condition that the app cannot evaluate
- **THEN** the package is shown and marked as conditional

#### Scenario: Condition that does not apply
- **WHEN** a package is only used under a condition that the app can evaluate and that is not met
- **THEN** the package is not shown

### Requirement: Search
The view SHALL offer a search that keeps only projects whose name, or the name of a package they use directly, contains the text.

#### Scenario: Search for a package
- **WHEN** the user enters the name of a package
- **THEN** every project that uses it is shown, unfolded, with the matching packages

#### Scenario: Nothing found
- **WHEN** neither a project nor a package matches
- **THEN** the view says so

#### Scenario: Clear the search
- **WHEN** the user clears the text
- **THEN** the tree is unfolded as it was before the search

### Requirement: Open a project
Choosing a project in the tree SHALL open its folder in the active tab. The project that contains the open folder SHALL be marked, and its full target framework and the projects of the solution that use it SHALL be shown.

#### Scenario: Click a project
- **WHEN** the user clicks the name of a project
- **THEN** the active tab shows its folder, the tree stays as it is, and Back returns to the previous folder

#### Scenario: Only unfold
- **WHEN** the user clicks the arrow of a project
- **THEN** it unfolds and the open folder does not change

#### Scenario: Folder inside a project
- **WHEN** the user opens a folder below that of a project in the file list
- **THEN** that project is marked and its details are shown

#### Scenario: Follow who uses it
- **WHEN** the user chooses a project under "Used by"
- **THEN** its folder is opened and it is marked in the tree

#### Scenario: Outside of all projects
- **WHEN** the open folder belongs to no project
- **THEN** no project is marked and no details are shown

### Requirement: Reading a solution runs nothing
Showing a solution SHALL NOT start a program, run code from the solution, change a file, or contact the internet or a computer other than the one holding the solution.

#### Scenario: Harmful project
- **WHEN** a project file contains a task or an expression that would run code when it is built or loaded
- **THEN** showing the solution does not run it

#### Scenario: Path to another computer
- **WHEN** a solution or project refers to a network path, an absolute path, or through a link in the file system
- **THEN** nothing is read from there, and the project is shown without its details

#### Scenario: Without the SDK
- **WHEN** the .NET SDK is not installed
- **THEN** the solution is shown as usual

### Requirement: Stay current
The system SHALL update the view when the solution or a file in its folder that was read for it changes, and SHALL read everything again when the user refreshes.

#### Scenario: Package added elsewhere
- **WHEN** another program adds a package to a project while the solution is shown
- **THEN** the package appears without a manual refresh, and the tree stays unfolded and scrolled as it was

#### Scenario: Shared settings above the solution
- **WHEN** a `Directory.Build.props` above the folder of the solution changes and the user presses F5
- **THEN** the new values are shown

#### Scenario: Rename the folder
- **WHEN** the solution is shown in one tab and the user renames its folder from another
- **THEN** the rename succeeds

### Requirement: Solutions do not slow the app
Reading a solution SHALL NOT block windows or delay the file list, and nothing SHALL be read while the pane is hidden.

#### Scenario: Large solution
- **WHEN** the user opens a solution with 300 projects
- **THEN** the window answers all the time and the tree can be scrolled as soon as it appears

#### Scenario: Hidden pane
- **WHEN** the preview pane is hidden
- **THEN** no solution is searched or read

#### Scenario: Late result
- **WHEN** the user moves to another solution while one is being read
- **THEN** only the new one is shown

### Requirement: Accessible tree
The view SHALL be usable with the keyboard and with screen readers.

#### Scenario: Keyboard
- **WHEN** the tree has focus
- **THEN** the up and down arrow keys move, the right and left ones unfold and fold, and Enter opens a project

#### Scenario: Screen reader
- **WHEN** a project has focus
- **THEN** its name, kind, .NET version, level and whether it is unfolded are available to assistive technology
