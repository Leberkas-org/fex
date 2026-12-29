# external-editor Specification

## Purpose

Defines how the app hands the current folder to VS Code, so users can go from browsing a project to editing it in one step.

## Requirements

### Requirement: Open the current folder in VS Code
The command bar SHALL offer a button that opens the folder shown in the active tab in VS Code.

#### Scenario: Open a folder
- **WHEN** a tab shows a folder and the user presses the button
- **THEN** VS Code opens that folder

#### Scenario: Subfolder is selected
- **WHEN** a subfolder is selected and the user presses the button
- **THEN** VS Code opens the folder shown in the tab, not the selected one

#### Scenario: Unusual paths
- **WHEN** the folder is a drive root, a network share, or has spaces or non-Latin characters in its path
- **THEN** VS Code opens exactly that folder

#### Scenario: No folder is shown
- **WHEN** the active tab shows This PC or Quick access
- **THEN** the button is visible but disabled

#### Scenario: VS Code cannot be started
- **WHEN** starting VS Code fails
- **THEN** the tab shows an error with the reason

#### Scenario: Screen reader
- **WHEN** a screen reader reaches the button
- **THEN** it announces "Open in VS Code"

### Requirement: Offer VS Code only if it is installed
The system SHALL show the button only while VS Code is installed, for the current user or for all users. Looking for VS Code SHALL NOT delay the first window.

#### Scenario: Not installed
- **WHEN** VS Code is not installed
- **THEN** the command bar has no VS Code button and no gap in its place

#### Scenario: Not in PATH
- **WHEN** VS Code is installed but was not added to PATH
- **THEN** the button is shown and works

#### Scenario: Installed while the app is running
- **WHEN** the user installs VS Code and returns to an open window
- **THEN** the button appears without a restart

### Requirement: Independence from the app
VS Code SHALL run independently of the app that started it.

#### Scenario: Close the app
- **WHEN** the user closes the app after opening a folder in VS Code
- **THEN** VS Code stays open

#### Scenario: App was started from a VS Code terminal
- **WHEN** the app itself was started from a terminal inside VS Code and the user presses the button
- **THEN** a VS Code window with the folder opens as usual
