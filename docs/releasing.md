# Commits and releases

## Commit subjects

Releases are made from the commit subjects on `main`, so each one needs a prefix.

| Prefix | For | Next version after 0.1.0 |
|---|---|---|
| `feat:` | something new for users | 0.2.0 |
| `fix:` | a repaired problem | 0.1.1 |
| `feat!:` or `fix!:` | a change that breaks something users rely on | 0.2.0 |
| `docs:`, `test:`, `refactor:`, `chore:`, `ci:` | everything users do not notice | no release |

The text after `feat:` and `fix:` becomes the changelog, so write it for users: `feat: open the current folder in VS Code`.
A commit without a prefix is missing from the changelog and does not lead to a release.

## Making a release

1. Push to `main`. The workflow `release` opens a pull request with the next version and its changelog, and keeps it up to date.
2. Merge that pull request. The workflow tags the version, tests and packs it, and publishes the release when all files are there.

Installed copies find it within six hours, or soon after their next start.

- **The packaging failed:** nothing is public yet. Run the failed job again. If the code has to change, push the fix and merge
  the next release pull request, and delete the draft.
- **A published version is broken:** revert the change with a `fix:` commit and release that. Installed copies never go back to a
  lower version.

## Once per repository

In *Settings > Actions > General*, turn on *Allow GitHub Actions to create and approve pull requests*. If it is greyed out, the
organization has to allow it first.

The default branch has to be `main`.

## Packing on your own computer

```
dotnet publish src/Fex.App -c Release -r win-x64 -p:Version=0.0.1 -o artifacts/fex
dotnet tool restore
bash scripts/pack.sh 0.0.1 artifacts/fex artifacts/releases
```

Publishing needs the C++ build tools of Visual Studio. If it says that `vswhere.exe` is not recognized, add
`C:\Program Files (x86)\Microsoft Visual Studio\Installer` to the PATH. The setup program it makes really installs fex on your account and
replaces an installed version.
