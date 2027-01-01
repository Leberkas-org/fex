# Spec Delta

## MODIFIED Requirements

### Requirement: Start Claude Code in the current folder
The command bar SHALL offer a button that starts a new Claude Code session in the folder shown in the active tab and opens it in a terminal window. It SHALL be a background session that keeps running when the window is closed, and it SHALL work directly in that folder, not in a copy. If Claude Code has no background sessions, the button SHALL start a session that ends with its window. When the user leaves the session, the window SHALL stay open with a PowerShell prompt in the same folder.

#### Scenario: Start a session
- **WHEN** a tab shows a folder and the user presses the button
- **THEN** a terminal window opens in front with a new Claude Code session for that folder

#### Scenario: Close the window
- **WHEN** the user closes the terminal window while Claude is working
- **THEN** Claude continues, and the session can be opened again from the list of sessions

#### Scenario: Claude edits a file
- **WHEN** the folder is in a git repository and Claude edits a file in the new session
- **THEN** the file in this folder is changed, and no git worktree is created for the session

#### Scenario: Leave the session
- **WHEN** the user leaves the session, or Claude Code stops with an error
- **THEN** its last output stays readable and the user can type further commands

#### Scenario: Folder is not trusted yet
- **WHEN** Claude Code has never been used in the folder
- **THEN** its question whether to trust the folder appears in the terminal window, and the session starts after the user agrees

#### Scenario: No background sessions
- **WHEN** the installed Claude Code has no background sessions, or they are turned off in its settings
- **THEN** the button starts a session that ends with its window
