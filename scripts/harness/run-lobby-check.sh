#!/usr/bin/env bash
# Prove the lobby slice: assignment at match start, ready-up, clear ready,
# even-side start, odd-count stay, seventh-join refusal, late join after start,
# and lobby disconnect.
# Also runs the existing one-client, two-player, and six-client checks.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"

{
  echo "Antrax lobby check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/lobby-check.log"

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
  echo "Lobby server is not accepting connections on ${ANTRAX_HOST}:${ANTRAX_PORT}" | tee -a "$log_dir/lobby-check.log" >&2
  cat "$log_dir/server.log" >&2 || true
  return 1
}
trap cleanup EXIT

echo "Running existing six-client roster check" | tee -a "$log_dir/lobby-check.log"
"$root/scripts/harness/run-roster-check.sh" | tee -a "$log_dir/lobby-check.log"

if ! grep -q "HARNESS_CHECK_OK" "$log_dir/check.log"; then
  echo "One-client check did not print HARNESS_CHECK_OK" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_SESSION_CHECK_OK" "$log_dir/session-check.log"; then
  echo "Two-player session check did not print HARNESS_SESSION_CHECK_OK" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_ROSTER_CHECK_OK" "$log_dir/roster-check.log"; then
  echo "Six-client roster check did not print HARNESS_ROSTER_CHECK_OK" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi

"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/lobby-check.log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"

dotnet build "$root/src/Antrax.Protocol/Antrax.Protocol.csproj" -c Debug --nologo | tee -a "$log_dir/lobby-check.log"
dotnet build "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --nologo | tee -a "$log_dir/lobby-check.log"
dotnet build "$root/client/Antrax.Client.csproj" -c Debug --nologo | tee -a "$log_dir/lobby-check.log"

godot="$("$root/scripts/harness/resolve-godot.sh")"

run_lobby_client() {
  local role="$1"
  local name="$2"
  local rendezvous="$3"
  local data_dir="$4"
  local client_log="$5"
  mkdir -p "$data_dir" "$rendezvous"
  ANTRAX_HARNESS_MODE=lobby \
    ANTRAX_HARNESS_ROLE="$role" \
    ANTRAX_CLIENT_NAME="$name" \
    ANTRAX_RENDEZVOUS_DIR="$rendezvous" \
    XDG_DATA_HOME="$data_dir" \
    timeout 150 "$godot" --headless --path "$root/client" \
    >"$client_log" 2>&1
}

fail_client() {
  local label="$1"
  local status="$2"
  local client_log="$3"
  echo "Lobby client ${label} failed (exit $status). See $client_log" | tee -a "$log_dir/lobby-check.log" >&2
  cat "$client_log" >&2 || true
  exit 1
}

require_ok() {
  local label="$1"
  local status="$2"
  local client_log="$3"
  if [[ $status -ne 0 ]] || ! grep -q "HARNESS_LOBBY_OK" "$client_log"; then
    fail_client "$label" "$status" "$client_log"
  fi
}

# Even-side start: assignment happens only when the match is about to start.
rm -f "$log_dir"/client-lobby-*.log
start_rendezvous="$log_dir/lobby-start-rendezvous"
rm -rf "$start_rendezvous"
mkdir -p "$start_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/lobby-check.log"
wait_for_server

run_lobby_client start-a "harness-lobby-a" "$start_rendezvous" "$log_dir/godot-data-lobby-a" "$log_dir/client-lobby-a.log" &
pid_start_a=$!
pids+=("$pid_start_a")
run_lobby_client start-b "harness-lobby-b" "$start_rendezvous" "$log_dir/godot-data-lobby-b" "$log_dir/client-lobby-b.log" &
pid_start_b=$!
pids+=("$pid_start_b")

set +e
wait "$pid_start_a"
status_start_a=$?
wait "$pid_start_b"
status_start_b=$?
set -e
require_ok start-a "$status_start_a" "$log_dir/client-lobby-a.log"
require_ok start-b "$status_start_b" "$log_dir/client-lobby-b.log"

if ! grep -q "CLIENT_SIDE_REJECTED" "$log_dir/client-lobby-a.log"; then
  echo "Start client A did not prove that a client cannot choose a side" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_UNREADY" "$log_dir/client-lobby-a.log"; then
  echo "Start client A did not clear ready" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_SAW_PEER_CLEAR" "$log_dir/client-lobby-b.log"; then
  echo "Start client B did not observe clear ready" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_MATCH_START count=2" "$log_dir/client-lobby-a.log" || ! grep -q "CLIENT_MATCH_START count=2" "$log_dir/client-lobby-b.log"; then
  echo "Even-side start clients did not observe a 1v1 match start" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -q "assigned=false" "$log_dir/client-lobby-a.log" || ! grep -q "assigned=false" "$log_dir/client-lobby-b.log"; then
  echo "Lobby clients saw a side assignment before the match was about to start" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi

side_a="$(awk '{print $NF}' <<<"$(grep "CLIENT_MATCH_START" "$log_dir/client-lobby-a.log")")"
side_b="$(awk '{print $NF}' <<<"$(grep "CLIENT_MATCH_START" "$log_dir/client-lobby-b.log")")"
side_a="${side_a#side=}"
side_b="${side_b#side=}"
if [[ "$side_a" != "conquer" && "$side_a" != "protect" ]]; then
  echo "Start client A received invalid side=$side_a" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if [[ "$side_b" != "conquer" && "$side_b" != "protect" ]]; then
  echo "Start client B received invalid side=$side_b" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if [[ "$side_a" == "$side_b" ]]; then
  echo "Even-side start assigned both players to $side_a" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -q "MATCH_START count=2 conquer=1 protect=1" "$log_dir/server.log"; then
  echo "Server log is missing even-side MATCH_START" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-lobby-start.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/lobby-check.log"

# Odd count may join, ready, and stay in the lobby.
odd_rendezvous="$log_dir/lobby-odd-rendezvous"
rm -rf "$odd_rendezvous"
rm -f "$log_dir"/client-lobby-odd-*.log
mkdir -p "$odd_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/lobby-check.log"
wait_for_server

odd_pids=()
for slot in 1 2 3; do
  run_lobby_client "odd-${slot}" "harness-lobby-odd-${slot}" "$odd_rendezvous" "$log_dir/godot-data-lobby-odd-${slot}" "$log_dir/client-lobby-odd-${slot}.log" &
  odd_pids+=("$!")
  pids+=("$!")
done

for slot in 1 2 3; do
  if ! wait_for_log "$log_dir/client-lobby-odd-${slot}.log" "CLIENT_ODD_STAY count=3 phase=lobby"; then
    echo "Odd lobby client ${slot} did not stay in the lobby" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-odd-${slot}.log" >&2 || true
    exit 1
  fi
done

if grep -q "MATCH_START" "$log_dir/server.log"; then
  echo "Odd player count started a match" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
touch "$odd_rendezvous/release"

slot=1
for pid in "${odd_pids[@]}"; do
  set +e
  wait "$pid"
  status=$?
  set -e
  require_ok "odd-${slot}" "$status" "$log_dir/client-lobby-odd-${slot}.log"
  slot=$((slot + 1))
done
cp "$log_dir/server.log" "$log_dir/server-lobby-odd.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/lobby-check.log"

# Five connected players may join, ready, and stay in the lobby.
odd5_rendezvous="$log_dir/lobby-odd5-rendezvous"
rm -rf "$odd5_rendezvous"
rm -f "$log_dir"/client-lobby-odd5-*.log
mkdir -p "$odd5_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/lobby-check.log"
wait_for_server

odd5_pids=()
for slot in 1 2 3 4 5; do
  run_lobby_client "odd5-${slot}" "harness-lobby-odd5-${slot}" "$odd5_rendezvous" "$log_dir/godot-data-lobby-odd5-${slot}" "$log_dir/client-lobby-odd5-${slot}.log" &
  odd5_pids+=("$!")
  pids+=("$!")
done

for slot in 1 2 3 4 5; do
  if ! wait_for_log "$log_dir/client-lobby-odd5-${slot}.log" "CLIENT_ODD_STAY count=5 phase=lobby"; then
    echo "Five-player lobby client ${slot} did not stay in the lobby" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-odd5-${slot}.log" >&2 || true
    exit 1
  fi
done

if grep -q "MATCH_START" "$log_dir/server.log"; then
  echo "Five-player lobby started a match" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
touch "$odd5_rendezvous/release"

slot=1
for pid in "${odd5_pids[@]}"; do
  set +e
  wait "$pid"
  status=$?
  set -e
  require_ok "odd5-${slot}" "$status" "$log_dir/client-lobby-odd5-${slot}.log"
  slot=$((slot + 1))
done
cp "$log_dir/server.log" "$log_dir/server-lobby-odd5.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/lobby-check.log"

run_even_start_phase() {
  local prefix="$1"
  local count="$2"
  local half="$3"
  local rendezvous="$log_dir/lobby-${prefix}-rendezvous"
  rm -rf "$rendezvous"
  rm -f "$log_dir"/client-lobby-"${prefix}"-*.log
  mkdir -p "$rendezvous"
  "$root/scripts/harness/start-server.sh" | tee -a "$log_dir/lobby-check.log"
  wait_for_server

  local phase_pids=()
  local slot
  for slot in $(seq 1 "$count"); do
    run_lobby_client "${prefix}-${slot}" "harness-lobby-${prefix}-${slot}" "$rendezvous" "$log_dir/godot-data-lobby-${prefix}-${slot}" "$log_dir/client-lobby-${prefix}-${slot}.log" &
    phase_pids+=("$!")
    pids+=("$!")
  done

  for slot in $(seq 1 "$count"); do
    set +e
    wait "${phase_pids[$((slot - 1))]}"
    status=$?
    set -e
    require_ok "${prefix}-${slot}" "$status" "$log_dir/client-lobby-${prefix}-${slot}.log"
    if ! grep -q "CLIENT_LOBBY_STATE phase=lobby count=${count} assigned=false" "$log_dir/client-lobby-${prefix}-${slot}.log"; then
      echo "${count}-player start client ${slot} saw a side assignment before the match was about to start" | tee -a "$log_dir/lobby-check.log" >&2
      exit 1
    fi
    if ! grep -q "CLIENT_MATCH_START count=${count}" "$log_dir/client-lobby-${prefix}-${slot}.log"; then
      echo "${count}-player start client ${slot} did not observe a match start" | tee -a "$log_dir/lobby-check.log" >&2
      exit 1
    fi
  done

  local conquer=0
  local protect=0
  for slot in $(seq 1 "$count"); do
    local side
    side="$(awk '{print $NF}' <<<"$(grep "CLIENT_MATCH_START" "$log_dir/client-lobby-${prefix}-${slot}.log")")"
    side="${side#side=}"
    if [[ "$side" == "conquer" ]]; then
      conquer=$((conquer + 1))
    elif [[ "$side" == "protect" ]]; then
      protect=$((protect + 1))
    else
      echo "${count}-player start client ${slot} received invalid side=$side" | tee -a "$log_dir/lobby-check.log" >&2
      exit 1
    fi
  done
  if [[ "$conquer" -ne "$half" || "$protect" -ne "$half" ]]; then
    echo "${count}-player start assigned conquer=${conquer} protect=${protect}; expected ${half}v${half}" | tee -a "$log_dir/lobby-check.log" >&2
    exit 1
  fi
  if ! grep -q "MATCH_START count=${count} conquer=${half} protect=${half}" "$log_dir/server.log"; then
    echo "Server log is missing ${count}-player MATCH_START" | tee -a "$log_dir/lobby-check.log" >&2
    exit 1
  fi
  cp "$log_dir/server.log" "$log_dir/server-lobby-${prefix}.log"
  "$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/lobby-check.log"
}

run_even_start_phase quad 4 2
run_even_start_phase hex 6 3

# A seventh join is refused while six players stay in the lobby.
cap_rendezvous="$log_dir/lobby-cap-rendezvous"
rm -rf "$cap_rendezvous"
rm -f "$log_dir"/client-lobby-cap-*.log
mkdir -p "$cap_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/lobby-check.log"
wait_for_server

cap_pids=()
for slot in 1 2 3 4 5 6; do
  run_lobby_client "cap-${slot}" "harness-lobby-cap-${slot}" "$cap_rendezvous" "$log_dir/godot-data-lobby-cap-${slot}" "$log_dir/client-lobby-cap-${slot}.log" &
  cap_pids+=("$!")
  pids+=("$!")
done
run_lobby_client cap-7 "harness-lobby-cap-7" "$cap_rendezvous" "$log_dir/godot-data-lobby-cap-7" "$log_dir/client-lobby-cap-7.log" &
cap_pids+=("$!")
pids+=("$!")

if ! wait_for_log "$log_dir/client-lobby-cap-7.log" "CLIENT_JOIN_REFUSED"; then
  echo "Seventh lobby client was not refused" | tee -a "$log_dir/lobby-check.log" >&2
  cat "$log_dir/client-lobby-cap-7.log" >&2 || true
  exit 1
fi
if ! grep -q "JOIN_REFUSED" "$log_dir/server.log"; then
  echo "Server log is missing JOIN_REFUSED for the seventh join" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
join_ack_count="$(grep -c "JOIN_ACK " "$log_dir/server.log" || true)"
if [[ "$join_ack_count" -ne 6 ]]; then
  echo "Full lobby server log has ${join_ack_count} JOIN_ACK lines; expected exactly 6" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
for slot in 1 2 3 4 5 6; do
  if ! wait_for_log "$log_dir/client-lobby-cap-${slot}.log" "CLIENT_FULL_LOBBY_HELD count=6"; then
    echo "Full lobby client ${slot} did not keep a six-player lobby after the seventh join" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-cap-${slot}.log" >&2 || true
    exit 1
  fi
done
touch "$cap_rendezvous/release"

slot=1
for pid in "${cap_pids[@]}"; do
  set +e
  wait "$pid"
  status=$?
  set -e
  require_ok "cap-${slot}" "$status" "$log_dir/client-lobby-cap-${slot}.log"
  slot=$((slot + 1))
done
cp "$log_dir/server.log" "$log_dir/server-lobby-cap.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/lobby-check.log"

# After a match starts, a late join fills the smaller side, the filled roster is 3v3,
# and a seventh join is still refused.
late_rendezvous="$log_dir/lobby-late-rendezvous"
rm -rf "$late_rendezvous"
rm -f "$log_dir"/client-lobby-hold-*.log "$log_dir"/client-lobby-late-*.log
mkdir -p "$late_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/lobby-check.log"
wait_for_server

late_pids=()
run_lobby_client hold-a "harness-lobby-hold-a" "$late_rendezvous" "$log_dir/godot-data-lobby-hold-a" "$log_dir/client-lobby-hold-a.log" &
late_pids+=("$!")
pids+=("$!")
run_lobby_client hold-b "harness-lobby-hold-b" "$late_rendezvous" "$log_dir/godot-data-lobby-hold-b" "$log_dir/client-lobby-hold-b.log" &
late_pids+=("$!")
pids+=("$!")

if ! wait_for_log "$log_dir/client-lobby-hold-a.log" "CLIENT_MATCH_START count=2"; then
  echo "Late-join hold client A did not observe a 1v1 match start" | tee -a "$log_dir/lobby-check.log" >&2
  cat "$log_dir/client-lobby-hold-a.log" >&2 || true
  exit 1
fi
if ! wait_for_log "$log_dir/client-lobby-hold-b.log" "CLIENT_MATCH_START count=2"; then
  echo "Late-join hold client B did not observe a 1v1 match start" | tee -a "$log_dir/lobby-check.log" >&2
  cat "$log_dir/client-lobby-hold-b.log" >&2 || true
  exit 1
fi
if ! wait_for_log "$log_dir/server.log" "MATCH_START count=2 conquer=1 protect=1"; then
  echo "Late-join server log is missing even-side MATCH_START" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi

for slot in 1 2 3 4; do
  run_lobby_client "late-${slot}" "harness-lobby-late-${slot}" "$late_rendezvous" "$log_dir/godot-data-lobby-late-${slot}" "$log_dir/client-lobby-late-${slot}.log" &
  late_pids+=("$!")
  pids+=("$!")
done

for slot in 1 2 3 4; do
  if ! wait_for_log "$log_dir/client-lobby-late-${slot}.log" "CLIENT_LATE_JOIN"; then
    echo "Late join client ${slot} was not accepted after match start" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-late-${slot}.log" >&2 || true
    exit 1
  fi
  late_line="$(grep "CLIENT_LATE_JOIN " "$log_dir/client-lobby-late-${slot}.log" | head -n 1)"
  late_side="$(awk '{for (i = 1; i <= NF; i++) if ($i ~ /^side=/) { print substr($i, 6); exit }}' <<<"$late_line")"
  late_conquer="$(awk '{for (i = 1; i <= NF; i++) if ($i ~ /^conquer=/) { print substr($i, 9); exit }}' <<<"$late_line")"
  late_protect="$(awk '{for (i = 1; i <= NF; i++) if ($i ~ /^protect=/) { print substr($i, 9); exit }}' <<<"$late_line")"
  if [[ "$late_side" != "conquer" && "$late_side" != "protect" ]]; then
    echo "Late join client ${slot} did not receive a side" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-late-${slot}.log" >&2 || true
    exit 1
  fi
  if [[ -z "$late_conquer" || -z "$late_protect" ]]; then
    echo "Late join client ${slot} did not report side counts" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-late-${slot}.log" >&2 || true
    exit 1
  fi
  late_diff=$((late_conquer - late_protect))
  if [[ "$late_diff" -lt 0 ]]; then
    late_diff=$((-late_diff))
  fi
  if [[ "$late_diff" -gt 1 ]]; then
    echo "Late join client ${slot} left sides conquer=${late_conquer} protect=${late_protect}; difference is greater than one" | tee -a "$log_dir/lobby-check.log" >&2
    exit 1
  fi
  prior_conquer="$late_conquer"
  prior_protect="$late_protect"
  if [[ "$late_side" == "conquer" ]]; then
    prior_conquer=$((prior_conquer - 1))
  else
    prior_protect=$((prior_protect - 1))
  fi
  if [[ "$prior_conquer" -lt "$prior_protect" && "$late_side" != "conquer" ]]; then
    echo "Late join client ${slot} joined ${late_side} while conquer was smaller" | tee -a "$log_dir/lobby-check.log" >&2
    exit 1
  fi
  if [[ "$prior_protect" -lt "$prior_conquer" && "$late_side" != "protect" ]]; then
    echo "Late join client ${slot} joined ${late_side} while protect was smaller" | tee -a "$log_dir/lobby-check.log" >&2
    exit 1
  fi
done
if ! grep -q "LATE_JOIN " "$log_dir/server.log"; then
  echo "Server log is missing LATE_JOIN after match start" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
late_join_count="$(grep -c "LATE_JOIN " "$log_dir/server.log" || true)"
if [[ "$late_join_count" -ne 4 ]]; then
  echo "Late-join server log has ${late_join_count} LATE_JOIN lines; expected 4" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if grep "LATE_JOIN " "$log_dir/server.log" | grep -Evq "side=(conquer|protect)"; then
  echo "A late join was accepted without a conquer or protect side" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
first_late="$(grep "LATE_JOIN " "$log_dir/server.log" | head -n 1)"
if ! grep -q "count=3" <<<"$first_late"; then
  echo "First late join after 1v1 did not produce a three-player started match" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -Eq "conquer=2 protect=1|conquer=1 protect=2" <<<"$first_late"; then
  echo "First late join after 1v1 was not 2v1" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
for role in hold-a hold-b; do
  if ! wait_for_log "$log_dir/client-lobby-${role}.log" "CLIENT_LATE_HOLD count=6 phase=started conquer=3 protect=3"; then
    echo "Late-join hold client ${role} did not observe a filled 3v3 roster" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-${role}.log" >&2 || true
    exit 1
  fi
done

run_lobby_client late-7 "harness-lobby-late-7" "$late_rendezvous" "$log_dir/godot-data-lobby-late-7" "$log_dir/client-lobby-late-7.log" &
late_pids+=("$!")
pids+=("$!")

if ! wait_for_log "$log_dir/client-lobby-late-7.log" "CLIENT_JOIN_REFUSED"; then
  echo "Seventh join after match start was not refused" | tee -a "$log_dir/lobby-check.log" >&2
  cat "$log_dir/client-lobby-late-7.log" >&2 || true
  exit 1
fi
if ! grep -q "JOIN_REFUSED" "$log_dir/server.log"; then
  echo "Server log is missing JOIN_REFUSED for the seventh join after match start" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
join_ack_count="$(grep -c "JOIN_ACK " "$log_dir/server.log" || true)"
if [[ "$join_ack_count" -ne 6 ]]; then
  echo "Late-join server log has ${join_ack_count} JOIN_ACK lines; expected exactly 6" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
for role in hold-a hold-b; do
  if ! wait_for_log "$log_dir/client-lobby-${role}.log" "CLIENT_LATE_FULL_HELD count=6"; then
    echo "Late-join hold client ${role} did not keep six started players after the seventh join" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-${role}.log" >&2 || true
    exit 1
  fi
done
for slot in 1 2 3 4; do
  if ! wait_for_log "$log_dir/client-lobby-late-${slot}.log" "CLIENT_LATE_JOIN_HELD"; then
    echo "Late join client ${slot} did not keep the six-player started roster after the seventh join" | tee -a "$log_dir/lobby-check.log" >&2
    cat "$log_dir/client-lobby-late-${slot}.log" >&2 || true
    exit 1
  fi
done
touch "$late_rendezvous/release"

for pid in "${late_pids[@]}"; do
  set +e
  wait "$pid"
  status=$?
  set -e
  if [[ $status -ne 0 ]]; then
    echo "Late-join lobby client failed (exit $status)" | tee -a "$log_dir/lobby-check.log" >&2
    exit 1
  fi
done
require_ok hold-a 0 "$log_dir/client-lobby-hold-a.log"
require_ok hold-b 0 "$log_dir/client-lobby-hold-b.log"
for slot in 1 2 3 4 7; do
  require_ok "late-${slot}" 0 "$log_dir/client-lobby-late-${slot}.log"
done
cp "$log_dir/server.log" "$log_dir/server-lobby-late.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/lobby-check.log"

# A disconnect after match start removes that player. The match continues short-handed.
dropstart_rendezvous="$log_dir/lobby-dropstart-rendezvous"
rm -rf "$dropstart_rendezvous"
rm -f "$log_dir"/client-lobby-dropstart-*.log
mkdir -p "$dropstart_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/lobby-check.log"
wait_for_server

run_lobby_client dropstart-a "harness-lobby-dropstart-a" "$dropstart_rendezvous" "$log_dir/godot-data-lobby-dropstart-a" "$log_dir/client-lobby-dropstart-a.log" &
pid_dropstart_a=$!
pids+=("$pid_dropstart_a")
run_lobby_client dropstart-b "harness-lobby-dropstart-b" "$dropstart_rendezvous" "$log_dir/godot-data-lobby-dropstart-b" "$log_dir/client-lobby-dropstart-b.log" &
pid_dropstart_b=$!
pids+=("$pid_dropstart_b")

if ! wait_for_log "$log_dir/client-lobby-dropstart-a.log" "CLIENT_MATCH_START count=2"; then
  echo "Started-disconnect client A did not observe a 1v1 match start" | tee -a "$log_dir/lobby-check.log" >&2
  cat "$log_dir/client-lobby-dropstart-a.log" >&2 || true
  exit 1
fi
if ! wait_for_log "$log_dir/client-lobby-dropstart-b.log" "CLIENT_MATCH_START count=2"; then
  echo "Started-disconnect client B did not observe a 1v1 match start" | tee -a "$log_dir/lobby-check.log" >&2
  cat "$log_dir/client-lobby-dropstart-b.log" >&2 || true
  exit 1
fi
set +e
wait "$pid_dropstart_a"
status_dropstart_a=$?
set -e
touch "$dropstart_rendezvous/dropstart-a.left"
set +e
wait "$pid_dropstart_b"
status_dropstart_b=$?
set -e
require_ok dropstart-a "$status_dropstart_a" "$log_dir/client-lobby-dropstart-a.log"
require_ok dropstart-b "$status_dropstart_b" "$log_dir/client-lobby-dropstart-b.log"
if ! grep -q "CLIENT_STARTED_LEAVE count=1 phase=started" "$log_dir/client-lobby-dropstart-b.log"; then
  echo "Remaining started client did not stay in the short-handed match" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_PONG id=harness-dropstart-b" "$log_dir/client-lobby-dropstart-b.log"; then
  echo "Remaining started client could not ping after the disconnect" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-lobby-dropstart.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log_dir/lobby-check.log"

# Lobby disconnect removes that player and the rest stay in the lobby.
drop_rendezvous="$log_dir/lobby-drop-rendezvous"
rm -rf "$drop_rendezvous"
rm -f "$log_dir"/client-lobby-drop-*.log
mkdir -p "$drop_rendezvous"
"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/lobby-check.log"
wait_for_server

run_lobby_client drop-a "harness-lobby-drop-a" "$drop_rendezvous" "$log_dir/godot-data-lobby-drop-a" "$log_dir/client-lobby-drop-a.log" &
pid_drop_a=$!
pids+=("$pid_drop_a")
run_lobby_client drop-b "harness-lobby-drop-b" "$drop_rendezvous" "$log_dir/godot-data-lobby-drop-b" "$log_dir/client-lobby-drop-b.log" &
pid_drop_b=$!
pids+=("$pid_drop_b")

set +e
wait "$pid_drop_a"
status_drop_a=$?
set -e
touch "$drop_rendezvous/drop-a.left"
set +e
wait "$pid_drop_b"
status_drop_b=$?
set -e
require_ok drop-a "$status_drop_a" "$log_dir/client-lobby-drop-a.log"
require_ok drop-b "$status_drop_b" "$log_dir/client-lobby-drop-b.log"

if ! grep -q "CLIENT_LOBBY_AFTER_LEAVE count=1" "$log_dir/client-lobby-drop-b.log"; then
  echo "Remaining lobby client did not see the disconnected player removed" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_SINGLE_STAY count=1 phase=lobby" "$log_dir/client-lobby-drop-b.log"; then
  echo "Remaining lobby client did not stay in the lobby with one player" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if ! grep -q "CLIENT_PONG id=harness-drop-b" "$log_dir/client-lobby-drop-b.log"; then
  echo "Remaining lobby client could not ping after the disconnect" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
if grep -q "MATCH_START" "$log_dir/server.log"; then
  echo "Lobby disconnect phase started a match" | tee -a "$log_dir/lobby-check.log" >&2
  exit 1
fi
cp "$log_dir/server.log" "$log_dir/server-lobby-drop.log"

{
  echo "HARNESS_LOBBY_CHECK_OK"
  echo "start_side_a=$side_a"
  echo "start_side_b=$side_b"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/lobby-check.log"
