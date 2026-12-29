# Tasks

UI tests run headless or on an invisible desktop and use their own `FEX_PROFILE`, so they neither open visible windows nor touch the user's session.

## 1. End of a Windows session

- [x] 1.1 Spike under `spikes/` how Avalonia reports sign-out and shutdown with three windows open, by sending the end-session messages to the spike's own windows; verify the order of events and the chosen hook are recorded in `docs/spikes/`, and update design decision 3 if they differ from it

## 2. Session storage

- [x] 2.1 Add the session model and store with delayed saving, freezing and a final save on dispose; verify unit tests cover round trip, damaged file, unknown addresses, continuous changes saved within 2 seconds, and changes ignored while frozen

## 3. Tabs that start later and stay put

- [x] 3.1 Add the option to keep an unreachable start location to the tab actor, with refresh and up working from there; verify tests cover failure, cancel, successful retry, and that new tabs still fall back to This PC
- [x] 3.2 Let a tab view model open its session when first activated; verify tests cover that a background tab reads nothing, starts once when shown, survives settings changes before that, and that tabs the user opens in the background still load at once
- [x] 3.3 Show the error of an unreachable tab with a retry button that is reachable by keyboard and named for screen readers; verify with a headless test

## 4. Remembering and forgetting

- [x] 4.1 Capture windows and tabs from the window manager and request saves on tab, navigation and placement changes; verify headless tests cover each kind of change and that a tab drag never saves a session without the dragged tab
- [x] 4.2 Implement the closing rules from design decision 3; verify headless tests cover closing the last tab, the last window, one of several windows, and one of several tabs
- [x] 4.3 Freeze the session when Windows ends it, using the hook from task 1.1; verify a test with three windows keeps all three

## 5. Restoring

- [x] 5.1 Track normal bounds and restore placement on connected displays; verify tests cover maximized, minimized, full-screen, a missing display and a window larger than the display
- [x] 5.2 Restore the session at the start, with stacking order, focus and the additional window for a folder argument; verify headless tests cover no session, several windows, a folder argument, a launch while windows are open, and a launch while none is open

## 6. Integration

- [x] 6.1 Run the published app on an invisible desktop through close and start, last tab closed, and a killed process; verify each matches the spec
- [x] 6.2 Measure the start with one window and with three windows of 20 tabs each; verify the first usable window appears in under 500 ms and record the results in `docs/performance.md`
- [ ] 6.3 Close several windows one after the other and start fex again; verify manually that only the window closed last returns, with its tabs and at its place, including on two displays with different scaling
