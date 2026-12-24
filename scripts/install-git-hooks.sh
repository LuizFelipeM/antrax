#!/usr/bin/env bash
# Point this clone at the tracked Conventional Commits hook.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

if ! git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  echo "install-git-hooks: not a git repository: $root" >&2
  exit 1
fi

chmod +x "$root/.githooks/commit-msg"
git config core.hooksPath .githooks

echo "Git hooks installed: core.hooksPath=.githooks"
echo "commit-msg will reject messages that are not Conventional Commits."
