# file-preview Specification

## Purpose

Defines the preview pane and the contract for preview plugins, so new file types can be added over time and external plugins can later be supported through a proxy plugin.

## Requirements

### Requirement: Preview pane
The system SHALL offer a preview pane that can be shown, hidden and resized, and that previews the selected file.

#### Scenario: Select a file
- **WHEN** the preview pane is visible and the user selects a supported file
- **THEN** the pane shows a preview of that file

#### Scenario: No single file selected
- **WHEN** nothing, several items or a folder is selected outside a repository
- **THEN** the pane shows a neutral message instead of a preview

#### Scenario: No single file selected in a repository
- **WHEN** nothing, several items or a folder is selected inside a git repository
- **THEN** the pane shows the repository instead of a preview

#### Scenario: Hidden pane
- **WHEN** the preview pane is hidden
- **THEN** no previews are generated

### Requirement: Only the latest selection is previewed
The system SHALL cancel outdated previews and SHALL never show a preview for a file that is no longer selected.

#### Scenario: Move quickly through files
- **WHEN** the user holds the arrow key to move through many files
- **THEN** the list stays responsive and the pane ends on the preview of the last selected file

#### Scenario: Late result
- **WHEN** a preview finishes after another file was selected
- **THEN** its result is discarded

### Requirement: Preview failures
The system SHALL show failed, timed out and unsupported previews as a message in the pane and stay usable.

#### Scenario: Damaged file
- **WHEN** a plugin cannot read the selected file
- **THEN** the pane states that the file cannot be previewed

#### Scenario: Plugin takes too long
- **WHEN** a plugin does not answer within its time limit
- **THEN** the preview is cancelled and the pane says that it took too long

#### Scenario: Unsupported type
- **WHEN** no plugin supports the selected file
- **THEN** the pane states that no preview is available

### Requirement: Files are not locked or changed
Previewing SHALL NOT change a file or prevent other operations on it.

#### Scenario: Delete a previewed file
- **WHEN** the user deletes the file currently shown in the pane
- **THEN** the deletion succeeds

### Requirement: Plugin description
Each preview plugin SHALL declare an identifier, a name, the file types it supports and a priority.

#### Scenario: Two plugins support a type
- **WHEN** two plugins support the selected file type
- **THEN** the plugin with the higher priority is used

#### Scenario: Preferred plugin declines
- **WHEN** the preferred plugin reports that it does not support a particular file
- **THEN** the plugin with the next highest priority is used

### Requirement: Plugin results are data
A plugin SHALL return its result only as text, image, table or property data, which the app displays. The contract SHALL NOT require a plugin to run in the same process as the app.

#### Scenario: Consistent display
- **WHEN** two plugins return text
- **THEN** both are shown with the same fonts, theme, scrolling and shortcuts

#### Scenario: Contract crosses a process boundary
- **WHEN** a request and its result are converted to bytes and back
- **THEN** the preview shown is the same as without the conversion

### Requirement: Plugins can change at runtime
The system SHALL support preview plugins being added and removed while it is running.

#### Scenario: Plugin added
- **WHEN** a plugin for a previously unsupported type is added
- **THEN** the next selected file of that type is previewed without a restart

#### Scenario: Plugin removed during a preview
- **WHEN** a plugin is removed while it is producing a preview
- **THEN** that preview is cancelled and the app stays usable

### Requirement: Text preview
The system SHALL include a plugin that previews text files as read-only, selectable text.

#### Scenario: Text encoding
- **WHEN** the user selects a UTF-8 or UTF-16 text file
- **THEN** its characters are shown correctly

#### Scenario: Very large text file
- **WHEN** the user selects a text file too large to preview fully
- **THEN** the beginning is shown with a note that the preview is shortened

#### Scenario: Binary content
- **WHEN** a file with a text extension contains binary data
- **THEN** the pane states that the file cannot be previewed

### Requirement: Image preview
The system SHALL include a plugin that previews PNG, JPEG, GIF, BMP, WebP and ICO images scaled to fit the pane.

#### Scenario: Rotated photo
- **WHEN** the user selects a JPEG that stores its rotation as metadata
- **THEN** the photo is shown upright

#### Scenario: Very large image
- **WHEN** the user selects an image much larger than the pane
- **THEN** a scaled version is shown and the app stays responsive
