#!/usr/bin/env bash
# Run the Godot client headless. Exits non-zero if the round-trip fails.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"

export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"
export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"

godot="$("$root/scripts/harness/resolve-godot.sh")"

dotnet build "$root/client/Antrax.Client.csproj" -c Debug --nologo -v q

set +e
timeout 60 "$godot" --headless --path "$root/client" \
  >"$log_dir/client.log" 2>&1
status=$?
set -e

if [[ $status -eq 0 ]] && grep -q "HARNESS_OK" "$log_dir/client.log"; then
  echo "Client round-trip succeeded"
  echo "Client log: $log_dir/client.log"
  exit 0
fi

echo "Client round-trip failed (exit $status). See $log_dir/client.log" >&2
cat "$log_dir/client.log" >&2 || true
exit 1
