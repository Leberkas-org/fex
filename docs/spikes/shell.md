# Windows shell integration under Native AOT

`spikes/Fex.Spikes.Shell`, published with Native AOT and source-generated COM interfaces. No trim or AOT warnings.

Run the automatic checks without showing any window:

```
python scripts/run-hidden.py 40 artifacts/spikes/shell/Fex.Spikes.Shell.exe files
python scripts/run-hidden.py 40 artifacts/spikes/shell/Fex.Spikes.Shell.exe menu
python scripts/run-hidden.py 20 artifacts/spikes/shell/Fex.Spikes.Shell.exe drop
python scripts/run-hidden.py --own-clipboard 30 artifacts/spikes/shell/Fex.Spikes.Shell.exe clipboard
```

## File operations: works

- Copy, rename, new folder, delete and move succeed, and progress notifications report each resulting item.
- A name conflict shows the Windows dialog. Dismissing it aborts the operation and leaves the existing file unchanged.
- Deleting reports the file's new path inside the Recycle Bin.
- **Restoring:** moving that path back to the original folder works, and the Recycle Bin stops listing the file. Finding the
  Recycle Bin's own entry and running its restore command also works, but the lookup took over 2 seconds here. Both leave
  the same small `$I` record file behind, which Windows does not show.

## Right-click menu: works, hands-on check open

- File and background menus list all entries, including filled submenus for Open with, Send to, New, 7-Zip and GpgEX.
- 7-Zip's "Add to zip" and Send to's compressed folder ran and created their files.
- Holding Shift adds entries for folders.
- **Open:** showing the menu at the pointer and choosing from Open with.

## Clipboard: works

- The shell's own paste copies and moves files placed on the clipboard by the spike.
- The spike reads files cut by the shell, including that they were cut.

## Drag and drop: hands-on check open

- The shell's folder drop target accepts the spike's data object, offers move on the same drive and copy with Ctrl.
- **Open:** dragging with the mouse in both directions. The drag loop needs real mouse input and does not run on a hidden
  desktop.

## Installed menu extensions: no helper process

Checked in the published app on 2026-12-29 with the checks `menu` and `create` of `spikes/Fex.EndToEnd`.

- Entries of these programs appeared: 7-Zip, GpgEX, PowerToys (PowerRename, File Locksmith), Microsoft Defender, Notepad++,
  VS Code, GitKraken, Git, GoLand and JetBrains Rider.
- The menus opened, their submenus were filled when opened, and nothing crashed or hung in any run.
- Later that day Google Drive's extension hung for 30 seconds per menu. Extensions now run on a thread of their own with a
  time limit, which needs no helper process.
- **Decision:** menus stay inside the app. A helper process would cost an extra start for each menu and complicate focus and
  window ownership, without a problem to justify it. An extension that crashes would still take the app down with it, so
  this is to be reconsidered with the first such report.
- **Not covered:** running each program's entries, and long use.
