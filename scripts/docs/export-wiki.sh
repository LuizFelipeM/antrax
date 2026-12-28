#!/usr/bin/env bash
# Copy repo docs into a GitHub-wiki-style folder. Does not publish anything.
# Usage: ./scripts/docs/export-wiki.sh [output-dir]
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
out="${1:-$root/logs/wiki-export}"

rm -rf "$out"
mkdir -p "$out"

# GitHub wiki looks for Home.md as the landing page.
cp "$root/docs/index.md" "$out/Home.md"

for page in game-concept tests harness commits architecture two-player-session session-up-to-3v3 lobby client-lobby packages docker match-and-round-phases isometric-arena round-objective combat-input-death match-hud code-review publishing; do
  cp "$root/docs/${page}.md" "$out/${page}.md"
done

# Rewrite repo-relative markdown links so they resolve inside the wiki export.
# index.md -> Home.md
python3 - "$out" <<'PY'
import pathlib, re, sys
out = pathlib.Path(sys.argv[1])
for path in out.glob("*.md"):
    text = path.read_text()
    text = text.replace("(index.md)", "(Home.md)")
    text = text.replace("(index.md#", "(Home.md#")
    path.write_text(text)
PY

echo "Wiki export written to $out"
echo "This script does not push or publish. Review the files, then publish only if asked."
