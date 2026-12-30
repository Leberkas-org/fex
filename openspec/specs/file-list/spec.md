# file-list Specification

## Purpose

Defines how the contents of a folder are shown, sorted, filtered, selected and kept current, including in very large folders.

## Requirements

### Requirement: Progressive loading
The system SHALL show items while a folder is still loading and SHALL NOT wait for icons, thumbnails or other slow details before showing names.

#### Scenario: Large folder
- **WHEN** the user opens a folder with 100,000 files
- **THEN** the first items appear before the whole folder has been read
- **AND** the user can scroll, select and navigate away while loading continues

#### Scenario: Slow icons
- **WHEN** icons for the visible items are not available yet
- **THEN** the items are shown with placeholder icons that are replaced once the real ones arrive

#### Scenario: Leave while loading
- **WHEN** the user opens another folder before loading has finished
- **THEN** no items from the first folder appear in the new one

### Requirement: Views
The system SHALL offer details, list, tiles, and small, medium, large and extra large icon views.

#### Scenario: Switch view
- **WHEN** the user switches from details to large icons
- **THEN** the same items are shown as large icons with the selection unchanged

#### Scenario: Image thumbnails
- **WHEN** a folder with images is shown in medium icons or larger
- **THEN** visible images show thumbnails of their content

### Requirement: Remembered folder view
The system SHALL remember the view, sorting and column widths of a folder.

#### Scenario: Return to a folder
- **WHEN** the user changes a folder to large icons and opens it again after a restart
- **THEN** the folder is shown in large icons

### Requirement: Details columns
The details view SHALL show name, date modified, type and size columns that can be resized and reordered.

#### Scenario: Resize a column
- **WHEN** the user drags the edge of a column header
- **THEN** the column width follows the pointer

#### Scenario: Fit a column to its content
- **WHEN** the user double-clicks the edge of a column header
- **THEN** the column is resized to fit the loaded content

### Requirement: Sorting
The system SHALL sort by any details column in either direction, keep folders ahead of files when sorting by name, and compare names the way Windows Explorer does.

#### Scenario: Numbers in names
- **WHEN** a folder with `file10.txt` and `file2.txt` is sorted by name ascending
- **THEN** `file2.txt` comes before `file10.txt`

#### Scenario: Reverse the order
- **WHEN** the user clicks the header of the column already used for sorting
- **THEN** the sort direction is reversed and the selection is kept

### Requirement: Filter the current folder
The system SHALL filter the current folder by name as the user types, without searching subfolders.

#### Scenario: Filter by text
- **WHEN** the user types `report` into the filter box
- **THEN** only items whose name contains `report`, ignoring case, are shown

#### Scenario: Clear the filter
- **WHEN** the user clears the filter
- **THEN** all items are shown again

### Requirement: Selection
The system SHALL support single, range and additive selection by mouse and keyboard, and selection by dragging a rectangle.

#### Scenario: Select a range
- **WHEN** the user clicks one item and Shift+clicks another
- **THEN** both items and everything between them are selected

#### Scenario: Add to the selection
- **WHEN** the user Ctrl+clicks an unselected item
- **THEN** it is added to the existing selection

#### Scenario: Type to select
- **WHEN** the list has focus and the user types the first letters of a name
- **THEN** the next item starting with those letters is selected and scrolled into view

### Requirement: Live updates
The system SHALL reflect changes made by other programs in the open folder while keeping the selection and scroll position.

#### Scenario: File created elsewhere
- **WHEN** another program creates a file in the open folder
- **THEN** the file appears without a manual refresh

#### Scenario: Many changes at once
- **WHEN** more changes happen than can be tracked individually
- **THEN** the folder is read again and the list matches what is on disk

#### Scenario: Location without change notifications
- **WHEN** a network share does not report changes and the user refreshes
- **THEN** the list matches the current contents of the share

### Requirement: Hidden items and extensions
The system SHALL let the user choose whether hidden items and file name extensions are shown.

#### Scenario: Show hidden items
- **WHEN** the user turns on hidden items
- **THEN** hidden files and folders appear dimmed in all tabs

#### Scenario: Protected system files
- **WHEN** hidden items are turned on
- **THEN** items marked both hidden and system stay hidden

### Requirement: Status bar
The status bar SHALL show the number of items in the folder and, unless the user has turned that off, the number and total size of selected files.

#### Scenario: Select files
- **WHEN** the user selects three files
- **THEN** the status bar shows three selected items and their combined size

#### Scenario: Selection turned off
- **WHEN** the user has turned off the selection in the settings and selects three files
- **THEN** the status bar shows only the number of items

### Requirement: Open items
The system SHALL open folders in the app and files with their default Windows program.

#### Scenario: Open a file
- **WHEN** the user double-clicks a file with a default program
- **THEN** the file opens in that program

#### Scenario: No default program
- **WHEN** the user double-clicks a file without a default program
- **THEN** the Windows dialog for choosing a program appears
