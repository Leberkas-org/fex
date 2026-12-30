# Design

## Context

- `AppServices` is used in nine files of the app. Its constructor also contains the order of creation, and `Dispose` the order of ending.
- `WindowManager` and `SessionStore` need each other, and so do `Updates` and both of them, through events.
- fex is published as Native AOT, and warnings are errors. The start has a limit of 500 ms (`docs/performance.md`).
- `Servus.Core` was renamed: the current packages are `Servus` 0.35.1 and `Servus.Akka` 0.4.0, which needs `Servus`.
- `brim` already uses the same layout: tests as siblings, slices inside the projects.

Tried on 2026-12-30 with a small program published as Native AOT, with Akka 1.6.0-rc.1, 8 starts each:

| | Akka only | With Servus and Servus.Akka |
|---|---|---|
| First answer of an actor after the process started | 17-19 ms | 24-32 ms |
| Size | 6.4 MB | 8.8 MB |

`Register<TActor>()` of Servus.Akka failed there at first, with "A suitable constructor could not be located". `TActor` lacks `[DynamicallyAccessedMembers]`, so the compiler removes the constructor. With `[DynamicDependency]` in the program it works.

## Goals / Non-Goals

**Goals:**
- What belongs to a feature is found under one name in every project.
- A new feature is added with its own container, without touching a central class.
- The tests build the app with the same containers as the real program.

**Non-Goals:**
- A service locator: only the start itself asks the service provider for something.
- Dependency injection for controls that a window creates for itself.

## Decisions

### 1. Slices

| Slice | App | Core | Windows |
|---|---|---|---|
| `Files` | list, columns, selection, command bar, file commands, images | reading and sorting folders, file operations and their contracts | file operations, clipboard and dragging, icons, type names |
| `ContextMenu` | - | contract of the menu | menu and its threads |
| `Navigation` | address bar, navigation pane | locations, drives, pinned folders | known folders |
| `Tabs` | tab strip, dragging tabs, view model | actors of a tab | - |
| `Windows` | explorer window, window manager, shortcuts, dialogs, session | - | - |
| `Sessions` | - | session and its store | - |
| `Git` | as today | as today | - |
| `Previews` | preview pane, code and document views | as today | - |
| `Programs` | search for programs | contracts for VS Code, consoles and opening files | VS Code, terminal, environment, opening files |
| `Settings` | settings page | settings and their store | Windows+E |
| `Updates` | updates, Velopack, running work | - | - |
| `Appearance` | palette, shared controls | - | - |
| `Startup` | host, profile, single instance, error guard | - | - |

- `Program` and `App` stay at the root of the app, and `Interop` stays in `Fex.Windows`: the declarations are shared by several slices.
- `ShellContracts.cs` is divided among the slices. The preview projects are slices already and stay as they are.
- Folders such as `Services`, `Shared`, `Helpers` or `Common` are not used any more. What two slices need lies in the one it belongs to.
- Tests lie in the slice they test. Tests that cross slices stay at the root of their project, with the stand-ins.

One project per feature was rejected: the compiler could no longer keep UI and Windows code out of the core.

### 2. Tests beside the projects

The build settings of `tests` move into `src/Directory.Build.props` and apply to projects whose name ends with `.Tests`. The folders keep their depth, so most relative paths stay right. Files are moved with `git mv`, and moves are committed without other changes, so that Git follows their history.

### 3. The start

Order in `Program.Main`:

1. Velopack, as today, because setup and uninstalling start the app and expect it to end at once.
2. The check for a running instance. A second start must not create a host.
3. The host, built with the `AppBuilder` of Servus from an *empty* `HostApplicationBuilder`. It reads no files, environment variables or arguments, and has no loggers, none of which fex uses.
4. The host starts on another thread, while the main thread, which has to be a single-threaded apartment, starts Avalonia. `App` waits for the host before it opens the first window.
5. After the UI has ended, the host is stopped, and only then an update is installed.

- `AppRunner` does not give access to the host. The function that creates it is ours, so it keeps the reference.
- `OnApplicationStarted` and its siblings only work for web apps and are not used.
- `AppBuilder` exists in Avalonia as well. The host is built in `Startup`, so that no file needs both.
- What belongs to the UI thread is only created there. No hosted service may ask for it.

### 4. One container per slice

Each slice of the app has a container, such as `GitSetup`, that implements `IServiceSetupContainer` and also registers the parts from the core and from Windows. The core does not refer to Servus, because this would bring ASP.NET Core along.

- `ShellServices` disappears. The interfaces are registered one by one.
- Tests start the same containers and add one of their own at the end. The last registration counts, so it replaces what tests replace today.
- Registrations use constructors known to the compiler, or functions. No assembly is searched.

### 5. Windows without `AppServices`

`WindowManager` creates windows with a function from the container. `ExplorerWindow` gets one object per slice instead of every single service, and passes each part only what that part uses. The circle of `WindowManager` and `SessionStore` is broken with a function that is first called when the session is saved.

The events between slices (last window closed, restart for an update, Windows is ending) are connected in one place in `Startup`.

### 6. Actors

- The system is created in a container derived from `ActorSystemSetupContainer`, with the same log level as today.
- The two actors that live as long as the app, for file operations and for repositories, are registered with `WithResolvableActors`. Both get `[DynamicDependency]`, with a comment that it can go once Servus.Akka has the attribute.
- Actors of a tab, a preview or a single repository are still created with `Props.Create`. They get arguments that only exist at that moment, and the compiler checks this form.

### 7. Ending

The container disposes in reverse order of creation, which would depend on what happened to be used first. The order matters: updates, session, pictures, clones, actor system, settings. It stays explicit in `Startup`, and a test covers it. Disposing something twice does no harm.

### 8. Rules for later

The rules of decisions 1 and 2 are written into `context` in `openspec/config.yaml`, as in `brim`. `ProjectDependencyTests` is extended to the app, so that a new dependency is a conscious decision.

## Risks / Trade-offs

- [The start gets slower] → The host starts beside Avalonia. The start is measured before and after on the same day. If the median grows by more than 20 ms, stop and decide.
- [Something works in tests, but not as Native AOT, as `Register<TActor>` did] → The published program is checked on the invisible desktop: windows, a file operation, Git, a preview, and a second start.
- [A mistake in a container only shows when a service is asked for] → A test creates every registered service.
- [The host or Akka reacts to Windows ending, and the session is lost] → The check for signing out is run with the new build.
- [Publishing puts `aspnetcorev2_inprocess.dll` next to `fex.exe`] → It is left out of the output, and the program is checked without it.
- [Akka 1.6 is a release candidate, and Servus.Akka was built for 1.5] → The versions of `Akka.Hosting` and `Akka.Streams` are fixed to that of `Akka`.
- [Moving files collides with the two open changes] → Their code is finished, and only trials with the user are left. Their documents keep the old names.

## Migration Plan

Three commits, each with all tests passing: tests beside the projects, slices, the new start. Each can be reverted on its own, the latest first. The type `refactor` does not trigger a release.
