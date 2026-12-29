# End of a Windows session

`spikes/Fex.Spikes.EndSession`, with three windows on an invisible desktop. The spike sends the messages Windows sends at
sign-out, but only to its own windows. Avalonia 12.2.2, 2026-12-29.

```
dotnet build spikes/Fex.Spikes.EndSession
python scripts/run-hidden.py 20 spikes/Fex.Spikes.EndSession/bin/Debug/net10.0-windows10.0.22000.0/Fex.Spikes.EndSession.exe end
```

## Order of events

1. Windows asks each window whether the session may end (`WM_QUERYENDSESSION`). Avalonia reacts when its own hidden window
   is asked.
2. `ShutdownRequested` of the desktop lifetime. All windows are still open.
3. `Closing` and `Closed` of each window, the first opened one first, with the reason `OSShutdown`.
4. `Exit`. All of this happens before Avalonia answers Windows, about 60 ms after the question.

## Consequences

- **Chosen hook:** `ShutdownRequested`. It comes before the first window closes, so no own message handling is needed.
- Calling `Shutdown()` when the last window closes, as fex does, raises `Exit` a second time. fex leaves it out here.
- Avalonia closes everything when asked, not when the session really ends. If another program refuses, Windows goes on
  without fex. The session is saved by then, so the next start brings everything back.
- **Not covered:** a real sign-out.
