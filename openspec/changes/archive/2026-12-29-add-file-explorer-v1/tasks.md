# Tasks

## 1. Foundation and risk spikes

Spikes live under `spikes/`, are published with Native AOT, and record their findings in `docs/spikes/`. If one fails, update `design.md` before continuing.

- [x] 1.1 Create the solution, the projects from design decision 1, matching test projects, central package versions and a pinned SDK; verify `dotnet build` and `dotnet test` succeed
- [x] 1.2 Publish an empty Avalonia window plus a local Akka actor system with Native AOT; verify it starts, exchanges a message and publishes without unexplained trim or AOT warnings
- [x] 1.3 Spike `IFileOperation` with progress notifications under AOT; verify copy, conflict dialog, Recycle Bin deletion and restoring the deleted item in a temporary folder
- [ ] 1.4 Spike the classic right-click menu under AOT; verify Open With, Send To and at least one third-party submenu open and run
- [x] 1.5 Spike clipboard and drag and drop with a shell data object under AOT; verify files move both ways between the spike and Explorer
- [x] 1.6 Measure startup, memory and 100,000-file loading with and without Akka; verify results and reference machine are recorded, and confirm the targets and the use of Akka with the user
- [x] 1.7 Add a CI build that runs the tests and an AOT publish; verify a new AOT warning fails the build

## 2. Locations and folder loading

- [x] 2.1 Implement the `Location` type with parsing, environment variables, UNC paths, parents and display names; verify with unit tests, including rejected virtual locations
- [x] 2.2 Implement staged folder reading with cancellation and generations; verify tests cover early first batch, access denied, missing folder and leaving while loading
- [x] 2.3 Implement Explorer-compatible sorting and name filtering off the UI thread; verify tests cover numbered names, folders first, every column and case-insensitive filtering
- [x] 2.4 Implement the folder watcher with merged changes and re-read on overflow; verify integration tests cover create, rename, delete, overflow and removal of the open folder
- [x] 2.5 Implement the tab actor with history and fallback to an existing parent; verify TestKit tests cover back, forward, up, cancel and stale batches
- [x] 2.6 Isolate slow network locations with limited dedicated threads; verify a test with a blocked location shows other tabs still loading
- [x] 2.7 Implement settings storage with atomic writes and recovery; verify tests cover round trip and a damaged file

## 3. Window shell and appearance

- [ ] 3.1 Capture reference screenshots of Windows 11 Explorer in light and dark at 100% and 150%; verify they are stored with the Windows build number
- [ ] 3.2 Build the window layout with title bar tabs, address row, command bar, panes and status bar; verify side-by-side against the references
- [ ] 3.3 Implement light, dark, accent and contrast themes that follow Windows; verify by switching each while the app is running
- [ ] 3.4 Support snap layouts, title bar actions, remembered window size and moving between scaled displays; verify manually on two displays with different scaling
- [ ] 3.5 Implement icon and thumbnail loading with caching; verify tests cover cache rules and icons match Explorer for a sample folder

## 4. File list

- [x] 4.1 Build the virtualized list with the details layout and progressive loading; verify a headless test shows only visible rows are created for 100,000 items
- [x] 4.2 Implement the selection model with mouse, keyboard, rectangle and type-to-select; verify with unit and headless tests
- [x] 4.3 Add column resizing, reordering, fitting and sort headers; verify with headless tests
- [ ] 4.4 Add list, tiles and icon layouts with thumbnails; verify switching keeps the selection and compare with the references
- [x] 4.5 Keep selection and scroll position across live updates; verify tests cover insert, remove and rename above and inside the visible area
- [x] 4.6 Add remembered folder views, hidden items, extensions, filter box and status bar; verify the matching `file-list` scenarios with tests
- [ ] 4.7 Open files with their default program and show the Windows chooser when there is none; verify both cases manually
- [ ] 4.8 Add UI Automation support for the list; verify with Accessibility Insights and Narrator

## 5. Navigation

- [x] 5.1 Build the address bar with segments, sibling menus and text entry; verify the `location-navigation` address scenarios with headless tests
- [x] 5.2 Build the navigation pane with Quick access and a lazily loaded tree; verify expanding does not change the current tab
- [ ] 5.3 Build This PC with live drive changes; verify by connecting and removing a USB drive
- [x] 5.4 Build Quick access with pinning and unpinning across windows; verify tests cover first start, persistence and updates in all windows
- [x] 5.5 Show loading, cancel and error states; verify with a missing path, a denied folder and an unresponsive share

- [x] 5.6 Change the default pins to the profile folder, Downloads, Desktop and Screenshots, and reset the developer's saved pins once with the app closed, checking first that they are still the six old defaults; verify tests cover the order and a missing Screenshots folder
- [x] 5.7 Support pinning several folders at a position and moving existing pins in the settings store; verify unit tests cover inserting, appending, moving up and down, and duplicates
- [x] 5.8 Pin folders dropped on the Quick access section, with a line at the drop position and without moving anything on disk; verify headless tests cover the `location-navigation` drag scenarios, and dragging from Windows Explorer manually

## 6. Tabs and windows

- [x] 6.1 Implement opening, closing, switching and middle-click tabs; verify with headless tests, including closing the last tab
- [x] 6.2 Implement reordering tabs by dragging; verify with headless tests
- [ ] 6.3 Implement pulling a tab out into a window that follows the pointer; verify the pull-out and single-tab scenarios manually
- [ ] 6.4 Implement merging into another window, with an insertion marker and Escape to cancel; verify manually across displays with different scaling
- [x] 6.5 Preserve all tab state on moving; verify a test moves a loading tab without restarting the load
- [x] 6.6 Implement the single running instance and folder arguments; verify a second launch opens a window in the first process

## 7. File operations

- [x] 7.1 Implement the operations actor and `IFileOperation` service for copy, move, rename, delete and create; verify integration tests in temporary folders
- [x] 7.2 Implement in-place rename for one and several items, new folder and name checks; verify the `file-operations` rename and create scenarios
- [x] 7.3 Implement cut, copy and paste with dimmed cut items; verify both directions with Explorer
- [x] 7.4 Implement permanent deletion and locations without a Recycle Bin; verify nothing is deleted without confirmation
- [x] 7.5 Implement the undo journal with safety checks; verify integration tests cover every undoable operation and a changed item
- [x] 7.6 Implement dragging files between tabs, windows and programs, including modifier keys and hovering over tabs; verify each drag scenario manually
- [x] 7.7 Select results after an operation and keep the app alive until operations finish; verify by closing the last window during a large copy

## 8. Right-click menu

- [ ] 8.1 Implement the item menu for one and several items, including submenus and the extended menu; verify against Explorer's classic menu
- [x] 8.2 Implement the folder background menu, including New; verify a created file starts in rename mode
- [x] 8.3 Route shared commands to the app; verify rename, open folder, and undoing a delete started from the menu
- [x] 8.4 Assess stability with installed third-party extensions; verify findings are recorded and decide whether a helper process is needed

- [x] 8.5 Replace the Windows entry for pinning with the app's own in the item and background menus; verify tests cover the label, several folders and a selection with a file, and manually that Explorer's pins do not change

## 9. Preview

- [x] 9.1 Define the plugin contract and runtime registry; verify tests cover priority, declining, adding and removing plugins
- [x] 9.2 Implement the preview coordinator with debounce, timeout, cancellation and a limit on abandoned calls; verify TestKit tests cover fast selection changes and late results
- [x] 9.3 Build the preview pane for text, image, table, properties and message results; verify with headless tests for every result type
- [x] 9.4 Implement the text plugin with encoding detection, size limit and binary detection; verify with sample files
- [x] 9.5 Implement the image plugin with rotation and scaled decoding; verify with samples of every supported format and a very large image
- [x] 9.6 Add the serializing test wrapper and run both plugins through it; verify results equal those of direct calls
- [x] 9.7 Open preview files without blocking other operations; verify a test deletes a file while it is being previewed
- [x] 9.8 Document the plugin contract and its rules for a future proxy in `docs/preview-plugins.md`; verify the documented example compiles

## 10. Shortcuts

- [x] 10.1 Implement one shortcut map covering every shortcut in the `keyboard-shortcuts` spec; verify a table-driven test covers each entry
- [x] 10.2 Give focused text fields priority; verify tests cover Delete, Backspace, Ctrl+A, Ctrl+Z and Escape while editing

## 11. Integration checks

- [x] 11.1 Run all automated tests against the final build and publish with Native AOT; verify no failures and no unexplained AOT warnings
- [x] 11.2 Measure the published app against the agreed performance targets; verify results are recorded in `docs/performance.md`
- [ ] 11.3 Walk through every spec scenario in the published app; verify each result is recorded and deviations are resolved or accepted by the user
