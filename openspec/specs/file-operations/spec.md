# file-operations Specification

## Purpose

Defines how files and folders are created, copied, moved, renamed, deleted and restored, with the same safeguards users expect from Windows.

## Requirements

### Requirement: Standard Windows operation behavior
Copy, move, rename and delete SHALL use the standard Windows progress, conflict, permission and error dialogs.

#### Scenario: Name conflict
- **WHEN** a copied file already exists in the target folder
- **THEN** the Windows dialog to replace, skip or compare appears before anything is overwritten

#### Scenario: Administrator rights needed
- **WHEN** an operation needs administrator rights
- **THEN** Windows asks for permission and the operation continues only if it is granted

#### Scenario: App stays usable
- **WHEN** a large copy is running
- **THEN** the user can keep browsing and start further operations

### Requirement: Clipboard
The system SHALL exchange cut and copied files with Windows Explorer and other programs through the Windows clipboard.

#### Scenario: Copy to Explorer
- **WHEN** the user copies a file in the app and pastes it in Windows Explorer
- **THEN** Explorer creates a copy of the file

#### Scenario: Cut in Explorer
- **WHEN** the user cuts a file in Windows Explorer and pastes it in the app
- **THEN** the file is moved to the current folder

#### Scenario: Cut items are marked
- **WHEN** the user cuts files in the app
- **THEN** they are shown dimmed until they are pasted or the clipboard changes

### Requirement: Rename
The system SHALL rename items in place.

#### Scenario: Rename a file
- **WHEN** the user starts renaming a file
- **THEN** its name becomes editable with the part before the extension selected

#### Scenario: Invalid name
- **WHEN** the user enters a name with a character Windows does not allow
- **THEN** the system explains the problem and the file keeps its old name

#### Scenario: New name is taken
- **WHEN** the user enters a name that another item in the folder already has
- **THEN** the system offers the next free numbered name and changes nothing unless the user accepts it

#### Scenario: Rename several items
- **WHEN** several items are selected and the user renames one to `Trip`
- **THEN** all selected items are named `Trip (1)`, `Trip (2)` and so on, with their extensions kept

#### Scenario: Change the extension
- **WHEN** the user changes a file's extension
- **THEN** the system asks for confirmation first

### Requirement: Create a folder
The system SHALL create a folder in the current location and start renaming it immediately.

#### Scenario: Default name is taken
- **WHEN** the user creates a folder and one with the default name already exists
- **THEN** the new folder gets the next free numbered name and its name is editable

### Requirement: Delete
The system SHALL move deleted items to the Recycle Bin unless the user explicitly asks for permanent deletion.

#### Scenario: Normal delete
- **WHEN** the user deletes a file on a drive that has a Recycle Bin
- **THEN** the file is moved to the Recycle Bin

#### Scenario: Permanent delete
- **WHEN** the user asks for permanent deletion
- **THEN** the system asks for confirmation before anything is deleted

#### Scenario: No Recycle Bin
- **WHEN** the user deletes a file on a location without a Recycle Bin
- **THEN** the system warns that the deletion is permanent and asks for confirmation

### Requirement: Undo
The system SHALL undo rename, move, copy, create and Recycle Bin deletions made in the app during the current session, latest first.

#### Scenario: Undo a delete
- **WHEN** the user undoes a deletion that went to the Recycle Bin
- **THEN** the items are back in their original location

#### Scenario: Undo a copy
- **WHEN** the user undoes a copy
- **THEN** the created copies are moved to the Recycle Bin and the originals are unchanged

#### Scenario: Undo is no longer possible
- **WHEN** the affected items were changed or removed so that undo cannot be done safely
- **THEN** the system explains why and changes nothing

### Requirement: Drag and drop files
The system SHALL support dragging files between tabs, windows and other programs, with the same default action and modifier keys as Windows Explorer.

#### Scenario: Same drive
- **WHEN** the user drops files on a folder on the same drive without a modifier key
- **THEN** the files are moved

#### Scenario: Different drive
- **WHEN** the user drops files on a folder on a different drive without a modifier key
- **THEN** the files are copied

#### Scenario: Force a copy
- **WHEN** the user holds Ctrl while dropping files on the same drive
- **THEN** the files are copied

#### Scenario: Drag to another program
- **WHEN** the user drags files from the app onto a program that accepts files
- **THEN** that program receives the files

#### Scenario: Hover over a tab
- **WHEN** the user holds dragged files over an inactive tab
- **THEN** that tab becomes active so the files can be dropped there

### Requirement: Show the result
The system SHALL select the resulting items after an operation finishes in the folder being shown.

#### Scenario: Paste files
- **WHEN** a paste into the current folder finishes and the user has not changed the selection or folder
- **THEN** the pasted items are selected
