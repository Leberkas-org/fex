# Tasks

Tests create their repositories in temporary folders, with `GIT_CONFIG_GLOBAL` and `GIT_CONFIG_SYSTEM` pointing to test files, and never contact real remotes or Gravatar. UI tests run headless.

## 1. Running git safely

- [x] 1.1 Confirm the mockup with the user; verify agreed changes are reflected in `mockup.html` and the specs
- [x] 1.2 Find git through PATH; verify tests cover a `git.exe` in the opened folder, relative entries, entries inside the repository, links into it, and no git at all
- [x] 1.3 Implement the runner with read and command calls, clean environment, argument lists and cancellation; verify tests cover inherited `GIT_DIR`, a branch name starting with `-`, unusual file names, and that cancelling ends child processes
- [x] 1.4 Read the configuration by scope and override the program settings from design decision 3; verify a test plants a marker command in every listed setting, including through an included file and a worktree configuration, and none runs
- [x] 1.5 Keep the user's own programs working; verify tests with a credential helper, a filter and a signing program in the global test configuration
- [x] 1.6 Refuse commands that need a required filter defined only by the repository; verify a test checks the message and that nothing was changed
- [x] 1.7 Publish with Native AOT; verify there are no new warnings

## 2. Repository state

- [x] 2.1 Find the repository root on the device threads; verify tests cover subfolders, worktrees, submodules, damaged `.git` and folders outside a repository
- [x] 2.2 Read branch, upstream and counts; verify tests cover no commits, no upstream, a deleted upstream and a directly checked out commit
- [x] 2.3 Implement the repository actor with shared use, generations and reading only what is visible; verify TestKit tests cover two tabs on one repository, late results and stopping with the last tab
- [x] 2.4 Implement the watcher; verify integration tests cover a commit from outside, a worktree, overflow, and renaming the root while it is watched
- [x] 2.5 Verify with a test that repeated reads during commits from another process never make those commits fail and never run a hook

## 3. Branch button and pane

- [x] 3.1 Show the branch button in the command bar; verify headless tests cover counts, no branch, no commits and hiding outside repositories
- [x] 3.2 Host the repository pane beside the file preview and switch by selection; verify headless tests cover file, folder, several items, no selection, a hidden pane, and keeping view and scroll position
- [x] 3.3 Show git's message when it refuses a repository; verify with a test using a simulated refusal

## 4. History

- [x] 4.1 Read commits in pages from recorded tips; verify tests cover merges, tags, several roots and mailmap addresses and a commit added between pages
- [x] 4.2 Implement lane assignment as a pure function; verify unit tests cover linear history, merges, merges with three parents, crossing branches, more lanes than fit, and the same result across page borders
- [x] 4.3 Build the virtualized graph control for light, dark and contrast themes; verify headless pictures against the mockup
- [x] 4.4 Draw initials with a stable color per author; verify tests cover one name, several names, non-Latin names, an empty name and the same author in two repositories
- [x] 4.5 Implement the avatar service with storage; verify tests against a local stand-in cover the documented example hash, not found, too large, damaged, slow and offline answers, one request per author, and no repeat after a restart
- [x] 4.6 Add the offer and the setting; verify headless tests show that nothing is requested before consent or after turning it off, and that turning it off deletes stored pictures
- [x] 4.7 Publish with Native AOT and compare the size with and without web requests; verify a real picture loads after consent and the size is reported to the user
- [x] 4.8 Show commit details with changed files and copying the id; verify tests cover a normal, a first and a merge commit
- [x] 4.9 Add keyboard use and UI Automation; verify headless tests for the arrow keys and the announced text
- [x] 4.10 Measure a repository with at least 100,000 commits; verify the time to the first page and UI stalls are recorded in `docs/performance.md` and stalls stay under 50 ms

## 5. Hooks and commands

- [x] 5.1 Detect which existing hooks a command would trigger; verify tests cover each command, `.sample` files, a hooks folder inside the repository and the user's own hooks folder
- [x] 5.2 Build the hook question and store and withdraw approvals; verify tests cover all three choices, a restart, another clone and changed hooks
- [x] 5.3 Implement running one command at a time with progress, cancel and error display without credentials; verify tests cover two tabs, a blocked remote and an address with a password
- [ ] 5.4 Implement fetch and push; verify tests against a local bare remote cover a new branch, several remotes, a refused push, and configured forced and mirror pushes that must not overwrite anything
- [x] 5.5 Implement pull, showing unfinished operations and abort; verify tests cover fast forward, merge, rebase, diverged without a configured method, conflicts, abort and finishing outside
- [x] 5.6 Implement the branch menu with filter, switching and creating; verify tests cover remote branches, changes in the way, and invalid and existing names
- [x] 5.7 Clone a pasted address; verify tests cover recognized and refused addresses, an existing folder, failure, cancel, files in the clipboard, and the address bar
- [x] 5.8 Offer a pasted address as `origin` inside a repository; verify tests cover adding, replacing and declining

## 6. Changes and commit

- [x] 6.1 List changes and keep ticks while the list updates; verify tests cover each kind of change, unusual names, and unticked files staying unticked
- [x] 6.2 Commit the ticked files; verify tests cover new, deleted and renamed files, a file staged outside, a message starting with `#`, and an unchanged staged state after a refused commit
- [x] 6.3 Build the Changes view with message box and button; verify headless tests cover the disabled states, opening an entry, and keeping the message after cancel or failure

## 7. Integration checks

- [ ] 7.1 In the published app, push to and pull from a private test repository of the user's choice with Git Credential Manager; verify sign-in works and no console window appears
- [ ] 7.2 Walk through every scenario of this change; verify results are recorded in `docs/scenarios.md` and deviations are resolved or accepted by the user
- [x] 7.3 Measure start time and folder loading inside a repository; verify the targets of v1 still hold
