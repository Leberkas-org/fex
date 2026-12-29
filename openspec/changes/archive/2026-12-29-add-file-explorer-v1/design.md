# Design

## Context

The repository is empty, so this design sets the initial architecture. See `proposal.md` for motivation and `specs/` for behavior.

Constraints and findings from documentation, package metadata and the spikes recorded in `docs/spikes/`:

- The app is published with Native AOT, which cannot load .NET plugin assemblies at runtime.
- Akka.NET `1.6.0-rc.1` targets `net10.0`. Its Native AOT documentation covers local actor systems, routers, stash and timers. The package turns off dynamic type loading automatically for AOT builds.
- Avalonia 12 supports Native AOT when compiled bindings are used.
- Avalonia's `TreeDataGrid` requires an Avalonia Pro license.

## Goals / Non-Goals

**Goals:**

- Keep the UI thread free of disk, network and shell work.
- Keep Windows integration, app logic and UI separable and testable.
- Allow external preview plugins later without changing the app's preview code.

**Non-Goals:**

- A cross-platform abstraction over Windows features.
- Designing the external plugin protocol. The direction discussed is Protobuf over a named pipe, with Akka.Streams inside the proxy plugin only.
- Akka.Hosting, Remote, Cluster, Persistence or Streams in this version.

### Performance targets

The user confirmed these targets on 2026-12-29. The measurements and the reference machine are in `docs/performance.md`.

| Measure | Target |
|---|---|
| Start to first usable window | under 500 ms |
| First items of a 100,000-file folder on a local SSD | under 100 ms |
| Longest UI thread stall while loading or scrolling | under 50 ms |

## Decisions

### 1. Project structure

| Project | Responsibility |
|---|---|
| `Fex.App` | Avalonia executable: windows, tabs, controls, view models, startup |
| `Fex.Core` | Locations, folder model, actors, undo journal, settings; no Avalonia or Windows interop |
| `Fex.Windows` | Shell and Win32 interop behind interfaces declared in `Fex.Core` |
| `Fex.Previews.Abstractions` | Preview plugin contract; no dependencies |
| `Fex.Previews.BuiltIn` | Text and image plugins |

The contract has its own project so a later proxy plugin, or a plugin SDK, can reference it alone. Merging `Fex.Windows` into `Fex.Core` was considered, but it would make core tests depend on the real shell.

### 2. One process for all windows

All windows share one process and one UI thread. Moving a tab transfers its view model to another window and rebuilds only the view, which preserves history, selection and running work.

A named mutex and named pipe, both scoped to the user session, forward later launches to the running instance. One process per window was rejected because moving a tab would require serializing its live state.

### 3. Actors coordinate, view models display

Actors are used where there is lifecycle, cancellation or supervision:

- **Tab actor**, one per tab: current location and load generation; owns the loader and watcher.
- **Folder loader**: reads a folder and emits batches.
- **Folder watcher**: merges change notifications and requests a re-read when they overflow.
- **Operations actor**: starts shell operations, tracks them and maintains the undo journal.
- **Preview coordinator**, one per window: debounce, plugin choice, timeout and discarding late results.

There is no actor per file. Actors never touch Avalonia objects. They publish immutable messages through an interface that posts to Avalonia's UI thread. This avoids a custom Akka dispatcher, which would add configuration-based type loading to an AOT build.

Every load has a generation number. The view model ignores batches from older generations, so items from a previous folder cannot appear.

Plain tasks and channels were considered and would work. Akka is preferred for supervision and explicit lifecycles, and because the later plugin proxy benefits from both. View models talk to a small tab and preview service interface, so Akka stays replaceable. Task 1.6 measured about 10 MB of memory, 3.6 MB of file size and no measurable start time, and the user confirmed keeping Akka on 2026-12-29.

### 4. Locations are a type, not strings

A closed `Location` hierarchy covers file system paths, This PC and Quick access. Later virtual locations can be added as new cases backed by shell item IDs. Raw path strings were rejected because they would spread assumptions that are hard to remove later.

### 5. Folder loading in stages

1. Enumerate names, attributes, sizes and dates with .NET's `FileSystemEnumerable`, which reads them without opening each file.
2. Send a small first batch immediately, then larger batches.
3. Sort and filter off the UI thread and publish the result as a snapshot of indexes.
4. Request icons and thumbnails only for visible rows, plus a small margin. Cache ordinary icons by extension, and per file for types such as `.exe`, `.lnk` and `.ico`.

Name sorting uses Windows' `StrCmpLogicalW` so the order matches Explorer. Blocking calls run on dedicated threads with a limit per network host, so an unresponsive share cannot exhaust the thread pool.

### 6. Own virtualized file list

One custom Avalonia control draws all views over the same item snapshot and selection model, with an interchangeable layout per view. It creates visuals only for visible items.

`TreeDataGrid` was rejected because of its license and because it does not cover icon views. Combining several stock controls was rejected because selection, dragging and renaming would need to be implemented for each one.

The control must provide its own UI Automation peers, since it does not inherit them from a stock list.

### 7. Shell interop with source-generated COM

COM interfaces use .NET's source-generated COM support, which works with AOT. Runtime-generated interop does not.

- **File operations:** `IFileOperation`, with each operation on its own STA thread so its dialogs do not block the app.
- **Right-click menu:** `IContextMenu`, `IContextMenu2` and `IContextMenu3`, with window messages forwarded so submenus are filled and drawn. Shared verbs such as rename and delete are intercepted and routed to the app's own commands. All calls to the extensions run on one thread that stays for the life of the app, each with a limit of 2 seconds for the caller. Only the finished menu is shown on the UI thread, so focus works as usual. Windows offers all entries in a single call, so a menu without just the slow program is not possible; the app shows its own short menu instead.
- **Clipboard and dragging out:** a shell data object, so other programs receive the formats Explorer would provide. Avalonia's own drag and drop is the fallback for dragging in.
- **Icons and thumbnails:** shell image APIs on dedicated threads.

### 8. The app keeps its own undo journal

As far as we know, Windows has no public API for triggering Explorer's undo. The operations actor therefore records what each operation actually did, using `IFileOperation` progress notifications, including the resulting Recycle Bin item. Undo runs the inverse through `IFileOperation`. A deleted file is restored by moving the reported Recycle Bin path back; looking up the Recycle Bin's own entry works too but took over 2 seconds in the spike.

Before undoing, the app checks that the affected items still match the journal. The journal lives in memory and ends with the session.

### 9. Tab dragging uses pointer tracking

Tab dragging captures the pointer and compares screen coordinates with the tab strips of all windows, using physical pixels to handle mixed scaling. System drag and drop was rejected for tabs: it does not let a real window follow the pointer, and other programs could receive the drop.

### 10. Preview plugins behave as if they were remote

The contract follows these rules so that one internal plugin can later act as a proxy for external ones:

- A **descriptor** contains identifier, name, supported extensions and priority.
- A **request** contains the file path, pane size in pixels, scaling and theme.
- A **result** is one of: text, image, table, properties, not supported, or failed with a message.
- Calls are asynchronous and cancellable. Requests and results are immutable and contain no Avalonia types, streams or callbacks.
- Images are returned as pixel buffers with width, height, stride and format.
- A **registry** publishes additions and removals. A source can register many descriptors, so a proxy can register one per external plugin.

A test-only plugin wrapper serializes every request and result. Running the built-in plugins through it proves that the contract does not depend on a shared process.

Built-in plugins are registered in code, without assembly scanning. Letting plugins return Avalonia controls was rejected because a proxy could not forward them.

The app cannot forcibly stop an internal plugin that ignores cancellation. The coordinator stops waiting, discards the result, and limits how many abandoned calls a plugin may have before it is disabled for the session.

### 11. Settings

Settings, Quick access pins and folder views are stored as JSON under `%LOCALAPPDATA%\fex`, using source-generated serialization. Files are written to a temporary file and then swapped in. Unreadable files are kept as a backup and replaced by defaults.

### 12. Quick access is the app's own list

The app does not read or change Windows Explorer's pins. The defaults are the user's profile folder, Downloads, Desktop and Screenshots, looked up as Windows known folders so that moved folders are found and missing ones are skipped. They apply only while no pins are saved. There is no migration from the earlier defaults, because the app has not been released; the developer's saved list is reset by hand.

**Menu:** Windows adds its own entry, `pintohome`, which pins to Explorer and takes its label from Explorer's list. The app removes that entry from the menu and inserts its own, labelled from the app's pins. Only relabelling or intercepting the Windows entry was rejected: it depends on Windows offering the entry, and folder backgrounds may not have it.

**Dragging:** dropping folders on the Quick access section only ever pins. The drop reports the link effect, or no effect if the source does not allow links, and never a move, because a source may delete the originals after a move. Explorer instead moves or copies into a pin when the drop lands on it. This was rejected because a drop a few pixels off would move a real folder. Dragging pins within the pane is left out; dropping a pinned folder again changes its position.

## Risks / Trade-offs

- [Akka.NET 1.6 is a release candidate] → Pin the version, use only the core package, keep it behind service interfaces, and update when 1.6 is final.
- [Shell integration may not work under AOT] → Prove each part in AOT-published spikes before building on it (task group 1).
- [Third-party menu extensions run inside the app and can crash or hang it] → Keep the extensions away from the start of the app: one second after it, a background thread builds menus nobody sees, because the first one takes several times as long as later ones. An extension that crashes there would do so at every start. One that hangs only blocks the thread for menus, not the app. If the spike shows this is a real problem, move menu hosting to a helper process.
- [Closely matching Explorer's look is open-ended, and Windows changes over time] → Compare against reference screenshots from one recorded Windows build and agree on the result per area.
- [A custom file list is a large piece of work] → Build details view first and add layouts one at a time over the shared model.
- [Mistakes can destroy user data] → Use `IFileOperation` for every change, never custom copy or delete code, and run integration tests only in temporary folders.
- [Change notifications are unreliable on some network shares] → Re-read on overflow and always offer F5.

## Migration Plan

There is no existing version to migrate from. The app does not register itself as a replacement for Explorer, so removing it leaves Windows unchanged apart from its settings folder.
