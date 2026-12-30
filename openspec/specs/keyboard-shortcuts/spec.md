# keyboard-shortcuts Specification

## Purpose

Defines the Windows Explorer keyboard shortcuts the app supports, so existing habits carry over without relearning.

## Requirements

### Requirement: File shortcuts
The system SHALL support F2 (rename), Ctrl+Shift+N (new folder), Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+Z (undo), Delete, Shift+Delete (permanent delete), Ctrl+Shift+C (copy as path) and Alt+Enter (properties).

#### Scenario: Rename
- **WHEN** an item is selected and the user presses F2
- **THEN** the item's name becomes editable

#### Scenario: New folder
- **WHEN** the user presses Ctrl+Shift+N
- **THEN** a folder is created in the current location and its name is editable

#### Scenario: Properties
- **WHEN** an item is selected and the user presses Alt+Enter
- **THEN** the Windows properties dialog for the item opens

### Requirement: Navigation shortcuts
The system SHALL support Alt+Left and Backspace (back), Alt+Right (forward), Alt+Up (parent), Enter (open), F5 (refresh), Alt+D and Ctrl+L (address bar), and Ctrl+F, Ctrl+E and F3 (filter box).

#### Scenario: Go to the parent folder
- **WHEN** the user presses Alt+Up
- **THEN** the tab shows the parent folder

#### Scenario: Edit the address
- **WHEN** the user presses Alt+D
- **THEN** the address bar has focus with the full path selected

### Requirement: Tab and window shortcuts
The system SHALL support Ctrl+T (new tab), Ctrl+W (close tab), Ctrl+N (new window), Ctrl+Tab and Ctrl+Shift+Tab (next and previous tab), and Ctrl+1 to Ctrl+9 (go to tab, with 9 as the last).

#### Scenario: New window
- **WHEN** the user presses Ctrl+N
- **THEN** a new window opens at the current location

#### Scenario: Go to the last tab
- **WHEN** a window has twelve tabs and the user presses Ctrl+9
- **THEN** the twelfth tab becomes active

### Requirement: View and selection shortcuts
The system SHALL support Ctrl+A (select all), Ctrl+Shift+1 to Ctrl+Shift+8 (views), Ctrl+mouse wheel (icon size), Alt+P (preview pane) and F11 (full screen).

#### Scenario: Switch to details
- **WHEN** the user presses Ctrl+Shift+6
- **THEN** the folder is shown in the details view

#### Scenario: Toggle the preview pane
- **WHEN** the user presses Alt+P
- **THEN** the preview pane is shown if it was hidden, and hidden if it was shown

### Requirement: Shortcuts respect text editing
Shortcuts that also have a meaning in text fields SHALL act on the text while a text field has focus.

#### Scenario: Delete while renaming
- **WHEN** the user presses Delete while editing a file name
- **THEN** a character is deleted and the file is not

#### Scenario: Backspace in the address bar
- **WHEN** the user presses Backspace while typing a path
- **THEN** a character is deleted and the tab does not navigate

#### Scenario: Cancel a rename
- **WHEN** the user presses Escape while editing a file name
- **THEN** editing ends and the old name is kept

### Requirement: Settings shortcut
The system SHALL support F12 to open the settings page, and to close it if it is open.

#### Scenario: Open the settings
- **WHEN** the user presses F12 while the files are shown
- **THEN** the settings page opens

#### Scenario: Close the settings
- **WHEN** the user presses F12 while the settings page is shown
- **THEN** the page closes

#### Scenario: Press F12 in a text field
- **WHEN** a text field such as the filter has the focus and the user presses F12
- **THEN** the settings page opens and the text is kept
