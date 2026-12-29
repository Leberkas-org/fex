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
