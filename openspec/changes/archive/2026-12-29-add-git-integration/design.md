# Design

## Context

See `proposal.md` for motivation and `specs/` for behavior. Facts from the code that shape the approach:

- Preview plugins (`PreviewContract.cs`) take one file path and return finished data once. `PreviewPane` belongs to a window and shows one file.
- `ExplorerWindow.UpdateSelection` already decides what the preview pane shows, and passes null when there is not exactly one file.
- `FolderWatcher` watches only the open folder, without subfolders.
- Actors coordinate and view models display. The UI thread does no disk or process work.
- The app is published with Native AOT.

Tested on 2026-12-29 with git 2.35.1.windows.2 in throwaway repositories:

| Test | Result |
|---|---|
| `git status` with `core.fsmonitor` or `filter.x.clean` in the repository's config | Runs the named command |
| The same with `-c core.fsmonitor=false` or `-c filter.x.clean= -c filter.x.process= -c filter.x.required=false` | Runs nothing, status is correct |
| `git status` in the parent of a submodule whose own config sets `core.fsmonitor` | Runs the submodule's command; not with `-c core.fsmonitor=false` |
| `git status` after a file was touched | Runs the `post-index-change` hook; not with `GIT_OPTIONAL_LOCKS=0` |
| `git commit --no-verify` | Still runs `post-commit` and `reference-transaction` |
| `git commit` with `core.hooksPath` set to an empty folder | Runs no hook |
| `add -N` for new files, then `commit --only` with a path list | Commits exactly those files; another staged file stays staged |
| Renaming a repository folder while `.git` is watched | Denied |
| The same while the repository's root is watched with subfolders | Works |

## Goals / Non-Goals

**Goals:**

- Make opening an untrusted folder as safe as it is without git support.
- Keep one place that starts git, so that the safety rules cannot be bypassed.
- Leave the preview plugin contract unchanged.

**Non-Goals:**

- A general git library or a plugin interface for other version control systems.
- Protection against programs that the user configured or put in PATH.
- Protection against flaws in git itself.

## Decisions

### 1. Use the installed git program

All reading and changing goes through `git.exe`, with output formats meant for programs (`--porcelain=v2`, `-z`, explicit `--format`).

LibGit2Sharp was rejected: sign-in, SSH, hooks, signing and parts of the configuration would have to be rebuilt or would behave differently from the terminal, and it adds a native library to the AOT build. Reading `.git` directly was rejected because of the number of storage formats.

### 2. One git runner enforces the rules

`GitRunner` in `Fex.Core` is the only code that starts git. It offers two kinds of call, **read** and **command**, and applies the following to both:

- **Finding git:** walk through PATH, skip entries that are relative or lie inside the repository, and take the first `git.exe`. Start it by its absolute path, without a shell. Links are resolved before the check.
- **Environment:** PATH without the skipped entries, `NoDefaultCurrentDirectoryInExePath=1`, `GIT_TERMINAL_PROMPT=0`, `GIT_LITERAL_PATHSPECS=1`, `GIT_CEILING_DIRECTORIES` set to the root's parent, and no inherited variables that point to a repository, such as `GIT_DIR`.
- **Settings:** overrides are passed in environment variables (`GIT_CONFIG_COUNT`), which needs git 2.31. With `-c`, a name containing `=` would be ambiguous.
- **Arguments:** passed as a list, never as one command line. Branch names are passed as full refs or after `--end-of-options`, so that a name starting with `-` is not read as an option. Paths go through standard input.
- **Process:** no window, standard input closed after use, killed together with its children on cancel.

Reads also set `GIT_OPTIONAL_LOCKS=0`, always disable hooks, and use `--no-ext-diff`, `--no-textconv`, `--no-show-signature` and `--ignore-submodules=dirty`. The last one avoids running git inside submodules, whose configuration has not been checked.

### 3. Neutralize the repository's program settings

Before other calls, the runner lists the configuration with `git config --list --show-scope -z`, which runs nothing and follows includes. Settings with scope `local` or `worktree` that name programs are overridden:

| Setting in the repository | Override |
|---|---|
| `core.fsmonitor` | `false`, always |
| `core.hooksPath` | see decision 4 |
| `core.alternateRefsCommand` | user's value, otherwise a no-op, always |
| `filter.*.clean`, `smudge`, `process`, `required` | user's value, otherwise empty and not required |
| `gpg.program`, `gpg.*.program`, `gpg.ssh.defaultKeyCommand` | user's value, otherwise git's default |
| `credential.helper`, `credential.*.helper` | list reset, then the user's values added again |
| `core.sshCommand`, `core.askPass` | user's value, otherwise git's default |
| `merge.*.driver` | user's value, otherwise a command that fails, so that git reports a conflict |
| `diff.*.command`, `diff.*.textconv`, `diff.external` | user's value, otherwise empty |
| `remote.*.uploadpack`, `receivepack`, `vcs`, and `core.gitProxy` for `git://` | git uses the first value, so they cannot be overridden: commands with that remote are refused |
| `protocol.ext.allow` | never allowed |
| `gc.auto`, `maintenance.auto` | off, because cleaning up runs a hook and goes on after the command |
| `submodule.*.update` | commands never update submodules |
| `core.editor`, `sequence.editor`, `core.pager` | never needed; replaced by a no-op |
| `hook.*` in git versions with hooks in the configuration | treated as hooks, see decision 4 |

"User's value" is the last value with scope `system` or `global`.

If a repository filter with `required` has no user value, commands that would write or commit files with it are refused with an explanation, because running without it would store wrong content. The configuration is read again before every command and when it changes.

Asking whether to trust a repository was rejected as the main protection: people confirm such questions without reading. Ignoring the repository's configuration altogether is not possible in git, and would also lose remotes and upstream branches.

### 4. Hooks

- **Reads:** `core.hooksPath` always points to an empty folder owned by the app.
- **Commands without approval:** the same, unless the user's own configuration sets an absolute hooks folder outside the repository. That one is the user's choice and is used.
- **Commands with approval:** the repository's hooks folder is used as git would.

`--no-verify` was rejected because it skips only some hooks.

A table maps each command to the hooks it can trigger, including `reference-transaction` and `post-index-change`. Before a command, the app looks for existing hook files with those names, ignoring `.sample` files, and asks if it finds any. The question names the hooks and says that approved hooks also run after they have changed.

Approvals are stored in `AppSettings` as full root paths and compared without case. They cover hooks only, never the settings of decision 3. The hook files' content is deliberately not remembered: the user asked for "never ask again".

### 5. One actor per repository

A **repository actor** is shared by all tabs and windows showing the same root, and stops when the last one leaves. It owns the watcher, reads state, runs commands one at a time and publishes immutable snapshots, as the tab actor does. A generation number discards late results.

What is read depends on what is visible, so a repository costs little while the pane is hidden:

- **Branch button:** branch and counts, whenever the active tab is in a repository.
- **History:** only while that view is visible.
- **Changes:** only while the pane is visible, since the tab title shows the number of changes.

The root is found by looking for `.git` (a folder, or a file for worktrees and submodules) from the open folder upwards, on the existing device threads. Git confirms it afterwards. A folder that merely looks like a bare repository is ignored.

### 6. Watch the root, not `.git`

One watcher covers the root with its subfolders. It sees both file changes and `.git`, and does not block renaming the folder. For worktrees and submodules, whose git data lies elsewhere, a second watcher covers that folder.

Changes are merged. History and branch are read again only when `HEAD`, refs or `packed-refs` changed, and the list of changes at most once per second. Lock files and `.git/objects` are ignored. An overflow counts as "everything changed".

### 7. The repository view is its own control

The preview column hosts either `PreviewPane` or a new `RepositoryPane`. The choice is made where the window already decides what to preview: exactly one file selected shows the preview, anything else inside a repository shows the repository.

Extending the plugin contract with a graph result was rejected. It would need paging, selection and refresh, which contradicts its rule of one request and one finished result.

### 8. Graph

Commits are read in pages of 500 with `git log` in its default order by date, starting from branch, remote and tag tips that are recorded with the first page. Later pages use the same tips, so new commits cannot shift them. Keeping one git process open for scrolling was rejected because it would hold files of the repository open.

`--topo-order` was rejected because git then reads the whole history before the first commit. Commits of the same second or with wrong dates can come before their children in the default order. Each page is therefore sorted again, and across pages the graph leaves out the line.

Each commit is drawn as the author's picture, a 22-pixel circle with a border in the color of its line. Merge commits look the same; their lines already tell them apart.

Lane assignment is a pure function in `Fex.Core`: it takes the open lanes and the next commits, and returns the lanes and lines per row. This makes it testable without UI and lets it continue from page to page.

One virtualized control draws the visible rows, like the file list. Lanes are 26 pixels apart because of the pictures. As many are drawn as fit into 40% of the pane, between 2 and 8; further ones share the last lane. Colors come from a fixed set per theme, and contrast themes use the text color only. The current branch is also marked by a filled label and bold text.

### 9. Author pictures

Initials are drawn by the graph control itself. The color is picked from the author's email address, so it needs no storage.

**Consent:** asking Gravatar tells it the user's internet address and hashes of the authors' addresses. Such hashes can be matched to known addresses, so this can reveal who works on a private project. It is therefore off until the user accepts the offer in the History view. Turning it on by default was rejected for this reason. The setting is one for the whole app and has three states: undecided, on, off.

**Request:** `https://gravatar.com/avatar/<hash>?s=64&d=404&r=g`, where the hash is the SHA256 of the trimmed, lower-case address, as Gravatar documents it. `d=404` returns "not found" instead of a generic picture, so the app can show initials. Addresses follow the repository's mailmap. The host is fixed, redirects are not followed, and no repository content reaches the request except the hash.

**Loading:** an avatar service in `Fex.Core` loads pictures for visible commits only, one request per author, at most four at a time, with a timeout. Answers over 256 KB are dropped. Pictures are decoded off the UI thread and limited to 64 pixels.

**Storage:** pictures are kept under `%LOCALAPPDATA%\fex\avatars`, named by hash, for 7 days. "Not found" is stored for the same time, network failures are retried after 10 minutes. Gravatar's documentation states no caching rule or request limit, so these values are our own; an answer that asks to wait is respected.

The service sits behind an interface, so tests never contact Gravatar and other sources could follow later.

### 10. Commands

- **Commit:** new ticked files are first added with `add --intent-to-add`, then `commit --only` receives all ticked paths. For renames both paths are passed. If the commit fails, those intents are removed again. The message is passed as a file in the app's own folder, so lines starting with `#` are kept.
- **Push:** always with an explicit source and target ref and mirroring disabled. A configured forced refspec therefore has no effect. For a remote on this computer git also runs the receiving side here, so its hooks are part of the question and its settings are overridden too.
- **Clone:** only for addresses the user pastes, in the forms `git@server:path`, `ssh://` and `https://...git`. It starts without asking, into a new folder with the repository's name. Only the user's own settings apply, no hooks run, and cancelling deletes the new folder.
- **Origin:** pasting an address inside a repository offers to add it as `origin`, or to replace the address if there is one.
- **Pull:** a fetch, which can be cancelled, followed by a local pull from the fetched branch, which cannot. This way cancelling never interrupts a merge.
- **Abort:** `merge --abort` or `rebase --abort`, depending on what is unfinished, after a confirmation.

Commits are disabled during an unfinished merge, because git refuses to commit single files then.

Output shown to the user has credentials removed from addresses.

## Risks / Trade-offs

- [A setting that starts a program is missing from the table, or a later git version adds one] → Tests plant a marker command in every listed setting and run every call. Check git's release notes when raising the tested version. This remains the main residual risk.
- [Git started by approved hooks or filters does not follow these rules] → Accepted, since the user approved or configured them.
- [Commits without hooks can lack checks the team expects] → The question before the command names the skipped hooks.
- [Profile pictures reveal authors and the user's internet address to Gravatar] → Off until accepted, only visible commits, stored for 7 days.
- [Web requests enlarge the AOT build] → Measure in the avatar task and report the difference.
- [Git's messages depend on version and language] → Decisions use exit codes and formats for programs. Messages are only displayed.
- [Status is slow in very large repositories] → Limited rate, only while visible, cancelled when the repository is left. The file list never waits for it.
- [Many changes in ignored folders such as build output cause reads] → Merging and the one-second limit; measure during implementation.
- [Overlap with unfinished work in `add-file-explorer-v1`] → Start after its open tasks for the command bar and layout, and archive v1 first.

## Migration Plan

The new settings have defaults, so existing settings files stay valid. Removing the feature leaves repositories unchanged.

## Open Questions

None. The oldest supported git version is 2.31, because of how settings are overridden. Testing uses 2.35.1.
