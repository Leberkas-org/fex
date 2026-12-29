# Proposal

## Why

Windows Explorer has the right interface but feels slow, its previews are hard to extend, and its tabs cannot be combined across windows the way Chrome's can. fex keeps the look and shortcuts people already know and improves speed, tab handling and previews.

## What Changes

- New Windows 11 desktop app that closely follows the look and layout of Windows Explorer, in light and dark themes.
- Browse real folders, drives and network shares, plus app-provided This PC and Quick access pages.
- Details and icon views that stay responsive in very large folders.
- Tabs that can be reordered, pulled out into a new window, and merged into another window.
- Explorer keyboard shortcuts, including F2 and Ctrl+Shift+N.
- Copy, move, rename, delete, create folder and undo, using the standard Windows dialogs and Recycle Bin.
- The classic Windows right-click menu, including entries added by installed programs.
- Drag and drop within the app and with other apps.
- Preview pane served by internal preview plugins, with text and image plugins included.

Out of scope for this change:

- External preview plugins. The internal plugin contract must allow a later plugin to act as a proxy for them.
- Preview handlers already installed in Windows.
- Virtual locations: Recycle Bin, phones, ZIP files opened as folders, Control Panel, libraries.
- Search beyond filtering the current folder, grouping, and tags.
- The new Windows 11 right-click menu.
- Replacing Explorer as the system default, including Win+E.
- Platforms other than Windows 11.

## Capabilities

### New Capabilities

- `location-navigation`: which locations can be opened, and moving between them with the address bar, navigation pane, history, This PC and Quick access.
- `file-list`: showing, sorting, filtering, selecting and refreshing the contents of a folder.
- `tabs-and-windows`: tab lifecycle, reordering, and moving tabs between windows.
- `file-operations`: copy, move, rename, delete, create, undo, clipboard, and drag and drop.
- `shell-context-menu`: the classic Windows right-click menu for items and folder backgrounds.
- `file-preview`: the preview pane, the internal preview plugin contract, and the included previews.
- `keyboard-shortcuts`: the Explorer shortcuts the app supports and when they apply.
- `explorer-appearance`: window layout, themes, scaling and accessibility.

### Modified Capabilities

None.

## Impact

- **Code:** new solution; the repository has no code yet.
- **Dependencies:** .NET 10 with Native AOT, Avalonia 12, and Akka.NET 1.6, which is a release candidate (`1.6.0-rc.1`) at the time of writing.
- **System:** uses Windows shell interfaces for file operations, icons, right-click menus, the clipboard, and drag and drop.
- **Data:** performs real file changes, including permanent deletion. Settings and Quick access pins are stored per user.
