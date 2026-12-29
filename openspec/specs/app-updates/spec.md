# app-updates Specification

## Purpose

Defines how an installed app finds, downloads and installs new versions without disturbing the user's work or losing their data.

## Requirements

### Requirement: Find and download updates
An installed app SHALL look for a newer released version shortly after it starts and regularly while it runs, and download it in the background.

#### Scenario: Newer version is available
- **WHEN** the app is running and a newer version has been released
- **THEN** it is downloaded without a dialog and without delaying the user's work

#### Scenario: App is up to date
- **WHEN** the app looks for updates and there is no newer version
- **THEN** nothing is shown

#### Scenario: Start of the app
- **WHEN** the app starts
- **THEN** its first window does not wait for the search

### Requirement: Ignore update problems
The system SHALL NOT show an error when looking for or downloading an update fails, and SHALL try again later.

#### Scenario: No connection
- **WHEN** the computer is offline
- **THEN** the app works as usual and tries again later

#### Scenario: Download is interrupted
- **WHEN** a download fails
- **THEN** no update is offered until a later download succeeds

### Requirement: Offer the restart
The system SHALL show a button in every window once an update is ready to install, naming the new version.

#### Scenario: Update is ready
- **WHEN** an update has been downloaded
- **THEN** all open windows, and those opened later, show the button

#### Scenario: Update left from an earlier run
- **WHEN** the app starts and a downloaded update has not been installed yet
- **THEN** the button is shown and the app starts without installing it first

### Requirement: Restart into the new version
The system SHALL close, install the update and start again when the user chooses the button.

#### Scenario: Several windows are open
- **WHEN** the user restarts for an update while three windows are open
- **THEN** the new version opens all three windows with their tabs

### Requirement: Install on closing
The system SHALL install a downloaded update after the user closes the app, without starting it again.

#### Scenario: Close the last window
- **WHEN** an update is ready and the user closes the last window
- **THEN** the update is installed without a window
- **AND** the next start runs the new version

#### Scenario: Windows shuts down
- **WHEN** an update is ready and Windows shuts down or the user signs out
- **THEN** the update is not installed and is offered again after the next start

### Requirement: Never interrupt operations
The system SHALL NOT install an update while a file or git operation started by the app is running.

#### Scenario: Restart while copying
- **WHEN** a copy is running and an update is ready
- **THEN** the button is disabled and says why
- **AND** it can be used once the copy has ended

#### Scenario: Close while copying
- **WHEN** the user closes the last window while a copy is running
- **THEN** the update is not installed and is offered again after the next start

### Requirement: Later starts do not install
Starting the app while it is already running SHALL open a window in the running app and never install an update.

#### Scenario: Second start with an update ready
- **WHEN** an update is ready and the user starts the app again
- **THEN** a new window opens and all other windows stay open

### Requirement: Update only installed copies
The system SHALL look for updates only in a copy installed by the setup program and running with the user's normal profile.

#### Scenario: Built from source
- **WHEN** the app runs from a build folder
- **THEN** it does not look for updates

#### Scenario: Test profile
- **WHEN** the app runs with a separate profile for testing
- **THEN** it does not look for updates

### Requirement: Keep the user's data
Updating, installing again and uninstalling SHALL keep the user's settings, pins and remembered windows.

#### Scenario: Update
- **WHEN** a new version is installed
- **THEN** all settings are unchanged

#### Scenario: Uninstall and install again
- **WHEN** the user uninstalls the app and installs it again
- **THEN** the earlier settings are in use
