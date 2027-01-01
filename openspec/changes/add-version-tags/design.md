# Design

## Context

See proposal.md for the motivation. `GitCommands` runs one `GitCommand` at a time per repository. If it needs an answer, it returns a result such as `AskAboutHooks` before anything has happened, and `RepositoryCommands` asks and runs the command again. `Push` names exactly one branch, so no tag goes with it.

## Goals / Non-Goals

**Goals:** creating and pushing is one command for the user and for the repository's queue; the same safety rules as for `Push`.

**Non-Goals:** knowing whether a tag really starts a release. The dialog only says that it may.

## Decisions

### 1. One command for both dialogs
`GitCommand.CreateTag(Name, Target, Remote, Unpushed)`. `Remote` is null for "Create only". `Unpushed` says what to do with a commit that is not on the server: `Refuse` (versions), `Ask` (tags, first try) or `Push` (after the user agreed). `Ask` leads to a new result `AskAboutUnpushed`, like the question about hooks.

A version is only a name with stricter rules, so it needs no command of its own. Two commands, create and then push, were rejected: another command could run between them, and hooks would be asked about twice.

### 2. Order of the steps
1. Check the name with `check-ref-format refs/tags/<name>` and refuse a leading "-".
2. Compare with the names of all tags, ignoring case. `ReadReferences` leaves out tags that do not lead to a commit, so this reads `refs/tags` itself. The exact name at the same commit is allowed when pushing.
3. When pushing, check the addresses, then whether the commit is on the server.
4. Ask about hooks.
5. Create the tag, unless it exists.
6. Push it.

Everything that can be refused locally is therefore refused before anything changes.

### 3. The server decides whether a name is taken
fex does not ask with `ls-remote` first. That would cost a second connection and could be outdated a moment later. Without force, git refuses to replace a tag: `[rejected] (already exists)`. If this run created the tag, it is then removed again with `update-ref -d` and its expected value, so that only this very tag can be deleted. After any other failure it stays, because it is unknown whether the server has received it.

If git reports the tag as up to date, fex says that it is already on the server.

### 4. Arguments
- `tag --no-sign --end-of-options <name> <commit>`. Without `--no-sign`, the setting `tag.gpgSign` would make git open an editor for a message.
- `push --progress --porcelain --no-force --no-follow-tags --no-recurse-submodules --end-of-options <remote> refs/tags/<name>:refs/tags/<name>`, with the rules of `Push` for addresses on this computer, `--receive-pack` and hooks of the receiver. These parts are shared with `Push`, not copied.

### 5. Whether a commit is on the server
`for-each-ref --contains <commit> --count=1 refs/remotes/<remote>/`. This uses what the last fetch or push has seen and needs no connection.

### 6. Hooks and cancelling
`GitHooks.TriggeredBy` returns `reference-transaction`, and also `pre-push` when pushing. Creating a tag takes only a moment and is not cancelled halfway. The push can be cancelled, so the command does not call `BeginChanges`.

### 7. Version numbers
A small type in `Fex.Core/Git` parses, compares and suggests versions by the rules of Semantic Versioning, including suffixes and no leading zeros. Build information (`+...`) is refused. Only tags that start with "v" count as versions. 

The suggestion comes from the commits between the highest version that the current commit contains and that commit, without merge commits, as in `scripts/release-notes.sh`. Versions on other branches do not count, but their numbers are skipped. `perf:` and `revert:` count as fixes. A preview already stands for a change as big as its numbers say, so only a bigger one leads beyond it.

The commits are read once before the dialog opens, for at most five seconds. If that fails, the suggestion comes from the names of the tags alone. A suggestion that arrives later would replace what the user is typing.

### 8. Dialog
One new window in `Fex.App/Git`, used for both commands: name, a line with the consequence that follows the input, a hint, and one or two confirming buttons. `InputWindow` stays as it is for branches. While the dialog is open, it asks for `RepositoryParts.Changes`, because changes are otherwise only read while something shows them. The commit is fixed when the dialog opens, so a commit made meanwhile is not tagged by accident.

If there are several remotes and none is followed, the question about the remote comes before the dialog for a version, so that the dialog can name it. For other tags it comes afterwards, because "Create only" needs no remote.

## Risks / Trade-offs

- [One click can start a public release] → The dialog names tag, commit and remote, and the button says "Create and push".
- [Known tags are outdated, so the suggested version is taken] → The server refuses it, nothing is left behind, and the message suggests fetching first.
- [The server's branch was reset since the last fetch] → The commit counts as being on the server although it is not. The push then uploads it, as git would.
- [Users who sign all tags get unsigned ones] → Accepted, since signing needs a message and possibly a password. They can use a terminal.
- [Tags with a message are preferred by some tools] → Accepted. Release workflows that react to a pushed tag do not distinguish them.
