# location-navigation Specification

## Purpose

Defines which locations the app can open and how users move between them, so that getting around feels the same as in Windows Explorer.

## Requirements

### Requirement: Supported locations
The system SHALL open local folders, drives and network shares, and SHALL provide its own This PC and Quick access pages.

#### Scenario: Open a local folder
- **WHEN** the user opens an existing local folder
- **THEN** the current tab shows the contents of that folder

#### Scenario: Open a network share
- **WHEN** the user enters a reachable UNC path such as `\\server\share`
- **THEN** the current tab shows the contents of that share

#### Scenario: Open an unsupported virtual location
- **WHEN** the user enters a virtual location such as `shell:RecycleBinFolder`
- **THEN** the system states that the location is not supported
- **AND** the current tab stays at its previous location

### Requirement: Unavailable locations
The system SHALL report a location that is missing, unreachable or access-denied without blocking any tab or window.

#### Scenario: Path does not exist
- **WHEN** the user enters a path that does not exist
- **THEN** the system shows an error naming the path
- **AND** the current tab stays at its previous location

#### Scenario: Network share does not respond
- **WHEN** the user opens a network share that does not respond
- **THEN** the tab shows that it is loading and the user can cancel
- **AND** all other tabs and windows stay usable

#### Scenario: Open folder is removed
- **WHEN** the folder shown in a tab is deleted or its drive is disconnected
- **THEN** the tab goes to the nearest parent that still exists, or to This PC if there is none

### Requirement: Navigation history
Each tab SHALL keep its own back and forward history.

#### Scenario: Go back
- **WHEN** the user goes back after opening a subfolder
- **THEN** the tab shows the previous folder with its earlier selection and scroll position

#### Scenario: New navigation clears forward history
- **WHEN** the user goes back and then opens a different folder
- **THEN** the forward history of that tab is empty

### Requirement: Navigate to parent
The system SHALL let the user go to the parent of the current location.

#### Scenario: Go up from a folder
- **WHEN** the user goes up from a folder
- **THEN** the tab shows the parent folder with the folder just left selected

#### Scenario: Go up from a drive root
- **WHEN** the user goes up from the root of a drive
- **THEN** the tab shows This PC

### Requirement: Address bar
The address bar SHALL show the current location as clickable segments and SHALL allow a path to be typed.

#### Scenario: Click a segment
- **WHEN** the user clicks a segment of the address bar
- **THEN** the tab opens the folder that segment represents

#### Scenario: Pick a sibling folder
- **WHEN** the user clicks the arrow next to a segment
- **THEN** the system lists the subfolders of that segment and opens the one the user picks

#### Scenario: Type a path with an environment variable
- **WHEN** the user types `%USERPROFILE%` and presses Enter
- **THEN** the tab opens the user's profile folder

### Requirement: Navigation pane
The navigation pane SHALL show Quick access and an expandable folder tree under This PC.

#### Scenario: Expand a folder
- **WHEN** the user expands a folder in the navigation pane
- **THEN** its subfolders appear below it without changing the current tab

#### Scenario: Open from the navigation pane
- **WHEN** the user clicks a folder in the navigation pane
- **THEN** the current tab opens that folder

### Requirement: This PC page
The This PC page SHALL list the available drives and update when drives are added or removed.

#### Scenario: Drive capacity
- **WHEN** the user opens This PC
- **THEN** each ready drive is shown with its name, letter, free space and total size

#### Scenario: Plug in a USB drive
- **WHEN** a USB drive is connected while This PC is open
- **THEN** the drive appears without a manual refresh

### Requirement: Quick access page
The Quick access page SHALL show folders pinned by the user and SHALL keep the pins between sessions.

#### Scenario: First start
- **WHEN** the app starts for the first time
- **THEN** Quick access contains the user's profile folder, Downloads, Desktop and Screenshots, in that order

#### Scenario: No Screenshots folder
- **WHEN** the app starts for the first time and Windows has no Screenshots folder for the user
- **THEN** Quick access contains the other default folders and no error is shown

#### Scenario: Pin a folder
- **WHEN** the user pins a folder
- **THEN** it appears in Quick access in every window and is still there after a restart

#### Scenario: Unpin a folder
- **WHEN** the user unpins a folder
- **THEN** it disappears from Quick access and the folder itself is unchanged

### Requirement: Pin by dragging
The system SHALL pin folders that are dropped on the Quick access section of the navigation pane, meaning its heading or its pins. A drop there SHALL NOT move, copy or change anything on disk.

#### Scenario: Drop between pins
- **WHEN** the user drags a folder from the file list and drops it between two pins
- **THEN** the folder is pinned at that position

#### Scenario: Show the position
- **WHEN** the user holds a dragged folder over the pins
- **THEN** a line shows where it will be pinned and the pointer indicates a link, not a move or copy

#### Scenario: Drop on the heading
- **WHEN** the user drops a folder on the Quick access heading
- **THEN** the folder is pinned after the existing pins

#### Scenario: Drop several folders
- **WHEN** the user drops several folders
- **THEN** all of them are pinned at that position, in the order they were dragged

#### Scenario: Drag from another program
- **WHEN** the user drags a folder from Windows Explorer onto the Quick access section
- **THEN** the folder is pinned and stays where it is on disk

#### Scenario: Folder is already pinned
- **WHEN** the user drops a folder that is already pinned
- **THEN** its pin moves to the new position and is not duplicated

#### Scenario: Drag files
- **WHEN** the dragged items include a file
- **THEN** the Quick access section does not accept the drop

### Requirement: Mark folders pinned by the user
The navigation pane SHALL show a pin at the right edge of each Quick access folder except the profile folder, Downloads, Desktop and Screenshots.

#### Scenario: Pin a folder
- **WHEN** the user pins a folder of their own
- **THEN** its row in the navigation pane shows a pin at the right edge

#### Scenario: Default folders
- **WHEN** the default folders are pinned, including after the user unpinned and pinned one again
- **THEN** their rows show no pin

#### Scenario: Narrow pane
- **WHEN** the name of a pinned folder does not fit into the pane
- **THEN** the name is shortened and the pin stays visible

#### Scenario: Click the pin
- **WHEN** the user clicks the pin
- **THEN** the folder opens, as with a click elsewhere on the row

#### Scenario: Screen reader
- **WHEN** a screen reader reaches a folder pinned by the user
- **THEN** it announces the folder's name and that it is pinned
