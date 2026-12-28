#!/usr/bin/env bash
# Prove the match and round phase slice: match start, 180-second timer,
# protect win on timer expiry, intermission, side swap, first to 3,
# return to lobby, late-join wait, unique names, unused player ids,
# idle timeout, and short-handed continue after a live-round disconnect.
# Also runs the existing one-client, two-player, six-client, and lobby checks.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"

# Test-only clock speedup. Game timings stay the same in game seconds.
clock_scale="${ANTRAX_HARNESS_TEST_SCALE:-10}"
idle_scale="${ANTRAX_HARNESS_TEST_IDLE_SCALE:-20}"
unset ANTRAX_HARNESS_CLOCK_SCALE ANTRAX_HARNESS_IDLE_SCALE

{
  echo "Antrax phase check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/phase-check.log"

pids=()
cleanup() {
  "$root/scripts/harness/stop-server.sh" || true
  local pid
  for pid in "${pids[@]+"${pids[@]}"}"; do
    if [[ -n "$pid" ]] && kill -0 "$pid" 2>/dev/null; then
      kill "$pid" 2>/dev/null || true
    fi
  done
}

wait_for_log() {
  local path="$1"
  local pattern="$2"
  local attempts="${3:-300}"
  local i
  for i in $(seq 1 "$attempts"); do
    if [[ -f "$path" ]] && grep -q "$pattern" "$path"; then
      return 0
    fi
    sleep 0.1
  done
  return 1
}

wait_for_server() {
  local i
  for i in $(seq 1 50); do
    if python3 - "$ANTRAX_HOST" "$ANTRAX_PORT" <<'PY'
import socket, sys
host, port = sys.argv[1], int(sys.argv[2])
s = socket.socket()
s.settimeout(0.2)
try:
    s.connect((host, port))
except OSError:
    sys.exit(1)
finally:
    s.close()
PY
    then
      return 0
    fi
    sleep 0.1
  done
  echo "Phase server is not accepting connections on ${ANTRAX_HOST}:${ANTRAX_PORT}" | tee -a "$log_dir/phase-check.log" >&2
  cat "$log_dir/server.log" >&2 || true
  return 1
}
trap cleanup EXIT

echo "Running existing lobby check" | tee -a "$log_dir/phase-check.log"
"$root/scripts/harness/run-lobby-check.sh" | tee -a "$log_dir/phase-check.log"

if ! grep -q "HARNESS_CHECK_OK" "$log_dir/check.log"; then
  echo "One-client check did not print HARNESS_CHECK_OK" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_SESSION_CHECK_OK" "$log_dir/session-check.log"; then
  echo "Two-player session check did not print HARNESS_SESSION_CHECK_OK" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_ROSTER_CHECK_OK" "$log_dir/roster-check.log"; then
  echo "Six-client roster check did not print HARNESS_ROSTER_CHECK_OK" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_LOBBY_CHECK_OK" "$log_dir/lobby-check.log"; then
  echo "Lobby check did not print HARNESS_LOBBY_CHECK_OK" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi

"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/phase-check.log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"

dotnet build "$root/src/Antrax.Protocol/Antrax.Protocol.csproj" -c Debug --nologo | tee -a "$log_dir/phase-check.log"
dotnet build "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --nologo | tee -a "$log_dir/phase-check.log"
dotnet build "$root/client/Antrax.Client.csproj" -c Debug --nologo | tee -a "$log_dir/phase-check.log"

godot="$("$root/scripts/harness/resolve-godot.sh")"

run_phase_client() {
  local role="$1"
  local name="$2"
  local rendezvous="$3"
  local data_dir="$4"
  local client_log="$5"
  local timeout_s="${6:-60}"
  mkdir -p "$data_dir" "$rendezvous"
  ANTRAX_HARNESS_MODE=phase \
    ANTRAX_HARNESS_ROLE="$role" \
    ANTRAX_CLIENT_NAME="$name" \
    ANTRAX_RENDEZVOUS_DIR="$rendezvous" \
    XDG_DATA_HOME="$data_dir" \
    timeout "$timeout_s" "$godot" --headless --path "$root/client" \
    >"$client_log" 2>&1
}

fail_client() {
  local label="$1"
  local status="$2"
  local client_log="$3"
  echo "Phase client ${label} failed (exit $status). See $client_log" | tee -a "$log_dir/phase-check.log" >&2
  cat "$client_log" >&2 || true
  exit 1
}

require_ok() {
  local label="$1"
  local status="$2"
  local client_log="$3"
  if [[ $status -ne 0 ]] || ! grep -q "HARNESS_PHASE_OK" "$client_log"; then
    fail_client "$label" "$status" "$client_log"
  fi
}

# Unique display names and unused player ids.
name_rendezvous="$log_dir/phase-name-rendezvous"
rm -rf "$name_rendezvous"
rm -f "$log_dir"/client-phase-name-*.log "$log_dir/client-phase-id-a.log"
mkdir -p "$name_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/phase-check.log"
wait_for_server

run_phase_client name-a "harness-phase-shared" "$name_rendezvous" "$log_dir/godot-data-phase-name-a" "$log_dir/client-phase-name-a.log" 40 &
pid_name_a=$!
pids+=("$pid_name_a")
run_phase_client name-b "harness-phase-shared" "$name_rendezvous" "$log_dir/godot-data-phase-name-b" "$log_dir/client-phase-name-b.log" 40 &
pid_name_b=$!
pids+=("$pid_name_b")

set +e
wait "$pid_name_a"
status_name_a=$?
wait "$pid_name_b"
status_name_b=$?
set -e
require_ok name-a "$status_name_a" "$log_dir/client-phase-name-a.log"
require_ok name-b "$status_name_b" "$log_dir/client-phase-name-b.log"
if ! grep -q "CLIENT_NAME_REFUSED" "$log_dir/client-phase-name-b.log"; then
  echo "Duplicate display name was not refused" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi

run_phase_client id-a "harness-phase-id" "$name_rendezvous" "$log_dir/godot-data-phase-id-a" "$log_dir/client-phase-id-a.log" 40
require_ok id-a 0 "$log_dir/client-phase-id-a.log"
if ! grep -q "CLIENT_ID_NOT_REUSED" "$log_dir/client-phase-id-a.log"; then
  echo "Player id reuse check did not print CLIENT_ID_NOT_REUSED" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-phase-identity.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/phase-check.log"

# Idle timeout is 2 minutes.
idle_rendezvous="$log_dir/phase-idle-rendezvous"
rm -rf "$idle_rendezvous"
mkdir -p "$idle_rendezvous"
export ANTRAX_HARNESS_IDLE_SCALE="$idle_scale"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/phase-check.log"
wait_for_server
run_phase_client idle-a "harness-phase-idle" "$idle_rendezvous" "$log_dir/godot-data-phase-idle-a" "$log_dir/client-phase-idle-a.log" 160
require_ok idle-a 0 "$log_dir/client-phase-idle-a.log"
if ! grep -q "CLIENT_IDLE_TIMEOUT" "$log_dir/client-phase-idle-a.log"; then
  echo "Idle client did not observe the 2-minute timeout" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "IDLE_TIMEOUT" "$log_dir/server.log"; then
  echo "Server log is missing IDLE_TIMEOUT" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if [[ "$idle_scale" != "1" ]] && ! grep -q "HARNESS_CLOCK phaseScale=1 idleScale=$idle_scale" "$log_dir/server.log"; then
  echo "Idle server did not use the harness idle clock" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
unset ANTRAX_HARNESS_IDLE_SCALE
cp "$log_dir/server.log" "$log_dir/server-phase-idle.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/phase-check.log"

# Live-round disconnect continues short-handed with no side reassignment.
drop_rendezvous="$log_dir/phase-drop-rendezvous"
rm -rf "$drop_rendezvous"
rm -f "$log_dir"/client-phase-drop-*.log
mkdir -p "$drop_rendezvous"
export ANTRAX_HARNESS_CLOCK_SCALE="$clock_scale"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/phase-check.log"
wait_for_server

run_phase_client drop-a "harness-phase-drop-a" "$drop_rendezvous" "$log_dir/godot-data-phase-drop-a" "$log_dir/client-phase-drop-a.log" 120 &
pid_drop_a=$!
pids+=("$pid_drop_a")
run_phase_client drop-b "harness-phase-drop-b" "$drop_rendezvous" "$log_dir/godot-data-phase-drop-b" "$log_dir/client-phase-drop-b.log" 120 &
pid_drop_b=$!
pids+=("$pid_drop_b")

if ! wait_for_log "$log_dir/client-phase-drop-a.log" "CLIENT_MATCH_START" 900; then
  echo "Live-disconnect client A did not observe match start" | tee -a "$log_dir/phase-check.log" >&2
  cat "$log_dir/client-phase-drop-a.log" >&2 || true
  exit 1
fi
set +e
wait "$pid_drop_a"
status_drop_a=$?
set -e
touch "$drop_rendezvous/drop-a.left"
set +e
wait "$pid_drop_b"
status_drop_b=$?
set -e
require_ok drop-a "$status_drop_a" "$log_dir/client-phase-drop-a.log"
require_ok drop-b "$status_drop_b" "$log_dir/client-phase-drop-b.log"
if ! grep -q "CLIENT_SHORT_HANDED" "$log_dir/client-phase-drop-b.log"; then
  echo "Remaining live-round client did not stay in the short-handed match" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-phase-drop.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/phase-check.log"

# Full phase clock: match start, 180-second rounds, intermission, swap, first to 3, return to lobby.
clock_rendezvous="$log_dir/phase-clock-rendezvous"
rm -rf "$clock_rendezvous"
rm -f "$log_dir"/client-phase-clock-*.log "$log_dir/client-phase-late-1.log"
mkdir -p "$clock_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/phase-check.log"
wait_for_server

run_phase_client clock-a "harness-phase-a" "$clock_rendezvous" "$log_dir/godot-data-phase-clock-a" "$log_dir/client-phase-clock-a.log" 1900 &
pid_clock_a=$!
pids+=("$pid_clock_a")
run_phase_client clock-b "harness-phase-b" "$clock_rendezvous" "$log_dir/godot-data-phase-clock-b" "$log_dir/client-phase-clock-b.log" 1900 &
pid_clock_b=$!
pids+=("$pid_clock_b")
run_phase_client late-1 "harness-phase-late-1" "$clock_rendezvous" "$log_dir/godot-data-phase-late-1" "$log_dir/client-phase-late-1.log" 1900 &
pid_late=$!
pids+=("$pid_late")

set +e
wait "$pid_clock_a"
status_clock_a=$?
wait "$pid_clock_b"
status_clock_b=$?
wait "$pid_late"
status_late=$?
set -e
require_ok clock-a "$status_clock_a" "$log_dir/client-phase-clock-a.log"
require_ok clock-b "$status_clock_b" "$log_dir/client-phase-clock-b.log"
require_ok late-1 "$status_late" "$log_dir/client-phase-late-1.log"

if ! grep -q "CLIENT_PHASE_CONTROL_REJECTED" "$log_dir/client-phase-clock-a.log"; then
  echo "Clock client A did not prove that a client cannot set phase, timer, or score" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_MATCH_START" "$log_dir/client-phase-clock-a.log" || ! grep -q "CLIENT_ROUND_LIVE" "$log_dir/client-phase-clock-a.log"; then
  echo "Clock client A did not observe match start and a live round" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_READY_DURING_MATCH_START" "$log_dir/client-phase-clock-a.log"; then
  echo "Clock client A did not change ready during match start" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_READY_REJECTED_LIVE" "$log_dir/client-phase-clock-a.log"; then
  echo "Clock client A did not prove ready is rejected during a live round" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_TIMER_WIN round=1 conquerScore=0 protectScore=1" "$log_dir/client-phase-clock-a.log"; then
  echo "Clock client A did not observe a protect timer win on round 1" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_INTERMISSION" "$log_dir/client-phase-clock-a.log"; then
  echo "Clock client A did not observe intermission" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_SIDE_SWAP" "$log_dir/client-phase-clock-a.log" || ! grep -q "CLIENT_SIDE_SWAP" "$log_dir/client-phase-clock-b.log"; then
  echo "Clock clients did not observe a side swap after 2 rounds" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_LATE_WAIT" "$log_dir/client-phase-clock-a.log" || ! grep -q "CLIENT_LATE_PLAY" "$log_dir/client-phase-clock-a.log"; then
  echo "Clock client A did not observe the late-join wait and next-round play" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_LATE_JOIN" "$log_dir/client-phase-late-1.log" || ! grep -q "CLIENT_LATE_NEXT_ROUND" "$log_dir/client-phase-late-1.log"; then
  echo "Late join client did not wait until the next round" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_RETURN_LOBBY" "$log_dir/client-phase-clock-a.log" || ! grep -q "CLIENT_RETURN_LOBBY" "$log_dir/client-phase-clock-b.log"; then
  echo "Clock clients did not return to the lobby after match end" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "ROUND_END winner=protect cause=timer" "$log_dir/server.log"; then
  echo "Server log is missing a protect timer round end" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "MATCH_END" "$log_dir/server.log"; then
  echo "Server log is missing MATCH_END" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if ! grep -q "RETURN_LOBBY" "$log_dir/server.log"; then
  echo "Server log is missing RETURN_LOBBY" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
if [[ "$clock_scale" != "1" ]] && ! grep -q "HARNESS_CLOCK phaseScale=$clock_scale idleScale=1" "$log_dir/server.log"; then
  echo "Phase server did not use the harness clock" | tee -a "$log_dir/phase-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-phase-clock.log"

{
  echo "HARNESS_PHASE_CHECK_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/phase-check.log"
