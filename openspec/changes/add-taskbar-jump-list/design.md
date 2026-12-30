# Design

## Context

Quick access pins lie in `AppSettings.Pins`. `SettingsStore` raises `PinsChanged` on the thread that made the change. `Program.Main` accepts a folder as its only argument, and `SingleInstance` hands it to a running fex, which opens a window. So an entry of the Jump List only has to start `fex.exe` with a path.

Windows builds a Jump List from `ICustomDestinationList`. Its documentation sets these limits:

- By default 10 entries are shown. `BeginList` returns the number. More can be added but are not shown.
- `BeginList` also returns what the user has removed since the last successful commit. Adding such an entry again in the same update makes `AppendCategory` fail for the whole group. After a commit without such a failure, Windows forgets the removals.
- Privacy settings or a group policy can refuse custom groups with `E_ACCESSDENIED`. The app should still commit.
- The app cannot read or change the "Pinned" group.

## Goals / Non-Goals

**Goals:**

- One list of pins to maintain: Quick access decides content and order.
- No effect on the start time or the responsiveness of the windows.
- A problem with the Jump List never disturbs the user.

**Non-Goals:**

- Recent folders, commands, and a choice for each pin.
- Showing more entries than Windows allows.

## Decisions

### 1. Use the app ID that Velopack gives the process

A Jump List belongs to an Application User Model ID. It has to be the one of the taskbar button. Velopack documents that it sets one for the process, `velopack.fex` by default, and offers it as `IVelopackLocator.AppUserModelId`. fex passes that value to `SetAppID` instead of repeating the text. A copy that is not installed has no such ID. It sets none, and Windows then uses the ID it derives from the program, for the button as well as for the list.

The documentation does not show that the button, the Start menu entry and an icon pinned to the taskbar all use this ID. Velopack's code takes the ID of the process from the manifest of the package. The user decided to build first and to do the trial of task 1.1 later.

*Alternative:* an ID of our own with `SetAppUserModelId`. It could separate taskbar icons that users have already pinned from the running app, so it is only the fallback if the trial fails.

### 2. A slice named `JumpList`

- `Fex.Core/JumpList`: the interface `IJumpList`, and the logic that decides from pins, removals, hidden folders and the option what is shown. It has no Windows code, so tests need no taskbar.
- `Fex.Windows/JumpList`: the implementation with source-generated COM interfaces, like those in `Interop/Types.cs`. This works with Native AOT.
- `Fex.App/JumpList`: the setup container, which connects both to `SettingsStore`.

Every copy without a test profile registers `IJumpList`. Unlike Windows+E, this changes only the icon of the copy itself, so it needs no installed one. Without it nothing listens to the pins.

### 3. Write the whole list on every change

fex writes the list one second after the first window is shown, so that it does not slow down the start, after `PinsChanged`, and when the option changes. Each update runs these steps:

1. `BeginList`, which returns the number of entries and the removals.
2. Remember removals that are still pinned as hidden folders (decision 4).
3. Append the pins without the hidden ones, up to that number. With no folders or the option off, append nothing.
4. `CommitList`, also if Windows refused the group.

Turning the option off uses the same path instead of `DeleteList`, so that no removal is lost.

The updates run one after another on a single-threaded apartment of their own, never on the UI thread. They are not merged: unpinning and pinning a folder again has to reach Windows as two updates, because an entry cannot return in the update that reports its removal.

### 4. Remember hidden folders in the settings

Windows forgets removals after a commit, so fex has to remember them. `AppSettings` gets `JumpListHidden`, a list of paths. Unpinning a folder removes it from this list in the same step, which is how the user brings a folder back. Moving a pin does not.

*Alternative:* unpin the folder in fex as well. Rejected, because "Remove from this list" says nothing about fex, and the user would lose a pin without seeing it.

### 5. Entries are shell links

Each entry is an `IShellLink` to the running `fex.exe` with the path as argument:

- **Title:** the name that Quick access shows. Set as `PKEY_Title`.
- **Tooltip:** the full path, which tells folders of the same name apart. Of a path with more than 259 characters only the end is shown, to stay within the length Windows is known to show.
- **Icon:** the normal folder icon of Windows. Icons of the folders themselves would mean reading `desktop.ini`, which can block on a network share.
- **Argument:** quoted. A backslash at the end is doubled, because `"D:\"` would otherwise reach fex as `D:"`.

fex does not check whether a folder exists. An entry for a missing folder opens a window with the usual error.

*Alternative:* `IShellItem` entries. Rejected, because Windows only accepts them for registered file types, and they would open in Explorer.

### 6. The option

`AppSettings` gets `ShowJumpList`, on by default. The settings page shows it as "Quick access in the taskbar menu" below "Windows". With a test profile it is disabled, with a note.

### 7. Failures are silent

If an update fails, fex calls `AbortList` and keeps running. The previous Jump List stays, and the next change or start tries again. No message is shown, because the user has not asked for anything at that moment.

### 8. Uninstalling

The uninstall hook calls `DeleteList` with the app ID, next to returning Windows+E. An error in one must not prevent the other.

### 9. Ending

When fex ends, it waits up to one second for updates that are still running, because the list is also used while fex is closed.

## Risks / Trade-offs

- **The app ID does not match the taskbar button** → the trial comes first, and work stops for a decision if it fails.
- **Pinned folders become visible to people who see the screen** → the option turns this off, and the user can remove single entries in Windows.
- **Nothing removes the Jump List of a copy that was never installed** → turning the option off empties it.
- **The default pins take up to 4 of the 10 entries** → the user can reorder or unpin them. A choice for each pin could follow later.
- **A removed entry is only noticed at the next update** → it stays invisible meanwhile, because Windows hides it itself.

## Migration Plan

Old settings files lack both entries and get the defaults. The first start after the update writes the list. An older version ignores the new entries and leaves the last list in place, whose entries still work.

## Open Questions

None that change what gets built, unless the trial in task 1.1 fails.
