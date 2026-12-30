# Proposal

## Why

Windows+E always opens Windows Explorer, so users who prefer fex have to find it in the Start menu or taskbar. An option for this has no natural place today: fex's options are spread over several menus, and there is no overview of them.

## What Changes

- F12 and a button in the command bar open a settings page inside the window. F12 or Escape closes it.
- A new option, off by default, makes Windows+E open fex, also while fex is not running.
- The page also shows the options that exist already: file name extensions, hidden items, the preview pane and profile pictures. Their menu entries stay.
- The page lists the repositories whose hooks always run and lets the user remove them. Today that is only possible inside each repository.
- Uninstalling fex gives Windows+E back to Windows.

Out of scope for this change:

- Opening folders from other programs in fex, or replacing Explorer in the taskbar.
- Other global shortcuts, and changing fex's own shortcuts.
- Offering the Windows+E option during setup.

## Capabilities

### New Capabilities

- `app-settings`: the settings page, how it is opened and closed, and which options it offers.
- `windows-e-shortcut`: how fex takes over Windows+E, shows who has it, and gives it back.

### Modified Capabilities

- `keyboard-shortcuts`: adds F12 for the settings page.

## Impact

- **Code:** `ExplorerWindow`, `FileCommandBar`, `Shortcuts` and `AppServices` in `Fex.App`, a new page there, a registry service in `Fex.Windows`, and the Velopack start in `Program.cs`.
- **User's system:** writes one key below `HKEY_CURRENT_USER\Software\Classes\CLSID`, only when the user asks for it. No administrator rights.
- **Dependencies:** none added.
- **README:** one line in the list of shortcuts.
