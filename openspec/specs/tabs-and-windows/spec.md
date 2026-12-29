# tabs-and-windows Specification

## Purpose

Defines how tabs and windows are created, closed and combined, so users can arrange folders freely by dragging tabs as they would in Chrome.

## Requirements

### Requirement: Tab lifecycle
Each window SHALL hold one or more independent tabs that can be opened, closed and switched.

#### Scenario: Open a new tab
- **WHEN** the user opens a new tab
- **THEN** a tab showing This PC is added and becomes active

#### Scenario: Open a folder in a new tab
- **WHEN** the user middle-clicks a folder
- **THEN** the folder opens in a new background tab

#### Scenario: Close the last tab
- **WHEN** the user closes the only tab of a window
- **THEN** the window closes

### Requirement: Reorder tabs
The system SHALL let the user reorder the tabs of a window by dragging.

#### Scenario: Drag within the tab strip
- **WHEN** the user drags a tab past its neighbour
- **THEN** the two tabs swap places while the drag is still in progress

### Requirement: Pull a tab out into a window
The system SHALL turn a tab dragged out of the tab strip into its own window.

#### Scenario: Drop a tab on the desktop
- **WHEN** the user drags a tab out of the strip and releases it away from any tab strip
- **THEN** the tab is in a new window at the pointer position
- **AND** it is no longer in the original window

#### Scenario: Drag the only tab of a window
- **WHEN** the user drags the only tab of a window
- **THEN** the whole window moves with the pointer

### Requirement: Merge a tab into another window
The system SHALL let the user move a tab into the tab strip of any other window of the app.

#### Scenario: Drop on another tab strip
- **WHEN** the user drags a tab over the tab strip of another window and releases it
- **THEN** the tab is inserted at the indicated position and becomes active there

#### Scenario: Merge the last tab
- **WHEN** the moved tab was the only tab of its window
- **THEN** the emptied window closes

#### Scenario: Windows on displays with different scaling
- **WHEN** the user moves a tab to a window on a display with different scaling
- **THEN** the insertion position matches the pointer and the tab is drawn at the target scaling

### Requirement: Cancel a tab drag
The system SHALL restore the original arrangement when a tab drag is cancelled.

#### Scenario: Press Escape while dragging
- **WHEN** the user presses Escape during a tab drag
- **THEN** the tab returns to its original window and position

### Requirement: Keep tab state when moving
A tab SHALL keep its location, history, selection, scroll position, view and running work when it moves to another window.

#### Scenario: Move while loading
- **WHEN** the user moves a tab whose folder is still loading
- **THEN** loading continues in the new window without starting over

### Requirement: Single running instance
The system SHALL run once per user session and hand later launches to the running instance.

#### Scenario: Launch again
- **WHEN** the user starts the app while it is already running
- **THEN** a new window opens in the running instance

#### Scenario: Launch with a folder
- **WHEN** the app is started with a folder path as argument
- **THEN** a window showing that folder opens

### Requirement: Closing during file operations
The system SHALL let running file operations finish after their tab or window is closed.

#### Scenario: Close the last window while copying
- **WHEN** the user closes the last window while a copy is running
- **THEN** the copy continues with its progress dialog and the app exits once it has finished
