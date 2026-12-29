# Design

## Context

See `proposal.md` for motivation and `specs/session-restore/spec.md` for behavior. What shapes the approach today:

- `App.Open` handles both the first start and launches forwarded from a second process. It always opens one window.
- `WindowManager` keeps all windows, the most recently used one first. The app exits when the last one has closed.
- `CloseTab` removes the tab first and then closes the empty window. Closing the window itself reaches `OnClosing` with its tabs still present, and `OnClosed` disposes them.
- `SettingsStore` saves 500 ms after a change through `JsonFile`, which replaces files atomically and keeps a damaged one as a backup.
- `Location.Address` parses back to the same location, including This PC and Quick access.
- A `TabViewModel` starts its actor, and so reading, in its constructor. If the first location fails, or is cancelled, the actor opens This PC instead.

## Goals / Non-Goals

**Goals:**

- Keep the v1 start target of 500 ms to the first usable window.
- Make the rules for remembering and forgetting testable without real windows.

**Non-Goals:**

- Persisting the state of tab actors. Restored tabs are new tabs at a known location.
- Registering with the Windows restart manager.

## Decisions

### 1. A separate session file

The session is stored in `session.json` in the settings folder, using `JsonFile` and source-generated JSON like the other files. It holds the windows from front to back, each with tab addresses, the index of the active tab, position, size and whether it is maximized.

Adding it to `settings.json` was rejected: the session changes with every navigation, and every settings change notifies all windows. A damaged session must not cost the user their settings either.

Addresses that no longer parse are skipped, and a window without tabs is skipped.

### 2. Save a snapshot of everything, shortly after any change

A session store in `Fex.Core` takes a complete snapshot and saves it with the same 500 ms delay as settings. `Fex.App` requests a save when tabs are added, removed, moved, activated or navigated, and when a window is moved, resized, opened or closed.

The snapshot is built on the UI thread when the delay ends, not when the change happens. A tab drag briefly takes a tab out of every window, and this way that state is never saved. The file is written off the UI thread. Repeated changes do not postpone a save that is already due, so continuous changes cannot exceed the 2 seconds in the spec.

Saving only on exit was rejected because it does not cover crashes.

### 3. What closing means

The window manager decides when a window is closing:

| Situation | Effect on the session |
|---|---|
| Window has no tabs left, other windows are open | The window is no longer in it |
| Window has no tabs left and is the only one | It becomes empty |
| Window has tabs, other windows are open | The window is no longer in it |
| Window has tabs and is the only one | It is captured before the tabs are disposed, then frozen |
| Windows is ending the session | It is captured before the first window closes, then frozen |

Frozen means that later changes are ignored, so disposing tabs cannot empty the file. The outstanding save is written before the process exits. A launch that arrives while no window is open, for example while a copy is still finishing, counts as a start: it restores the session and ends the freeze.

Avalonia raises `ShutdownRequested` before it closes the first window, so the app captures and freezes the session there. The spike in `docs/spikes/end-session.md` shows the order of events.

### 4. Restored tabs start on demand

A `TabViewModel` can be created without opening its session. It then knows its location and view, which is enough for the tab strip and the snapshot. It opens the session when it first becomes the active tab of a window. Until then, changed settings only affect what it will start with, and its tab shows the usual folder icon, because asking for the real one would touch the folder.

Tabs opened in the background by the user keep loading at once, as they do now. Starting all restored tabs with limited concurrency was considered, but it still wakes sleeping disks and waits for network shares nobody looks at.

### 5. Restored tabs keep an unreachable location

Opening a tab gets an option to stay at its start location if that fails or is cancelled. The actor then publishes the failure and remains without a current location. Refresh starts the same location again, and up navigates to its parent. The file list shows the error with a retry button that does the same as refresh.

New tabs keep falling back to This PC. Changing this for all tabs was rejected because it would alter v1 behavior that this change does not need to touch.

### 6. Window placement

Position is stored in screen pixels and size in device-independent units, as Avalonia uses them. Both are tracked while the window is in its normal state, so a maximized, minimized or full-screen window remembers the bounds it returns to. A full-screen window comes back in the state it had before.

If the title bar would not be reachable on any connected display, the window moves into the working area of the nearest one and shrinks to fit if needed. The existing remembered size in the settings still applies to new windows.

Windows open from back to front, so the stacking order results by itself. Only the front one takes the focus.

## Risks / Trade-offs

- [Windows closing one by one during shutdown leaves only the last one] → Task 1.1 checks this before anything is built on it, and the freeze is tested separately.
- [Several windows slow down the start] → Only active tabs read folders. The start is measured with three windows. If it misses the target, the front window opens first and the others follow.
- [A folder that crashes the app does so on every start] → Only active tabs are read. Deleting `session.json` starts fresh.
- [The file reveals which folders were open] → It stays in the user's local profile, where `views.json` already stores folder paths.

## Migration Plan

Without a session file the app starts as it does today. An older version ignores the file, so no rollback step is needed.
