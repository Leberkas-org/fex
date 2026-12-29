# git-commands Specification

## Purpose

Defines the everyday git commands offered inside a repository, so a normal edit, commit and push does not need another program.

## Requirements

### Requirement: Fetch
The system SHALL fetch from the current branch's remote, or the repository's default remote, only when the user asks for it.

#### Scenario: Fetch
- **WHEN** the user chooses Fetch
- **THEN** the remote branches and the behind count are updated and no local branch changes

### Requirement: Pull
The system SHALL pull the upstream of the current branch, following the user's git configuration for merging or rebasing.

#### Scenario: No conflicts
- **WHEN** the user pulls and the changes fit together
- **THEN** the current branch and the files contain the new commits

#### Scenario: Git needs a decision
- **WHEN** git refuses to pull because the branches have diverged and no method is configured
- **THEN** git's message is shown and nothing is changed

### Requirement: Unfinished operations
While a merge, rebase or similar operation is unfinished, the system SHALL say so, list files with conflicts, and disable pull, switch and commit.

#### Scenario: Conflicts after a pull
- **WHEN** a pull stops because of conflicts
- **THEN** the conflicting files are listed and the user can abort the pull

#### Scenario: Abort
- **WHEN** the user aborts the pull and confirms
- **THEN** the branch is back in its state before the pull

#### Scenario: Finished in a terminal
- **WHEN** the user finishes the operation in another program
- **THEN** the commands are available again

### Requirement: Push
The system SHALL push the current branch to its upstream and SHALL never overwrite commits on the remote, whatever the repository's configuration says.

#### Scenario: New branch
- **WHEN** the current branch has no upstream and the user pushes
- **THEN** the branch is created on the remote under the same name and set as upstream; with several remotes the user chooses one first

#### Scenario: Remote has newer commits
- **WHEN** the remote branch has commits that the local branch lacks
- **THEN** the push is refused, the remote stays unchanged, and the app suggests pulling first

### Requirement: Switch branch
The system SHALL let the user filter and switch to local and remote branches.

#### Scenario: Remote branch
- **WHEN** the user picks a remote branch without a local counterpart
- **THEN** a local branch that follows it is created and switched to

#### Scenario: Uncommitted changes in the way
- **WHEN** git refuses to switch because uncommitted changes would be overwritten
- **THEN** git's message is shown and the branch and files stay unchanged

### Requirement: Create branch
The system SHALL create a branch at the current commit and switch to it.

#### Scenario: Invalid name
- **WHEN** the user enters a name that git does not allow or that exists already
- **THEN** the reason is shown and no branch is created

### Requirement: Clone a pasted address
When the user pastes the address of a repository on a server into the file list or the address bar while the open folder is not inside a repository, the system SHALL clone it into a new folder there and open that folder. Addresses starting with `git@`, `ssh://`, and web addresses ending with `.git` SHALL be recognized.

#### Scenario: Paste an address
- **WHEN** the clipboard holds `git@github.com:Leberkas-org/fex.git` or `https://github.com/Leberkas-org/fex.git` and the user pastes in a folder
- **THEN** the repository is cloned into the new folder `fex` without a question, progress is shown, and the folder is opened afterwards

#### Scenario: Folder exists
- **WHEN** a folder or file with the repository's name exists already
- **THEN** nothing is changed and the reason is shown

#### Scenario: Cancel or failure
- **WHEN** the user cancels the clone or it fails
- **THEN** no partial folder remains, and git's message is shown after a failure

#### Scenario: Files in the clipboard
- **WHEN** the clipboard holds files
- **THEN** they are pasted as usual

### Requirement: Set origin from a pasted address
When the user pastes such an address inside a repository, the system SHALL ask whether to add it as the remote `origin`.

#### Scenario: No origin yet
- **WHEN** the repository has no `origin` and the user confirms
- **THEN** the address is added as `origin`, and fetch, pull and push can be used

#### Scenario: Other origin
- **WHEN** the repository has an `origin` with another address
- **THEN** the question names the current address, and it is replaced only after confirmation

#### Scenario: Decline
- **WHEN** the user declines
- **THEN** nothing is changed

### Requirement: List of changes
The Changes view SHALL list changed, new, deleted, renamed and conflicting files of the whole repository with their kind of change. Ignored files are not listed.

#### Scenario: Open a listed file
- **WHEN** the user opens an entry of the list
- **THEN** the active tab shows the folder of that file with the file selected

#### Scenario: Nothing changed
- **WHEN** no files are changed
- **THEN** the view states that there is nothing to commit

### Requirement: Commit ticked files
The system SHALL commit exactly the ticked files with their current content and the entered message. All listed files are ticked at first.

#### Scenario: Some files ticked
- **WHEN** three files are changed and the user commits with two ticked
- **THEN** the commit contains those two and the third stays changed

#### Scenario: File staged elsewhere
- **WHEN** a file was staged in a terminal and is not ticked
- **THEN** it is not part of the commit and stays staged

#### Scenario: List changes while ticking
- **WHEN** files change after the user has unticked some
- **THEN** unticked files stay unticked and new entries are ticked

#### Scenario: Missing message or files
- **WHEN** the message is empty or no file is ticked
- **THEN** the commit button is disabled

#### Scenario: Commit fails
- **WHEN** git or an approved hook refuses the commit
- **THEN** the message and ticks are kept, the staged state is as before, and the output is shown

### Requirement: Running commands
The system SHALL show that a command is running, let the user cancel a fetch, a push and the download part of a pull, and run only one command per repository at a time. The rest of the app SHALL stay usable.

#### Scenario: Slow remote
- **WHEN** a fetch waits for an unreachable server
- **THEN** the user can keep browsing and can cancel the fetch

#### Scenario: Same repository in two tabs
- **WHEN** a command runs and the same repository is shown in another tab
- **THEN** both show the running command and neither can start a second one

### Requirement: Failed commands
When a command fails, the system SHALL show git's own message without credentials contained in addresses. Every command SHALL come to an end, also after an unexpected error.

#### Scenario: Sign-in fails
- **WHEN** a push fails because the sign-in was refused
- **THEN** git's message is shown and the app does not wait for input that the user cannot give

#### Scenario: Unexpected error
- **WHEN** an error in the app itself stops a command
- **THEN** the reason is shown, the command is no longer shown as running, and the next command can start
