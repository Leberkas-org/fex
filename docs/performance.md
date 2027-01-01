# Performance of the published app

Measured with the check `speed` of `spikes/Fex.EndToEnd` on 2026-12-29. Task 11.2.

**Machine:** AMD Ryzen 9 5900X, 64 GB RAM, RTX 3090, SATA SSD (Crucial BX500), Windows 11 Pro 10.0.26300.
**Method:** native AOT build on an invisible desktop, observed from another process. 15 starts, and 7 loads each for the times
and the stalls. The files were most likely cached. Medians, with the range in brackets.

| Measure | Target | Result |
|---|---|---|
| Start until the window shows the folder and answers | 500 ms | 308 ms (289-393) |
| First item of 100,000 files, after pressing Enter | 100 ms | 9 ms (8-23) |
| Longest UI stall while loading them | 50 ms | 23 ms (11-27) |
| UI stall per page while scrolling through them | 50 ms | 0.2 ms (0-12) |
| Status bar shows all 100,000 items | - | 499 ms (466-547) |
| Private memory with that folder open | - | 245 MB |

- "First item" is when another program can read it from the list. Drawing it takes up to one more frame.
- An earlier run of the same day, while the computer was busier, had single stalls of 57 and 59 ms and a first item after 52 ms.
- **Not covered:** a start after a reboot, when nothing is cached.

## Start with a remembered session

Measured with the check `session-speed`, 12 starts each, in ms. The target for the first usable window is 500 ms.

| Remembered | First window answers | All windows answer |
|---|---|---|
| 1 window with 1 tab | 343 (319-420) | 344 (326-420) |
| 3 windows with 20 tabs each | 388 (353-444) | 424 (389-481) |

## Start with Servus

Measured with the check `speed` on 2026-12-30, before and after the app was started with Servus and setup containers. Both builds
took turns, two runs of 15 starts each. Medians in ms, with the range in brackets.

| Measure | Before | Now |
|---|---|---|
| Start until the window shows the folder and answers | 382 (330-436), 354 (324-411) | 360 (333-384), 359 (328-419) |
| From closing the last window to the end of the program, 5 times | 91 (83-103) | 84 (81-96) |
| Size of `fex.exe` | 48.9 MB | 51.1 MB |

## Status bar with segments

Measured on 2026-12-30 with the checks `speed` and `git-speed`. With the default settings, fex now also reads the changes of a
repository while the preview pane is closed. Medians, with the range in brackets.

| Measure | Target | Result |
|---|---|---|
| Start until the window shows the folder and answers | 500 ms | 339 ms (315-422) |
| Longest UI stall while loading 100,000 files | 50 ms | 10 ms (6-11) |
| First commits of the repository with 150,000 commits | - | 404 ms (336-424) |
| Longest UI stall while loading them | 50 ms | 4 ms (2-9) |
| One read of the changes there, with 500 files | 2 s | 132 ms, once |
| One read of the changes with 100,000 files in 400 folders | 2 s | 217 ms (207-236), 6 times |

- The reads were timed with git alone and cached files. fex reads at most once a second, and only after files have changed.

## Right-click menu

Measured with the check `menu-speed`, from the menu key until the menu is visible, in ms. The check looks about every 15 ms.

| Menu | Before | Now |
|---|---|---|
| First one, 3 s after the start | 359-440 | 126-238 |
| First one, right after the start | 344-391 | 428-436 |
| Later ones for files | 77-109 | 80-96 |
| Folder | 108-124 | 77-80, or 112-125 right after the start |
| While an installed program hangs | up to 30,000 | 2,000 for the first one, then 15 |

- Nearly all of it is Windows collecting the entries of installed programs. The app's own part is about 1 ms.
- "Now" loads the extensions one second after the start, on a thread of their own.
- The window answers within 5 ms while a menu is built, also with a program that hangs.
- The hang was a real one, of Google Drive's extension on 2026-12-29. It waited 30 seconds for its program each time.

## Git repositories

Measured with the check `git-speed` on a generated repository with 150,000 commits (`scripts/make-big-repository.py`), 2026-12-29.

| Measure | Result |
|---|---|
| First commits, after entering the folder's address | 413 ms (360-455) |
| Longest UI stall while loading them | 4 ms (2-6) |
| UI stall per page while scrolling | 3 ms (0-14) |
| Longest UI stall while older commits are added | 2 ms (0-13) |
| Private memory with 20,500 commits loaded | 193 MB |

- With `git log --topo-order`, the first commits took 1,175 ms, because git then reads the whole history first.
- The measures of v1 inside a repository, compared with the build before this change on the same day: start 372 ms (353 before), first
  of 100,000 files 19 ms (10), longest stall 24 ms (30). All targets still hold.
- The program is 28.6 MB. 1.95 MB of that are for web requests, which only the profile pictures need.

## Solutions

Measured with the check `solution-speed` on a generated solution with 300 projects (`scripts/make-big-solution.py`), 2026-12-30.

| Measure | Result |
|---|---|
| Projects, after entering the folder's address | 471 ms (416-556) |
| Longest UI stall while loading them | 13 ms (6-18) |
| UI stall per page while scrolling | 0.2 ms (0.1-14) |
| Longest UI stall while searching, also with every project unfolded | 24 ms (9-39) |
| Longest UI stall after a project has changed on the disk | 0.9 ms (0.7-1.8) |

- Real solutions with up to 46 projects took 20 to 250 ms to read, right after the start of a program without Native AOT.
- With this change: start 361 ms (331-444), first of 100,000 files 14 ms (11-27), longest stall while loading them 10 ms (9-12). All
  targets still hold.
- The program is 49.3 MB.

## Jump List

Measured with the check `speed` on 2026-12-30, the builds before and after this change in turns, two runs of 15 starts each. The list
is written one second after the start, on a thread of its own, and not in copies for testing, so it is not part of these times.

| | Before | After |
|---|---|---|
| Start until the window shows the folder and answers, medians | 397, 375 ms | 379, 403 ms |
| Longest stall while loading 100,000 files, medians | 11, 10 ms | 13, 11 ms |

## Previews

Measured with the check `preview-speed`, from the arrow key on, in ms. 100 ms of each time is the wait for further keys. The C# file has
714 KB and the Markdown page 39 KB, of which the first 32 K characters are shown. 2026-12-29.

| File | First preview | Later ones | Longest UI stall |
|---|---|---|---|
| Source code | 279 (262-279) | 230 (182-230) | 2 |
| Markdown page, until its beginning can be read | 532 (436-532) | 551 (534-551) | 18, or 34 while a screen reader follows |
| Drawing | 163 (144-163) | 162 (146-162) | 3 |

- The times are upper limits, because the check asks the UI thread for the result, and there are only 2 or 3 measurements of each.
- Holding the arrow key through 300 SVG, C# and Markdown files (check `preview-keys`): no stall above 22 ms.
- With the usual settings of .NET, single garbage collections stopped the window for up to 54 ms while a page was built. They
  are rarer but larger on a processor with a large cache. The program now collects after 4 MB, which takes less time each.
- With this change: start 371 ms (326-424), first of 100,000 files 16 ms (13-27), longest stall while loading them 19 ms (15-26). All
  targets still hold.
- The program is 47.7 MB. `docs/spikes/previews.md` has the parts.

## Claude sessions

Measured with the check `speed` on 2027-01-01, two runs of 15 starts each, in turns. The build before also had the unfinished version
tags. Claude Code 2.1.358.

| | Before | With Claude sessions |
|---|---|---|
| Start until the window shows the folder and answers, medians | 467, 435 ms | 463, 466 ms |
| First of 100,000 files, medians | 16, 16 ms | 15, 16 ms |
| Longest stall while loading them, medians | 13, 16 ms | 14, 16 ms |

- One request, `claude agents --json --all`: 841 ms and 284 ms of processor time on average, 20 requests. Without `--all`: 826 and 270 ms.
- A request every 30 seconds while a window is active is about 1% of a processor core.
- From the report of a session to the mark on the tab: 1.9 s, measured once.
