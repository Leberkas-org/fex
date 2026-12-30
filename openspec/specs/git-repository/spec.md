# git-repository Specification

## Purpose

Defines how the app recognizes a git repository, shows its state and keeps it current, and which programs may run on its behalf, so that opening an untrusted folder is safe.

## Requirements

### Requirement: Recognize repositories
The system SHALL recognize when the open folder is a git working folder or lies inside one, without delaying the display of the folder.

#### Scenario: Open a subfolder
- **WHEN** the user opens a folder below the root of a repository
- **THEN** the git features are shown for that repository

#### Scenario: Outside a repository
- **WHEN** the open folder is not inside a repository
- **THEN** no git features are shown

#### Scenario: Worktree or submodule
- **WHEN** the user opens a linked worktree or a submodule
- **THEN** the git features are shown for that worktree or submodule

#### Scenario: Git refuses the repository
- **WHEN** git refuses to open the repository, for example because it belongs to another user
- **THEN** the pane shows git's message and the app does not change git's settings

### Requirement: Git is optional
The system SHALL work without git installed.

#### Scenario: No git
- **WHEN** git cannot be found and the user opens a repository
- **THEN** the folder is shown as usual, without git features or an error

### Requirement: Current branch
The system SHALL show the current branch and how many commits it is ahead of and behind its upstream branch. The settings decide whether they are shown in the status bar, the command bar or both, and whether the status bar shows the numbers.

#### Scenario: Ahead and behind
- **WHEN** the branch has two commits that its upstream lacks and lacks one that its upstream has
- **THEN** the status bar shows the branch name with 2 ahead and 1 behind

#### Scenario: Branch in the command bar
- **WHEN** Powerline is off, or the user has chosen the command bar for the branch
- **THEN** the command bar shows the branch name with the numbers of commits ahead and behind

#### Scenario: No branch
- **WHEN** a commit is checked out directly instead of a branch
- **THEN** the short commit id is shown and marked as not being a branch

#### Scenario: Empty repository
- **WHEN** the repository has no commits yet
- **THEN** the name of the future branch is shown

### Requirement: Stay current
The system SHALL update the shown git state when the repository changes, including changes made by other programs.

#### Scenario: Commit in a terminal
- **WHEN** the user commits in a terminal while the repository is open in the app
- **THEN** the branch, history and changes update without a manual refresh

#### Scenario: Refresh
- **WHEN** the user presses F5
- **THEN** the git state is read again

### Requirement: Background reading does not interfere
Reading git state SHALL NOT change the repository or make git commands in other programs fail, and SHALL NOT prevent the repository folder from being renamed, moved or deleted.

#### Scenario: Commit during a refresh
- **WHEN** the user commits in a terminal while the app is reading the state
- **THEN** the commit is not refused because of a lock held by the app

#### Scenario: Rename the repository folder
- **WHEN** the repository is open in one tab and the user renames its folder from another
- **THEN** the rename succeeds

### Requirement: Programs only from PATH
The system SHALL start git only from an absolute folder listed in PATH, and SHALL NOT use programs from the opened folder or its repository.

#### Scenario: Git in the opened folder
- **WHEN** the opened folder contains a file named `git.exe`
- **THEN** that file is not started

#### Scenario: Relative or inner PATH entry
- **WHEN** PATH contains a relative entry such as `.`, or a folder inside the opened repository
- **THEN** that entry is ignored for git and for the programs that git starts

### Requirement: Repositories do not choose programs
The system SHALL prevent programs named in the repository's own configuration from running. Programs named in the user's or the system's git configuration SHALL keep working.

#### Scenario: Harmful setting
- **WHEN** the repository's configuration names a command for file monitoring, filters, signing, credentials or connections
- **THEN** opening the repository and running commands from the app does not start that command

#### Scenario: Credential manager
- **WHEN** the user's own configuration names a credential manager and a push needs a sign-in
- **THEN** that credential manager is used

#### Scenario: Setting cannot be neutralized
- **WHEN** a command cannot run without a program named only by the repository
- **THEN** the command is not run and the app states which setting is the reason

### Requirement: Background work never runs hooks
Reading git state SHALL NOT run hooks, even in repositories whose hooks are approved.

#### Scenario: Refresh in an approved repository
- **WHEN** the state is refreshed in a repository with approved hooks
- **THEN** no hook runs

### Requirement: Ask before skipping hooks
Before a user's command that would trigger hooks of an unapproved repository, the system SHALL name those hooks and let the user continue without them, approve them, or cancel. Continuing without them SHALL be the default choice.

#### Scenario: Continue without hooks
- **WHEN** the user commits, the repository has a `pre-commit` hook, and the user continues without hooks
- **THEN** the commit is made, the hook does not run, and the app asks again next time

#### Scenario: Cancel
- **WHEN** the user cancels the question
- **THEN** the command does not run and an entered commit message is kept

#### Scenario: No matching hook
- **WHEN** the repository has only hooks that the command does not trigger
- **THEN** the command runs without a question

### Requirement: Approve hooks per repository
The system SHALL let the user approve the hooks of one repository. Its hooks then run with the user's commands and the app no longer asks. The approval SHALL be stored outside the repository.

#### Scenario: Approve
- **WHEN** the user chooses to always run hooks in this repository
- **THEN** the hooks run now and with later commands, without a question, also after a restart

#### Scenario: Another copy
- **WHEN** the user opens another clone of an approved repository
- **THEN** the app asks again for that clone

#### Scenario: Changed hooks
- **WHEN** the hooks of an approved repository change
- **THEN** they run without a new question, as the approval stated

#### Scenario: Withdraw approval
- **WHEN** the user withdraws the approval in the branch menu
- **THEN** the next command that would trigger a hook asks again

### Requirement: Show the origin
The branch menu SHALL show the address of the remote `origin` without a password, and open its website in the default browser.

#### Scenario: Repository on GitHub
- **WHEN** the origin is `git@github.com:owner/name.git` and the user chooses it in the branch menu
- **THEN** `https://github.com/owner/name` opens in the default browser

#### Scenario: Origin without a website
- **WHEN** the origin is a folder or its website cannot be known
- **THEN** its address is shown and cannot be chosen

#### Scenario: No origin
- **WHEN** the repository has no origin
- **THEN** the branch menu shows no address
