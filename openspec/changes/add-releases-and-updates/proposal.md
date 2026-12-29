# Proposal

## Why

fex can only be used by building it from source, and there is no way to get a newer version to someone who has it. With the public repository `Leberkas-org/fex`, it can be released there and keep itself up to date.

## What Changes

- Every release offers a setup program for Windows x64 that installs fex for the current user, without administrator rights.
- An installed fex looks for new versions in the background and downloads them. A button offers to restart into the new version; otherwise it is installed when fex is closed.
- Restarting for an update brings back all windows and tabs.
- An update never interrupts running file or git operations.
- A release pull request collects the changes since the last release. Merging it creates the version, the changelog and the release.
- A release becomes visible only after its files were built, tested and uploaded.
- **BREAKING**: settings, the session and caches move from `%LocalAppData%\fex` to `%AppData%\fex`. Existing data is not taken over. The old folder becomes the installation folder, which is emptied by setup and uninstalling.
- **BREAKING** for contributors: commit subjects need a prefix such as `feat:` or `fix:`.

Out of scope for this change:

- Signing the setup program. Windows will probably warn when it is started.
- ARM64, a portable version, preview versions and other package sources such as winget.
- A setting to turn updates off, and showing release notes in the app.

## Capabilities

### New Capabilities

- `app-updates`: how an installed app finds, downloads and installs new versions, and what happens to the user's data.
- `app-releases`: how versions are created and published, and what a release contains.

### Modified Capabilities

None. `session-restore` already describes what the restart relies on.

## Impact

- **Code:** startup and shutdown in `Program.cs` and `App.axaml.cs`, `AppServices`, the command bar, and the tracking of running operations. `spikes/Fex.EndToEnd` uses the settings folder and has to follow.
- **Dependencies:** adds Velopack to `Fex.App`, and its command line tool to the repository.
- **CI:** adds a release workflow and the release-please configuration.
- **GitHub:** Actions must be allowed to create pull requests, in the repository and possibly in the organization.
- **Network:** installed copies contact GitHub regularly.
- **Overlap:** `add-explorer-conveniences` also changes the command bar and `AppServices`, and should be committed first.
