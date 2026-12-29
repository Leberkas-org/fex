# shell-context-menu Specification

## Purpose

Defines the right-click menu for items and folder backgrounds, so commands from Windows and installed programs stay available in the app.

## Requirements

### Requirement: Item menu
The system SHALL show the classic Windows right-click menu for the selected items, including entries added by installed programs.

#### Scenario: Menu for a file
- **WHEN** the user right-clicks a file
- **THEN** the classic Windows menu for that file appears at the pointer

#### Scenario: Menu for several items
- **WHEN** several items are selected and the user right-clicks one of them
- **THEN** the chosen command applies to all selected items

#### Scenario: Submenu from an installed program
- **WHEN** an installed program adds a submenu and the user opens it
- **THEN** its entries are shown and can be chosen

### Requirement: Programs that do not respond
The window SHALL stay usable while a menu is built. If Windows and the installed programs have not provided the menu within 2 seconds, the system SHALL show a menu with its own basic commands instead, and SHALL NOT make later menus wait while the same program is still not responding.

#### Scenario: Installed program does not respond
- **WHEN** the user right-clicks a file and an installed program does not provide its entries
- **THEN** a menu with the app's own commands appears after 2 seconds, says why entries are missing, and the window reacts in the meantime

#### Scenario: Next menu while the program is still stuck
- **WHEN** the user opens another menu while that program still does not respond
- **THEN** the menu with the app's own commands appears without waiting

#### Scenario: Selection changes before the menu appears
- **WHEN** the user selects something else while the menu is built
- **THEN** the menu for the old selection does not appear

### Requirement: Background menu
The system SHALL show the classic Windows folder background menu when the user right-clicks an empty area.

#### Scenario: Create a file from the menu
- **WHEN** the user picks a file type from the New submenu
- **THEN** the file is created in the current folder and its name is editable

### Requirement: App behavior for shared commands
Rename, cut, copy, paste, delete and opening a folder from the menu SHALL behave the same as the app's own commands.

#### Scenario: Rename from the menu
- **WHEN** the user picks Rename from the menu
- **THEN** the item's name becomes editable in the app

#### Scenario: Open a folder from the menu
- **WHEN** the user picks Open on a folder
- **THEN** the folder opens in the current tab, not in Windows Explorer

#### Scenario: Undo a delete from the menu
- **WHEN** the user deletes a file through the menu and then undoes it
- **THEN** the file is back in its original location

### Requirement: Pin from the menu
The right-click menus for folders and folder backgrounds SHALL offer to pin to or unpin from the app's own Quick access. Choosing the entry SHALL NOT change the pins of Windows Explorer.

#### Scenario: Pin a folder from the menu
- **WHEN** the user right-clicks a folder that is not pinned in the app and picks "Pin to Quick access"
- **THEN** the folder appears in the app's Quick access and Windows Explorer's pins are unchanged

#### Scenario: Pins differ from Windows Explorer
- **WHEN** a folder is pinned in Windows Explorer but not in the app and the user right-clicks it
- **THEN** the menu offers to pin it, not to unpin it

#### Scenario: Unpin on the Quick access page
- **WHEN** the user right-clicks a pinned folder and picks "Unpin from Quick access"
- **THEN** it disappears from the app's Quick access and the folder itself is unchanged

#### Scenario: Several folders
- **WHEN** several folders are selected, at least one of them is not pinned, and the user picks "Pin to Quick access"
- **THEN** all selected folders are pinned

#### Scenario: Pin the open folder
- **WHEN** the user right-clicks an empty area of a folder and picks "Pin to Quick access"
- **THEN** the open folder is pinned

#### Scenario: Selection includes a file
- **WHEN** the selected items include a file
- **THEN** the menu has no entry for pinning to Quick access

### Requirement: Extended menu
The system SHALL include the additional Windows entries when Shift is held while right-clicking.

#### Scenario: Shift and right-click
- **WHEN** the user holds Shift and right-clicks a file
- **THEN** the menu includes entries that Windows shows only in its extended menu
