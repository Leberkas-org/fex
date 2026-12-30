#!/usr/bin/env bash
# Writes what is new in a release: the features and fixes since the release before it.
#
# Usage: bash scripts/release-notes.sh <tag>
set -euo pipefail
tag=$1
previous=$(git describe --tags --abbrev=0 --match 'v[0-9]*' "$tag^" 2>/dev/null || true)

section() {
  local lines
  lines=$(git log --no-merges --format=%s "${previous:+$previous..}$tag" | sed -nE "s/^$2(\([^)]*\))?!?: /- /p")
  if [ -n "$lines" ]; then printf '### %s\n\n%s\n\n' "$1" "$lines"; fi
}

section Features feat
section Fixes fix
