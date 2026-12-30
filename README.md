<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/logo/fex-wordmark-dark.svg">
    <img src="docs/logo/fex-wordmark-light.svg" width="320" alt="fex">
  </picture>
</p>

<p align="center">
  A fast file explorer for Windows 11, with tabs, previews and git built in.
</p>

<p align="center">
  <a href="https://github.com/Leberkas-org/fex/releases/latest"><img src="https://img.shields.io/github/v/release/Leberkas-org/fex" alt="Latest release"></a>
  <a href="https://github.com/Leberkas-org/fex/actions/workflows/build.yml"><img src="https://github.com/Leberkas-org/fex/actions/workflows/build.yml/badge.svg" alt="Build"></a>
</p>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/git-dark.png">
  <img src="docs/screenshots/git-light.png" alt="A folder in fex, with the history of its git repository beside the files">
</picture>

fex looks and behaves like the Explorer you know: the same icons, the same right-click menu, the same shortcuts. It adds what
is missing when you work with projects all day.

## What it does

- **Tabs like in a browser.** Reorder them, pull one out into its own window, or drop it into another. Your windows and tabs
  come back after a restart.
- **Large folders without waiting.** You can scroll and select while a folder is still loading.
- **Previews beside the files.** Source code in color, formatted Markdown, pictures and SVG. Nothing is loaded from the
  internet.
- **Git where the files are.** See the branch, history and changes. Commit, fetch, pull, push and switch branches. Paste the
  address of a repository into the address bar to clone it.
- **.NET solutions at a glance.** See the projects of a `.slnx` file, what they use and their .NET versions.
- **Safe with your files.** Copying, moving, renaming and deleting use Windows' own dialogs and the Recycle Bin, and Ctrl+Z
  undoes them.
- **Safe with other people's repositories.** Their hooks only run if you allow it.
- **One click to VS Code**, if it is installed.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/preview-dark.png">
  <img src="docs/screenshots/preview-light.png" alt="A Markdown file and its formatted preview">
</picture>

## Install

Download [`fex-win-Setup.exe`](https://github.com/Leberkas-org/fex/releases/latest/download/fex-win-Setup.exe) and run it. It
installs fex for your user account, without administrator rights.

- You need Windows 11 on an x64 computer. The git features need [git](https://git-scm.com).
- The setup program is not signed yet, so Windows may warn you. Choose *More info*, then *Run anyway*.
- To open a folder from a terminal, type `fex .` or `fex <folder>`.
- fex updates itself. When a new version is ready, *Restart to update* appears above your files; otherwise it is installed when
  you close fex.

## Shortcuts

| Keys | |
|---|---|
| Ctrl+T, Ctrl+W, Ctrl+N | New tab, close tab, new window |
| Ctrl+L | Edit the address |
| Ctrl+F | Filter the folder |
| Alt+P | Preview pane |
| Ctrl+Shift+N | New folder |
| Ctrl+Shift+C | Copy as path |
| Ctrl+Z | Undo the last file operation |
| F12 | Settings |

The others are the same as in Explorer.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project src/Fex.App
dotnet test
```

To contribute, read [how commits and releases work](docs/releasing.md). Previews are
[plugins](docs/preview-plugins.md), which makes a new file type a good place to start.
