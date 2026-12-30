# app-settings Specification

## Purpose

Defines the page that brings the app's options together, so users can find and change them in one place without leaving their work.

## Requirements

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

### Requirement: Protect hidden files
While the settings page is open, no key, mouse button or drop in that window SHALL act on the files or the location behind it.

#### Scenario: Press Delete
- **WHEN** files are selected, the page is open and the user presses Delete
- **THEN** no file is deleted

#### Scenario: Drop files
- **WHEN** the user drops files on the page
- **THEN** nothing is copied or moved

### Requirement: Offer the existing options
The page SHALL offer file name extensions, hidden items, the preview pane and profile pictures. They SHALL be the same options as in the menus and apply at once, without a button to save.

#### Scenario: Change an option on the page
- **WHEN** the user turns hidden items on
- **THEN** all windows show hidden items, and the View menu shows the option as on

#### Scenario: Change an option elsewhere
- **WHEN** the page is open and the option is changed in another window
- **THEN** the page shows the new state

#### Scenario: Profile pictures
- **WHEN** the page shows the option for profile pictures
- **THEN** it says that a hash of each shown author's email address is sent to gravatar.com

### Requirement: Show the version
The page SHALL show which version of the app is running, visible without scrolling.

#### Scenario: Released version
- **WHEN** the user opens the page in a copy that was built for release 0.1.0
- **THEN** it says "Version 0.1.0"

#### Scenario: Built from source
- **WHEN** the app was built without a version
- **THEN** the page says that it is a development build

### Requirement: Withdraw permission for hooks
The page SHALL list the repositories whose hooks always run and let the user remove each of them.

#### Scenario: Remove a repository
- **WHEN** the user removes a repository from the list
- **THEN** its hooks no longer run without asking

#### Scenario: Repository no longer exists
- **WHEN** the folder of a listed repository was deleted
- **THEN** it is still listed and can be removed

#### Scenario: No repositories
- **WHEN** no repository is allowed to always run its hooks
- **THEN** the page says so instead of showing an empty list

### Requirement: Accessible settings
Every option SHALL be reachable with the keyboard and announced by screen readers with its name and state. The page SHALL stay usable at the smallest window size.

#### Scenario: Keyboard only
- **WHEN** the page opens and the user presses Tab repeatedly
- **THEN** the focus moves through the controls of the page and never to the hidden files

#### Scenario: Small window
- **WHEN** the window has its smallest size
- **THEN** all options can be reached by scrolling, and no text is cut off
