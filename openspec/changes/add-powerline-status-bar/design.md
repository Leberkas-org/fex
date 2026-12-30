# Design

## Context

See `proposal.md` for motivation, `specs/` for behavior and `mockup.html` for the look. Facts that shape the approach, checked in the code on 2026-12-30:

- The status bar is a `Border` of 26 px with one `TextBlock` in `ExplorerWindow`, filled by `StatusText`.
- `RepositoryModel` already has the branch, ahead and behind, the unfinished operation and the running command. It asks for the changes (`RepositoryParts.Changes`) only while the pane is visible.
- `RepositoryActor` reads the changes again only after files have changed, and waits a minimum time between two reads.
- `ActivityBar` shows running commands and clones above the files, after 400 ms.
- The pane shows the repository only if no single file is selected.
- `LocationReader` reads the free space of drives, but only for This PC. `DriveInfo` needs a drive letter.
- The smallest window is 480 px wide.

## Goals / Non-Goals

**Goals:**

- What is shown is decided in plain code that can be tested without a window.
- With Powerline off, nothing of this feature runs.

**Non-Goals:**

- A general model for segments that others can extend.
- Pixel-perfect equality with the mockup. It shows arrangement, colors and states.

## Decisions

### 1. A slice of its own

`StatusBar` becomes a slice in `Fex.Core` and `Fex.App`, with tests beside them. The core gets the options and a pure function from the state (items, selection, `RepositoryState`, running work, free space, options) to a list of segments with kind, text, spoken name and progress. The app draws them and connects the clicks.

Alternative: extending the `Git` slice. The bar also shows files and drives, so it does not belong there.

### 2. Drawing the arrows

A panel arranges one button per segment. Each button draws its shape as a geometry from its own size, overlapping its neighbor by the depth of the arrow minus 1 px, which leaves a fine gap. No font with powerline glyphs is needed, and the shape stays sharp at every scaling. Hit testing follows the shape, so that a click on the tip belongs to the visible segment.

Alternative: glyphs of a Nerd Font. It would have to be shipped, and its glyphs rarely fit the height exactly.

### 3. Colors belong to the palette

`Palette` gets the brushes for the segments in light and dark:

| Segment | Light | Dark |
|---|---|---|
| Items, free space | `#dde1e7` / `#1b1b1b` | `#454a51` / `#ffffff` |
| Selection | `#c6dcf0` / `#10304d` | `#24567f` / `#ffffff` |
| Branch | `#0d5c52` / `#ffffff` | same |
| Ahead and behind | `#137a6b` / `#ffffff` | same |
| Changes | `#ffdfbd` / `#4a2300` | `#fff1e0` / `#3d1d00` |
| Unfinished operation | `#ff6b3b` / `#2b0d00` | same |
| Conflicts | `#c42b1c` / `#ffffff` | same |

In the Subtle style, the segments have no background and only their text is colored, on the background of the bar: teal `#0d6b5e` in light and `#5fd0ba` in dark for branch and ahead and behind, orange `#a83c10` and `#ff9a73` for changes and the unfinished operation, red as in `Error` for conflicts, and the normal text color for the rest.

The colors come from the logo and not from the accent color, because each one has a meaning and an accent color could be the red of the conflicts. The progress is drawn as `#137a6b` over `#0a4a42`; the lighter fill of the mockup is too weak behind white text. In contrast themes, segments are rectangles with a border in the text color, in both styles.

### 4. Options as one record

`AppSettings` gets a record `StatusBarOptions` with `IsPowerline`, `Style`, `BranchPlace`, `HasRemoteButtons` and one flag per segment. Its defaults are those of the spec, so an existing `settings.json` without it gets them. The old bars are not a style but the other value of `IsPowerline`; the command bar, the activity bar and the reading of changes ask one place whether an option is in effect, which is never the case while Powerline is off.

### 5. Reading the changes

`RepositoryModel` adds `RepositoryParts.Changes` if the changes segment is in effect. The minimum time between two reads in the actor stays and applies here as well. A minimized window asks for nothing. The cost is measured in the generated repository of `git-speed`; if a read there takes more than 2 seconds, stop and decide whether the default is right.

Alternative: counting only when the window gets the focus. That is cheaper, but the number would be wrong while files change beside fex, which is what the watcher is for.

### 6. Showing the Changes view

A click turns the preview pane on, sets the view to Changes and clears the selection if a single file is selected, because the pane shows that file otherwise. The pane is a setting of all windows, so it opens in all of them, as with the button in the command bar.

### 7. Running work

`ActivityBar` keeps its list of running commands and clones and the wait of 400 ms, but both move into a small class that the segment uses as well. Either the bar or the segment is shown, never both. The percentage is taken from git's words. If there is none, a stripe moves through the segment, or stands still if Windows has animations turned off. Git counts several phases from 0 to 100, so the fill may start again; the text names the command, not the phase.

The segment always opens a list, even for a single command, so that a click never cancels something by accident.

### 8. Free space

It is read on a background thread when a folder is entered and after changes in it, at most once in 5 seconds, and only for paths with a drive letter. A result that arrives after the user has moved to another drive is dropped. The segment has a tooltip with the size of the drive and no click.

### 9. Fitting

The panel measures all segments and drops them in the order of the spec until the rest fits. The branch is at most 210 px wide, and is shortened to not less than 60 px once nothing is left to drop. This happens in the layout pass, without a second list of segments.

### 10. Status bar and settings page

The page covers the rows above the status bar instead of the whole content, also with Powerline off, so that nothing jumps when the switch is used. Meanwhile the bar takes no clicks and no focus.

## Risks / Trade-offs

- [`git status` is slow in very large repositories and now runs with the pane closed] → Existing minimum time between reads, a switch with a hint, and a measurement before release.
- [Users miss the branch after the update] → It is the most noticeable segment, and an option puts it back or shows it twice.
- [Colorful segments look unlike Explorer] → Subtle and off are one click away.
- [A click on the changes loses the selection] → Only if a single file is selected. Several stay selected.
- [`add-settings-page` is not archived yet, and the delta for `app-settings` changes a requirement from it] → Archive that change first, and compare the requirement again before archiving this one.
