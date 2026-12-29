#!/usr/bin/env bash
# Packs a published fex into the files of a release.
#
# Usage: bash scripts/pack.sh <version> <published app> <output folder>
# With the full package of the previous version in the output folder, a small update from it is made as well.
# The files that belong to the release end up in <output folder>/upload.
set -euo pipefail
version=$1 app=$2 output=$3

dotnet vpk pack --packId fex --packVersion "$version" --packDir "$app" --mainExe fex.exe \
  --packTitle fex --packAuthors Leberkas-org --icon src/Fex.App/Assets/fex.ico \
  --shortcuts StartMenuRoot --noPortable --outputDir "$output"

rm -rf "$output/upload"
mkdir "$output/upload"
cp "$output"/fex-"$version"-*.nupkg "$output/fex-win-Setup.exe" "$output/upload/"

# The list of packages also names the previous one, which is not part of this release.
node -e '
  const fs = require("fs"), [from, to, version] = process.argv.slice(1);
  const feed = JSON.parse(fs.readFileSync(from, "utf8").replace(/^\uFEFF/, ""));
  feed.Assets = feed.Assets.filter(a => a.Version === version);
  if (!feed.Assets.some(a => a.Type === "Full")) throw new Error("There is no full package of " + version);
  fs.writeFileSync(to, JSON.stringify(feed));
' "$output/releases.win.json" "$output/upload/releases.win.json" "$version"
ls -l "$output/upload"
