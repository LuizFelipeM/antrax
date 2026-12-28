#!/usr/bin/env bash
# Prove the combat slice: character picks, fallback assignment, each basic attack,
# cover blocking, friendly fire off, death, elimination, and refused combat intent.
# Also runs the existing checks through the arena check.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"

# A slower test clock leaves enough real time to fight inside one live round.
clock_scale="${ANTRAX_HARNESS_COMBAT_SCALE:-4}"
unset ANTRAX_HARNESS_CLOCK_SCALE ANTRAX_HARNESS_IDLE_SCALE

{
  echo "Antrax combat check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/combat-check.log"

echo "Running existing arena check" | tee -a "$log_dir/combat-check.log"
"$root/scripts/harness/run-arena-check.sh" | tee -a "$log_dir/combat-check.log"
if ! grep -q "HARNESS_ARENA_CHECK_OK" "$log_dir/arena-check.log"; then
  echo "Arena check did not print HARNESS_ARENA_CHECK_OK" | tee -a "$log_dir/combat-check.log" >&2
  exit 1
fi

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"
godot="$("$root/scripts/harness/resolve-godot.sh")"

trap '"$root/scripts/harness/stop-server.sh" || true' EXIT
ANTRAX_HARNESS_CLOCK_SCALE="$clock_scale" "$root/scripts/harness/start-server.sh" | tee -a "$log_dir/combat-check.log"

client_log="$log_dir/client-combat.log"
data_dir="$log_dir/godot-data-combat"
mkdir -p "$data_dir"
set +e
ANTRAX_HARNESS_MODE=combat XDG_DATA_HOME="$data_dir" \
  timeout 180 "$godot" --headless --path "$root/client" >"$client_log" 2>&1
status=$?
set -e
cp "$log_dir/server.log" "$log_dir/server-combat.log"

if [[ $status -ne 0 ]] || ! grep -q "HARNESS_COMBAT_OK" "$client_log"; then
  echo "Combat client failed (exit $status). See $client_log" | tee -a "$log_dir/combat-check.log" >&2
  cat "$client_log" >&2 || true
  exit 1
fi

for marker in \
  CLIENT_COMBAT_CONTROL_REJECTED \
  CLIENT_COMBAT_PICK \
  CLIENT_COMBAT_SKILLS \
  CLIENT_COMBAT_FALLBACK \
  CLIENT_COMBAT_LATE \
  CLIENT_COMBAT_SPEED \
  CLIENT_COMBAT_RANGE \
  CLIENT_COMBAT_COVER \
  CLIENT_COMBAT_FRIENDLY_FIRE \
  CLIENT_COMBAT_ATTACKS \
  CLIENT_COMBAT_DEATH \
  CLIENT_COMBAT_ELIMINATION \
  CLIENT_COMBAT_RESET \
  CLIENT_COMBAT_DISCONNECT; do
  if ! grep -q "$marker" "$client_log"; then
    echo "Combat client did not print $marker" | tee -a "$log_dir/combat-check.log" >&2
    exit 1
  fi
  grep "$marker" "$client_log" | tee -a "$log_dir/combat-check.log"
done

{
  echo "HARNESS_COMBAT_CHECK_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/combat-check.log"
