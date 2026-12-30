# Design

## Context

See `proposal.md` for motivation and `specs/` for behavior. Facts that shape the approach, checked on 2026-12-30:

- Windows 11 (26300) has the class `{52205fd8-5dfb-447d-801a-d0b52f2e83e1}` with `shell\OpenNewWindow\command`, whose `DelegateExecute` names Explorer's own handler. Nothing overrides it for the current user. That Windows+E uses this class, and that an override works, is **not yet tested** here. Microsoft does not document it.
- A second start of fex hands over to the running one, which opens a new window and may bring it to the front.
- fex ends with its last window, so nothing could listen for keys afterwards.
- Velopack installs to `%LocalAppData%\fex` and runs `current\fex.exe`. The path stays the same across updates. It calls `OnBeforeUninstallFastCallback` before uninstalling, for at most 30 seconds.
- `ExplorerWindow` handles all shortcuts in a tunneling handler, before any control sees the key.
- `SettingsStore` applies changes at once and raises `Changed`, but only knows `settings.json`.

## Goals / Non-Goals

**Goals:**

- No test writes to the real key or changes the developer's Windows+E.
- The start gets no slower: the registry is read only when the page is shown.

**Non-Goals:**

- A general framework for settings, search or categories.
- Restoring another program's assignment that the user has replaced.

## Decisions

### 1. Override the class for the current user

Turning the option on writes below `HKCU\Software\Classes\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\OpenNewWindow\command`:

| Value | Data |
|---|---|
| (Default) | `"<path of the running fex.exe>"` |
| `DelegateExecute` | empty |

The empty value is needed because Windows merges this key with the one for all users, and would otherwise find Explorer's handler there. `DelegateExecute` is written last, so that an interrupted change leaves Explorer in place.

Turning it off deletes `command`, and then each parent up to the class only if it is empty.

Alternatives: `RegisterHotKey` and a keyboard hook both need a running fex. Another tool such as AutoHotkey would have to be installed by every user.

### 2. The registry is the only truth

The state is not stored in `settings.json`, because it could then differ from what Windows does. A service in `Fex.Windows` reads one of three states:

| Key | State |
|---|---|
| No `command` key, or `DelegateExecute` is not empty or missing | Windows |
| Command starts this copy of fex | fex |
| Any other command | other program, with its name |

Paths are compared without case. The page reads the state when it opens and when its window is activated, off the UI thread. The service takes the key to work on as a parameter, as `VsCode` does for reading, so that its tests use a key of their own. `ShellServices` gets it behind an interface, and `TestShell` replaces it.

### 3. Only installed copies

The same condition as for updates decides: installed by Velopack and no test profile. It moves to one place that both use. A build folder can disappear and would leave Windows+E without a target.

### 4. Clean up in the uninstall hook

`Program.Main` registers `OnBeforeUninstallFastCallback`, which turns the option off only if the state is "fex". Errors are swallowed there, because uninstalling must not fail over this.

### 5. The page is a layer in the window, not a tab

The page replaces the content below the title bar while the controls behind it stay alive but hidden, which keeps selection, filter and scroll position without extra code. The preview behind it stays as it is.

A tab was rejected: a tab stands for a location, so history, address bar, session and new tabs would all need rules for it. A separate window was rejected because fex would have to manage one that is not an explorer window.

While the page is open, `ExplorerWindow` lets only commands for tabs, windows, full screen, the page itself and Escape through. This is a list of allowed commands, so that a command added later is blocked by default. Extra mouse buttons and drops are ignored as well.

### 6. Opening the page

F12 is free in fex and in Explorer. The button is an icon named "Settings (F12)" at the right end of the command bar, because a shortcut alone would not be found. It never shows text, so the widths at which other buttons lose theirs change only by its own.

### 7. Contents

Three groups, each option a switch with a short explanation where needed:

- **Windows:** Open fex with Windows+E
- **Files:** File name extensions, Hidden items, Preview pane
- **Git:** Profile pictures (Gravatar), Repositories whose hooks always run

Profile pictures that were never decided on are shown as off. Opening the page does not count as a decision, so the offer in the history stays.

## Risks / Trade-offs

- [The override does not work on this Windows build] → The user decided to build first and try later. If it fails, the option is taken out again; it is one card on the page, one service and the uninstall hook.
- [A Windows update changes the class] → Windows+E would open Explorer again, or stop working until the option is turned off. The page cannot detect this. Accepted.
- [Windows uses the class for more than Windows+E] → The trial checks Explorer's taskbar button, its "new window" entry and opening folders from other programs. Anything that changes is recorded here and decided with the user.
- [Windows+E is pressed while an update is being installed] → As with every start in these seconds, it may fail once. Accepted.
- [A command reaches the hidden files] → The list of allowed commands is covered by a test over all shortcuts.

## Migration Plan

Nothing to migrate, because the option is off by default. An older version of fex that is installed over this one leaves the key in place, and Windows+E keeps opening fex. Its uninstaller would not remove the key; that has to be done by hand.
