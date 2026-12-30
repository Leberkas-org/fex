# Proposal

## Why

Opening a pinned folder takes two steps when fex is not in front: switch to fex, then find the pin. Windows offers a shorter way that IDEs use for recent projects: the Jump List, the menu that appears on a right-click on the taskbar icon. The one of fex contains no folders today.

## What Changes

- The Jump List of fex shows the Quick access pins in a group named "Quick access", in the same order. It follows every change of the pins.
- A click opens the folder in a new window, also while fex is not running.
- A folder removed from the Jump List in Windows stays pinned in fex and does not return to the Jump List until it is unpinned and pinned again.
- A new option on the settings page, on by default, turns the group off.
- Uninstalling fex removes its Jump List.
- A fex that was built but not installed has a Jump List as well. Only test profiles have none.

Out of scope for this change:

- Recent or frequent folders. fex does not track them.
- Commands such as "New window" in the Jump List.
- Choosing for each pin whether it is shown.
- Windows' own "Pinned" group, which only the user can change.

## Capabilities

### New Capabilities

- `taskbar-jump-list`: which folders the Jump List shows, how it follows the pins and the user's removals, and how it is turned off.

### Modified Capabilities

None. Starting the app with a folder already works as `tabs-and-windows` describes.

## Impact

- **Code:** a new slice `JumpList` in `Fex.Core`, `Fex.Windows` and `Fex.App`, two entries in `AppSettings`, pruning in `SettingsStore`, one option in `SettingsPage`, and the uninstall hook in `Program.cs`.
- **User's system:** Windows stores the Jump List for the current user. The names and paths of pinned folders become visible in the taskbar.
- **Dependencies:** none added.
- **Other changes:** the option needs the page from `add-settings-page`, whose code is already there.
- **README:** no change.
