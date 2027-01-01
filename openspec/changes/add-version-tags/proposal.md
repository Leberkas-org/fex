# Proposal

## Why

Many repositories publish a release when a version tag arrives on the server. fex shows tags but cannot create them, and its Push sends only the current branch, so publishing a version still needs a terminal.

## What Changes

- "New version..." in the branch menu: the user enters a version such as `0.1.0`, and fex creates the tag `v0.1.0` at the current commit and pushes it. The next version is suggested from the commits since the latest one, by the rules of Conventional Commits, and the dialog lists what has changed.
- "New tag..." in the branch menu: creates a tag with any name at the current commit, with or without pushing it.
- "Tag..." in the details of a commit: the same for that commit.
- A version is only created from a commit that is on the server. For other tags fex asks first.
- Existing tags are never moved or overwritten, neither here nor on the server.

Out of scope: deleting and moving tags, tags with a message or signature, release notes, checking the prefixes of commits, settings for other rules, and creating releases on GitHub or elsewhere.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `git-commands`: new requirements for creating versions, creating tags and pushing tags.
- `git-history`: the details of a commit offer to tag it.

## Impact

- `src/Fex.Core/Git`: a new command with its checks and hooks, and the rules for version numbers.
- `src/Fex.App/Git` and `src/Fex.App/Windows`: branch menu, commit details, and a dialog for tags.
- No new dependencies and no new settings.
