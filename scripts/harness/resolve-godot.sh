#!/usr/bin/env bash
# Print the Godot binary path to stdout.
set -euo pipefail

tools_dir="${ANTRAX_TOOLS_DIR:-$HOME/.local}"
export PATH="$tools_dir/bin:$PATH"

if [[ -n "${GODOT:-}" && -x "${GODOT}" ]]; then
  printf '%s\n' "$GODOT"
  exit 0
fi

if command -v godot >/dev/null 2>&1; then
  command -v godot
  exit 0
fi

fallback="$tools_dir/opt/godot-4.8/Godot_v4.8-stable_mono_linux.x86_64"
if [[ -x "$fallback" ]]; then
  printf '%s\n' "$fallback"
  exit 0
fi

echo "resolve-godot: Godot .NET binary not found. Run ./scripts/harness/ensure-tools.sh" >&2
exit 1
