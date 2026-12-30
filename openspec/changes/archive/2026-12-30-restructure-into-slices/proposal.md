# Proposal

## Why

The code of one feature is spread over folders named after technical roles (`Services`, `Panes`, `Shell`), its tests live in a separate tree, and one class, `AppServices`, creates and hands out everything. With each feature it gets harder to see what belongs together. Sorting it now, before more features arrive, is cheaper than later.

## What Changes

- Each test project moves next to the project it tests: `src/Fex.Core` and `src/Fex.Core.Tests`. The `tests` folder disappears.
- Inside every project, folders and namespaces become vertical slices, with the same name wherever a slice exists: for example `Git` in the app, in the core and in both test projects.
- The app starts with the `AppBuilder` of Servus. Each slice registers what it needs in a setup container of its own, and `AppServices` is removed.
- The actor system is set up with Servus.Akka.
- The rules for the layout are written down for future changes.

Nothing changes for users. Out of scope:

- Merging the projects. The core stays free of UI and Windows code, which the compiler checks.
- Splitting large classes such as `ExplorerWindow` and `FileListView`, or other rewrites beyond what the new start needs.
- Changes to Servus and Servus.Akka themselves.
- The programs in `spikes`.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

None. The behavior stays the same, so this change sets `skip_specs`.

## Impact

- Almost every file moves and changes its namespace. Branches and stashes from before are hard to merge afterwards.
- New dependencies of the app only: `Servus`, `Servus.Akka`, `Akka.Hosting` and `Akka.Streams`. Servus refers to ASP.NET Core, so building and testing need its shared framework, which is part of the .NET SDK. Users do not need it.
- `fex.exe` grows. In a tiny trial program it was 2.5 MB, and the first answer of an actor came about 9 ms later. For fex itself this is an estimate until it is measured.
- `fex.slnx`, the shared build settings, some paths in tests and `docs`. The commands in the README, the workflows and `scripts` stay as they are.
