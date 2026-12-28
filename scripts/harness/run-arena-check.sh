#!/usr/bin/env bash
# Prove the isometric arena slice: shared map, role spawns, WASD and mouse
# intent, server authority, the isometric semi-fixed camera, late-join wait,
# spawn change after the side swap, and short-handed continue after disconnect.
# Also runs the existing one-client, two-player, six-client, lobby, and phase checks.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"

# Test-only clock speedup for scenarios that wait through match phases.
clock_scale="${ANTRAX_HARNESS_TEST_SCALE:-10}"
unset ANTRAX_HARNESS_CLOCK_SCALE ANTRAX_HARNESS_IDLE_SCALE

{
  echo "Antrax arena check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/arena-check.log"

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
  echo "Arena server is not accepting connections on ${ANTRAX_HOST}:${ANTRAX_PORT}" | tee -a "$log_dir/arena-check.log" >&2
  cat "$log_dir/server.log" >&2 || true
  return 1
}
trap cleanup EXIT

echo "Running existing phase check" | tee -a "$log_dir/arena-check.log"
"$root/scripts/harness/run-phase-check.sh" | tee -a "$log_dir/arena-check.log"

if ! grep -q "HARNESS_CHECK_OK" "$log_dir/check.log"; then
  echo "One-client check did not print HARNESS_CHECK_OK" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_SESSION_CHECK_OK" "$log_dir/session-check.log"; then
  echo "Two-player session check did not print HARNESS_SESSION_CHECK_OK" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_ROSTER_CHECK_OK" "$log_dir/roster-check.log"; then
  echo "Six-client roster check did not print HARNESS_ROSTER_CHECK_OK" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_LOBBY_CHECK_OK" "$log_dir/lobby-check.log"; then
  echo "Lobby check did not print HARNESS_LOBBY_CHECK_OK" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_PHASE_CHECK_OK" "$log_dir/phase-check.log"; then
  echo "Phase check did not print HARNESS_PHASE_CHECK_OK" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/arena-check.log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"

dotnet build "$root/src/Antrax.Protocol/Antrax.Protocol.csproj" -c Debug --nologo | tee -a "$log_dir/arena-check.log"
dotnet build "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --nologo | tee -a "$log_dir/arena-check.log"
dotnet build "$root/client/Antrax.Client.csproj" -c Debug --nologo | tee -a "$log_dir/arena-check.log"

godot="$("$root/scripts/harness/resolve-godot.sh")"

run_arena_client() {
  local role="$1"
  local name="$2"
  local rendezvous="$3"
  local data_dir="$4"
  local client_log="$5"
  local timeout_s="${6:-60}"
  mkdir -p "$data_dir" "$rendezvous"
  ANTRAX_HARNESS_MODE=arena \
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
  echo "Arena client ${label} failed (exit $status). See $client_log" | tee -a "$log_dir/arena-check.log" >&2
  cat "$client_log" >&2 || true
  exit 1
}

require_ok() {
  local label="$1"
  local status="$2"
  local client_log="$3"
  if [[ $status -ne 0 ]] || ! grep -q "HARNESS_ARENA_OK" "$client_log"; then
    fail_client "$label" "$status" "$client_log"
  fi
}

camera_rendezvous="$log_dir/arena-camera-rendezvous"
rm -rf "$camera_rendezvous"
mkdir -p "$camera_rendezvous"
run_arena_client camera "harness-arena-camera" "$camera_rendezvous" "$log_dir/godot-data-arena-camera" "$log_dir/client-arena-camera.log" 40
require_ok camera 0 "$log_dir/client-arena-camera.log"
if ! grep -q "CLIENT_ISOMETRIC_CAMERA yaw=45 pitchDown=30 height=18" "$log_dir/client-arena-camera.log"; then
  echo "Camera client did not prove the classic isometric camera" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_SEMI_FIXED_CAMERA" "$log_dir/client-arena-camera.log" || ! grep -q "CLIENT_NO_PLACEHOLDER_CAMERA" "$log_dir/client-arena-camera.log"; then
  echo "Camera client did not prove the semi-fixed camera" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

if ! grep -q "CLIENT_CAMERA_STABLE" "$log_dir/client-arena-camera.log"; then
  echo "Camera client did not prove a stable camera for a still cursor" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

play_rendezvous="$log_dir/arena-play-rendezvous"
rm -rf "$play_rendezvous"
rm -f "$log_dir"/client-arena-play-*.log
mkdir -p "$play_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/arena-check.log"
wait_for_server

run_arena_client play-a "harness-arena-a" "$play_rendezvous" "$log_dir/godot-data-arena-play-a" "$log_dir/client-arena-play-a.log" 90 &
pid_play_a=$!
pids+=("$pid_play_a")
run_arena_client play-b "harness-arena-b" "$play_rendezvous" "$log_dir/godot-data-arena-play-b" "$log_dir/client-arena-play-b.log" 90 &
pid_play_b=$!
pids+=("$pid_play_b")

set +e
wait "$pid_play_a"
status_play_a=$?
wait "$pid_play_b"
status_play_b=$?
set -e
require_ok play-a "$status_play_a" "$log_dir/client-arena-play-a.log"
require_ok play-b "$status_play_b" "$log_dir/client-arena-play-b.log"
if ! grep -q "CLIENT_ARENA_SPAWN" "$log_dir/client-arena-play-a.log" || ! grep -q "CLIENT_ARENA_SPAWN" "$log_dir/client-arena-play-b.log"; then
  echo "Play clients did not spawn on the shared map" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_SHARED_MAP" "$log_dir/client-arena-play-a.log" || ! grep -q "CLIENT_SHARED_MAP" "$log_dir/client-arena-play-b.log"; then
  echo "Play clients did not share one map" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_WASD" "$log_dir/client-arena-play-a.log" || ! grep -q "CLIENT_MOUSE_AIM" "$log_dir/client-arena-play-a.log"; then
  echo "Play client A did not prove WASD movement and mouse aim" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_ARENA_CONTROL_REJECTED" "$log_dir/client-arena-play-a.log"; then
  echo "Play client A did not prove that a client cannot set position or player id" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_SCREEN_MOVE key=W" "$log_dir/client-arena-play-a.log" || ! grep -q "CLIENT_SCREEN_MOVE key=W" "$log_dir/client-arena-play-b.log"; then
  echo "Play clients did not prove that W moves up the screen" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_COVER_BLOCK" "$log_dir/client-arena-play-a.log"; then
  echo "Play client A did not prove cover collision" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if grep -q "HARNESS_CLOCK" "$log_dir/server.log"; then
  echo "The default server unexpectedly used the harness clock" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_WALL_BLOCK" "$log_dir/client-arena-play-a.log"; then
  echo "Play client A did not prove outer-wall collision" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_MATCH_START_MOVE" "$log_dir/client-arena-play-a.log"; then
  echo "Play client A did not move during match start" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_SKILL_MAP" "$log_dir/client-arena-play-a.log"; then
  echo "Play client A did not record the reserved skill input map" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-arena-play.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/arena-check.log"

late_rendezvous="$log_dir/arena-late-rendezvous"
rm -rf "$late_rendezvous"
rm -f "$log_dir"/client-arena-late-*.log
mkdir -p "$late_rendezvous"
export ANTRAX_HARNESS_CLOCK_SCALE="$clock_scale"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/arena-check.log"
wait_for_server

run_arena_client late-hold-a "harness-arena-late-a" "$late_rendezvous" "$log_dir/godot-data-arena-late-a" "$log_dir/client-arena-late-hold-a.log" 420 &
pid_late_a=$!
pids+=("$pid_late_a")
run_arena_client late-hold-b "harness-arena-late-b" "$late_rendezvous" "$log_dir/godot-data-arena-late-b" "$log_dir/client-arena-late-hold-b.log" 420 &
pid_late_b=$!
pids+=("$pid_late_b")
run_arena_client late-1 "harness-arena-late-1" "$late_rendezvous" "$log_dir/godot-data-arena-late-1" "$log_dir/client-arena-late-1.log" 420 &
pid_late=$!
pids+=("$pid_late")

set +e
wait "$pid_late_a"
status_late_a=$?
wait "$pid_late_b"
status_late_b=$?
wait "$pid_late"
status_late=$?
set -e
require_ok late-hold-a "$status_late_a" "$log_dir/client-arena-late-hold-a.log"
require_ok late-hold-b "$status_late_b" "$log_dir/client-arena-late-hold-b.log"
require_ok late-1 "$status_late" "$log_dir/client-arena-late-1.log"
if ! grep -q "CLIENT_LATE_WAIT_MAP" "$log_dir/client-arena-late-1.log"; then
  echo "Late join client played on the map during the current round" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_LATE_SPAWN" "$log_dir/client-arena-late-1.log" \
  || ! grep -q "CLIENT_LATE_NEXT_MAP" "$log_dir/client-arena-late-hold-a.log" \
  || ! grep -q "CLIENT_LATE_NEXT_MAP" "$log_dir/client-arena-late-hold-b.log"; then
  echo "Late join client did not spawn on the next round" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-arena-late.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/arena-check.log"

swap_rendezvous="$log_dir/arena-swap-rendezvous"
rm -rf "$swap_rendezvous"
rm -f "$log_dir"/client-arena-swap-*.log
mkdir -p "$swap_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/arena-check.log"
wait_for_server

run_arena_client swap-a "harness-arena-swap-a" "$swap_rendezvous" "$log_dir/godot-data-arena-swap-a" "$log_dir/client-arena-swap-a.log" 700 &
pid_swap_a=$!
pids+=("$pid_swap_a")
run_arena_client swap-b "harness-arena-swap-b" "$swap_rendezvous" "$log_dir/godot-data-arena-swap-b" "$log_dir/client-arena-swap-b.log" 700 &
pid_swap_b=$!
pids+=("$pid_swap_b")

set +e
wait "$pid_swap_a"
status_swap_a=$?
wait "$pid_swap_b"
status_swap_b=$?
set -e
require_ok swap-a "$status_swap_a" "$log_dir/client-arena-swap-a.log"
require_ok swap-b "$status_swap_b" "$log_dir/client-arena-swap-b.log"
if ! grep -q "CLIENT_SWAP_SPAWN" "$log_dir/client-arena-swap-a.log" || ! grep -q "CLIENT_SWAP_SPAWN" "$log_dir/client-arena-swap-b.log"; then
  echo "Swap clients did not spawn for the new role after the side swap" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-arena-swap.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/arena-check.log"

drop_rendezvous="$log_dir/arena-drop-rendezvous"
rm -rf "$drop_rendezvous"
rm -f "$log_dir"/client-arena-drop-*.log
mkdir -p "$drop_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/arena-check.log"
wait_for_server

run_arena_client drop-a "harness-arena-drop-a" "$drop_rendezvous" "$log_dir/godot-data-arena-drop-a" "$log_dir/client-arena-drop-a.log" 120 &
pid_drop_a=$!
pids+=("$pid_drop_a")
run_arena_client drop-b "harness-arena-drop-b" "$drop_rendezvous" "$log_dir/godot-data-arena-drop-b" "$log_dir/client-arena-drop-b.log" 120 &
pid_drop_b=$!
pids+=("$pid_drop_b")

if ! wait_for_log "$log_dir/client-arena-drop-a.log" "CLIENT_DISCONNECT" 900; then
  echo "Disconnect client A did not leave the live round" | tee -a "$log_dir/arena-check.log" >&2
  cat "$log_dir/client-arena-drop-a.log" >&2 || true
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
require_ok drop-a "$status_drop_a" "$log_dir/client-arena-drop-a.log"
require_ok drop-b "$status_drop_b" "$log_dir/client-arena-drop-b.log"
if ! grep -q "CLIENT_SHORT_HANDED" "$log_dir/client-arena-drop-b.log"; then
  echo "Remaining arena client did not stay in the short-handed match" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

if [[ "$clock_scale" != "1" ]] && ! grep -q "HARNESS_CLOCK phaseScale=$clock_scale idleScale=1" "$log_dir/server.log"; then
  echo "Arena server did not use the harness clock" | tee -a "$log_dir/arena-check.log" >&2
  exit 1
fi

{
  echo "HARNESS_ARENA_CHECK_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/arena-check.log"
