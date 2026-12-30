# terminal Specification

## Purpose

Defines how the app opens PowerShell and Claude Code in the current folder, so users can go on in a terminal without finding their way there again.

## Requirements

### Requirement: Open PowerShell in the current folder
The command bar SHALL offer a button that opens PowerShell in the folder shown in the active tab. It SHALL use PowerShell 7 or later if installed, and Windows PowerShell otherwise.

#### Scenario: Open a folder
- **WHEN** a tab shows a folder and the user presses the button
- **THEN** a PowerShell window opens in front, with that folder as its current one

#### Scenario: Subfolder is selected
- **WHEN** a subfolder is selected and the user presses the button
- **THEN** PowerShell opens in the folder shown in the tab, not in the selected one

#### Scenario: Only Windows PowerShell is installed
- **WHEN** PowerShell 7 or later is not installed
- **THEN** the button opens Windows PowerShell

### Requirement: Start Claude Code in the current folder
The command bar SHALL offer a button that starts a new Claude Code session in the folder shown in the active tab. When the session ends, the window SHALL stay open with a PowerShell prompt in the same folder.

#### Scenario: Start a session
- **WHEN** a tab shows a folder and the user presses the button
- **THEN** a terminal window opens in front with a new Claude Code session for that folder

#### Scenario: Leave the session
- **WHEN** the user ends the session, or Claude Code stops with an error
- **THEN** its last output stays readable and the user can type further commands

### Requirement: Offer Claude Code only if it is installed
The system SHALL show the Claude Code button only while Claude Code is installed. Looking for it SHALL NOT delay the first window.

#### Scenario: Not installed
- **WHEN** Claude Code is not installed
- **THEN** the command bar has no such button and no gap in its place

#### Scenario: Installed while the app is running
- **WHEN** the user installs Claude Code and returns to an open window
- **THEN** the button appears without a restart, and works

### Requirement: Same rules for both buttons
Both buttons SHALL work for every folder a tab can show, and explain why if they cannot do their work.

#### Scenario: Unusual paths
- **WHEN** the folder is a drive root, a network share, or has spaces, special characters such as `&`, `%`, `'`, `;` and `[`, or non-Latin characters in its path
- **THEN** the window opens in exactly that folder

#### Scenario: No folder is shown
- **WHEN** the active tab shows This PC or Quick access
- **THEN** the buttons are visible but disabled

#### Scenario: Start fails
- **WHEN** the program cannot be started
- **THEN** the tab shows an error with the reason

#### Scenario: Screen reader
- **WHEN** a screen reader reaches the buttons
- **THEN** it announces "Open in PowerShell" and "Start Claude Code here"

### Requirement: Independent terminal windows
Terminal windows SHALL run independently of the app, and SHALL NOT inherit settings from the terminal the app was started from.

#### Scenario: Close the app
- **WHEN** the user closes or updates the app after opening a terminal window
- **THEN** the window and everything running in it continue

#### Scenario: App was started from a Claude Code session
- **WHEN** the app itself was started from within Claude Code and the user presses the Claude Code button
- **THEN** a session opens that is independent of the first one
