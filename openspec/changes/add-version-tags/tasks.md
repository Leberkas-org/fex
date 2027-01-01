# Tasks

Tests that push do so only between temporary folders and only with `FEX_PUSH_TESTS=1`, like the existing ones. UI tests run headless. No test may push to a real server.

## 1. Version numbers

- [x] 1.1 Add the type for versions to `Fex.Core/Git` (design decision 7); verify unit tests cover input with and without "v", missing numbers, leading zeros, suffixes, build information, very large numbers, order including suffixes, and the suggestions of the spec

## 2. Creating a tag

- [x] 2.1 Add `GitCommand.CreateTag` with title, name checks and creation without a remote; verify tests cover the current and an older commit, invalid names, a leading "-", a name taken in the same and in another case, a taken name whose tag does not lead to a commit, an unfinished operation, and `tag.gpgSign=true`
- [x] 2.2 Add its hooks to `GitHooks.TriggeredBy` and its name to the question about hooks; verify tests cover that an unapproved `reference-transaction` hook is asked about and does not run

## 3. Pushing a tag

- [ ] 3.1 Move what `Push` and tags share into one place; verify the existing push tests still pass with `FEX_PUSH_TESTS=1`
- [ ] 3.2 Push the created tag (design decisions 3 and 4); verify push tests cover a new tag, only this tag being sent with `push.followTags=true`, a repeated push after a failure, a tag that is already on the server, a taken name on the server that leaves no tag here, and hooks of the sender and the receiver
- [x] 3.3 Check whether the commit is on the server and add `AskAboutUnpushed` (design decisions 1 and 5); verify tests cover `Refuse`, `Ask` and `Push`, and that nothing is created before the answer
- [ ] 3.4 Handle cancelling; verify tests cover that a cancelled push leaves the tag here and the next command can start

## 4. User interface

- [x] 4.1 Add the dialog (design decision 8); verify headless tests cover the suggestion, the consequence following the input, invalid versions, the hint about uncommitted changes, "Create only" without a remote, Enter and Escape, and names for screen readers
- [x] 4.2 Add "New version..." and "New tag..." to the branch menu and `RepositoryCommands`, including the questions about the remote and about commits that are not on the server; verify headless tests cover both commands, their disabled states, cancelling each question, and a commit made while the dialog is open
- [x] 4.3 Add "Tag..." to the commit details; verify headless tests cover an older commit, the new name appearing in the history, and the button following the state of the repository
- [ ] 4.4 Say how to push again after a failed push; verify a test covers the message and that following it pushes the tag

## 5. Conventional Commits

- [x] 5.1 Read the changes since the latest version and derive the suggestion (design decision 7); verify tests cover all prefixes, footers, versions before and after 1.0.0, previews, merges, versions on other branches and taken numbers
- [x] 5.2 Show the numbers and the list of changes in the dialog; verify headless tests cover the summary, a long list, the hint about changes nobody notices, and a second click while the commits are read
- [x] 5.3 Keep `docs/releasing.md` in line with `release.yml`; fex itself is released by merging the pull request of release-please, not with this dialog

## 6. Integration checks

- [ ] 6.1 Run all tests, also with `FEX_PUSH_TESTS=1`; verify they pass
- [x] 6.2 Publish as Native AOT to `artifacts/publish`; verify there are no new warnings
- [ ] 6.3 Walk through every scenario of this change with temporary repositories; verify results are recorded in `docs/scenarios.md`
