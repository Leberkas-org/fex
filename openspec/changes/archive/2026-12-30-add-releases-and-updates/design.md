# Design

## Context

See `proposal.md` for motivation and `specs/` for behavior. Facts that shape the approach, checked on 2026-12-29:

- fex is published with Native AOT as one program and three native libraries. CI already does this. The repository has no version number yet.
- Velopack installs to `%LocalAppData%\{packId}`. Setup and uninstalling replace or delete the whole folder; an update only replaces `current` in it.
- fex keeps its data in `%LocalAppData%\fex`, set in `App.axaml.cs`. The end-to-end spike builds the same path.
- Velopack installs a downloaded update at the next start unless this is turned off. A second start of fex only passes its arguments to the running instance.
- `WaitExitThenApplyUpdates` waits 60 seconds for the app to end, then kills it.
- File operations can wait for the user for hours. Nothing counts the running ones.
- When all windows are closed one by one, the session keeps only the last. `SessionStore.Freeze` prevents that when Windows shuts down.
- Tags and releases created with the default token of GitHub Actions do not start other workflows.
- The latest stable version of the Velopack library and tool is 1.2.161.

Tried on 2026-12-29: Velopack works with Native AOT and adds no warnings. A native program found, downloaded and recognized an
update from a local folder, and read the releases on GitHub. The files for a release are:

| File | Size |
|---|---|
| `fex-win-Setup.exe` | 35 MB |
| `fex-0.1.1-full.nupkg` | 28 MB |
| `fex-0.1.1-delta.nupkg` | 17 KB, for the same program with another version number |
| `releases.win.json` | the list that installed copies read |

## Goals / Non-Goals

**Goals:**

- No network or disk access for updates on the UI thread.
- No test contacts GitHub or installs anything on the developer's account.
- No secrets beyond the default token of GitHub Actions.

**Non-Goals:**

- An own update server or installer.
- Moving data from the old folder.

## Decisions

### 1. Pack id `fex`, data in `%AppData%\fex`

The id names the installation folder and the downloads, and is hard to change after the first release. The user chose `fex`. The data therefore has to leave `%LocalAppData%\fex`, or every uninstall and repeated setup would delete it. `%AppData%` is the place Velopack recommends for data that should survive.

Everything moves together, including the caches. Splitting them would need two folders in `AppServices` for little gain. The path is built in one place that names the profile as well, so `FEX_PROFILE` works as before.

Another id with the data left in place was rejected by the user. Moving old data was rejected because only test configurations exist.

### 2. Velopack runs first and does not install at startup

`VelopackApp.Build().SetAutoApplyOnStartup(false).Run()` is the first statement in `Main`, before `SingleInstance`, because setup and uninstalling start the app with special arguments. Installing at startup is off because a second start would otherwise update underneath open windows.

### 3. An updater behind an interface

`Fex.App` gets an update service in `AppServices` that hides Velopack behind a small interface: find and download, the ready version, and install after exit with or without restart. Tests replace it. In a copy that is not installed, or with `FEX_PROFILE` set, it does nothing.

- It first looks 10 seconds after the start, then every 6 hours, on a background thread. Only one search runs at a time.
- It reads the public releases with `GithubSource`, without a token. GitHub allows 60 such requests per hour and address, which is far more than needed.
- An update left from an earlier run is offered right away through `UpdatePendingRestart`.
- Errors are swallowed at this one place, because the specification asks for silence. They are written to the debug output.

### 4. Install after the app has ended

`App` decides at the end whether to install; `Program.Main` starts the updater after the Avalonia lifetime has returned and the services are disposed. Session and settings are written by then, and the 60 seconds only have to cover the end of the process.

| How the app ends | Install | Start again |
|---|---|---|
| Button | yes | yes |
| Last window closed | yes, silently | no |
| Operation still running | no | no |
| Windows shuts down or user signs out | no | no |

The button calls `Session.Freeze` before it shuts the app down, so that all windows come back. `ApplyUpdatesAndRestart` was rejected because it ends the process at once and skips this.

### 5. Count running operations

`FileOperations` and the git commands report through one shared counter in `AppServices` whether anything is running. The button is disabled while it is not zero. Reading a repository or a folder does not count, because interrupting it does no harm.

### 6. The button sits in the command bar

It docks to the right, left of the VS Code button, and is hidden until an update is ready. It reads "Restart to update", loses its text in a narrow window like the other commands, and names the version in its tooltip. The title bar was rejected because tabs need the space and it is used to drag the window. A dialog or notification was rejected as too intrusive.

### 7. release-please with drafts

One workflow, `release.yml`, runs on pushes to `main` and has two jobs:

1. **release-please** maintains the release pull request. After its merge it creates the tag and a draft release.
2. **package** runs only if a release was created. It checks out the tag, tests, publishes with AOT, packs, uploads, and finally makes the release public.

- Both are in one workflow because the tag would not start another one. A personal access token would solve that too, but has to be stored and renewed.
- `draft` with `force-tag-creation` keeps unfinished releases hidden. Without the second setting, release-please does not find its last release.
- The release type is `simple`, with a manifest starting at `0.0.0` and `bump-minor-pre-major`. release-please takes `0.0.0` for "never released" and would start with 1.0.0, so `initial-version` is 0.1.0.
- The version is passed to `dotnet publish` and `vpk pack` from the tag. It is not stored in a project file as well.
- Uploading must be repeatable, so that a failed job can be run again. `gh release upload --clobber` replaces files that are already there. Running the job again also works after the release became public, because the version itself is left out when looking for the previous one.
- Only the workflow's own jobs get write access. `build.yml` stays read-only.

### 8. Packaging

- `vpk` is pinned as a local tool to the version of the library.
- `vpk pack` uses the title `fex`, the existing icon and `fex.exe`. It leaves out `.pdb` files by default.
- The previous release is downloaded first, so that small delta updates can be made. The first release has none, and the step must tolerate that.
- `scripts/pack.sh` does this, so that it can be tried without the workflow. It takes the previous version out of `releases.win.json`, because its files are not part of the release.
- There is no portable version, because it would be a second way to install that has to be tested.
- Setup creates only a Start menu entry. Velopack would also put one on the desktop.

## Risks / Trade-offs

- [Velopack does not work with Native AOT, or causes warnings, which are errors here] → The first task tries this before anything else is built. If it fails, the approach has to be discussed again.
- [Windows warns about the unsigned setup program] → Accepted for now. Signing can be added to the packaging step.
- [The user starts fex in the seconds while an update is installed on closing] → Tested by hand in the integration checks. The start may be delayed, but must not damage the installation.
- [A broken version cannot fetch its own fix] → The setup program of the next release repairs it, and the data stays.
- [A commit without a prefix is missing from the changelog] → Accepted. The rule is written down for contributors.
- [Checks do not run on the release pull request, because the default token created it] → The package job runs all tests before anything becomes public.

## Migration Plan

1. Commit the open work, then push `main` as the first and default branch.
2. Allow Actions to create pull requests on GitHub.
3. Merge this change with a `feat:` commit. The release pull request for 0.1.0 appears.
4. Merge it, install 0.1.0, and release 0.1.1 to prove the update.

To withdraw a version, release a higher one with the change reverted. Installed copies do not go back to a lower version.
