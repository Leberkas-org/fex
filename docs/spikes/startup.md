# Startup, memory and folder loading

`spikes/Fex.Spikes.Startup`, published with Native AOT, built once with Akka and once with a plain task.

**Machine:** AMD Ryzen 9 5900X, 64 GB RAM, RTX 3090, SATA SSD (Crucial BX500), Windows 11 Pro 10.0.26300.
**Method:** 12 alternating runs each, loading a local folder with 100,000 empty files. Runs were repeated back to back, so
the app's files and the folder were most likely cached. Medians, with the range in brackets.

| Measure | Target | Akka | Plain task |
|---|---|---|---|
| Process start to first frame | 500 ms | 339 ms (302-367) | 344 ms (314-396) |
| First items on screen after the request | 100 ms | 36 ms (23-46) | 29 ms (22-40) |
| All 100,000 names in the list | - | 39 ms (33-67) | 30 ms (28-36) |
| Longest UI stall | 50 ms | 27 ms (20-32) | 26 ms (20-31) |
| Actor system start and first reply | - | 3.5 ms (3.1-5.2) | - |
| Private memory | - | 114 MB | 104 MB |
| Executable size | - | 22.1 MB | 18.5 MB |

Neither variant produced trim or AOT warnings.

**Not covered:** a cold start after a reboot, icons, sorting, and the real file list and window layout. Task 11.2 measures
the finished app.
