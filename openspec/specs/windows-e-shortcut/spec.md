# windows-e-shortcut Specification

## Purpose

Defines how users let Windows+E open the app instead of Windows Explorer, and how the shortcut returns to Windows.

## Requirements

### Requirement: Open the app with Windows+E
The settings page SHALL offer an option that makes Windows+E open the app for the current user. It SHALL be off until the user turns it on, and need neither administrator rights nor a program in the background.

#### Scenario: App is not running
- **WHEN** the option is on, the app is not running and the user presses Windows+E
- **THEN** the app starts as it does from the Start menu

#### Scenario: App is running
- **WHEN** the option is on, the app is running and the user presses Windows+E
- **THEN** a new window of the app opens in front with the keyboard focus

#### Scenario: Never turned on
- **WHEN** the app is installed or updated and the user has not turned the option on
- **THEN** Windows+E does what it did before

#### Scenario: After an update
- **WHEN** the option is on and the app is updated
- **THEN** Windows+E opens the new version

### Requirement: Return the shortcut to Windows
Turning the option off SHALL make Windows+E open Windows Explorer again.

#### Scenario: Turn off
- **WHEN** the user turns the option off and presses Windows+E
- **THEN** Windows Explorer opens

### Requirement: Show the actual state
The option SHALL show what Windows+E really opens, also after a change made outside of the app.

#### Scenario: Changed elsewhere
- **WHEN** another program takes over Windows+E and the user returns to the open settings page
- **THEN** the option is shown as off

#### Scenario: Another program has the shortcut
- **WHEN** Windows+E is assigned to another program
- **THEN** the option is off and the page names that program
- **AND** the assignment is replaced only if the user turns the option on

#### Scenario: Change fails
- **WHEN** Windows refuses the change
- **THEN** the page shows the reason and the option shows the actual state

### Requirement: Clean up when uninstalled
Uninstalling SHALL return Windows+E to Windows if it opens the app, and leave it alone otherwise.

#### Scenario: Option is on
- **WHEN** the option is on and the user uninstalls the app
- **THEN** Windows+E opens Windows Explorer

#### Scenario: Another program has the shortcut
- **WHEN** Windows+E is assigned to another program and the user uninstalls the app
- **THEN** that assignment is unchanged

### Requirement: Only for installed copies
Only a copy installed by setup SHALL be able to take over Windows+E.

#### Scenario: Built from source or test profile
- **WHEN** the app was built from source or runs with a test profile
- **THEN** the option is visible but disabled, and the page says that it needs an installed copy
