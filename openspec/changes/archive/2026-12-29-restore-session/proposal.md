# Proposal

## Why

Every start of fex opens one window showing This PC, so a restart, a reboot or a crash loses the folders the user had arranged in tabs and windows. Users expect them to come back, as they do in a browser.

## What Changes

- fex remembers all open windows and their tabs and brings them back on the next start, including after a Windows shutdown or a crash.
- Closing the last remaining tab starts fresh next time. Closing the last window keeps its tabs.
- Closing one of several windows forgets only the tabs of that window.
- Only the active tab of each restored window reads its folder at the start. The others do so when first shown.
- A restored tab whose folder cannot be reached keeps its path and offers a retry.
- Starting fex with a folder restores the session and opens the folder in an additional window.

Out of scope for this change:

- Restoring history, selection, scroll position and filter.
- A setting to turn restoring off, and reopening a closed tab.
- Starting fex automatically after signing in to Windows.

## Capabilities

### New Capabilities

- `session-restore`: what fex remembers about open windows and tabs, when it forgets them, and how they come back.

### Modified Capabilities

None.

## Impact

- **Code:** startup, window manager, window closing and tab view model in `Fex.App`; tab actor and settings storage in `Fex.Core`.
- **Data:** a new per-user file with the paths of open tabs and the placement of windows, next to the existing settings.
- **Dependencies:** no new packages. Builds on `add-file-explorer-v1`, whose requirements stay unchanged.
