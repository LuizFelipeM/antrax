#!/usr/bin/env bash
# Prove the bomb slice: spawn, pickup, throw, plant, defuse, interrupts, drops,
# secure, elimination after a plant, and the round timer around a plant.
# Also runs the existing checks through the combat check.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"

# The test clock speeds up phases and the plant, defuse, and secure timers.
clock_scale="${ANTRAX_HARNESS_BOMB_SCALE:-4}"
timer_scale="${ANTRAX_HARNESS_BOMB_TIMER_SCALE:-10}"
unset ANTRAX_HARNESS_CLOCK_SCALE ANTRAX_HARNESS_IDLE_SCALE

{
  echo "Antrax bomb check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/bomb-check.log"

echo "Running existing combat check" | tee -a "$log_dir/bomb-check.log"
"$root/scripts/harness/run-combat-check.sh" | tee -a "$log_dir/bomb-check.log"
if ! grep -q "HARNESS_COMBAT_CHECK_OK" "$log_dir/combat-check.log"; then
  echo "Combat check did not print HARNESS_COMBAT_CHECK_OK" | tee -a "$log_dir/bomb-check.log" >&2
  exit 1
fi

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"
godot="$("$root/scripts/harness/resolve-godot.sh")"

trap '"$root/scripts/harness/stop-server.sh" || true' EXIT

run_bomb_client() {
  local mode="$1" scale="$2"
  shift 2
  ANTRAX_HARNESS_CLOCK_SCALE="$scale" "$root/scripts/harness/start-server.sh" | tee -a "$log_dir/bomb-check.log"

  local client_log="$log_dir/client-$mode.log"
  local data_dir="$log_dir/godot-data-$mode"
  mkdir -p "$data_dir"
  local status=0
  ANTRAX_HARNESS_MODE="$mode" ANTRAX_HARNESS_BOMB_SCALE="$scale" XDG_DATA_HOME="$data_dir" \
    timeout 270 "$godot" --headless --path "$root/client" >"$client_log" 2>&1 || status=$?
  cp "$log_dir/server.log" "$log_dir/server-$mode.log"
  "$root/scripts/harness/stop-server.sh"

  if [[ $status -ne 0 ]] || ! grep -q "HARNESS_BOMB_OK" "$client_log"; then
    echo "Bomb client $mode failed (exit $status). See $client_log" | tee -a "$log_dir/bomb-check.log" >&2
    cat "$client_log" >&2 || true
    exit 1
  fi

  local marker
  for marker in "$@"; do
    if ! grep -q "$marker" "$client_log"; then
      echo "Bomb client $mode did not print $marker" | tee -a "$log_dir/bomb-check.log" >&2
      exit 1
    fi
    grep "$marker" "$client_log" | tee -a "$log_dir/bomb-check.log"
  done
}

run_bomb_client bomb "$clock_scale" \
  CLIENT_BOMB_CONTROL_REJECTED \
  CLIENT_BOMB_SPAWN \
  CLIENT_BOMB_INPUT \
  CLIENT_BOMB_THROW \
  CLIENT_BOMB_PICKUP \
  CLIENT_BOMB_PLANT_INTERRUPT \
  "CLIENT_BOMB_PLANT site=A" \
  CLIENT_BOMB_DEFUSE_INTERRUPT \
  CLIENT_BOMB_DAMAGE \
  "CLIENT_BOMB_DEFUSE winner" \
  CLIENT_BOMB_DEATH_DROP \
  "CLIENT_BOMB_PLANT site=B" \
  CLIENT_BOMB_POST_PLANT_ELIMINATION \
  CLIENT_BOMB_DISCONNECT_DROP \
  CLIENT_BOMB_DEFUSER_DISCONNECT

run_bomb_client bomb-timer "$timer_scale" \
  CLIENT_BOMB_PLANTED_CONTINUES \
  CLIENT_BOMB_SECURE \
  CLIENT_BOMB_TIMER

{
  echo "HARNESS_BOMB_CHECK_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/bomb-check.log"
