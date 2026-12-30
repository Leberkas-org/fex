# Spec Delta

## MODIFIED Requirements

### Requirement: Open and close the settings page
The system SHALL show the settings page inside the current window, in place of everything between the title bar and the status bar. A button in the command bar SHALL open it, and a visible button on the page, Escape and F12 SHALL close it.

#### Scenario: Open with the button
- **WHEN** the user presses the settings button in the command bar
- **THEN** the page is shown in this window, and other windows are unchanged

#### Scenario: Return to the files
- **WHEN** the user closes the page
- **THEN** the tab shows the same location, selection, filter and scroll position as before
- **AND** the keyboard focus is back in the file list

#### Scenario: Use the tabs
- **WHEN** the page is open and the user chooses, opens or closes a tab
- **THEN** the page closes and the active tab is shown

#### Scenario: Restart
- **WHEN** the user closes the app while the page is open and starts it again
- **THEN** the windows and tabs come back without the page

#### Scenario: Status bar below the page
- **WHEN** the page is open and the user changes an option for the status bar
- **THEN** the status bar below the page shows the change at once
- **AND** its segments cannot be clicked or reached by keyboard until the page is closed
