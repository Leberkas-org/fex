# Commits and releases

## Commit subjects

The next version and the changelog come from the commit subjects, so each one needs a prefix.

| Prefix | For | Next version after 0.1.0 |
|---|---|---|
| `feat:` | something new for users | 0.2.0 |
| `fix:` | a repaired problem | 0.1.1 |
| `feat!:` or `fix!:` | a change that breaks something users rely on | 0.2.0 |
| `docs:`, `test:`, `refactor:`, `chore:`, `ci:` | everything users do not notice | no release |

The text after `feat:` and `fix:` becomes the changelog, so write it for users: `feat: open the current folder in VS Code`.
A commit without a prefix is missing from the changelog.

## Making a release

1. Push to `main`.
2. In fex, choose *New version...* in the branch menu. It suggests the version that follows from the commits, creates its tag and pushes it.
   `git tag v0.1.0` and `git push origin v0.1.0` do the same.

The workflow `release` tests and packs the tagged commit, and publishes the release when all files are there.

Installed copies find it within six hours, or soon after their next start.

- **The packaging failed:** nothing is public yet. Run the failed job again. If the code has to change, delete the draft if there is one,
  push the fix and create the next version.
- **A published version is broken:** revert the change with a `fix:` commit and release that. Installed copies never go back to a
  lower version.

## Packing on your own computer

```
dotnet publish src/Fex.App -c Release -r win-x64 -p:Version=0.0.1 -o artifacts/fex
dotnet tool restore
bash scripts/pack.sh 0.0.1 artifacts/fex artifacts/releases
```

Publishing needs the C++ build tools of Visual Studio. If it says that `vswhere.exe` is not recognized, add
`C:\Program Files (x86)\Microsoft Visual Studio\Installer` to the PATH. The setup program it makes really installs fex on your account and
replaces an installed version.
