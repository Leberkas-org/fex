# explorer-appearance Specification

## Purpose

Defines the window layout, theming, scaling and accessibility that make the app look and feel like Windows Explorer on Windows 11.

## Requirements

### Requirement: Explorer layout
Each window SHALL use the Windows 11 Explorer arrangement: tabs in the title bar, then the navigation buttons, address bar and filter box, then the command bar, then the navigation pane, file list and preview pane, with the status bar at the bottom.

#### Scenario: Side-by-side comparison
- **WHEN** the app and Windows 11 Explorer show the same folder at the same size, theme and scaling
- **THEN** the same areas appear in the same order with closely matching sizes, spacing, fonts and colors

### Requirement: Command bar
The command bar SHALL offer New, Cut, Copy, Paste, Rename, Delete, Sort, View and preview pane commands.

#### Scenario: Nothing selected
- **WHEN** no item is selected
- **THEN** commands that need a selection are disabled

### Requirement: Windows icons
The system SHALL show the same file, folder and drive icons as Windows, including icons registered by installed programs. The only exceptions are the user's profile folder and Screenshots in Quick access, for which Windows has no icon of their own.

#### Scenario: Registered file type
- **WHEN** a folder contains a file type with an icon registered by an installed program
- **THEN** that icon is shown

#### Scenario: Profile folder and Screenshots in Quick access
- **WHEN** the profile folder and Screenshots are pinned
- **THEN** the navigation pane and the Quick access page show them as a folder with a person and a folder with a picture

#### Scenario: Folder was moved
- **WHEN** the user has moved Screenshots to another drive in Windows and pins it there
- **THEN** it has the same icon as at its original place

#### Scenario: The same folders elsewhere
- **WHEN** the profile folder or Screenshots appears in the folder tree, the address bar or the list of its parent folder
- **THEN** it has the icon Windows shows

### Requirement: Theme
The system SHALL follow the Windows light or dark app theme and the accent color.

#### Scenario: Theme changes while running
- **WHEN** the user switches Windows from light to dark
- **THEN** all open windows change to dark without a restart

#### Scenario: High contrast
- **WHEN** a Windows contrast theme is active
- **THEN** text, selection and focus stay clearly distinguishable

### Requirement: Display scaling
The system SHALL stay sharp at any Windows display scaling and when moved between displays.

#### Scenario: Move to another display
- **WHEN** a window is moved from a display at 100% to one at 150%
- **THEN** text and icons are redrawn sharply at the new scaling

### Requirement: Window behavior
The system SHALL support Windows snapping, snap layouts and the usual title bar actions, and SHALL remember the last window size.

#### Scenario: Snap layouts
- **WHEN** the user hovers over the maximize button
- **THEN** the Windows 11 snap layouts appear

### Requirement: Accessibility
Every function SHALL be reachable by keyboard, and lists, tabs and controls SHALL expose their names and states to Windows accessibility tools.

#### Scenario: Screen reader in the file list
- **WHEN** a screen reader is active and the user moves to an item
- **THEN** its name and selection state are announced
