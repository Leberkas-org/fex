# Spec Delta

## Purpose

Defines how the app offers pinned folders in its Jump List, the menu of its taskbar icon, so users can open them without going through a window first.

## ADDED Requirements

### Requirement: Show pinned folders in the Jump List
The Jump List of the app SHALL show the Quick access folders in a group named "Quick access", in the order of Quick access. If Windows shows fewer entries than there are folders, the first ones SHALL be shown.

#### Scenario: Open the Jump List
- **WHEN** the user right-clicks the taskbar icon of the app
- **THEN** the group "Quick access" lists the pinned folders by name, in the same order as in the app

#### Scenario: More pins than entries
- **WHEN** Windows shows 10 entries and 14 folders are pinned
- **THEN** the first 10 folders are shown

#### Scenario: Folders with the same name
- **WHEN** two pinned folders have the same name and the user points at one of them
- **THEN** a tooltip shows its full path

#### Scenario: No pins
- **WHEN** no folder is pinned
- **THEN** the Jump List has no group "Quick access"

### Requirement: Follow the pins
The Jump List SHALL follow every change of the pins while the app is running, and keep its entries after the app has ended.

#### Scenario: Pin a folder
- **WHEN** the user pins a folder and opens the Jump List
- **THEN** the folder is listed

#### Scenario: Unpin a folder
- **WHEN** the user unpins a folder and opens the Jump List
- **THEN** the folder is not listed

#### Scenario: Move a pin
- **WHEN** the user moves a pin to another position
- **THEN** the Jump List shows the new order

#### Scenario: App is not running
- **WHEN** the app is closed, its icon is pinned to the taskbar and the user right-clicks it
- **THEN** the folders are listed

### Requirement: Open a folder from the Jump List
Choosing a folder in the Jump List SHALL open it in a new window in front.

#### Scenario: App is running
- **WHEN** the app is running and the user chooses a folder
- **THEN** a new window of the running app shows it and has the keyboard focus

#### Scenario: App is not running
- **WHEN** the app is not running and the user chooses a folder
- **THEN** the app starts, brings back the remembered windows and shows the folder in a new window in front of them

#### Scenario: Root of a drive
- **WHEN** the user chooses a pinned drive such as `D:\`
- **THEN** the window shows that drive

#### Scenario: Folder no longer exists
- **WHEN** the user chooses a folder that was deleted
- **THEN** a window opens and shows an error naming the folder

### Requirement: Respect removed entries
A folder that the user removes from the Jump List in Windows SHALL stay pinned in the app and SHALL NOT return to the Jump List until the user unpins it and pins it again.

#### Scenario: Remove an entry
- **WHEN** the user chooses "Remove from this list" for a folder and later pins another one
- **THEN** the removed folder is not listed, the other folders are, and Quick access still contains the removed one

#### Scenario: Restart
- **WHEN** the user has removed a folder and restarts the app twice
- **THEN** the folder is still not listed

#### Scenario: Pin again
- **WHEN** the user unpins a removed folder in the app and pins it again
- **THEN** the folder is listed

### Requirement: Turn the Jump List off
The settings page SHALL offer an option for the folders in the Jump List. It SHALL be on by default and apply at once.

#### Scenario: Turn off
- **WHEN** the user turns the option off
- **THEN** the Jump List has no group "Quick access", also after a restart
- **AND** the pins in the app are unchanged

#### Scenario: Turn on again
- **WHEN** the user turns the option on again
- **THEN** the pinned folders are listed, except those the user had removed

### Requirement: Never disturb the user
A problem with the Jump List SHALL NOT show a message, delay a window or end the app.

#### Scenario: Windows refuses the group
- **WHEN** a privacy setting of Windows does not allow the group
- **THEN** the app works as usual and shows no error

#### Scenario: Pinned network folder is unreachable
- **WHEN** a pinned folder lies on a server that does not respond
- **THEN** the Jump List is updated without waiting for it, and the folder is listed

### Requirement: Every normal copy has a Jump List
A copy installed by setup and one that was only built SHALL each keep the Jump List of their own taskbar icon. A copy that runs with a test profile SHALL NOT change any. Uninstalling SHALL remove the Jump List.

#### Scenario: Copy without setup
- **WHEN** the app was built from source and runs without a test profile
- **THEN** the pinned folders are listed at the icon of this copy

#### Scenario: Test profile
- **WHEN** the app runs with a test profile
- **THEN** it does not change any Jump List
- **AND** the option is visible but disabled, and the page says why

#### Scenario: Uninstall
- **WHEN** the user uninstalls the app
- **THEN** Windows no longer has a Jump List with folders for it
