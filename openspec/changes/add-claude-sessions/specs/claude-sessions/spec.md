# Spec Delta

## Purpose

Defines how the app shows the Claude Code sessions on this computer, so users see where Claude works or waits for them and get back to a session with one click.

## ADDED Requirements

### Requirement: List all sessions
The system SHALL offer a list of all Claude Code sessions of the user on this computer, however they were started. Each entry SHALL show the session's name, its folder and its state.

#### Scenario: Sessions from different places
- **WHEN** one session was started with fex and another one in a terminal
- **THEN** the list shows both

#### Scenario: Open from the command bar
- **WHEN** the user presses the arrow beside the Claude Code button
- **THEN** the list opens, also if no session is running or Powerline is off

#### Scenario: Nothing is running
- **WHEN** no session is running
- **THEN** the list says so

#### Scenario: Session without a name
- **WHEN** Claude Code reports no name for a session
- **THEN** the entry shows the name of its folder instead

### Requirement: Order of the list
The list SHALL show running sessions in three groups: those that need the user, those that belong to the open folder, and all others. Sessions that are not running SHALL be in a collapsed group at the end that shows their number.

#### Scenario: Session in another folder needs the user
- **WHEN** a session in another folder waits for a permission
- **THEN** it is in the first group

#### Scenario: Old session that was waiting
- **WHEN** a session was waiting for the user and its process has ended
- **THEN** it is in the group of sessions that are not running, and does not count as one that needs the user

### Requirement: States
The system SHALL distinguish sessions that need the user, are working, have finished, are ready for the next message, and are not running. The marks SHALL differ in shape, not only in color, and have a name for screen readers. The mark of a working session SHALL turn while the app is active, unless animations are turned off in Windows.

#### Scenario: Permission
- **WHEN** Claude Code reports that a session waits for a permission
- **THEN** the entry says that it needs the user and that it waits for a permission

#### Scenario: Unknown state
- **WHEN** Claude Code reports a state that fex does not know
- **THEN** the session is shown as ready, and the other sessions are shown correctly

### Requirement: Sessions that belong to a folder
If a folder is inside a git repository, the sessions anywhere in that repository SHALL belong to it. Otherwise, only sessions started in exactly this folder SHALL.

#### Scenario: Subfolder of a repository
- **WHEN** a session was started in the root of a repository and the user opens a subfolder
- **THEN** the session belongs to the open folder

#### Scenario: Outside of repositories
- **WHEN** `D:\` is open, is not in a repository, and a session runs in `D:\notes`
- **THEN** the session does not belong to the open folder

#### Scenario: Similar names
- **WHEN** the repository `D:\shop` is open and a session runs in `D:\shop-old`
- **THEN** the session does not belong to the open folder

#### Scenario: No folder is shown
- **WHEN** the tab shows This PC or Quick access
- **THEN** no session belongs to it

### Requirement: Open a background session
The list SHALL offer to open each background session, running or not, in a new terminal window. Closing that window SHALL NOT stop the session.

#### Scenario: Come back to a session
- **WHEN** the user has closed the window of a working session and opens it from the list
- **THEN** a terminal window shows the same conversation, and Claude has continued in the meantime

#### Scenario: Session is not running
- **WHEN** the user opens a background session that is not running
- **THEN** it is started again with its conversation

#### Scenario: Folder is gone
- **WHEN** the folder of the session no longer exists
- **THEN** the tab shows an error with the reason

### Requirement: Stop a background session
The list SHALL offer to stop each running background session. If it is working, the system SHALL ask first, and say that the conversation is kept.

#### Scenario: Working session
- **WHEN** the user stops a working session
- **THEN** it is stopped only after the user confirms

#### Scenario: Waiting or finished session
- **WHEN** the user stops a session that is not working
- **THEN** it is stopped without a question and moves to the sessions that are not running

#### Scenario: Stopping fails
- **WHEN** Claude Code cannot stop the session
- **THEN** the tab shows an error with the reason, and the list shows the actual state

### Requirement: Sessions that are not in the background
The list SHALL mark sessions that are not background sessions with "In a terminal", and offer neither to open nor to stop them.

#### Scenario: Session in a terminal
- **WHEN** a session was started with `claude` in a terminal
- **THEN** its entry has the label and offers only to go to its folder

### Requirement: Go to the folder of a session
Every entry SHALL lead to the folder of its session. The system SHALL switch to a tab of the window that shows this folder, or open a new one.

#### Scenario: Folder is open in a tab
- **WHEN** another tab of the window shows the folder
- **THEN** that tab becomes active and no new one is opened

#### Scenario: Folder is not open
- **WHEN** no tab of the window shows the folder
- **THEN** it opens in a new active tab

### Requirement: Marks on tabs
A tab SHALL show the mark of the most urgent running session that belongs to its folder: needs the user, then working, finished, and ready. It SHALL show none if there is no such session.

#### Scenario: Two sessions
- **WHEN** one session of the folder is working and another one needs the user
- **THEN** the tab shows that Claude needs the user

#### Scenario: Restored tab
- **WHEN** a restored tab has not opened its folder yet
- **THEN** the app does not access the folder to find a mark

#### Scenario: Screen reader
- **WHEN** a screen reader reaches a tab with a mark
- **THEN** it reads the state together with the name of the tab

### Requirement: Current without disturbing
While a window of the app is active, a changed state SHALL be shown within 5 seconds for sessions started with the app, and within 40 seconds for all others. While none is active, the system SHALL NOT look for sessions. Looking SHALL NOT delay the first window, open a console window, or block the app.

#### Scenario: Return to the app
- **WHEN** a session has finished while the user worked in another program and the user returns to fex
- **THEN** its new state is shown within 3 seconds

#### Scenario: Session from the app needs the user
- **WHEN** a window of the app is active and a session started with its button asks for a permission
- **THEN** the mark and the segment show it within 5 seconds

#### Scenario: App in the background
- **WHEN** the user works in another program
- **THEN** the app starts no program to look for sessions

#### Scenario: List stays usable
- **WHEN** the list is open and states change
- **THEN** it stays open, and the focus stays on the same entry as long as that exists

#### Scenario: Claude Code does not answer
- **WHEN** a request to Claude Code takes longer than 10 seconds
- **THEN** it is ended, and no second one was started in the meantime

### Requirement: Leave the user's settings alone
The system SHALL NOT change the settings of Claude Code, neither those of the user nor those of a repository. The user's own hooks SHALL keep working in sessions started with the app.

#### Scenario: User has hooks
- **WHEN** the user has a hook for the end of a turn and starts a session with the app
- **THEN** that hook runs as in every other session

### Requirement: Only with background sessions
The system SHALL show the list, its arrow, the marks and the segment only if Claude Code is installed and supports background sessions.

#### Scenario: Old version
- **WHEN** the installed Claude Code has no background sessions, or they are turned off in its settings
- **THEN** nothing of this appears, and no error is shown

#### Scenario: One failure
- **WHEN** a single request fails after earlier ones have succeeded
- **THEN** the last known sessions stay visible

### Requirement: Accessible list
Everything in the list SHALL be reachable by keyboard and have names for screen readers that include the session. Escape SHALL close the list and return the focus. The list SHALL be usable at the smallest window size.

#### Scenario: Keyboard only
- **WHEN** the user opens the list, moves to the "Stop" button of a session and presses Enter
- **THEN** the same happens as with a click

#### Scenario: Screen reader
- **WHEN** a screen reader reaches such a button
- **THEN** it reads the action and the name of the session
