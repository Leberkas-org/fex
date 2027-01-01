# Spec Delta

## ADDED Requirements

### Requirement: Create a version
The system SHALL let the user enter a version of three numbers with an optional suffix, create the tag made of "v" and that version at the current commit, and push it. Before the user confirms, it SHALL name the tag, the commit and the remote, and say that this may start a release.

#### Scenario: Enter a version
- **WHEN** the user chooses "New version...", enters `0.1.0` and confirms
- **THEN** the tag `v0.1.0` exists at the current commit, here and on the server

#### Scenario: Entered with a "v"
- **WHEN** the user enters `v0.1.0`
- **THEN** the tag is named `v0.1.0`

#### Scenario: Not a version
- **WHEN** the entered text is not a version, such as `0.1` or `next`
- **THEN** the dialog says what is expected and cannot be confirmed

#### Scenario: Commit is not on the server
- **WHEN** the current commit is not part of any known branch of the remote
- **THEN** no tag is created and the app suggests pushing the branch first

#### Scenario: Uncommitted changes
- **WHEN** the repository has uncommitted changes
- **THEN** the dialog says that they will not be part of the version, and the user can still confirm

#### Scenario: No remote
- **WHEN** the repository has no remote
- **THEN** "New version..." is disabled

### Requirement: Suggest the next version
The dialog for a new version SHALL show the highest version in the history of the current commit, and suggest a next one that no tag has yet. It SHALL follow from the commits since then by the rules of Conventional Commits: a breaking change raises the first number, a feature the second, everything else the third. Before version 1.0.0, a breaking change raises the second number. The user can enter any other version.

#### Scenario: Features and fixes
- **WHEN** the latest version is `v0.1.0` or `v1.2.3`, and there are commits with `feat:` and `fix:` since then
- **THEN** `0.2.0` or `1.3.0` is suggested

#### Scenario: Only fixes
- **WHEN** the latest version is `v1.2.3` and there are commits with `fix:`, but none with `feat:`
- **THEN** `1.2.4` is suggested

#### Scenario: Breaking change
- **WHEN** a commit since `v0.1.0` or `v1.2.3` has a prefix with `!`, or a footer `BREAKING CHANGE:`
- **THEN** `0.2.0` or `2.0.0` is suggested

#### Scenario: Other commits
- **WHEN** no commit since `v1.2.3` has a known prefix
- **THEN** `1.2.4` is suggested

#### Scenario: Latest version has a suffix
- **WHEN** the latest version is `v1.3.0-beta.1`
- **THEN** `1.3.0` is suggested, or `2.0.0` if there is a breaking change since then

#### Scenario: First version
- **WHEN** no tag is a version
- **THEN** `0.1.0` is suggested

#### Scenario: Version on another branch
- **WHEN** the highest version is on another branch only
- **THEN** its number is not suggested again, and it is shown as the latest one only if the current branch has none

### Requirement: Explain the suggested version
The dialog for a new version SHALL say how many breaking changes, features, fixes and other commits there are since the latest version, and list the breaking changes, features and fixes.

#### Scenario: Changes since the latest version
- **WHEN** there are one feature, one fix and one commit with `docs:` since `v0.1.0`
- **THEN** the dialog names these numbers and lists the feature and the fix

#### Scenario: Nothing that users notice
- **WHEN** all commits since the latest version have prefixes such as `docs:` or `test:`
- **THEN** the dialog says so, and the user can still confirm

### Requirement: Create a tag
The system SHALL create a tag without a message, with a name the user enters, at the current commit or at a commit chosen in the history. The user SHALL choose between only creating it and also pushing it.

#### Scenario: Only create
- **WHEN** the user enters a name and chooses "Create only"
- **THEN** the tag exists here, the history shows it at its commit, and nothing is sent to the server

#### Scenario: Create and push
- **WHEN** the user enters a name and chooses "Create and push"
- **THEN** the tag exists at the commit here and on the server

#### Scenario: Invalid name
- **WHEN** the user enters a name that git does not allow
- **THEN** the reason is shown and no tag is created

#### Scenario: Commit is not on the server
- **WHEN** the user wants to push a tag for a commit that is not part of any known branch of the remote
- **THEN** the app says that the commit is uploaded without its branch, and continues only after confirmation

#### Scenario: No remote
- **WHEN** the repository has no remote
- **THEN** only "Create only" is offered

#### Scenario: Unfinished operation
- **WHEN** a merge, rebase or similar operation is unfinished
- **THEN** creating tags and versions is disabled

### Requirement: Existing tags stay unchanged
The system SHALL never move or overwrite a tag, here or on the server, whatever the repository's configuration says.

#### Scenario: Name is taken here
- **WHEN** a tag with the entered name, or one that differs only in case, exists here at another commit
- **THEN** the app says so and nothing is changed

#### Scenario: Name is taken on the server
- **WHEN** the tag does not exist here, but the server has a different one with this name
- **THEN** the server's tag stays unchanged, no new tag remains here, and the app says that the name is taken

### Requirement: Push a tag
When pushing a tag, the system SHALL send only that tag and the commits it needs, to the remote that the current branch follows or else the only remote.

#### Scenario: Several remotes
- **WHEN** the repository has several remotes and the current branch follows none
- **THEN** the user chooses one before anything is created

#### Scenario: Other tags
- **WHEN** there are other tags that are not on the server
- **THEN** they are not pushed, even if the configuration asks for it

#### Scenario: Push fails
- **WHEN** the tag was created and the push fails or is cancelled
- **THEN** the tag stays here, git's message is shown after a failure, and the app says how to push it again

#### Scenario: Push again
- **WHEN** the user enters the name of a tag that exists here at the same commit, and chooses to push
- **THEN** the existing tag is pushed

#### Scenario: Already on the server
- **WHEN** the same tag is on the server already
- **THEN** the app says so and the server stays unchanged
