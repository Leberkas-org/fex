# session-restore Specification

## Purpose

Defines how open windows and tabs survive a restart of the app, so users can continue where they left off.

## Requirements

### Requirement: Restore windows and tabs
The system SHALL reopen the remembered windows when it starts, each with its tabs, their order and its active tab.

#### Scenario: Start with a remembered session
- **WHEN** the app starts and two windows with several tabs are remembered
- **THEN** both windows open with the same folders in the same tab order
- **AND** the tab that was active in each window is active again
- **AND** the window used last is in front

#### Scenario: Start without a remembered session
- **WHEN** the app starts and nothing is remembered
- **THEN** one window showing This PC opens

#### Scenario: Remembered session is damaged
- **WHEN** the app starts and the remembered session cannot be read
- **THEN** one window showing This PC opens

### Requirement: Remember tabs when the last window closes
The system SHALL remember the tabs of the last open window when the user closes that window.

#### Scenario: Close the last window
- **WHEN** the user closes the only open window while it has three tabs
- **THEN** the next start opens a window with those three tabs

### Requirement: Start fresh after closing the last tab
The system SHALL forget the session when the user closes the last remaining tab of the last window.

#### Scenario: Close the last remaining tab
- **WHEN** the user closes the only tab of the only open window
- **THEN** the next start opens one window showing This PC

### Requirement: Forget what the user closes
The system SHALL forget a tab when it is closed, and all tabs of a window when it is closed while other windows are open.

#### Scenario: Close one of several windows
- **WHEN** the user closes one of two windows and later closes the other
- **THEN** the next start opens only the window that was closed last

#### Scenario: Close one of several tabs
- **WHEN** the user closes one of three tabs and then the window, which is the only one
- **THEN** the next start opens a window with the other two tabs

### Requirement: Survive an unplanned end
The system SHALL keep the remembered session current while it runs, so that all open windows come back even if the app was not closed by the user.

#### Scenario: Windows shuts down
- **WHEN** Windows shuts down or the user signs out while three windows are open
- **THEN** the next start opens all three windows with their tabs

#### Scenario: The app crashes
- **WHEN** the app ends unexpectedly
- **THEN** the next start restores the windows and tabs as they were no more than 2 seconds before

### Requirement: Restore window placement
The system SHALL restore the position and size of each window, and whether it was maximized.

#### Scenario: Restore a maximized window
- **WHEN** a remembered window was maximized
- **THEN** it opens maximized on the same display
- **AND** restoring it down returns it to its earlier size

#### Scenario: Window was minimized
- **WHEN** a remembered window was minimized
- **THEN** it opens visibly at its earlier position

#### Scenario: Display is no longer connected
- **WHEN** a remembered window was on a display that is no longer connected
- **THEN** it opens fully reachable on a connected display

### Requirement: Read background tabs on demand
The system SHALL read the folder of a restored background tab only when the tab is first shown.

#### Scenario: Start with many tabs
- **WHEN** a window with 20 tabs is restored
- **THEN** all tabs show their folder names
- **AND** only the folder of the active tab is read

#### Scenario: Show a background tab
- **WHEN** the user switches to a restored tab for the first time
- **THEN** its folder is read and shown

#### Scenario: Restart without showing a tab
- **WHEN** the app is closed and started again before a restored tab was shown
- **THEN** that tab is restored again with the same folder

### Requirement: Keep unreachable tabs
A restored tab SHALL keep its location when the folder cannot be opened, explain the problem and offer to try again.

#### Scenario: Drive is not connected
- **WHEN** a restored tab is shown whose drive is not connected
- **THEN** the tab keeps its path and shows an error with a way to retry

#### Scenario: Retry after connecting the drive
- **WHEN** the user connects the drive and retries
- **THEN** the tab shows the folder

#### Scenario: Restart while still unreachable
- **WHEN** the app is restarted while the folder is still unreachable
- **THEN** the tab is restored again with the same path

### Requirement: Combine restoring with a requested folder
The system SHALL restore the session and open an additional window when it is started with a folder path.

#### Scenario: Start with a folder
- **WHEN** the app is not running and is started with a folder path as argument
- **THEN** the remembered windows are restored
- **AND** the folder opens in an additional window in front of them

#### Scenario: Launch while windows are open
- **WHEN** the user starts the app again while its windows are open
- **THEN** one new window opens and nothing is restored a second time
