#!/usr/bin/env bash
# Prove the session slice sized for up to 3v3 with six headless Godot clients.
# Also runs the existing one-client and two-player checks so those paths stay green.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
rendezvous="$log_dir/roster-rendezvous"
mkdir -p "$log_dir"

{
  echo "Antrax six-client roster session check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/roster-check.log"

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
trap cleanup EXIT

echo "Running existing one-client harness check" | tee -a "$log_dir/roster-check.log"
"$root/scripts/harness/run-check.sh" | tee -a "$log_dir/roster-check.log"

if ! grep -q "HARNESS_CHECK_OK" "$log_dir/check.log"; then
  echo "One-client check did not print HARNESS_CHECK_OK" | tee -a "$log_dir/roster-check.log" >&2
  exit 1
fi

echo "Running existing two-player session check" | tee -a "$log_dir/roster-check.log"
"$root/scripts/harness/run-session-check.sh" | tee -a "$log_dir/roster-check.log"

if ! grep -q "HARNESS_SESSION_CHECK_OK" "$log_dir/session-check.log"; then
  echo "Two-player session check did not print HARNESS_SESSION_CHECK_OK" | tee -a "$log_dir/roster-check.log" >&2
  exit 1
fi

"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/roster-check.log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"

dotnet build "$root/src/Antrax.Protocol/Antrax.Protocol.csproj" -c Debug --nologo | tee -a "$log_dir/roster-check.log"
dotnet build "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --nologo | tee -a "$log_dir/roster-check.log"
dotnet build "$root/client/Antrax.Client.csproj" -c Debug --nologo | tee -a "$log_dir/roster-check.log"

rm -rf "$rendezvous"
mkdir -p "$rendezvous"

"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/roster-check.log"

godot="$("$root/scripts/harness/resolve-godot.sh")"

run_roster_client() {
  local role="$1"
  local name="$2"
  local data_dir="$3"
  local client_log="$4"
  mkdir -p "$data_dir"
  ANTRAX_HARNESS_MODE=roster \
    ANTRAX_HARNESS_ROLE="$role" \
    ANTRAX_CLIENT_NAME="$name" \
    ANTRAX_RENDEZVOUS_DIR="$rendezvous" \
    XDG_DATA_HOME="$data_dir" \
    timeout 150 "$godot" --headless --path "$root/client" \
    >"$client_log" 2>&1
}

slot=1
while [[ $slot -le 6 ]]; do
  run_roster_client "$slot" "harness-client-${slot}" "$log_dir/godot-data-roster-${slot}" "$log_dir/client-roster-${slot}.log" &
  pids+=("$!")
  slot=$((slot + 1))
done

declare -a statuses=()
set +e
wait "${pids[0]}"
statuses[1]=$?
set -e
touch "$rendezvous/1.left"

slot=2
while [[ $slot -le 6 ]]; do
  idx=$((slot - 1))
  set +e
  wait "${pids[$idx]}"
  statuses[$slot]=$?
  set -e
  slot=$((slot + 1))
done

fail_client() {
  local role="$1"
  local status="$2"
  local client_log="$log_dir/client-roster-${role}.log"
  echo "Roster client ${role} failed (exit $status). See $client_log" | tee -a "$log_dir/roster-check.log" >&2
  cat "$client_log" >&2 || true
  exit 1
}

slot=1
while [[ $slot -le 6 ]]; do
  status="${statuses[$slot]}"
  client_log="$log_dir/client-roster-${slot}.log"
  if [[ $status -ne 0 ]] || ! grep -q "HARNESS_ROSTER_OK" "$client_log"; then
    fail_client "$slot" "$status"
  fi
  slot=$((slot + 1))
done

declare -A player_ids=()
slot=1
while [[ $slot -le 6 ]]; do
  player_id="$(awk -F= '/^playerId=/{print $2; exit}' "$rendezvous/${slot}.joined")"
  name="$(awk -F= '/^name=/{print $2; exit}' "$rendezvous/${slot}.joined")"
  if [[ -z "$player_id" || -z "$name" ]]; then
    echo "Missing playerId or name in roster rendezvous file for client ${slot}" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  if [[ "$name" != "harness-client-${slot}" ]]; then
    echo "Roster client ${slot} joined with unexpected name=$name" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  for other in "${!player_ids[@]}"; do
    if [[ "${player_ids[$other]}" == "$player_id" ]]; then
      echo "Roster clients ${other} and ${slot} received the same playerId=$player_id" | tee -a "$log_dir/roster-check.log" >&2
      exit 1
    fi
  done
  player_ids[$slot]="$player_id"
  slot=$((slot + 1))
done

slot=1
while [[ $slot -le 6 ]]; do
  player_id="${player_ids[$slot]}"
  if ! grep -q "JOIN_ACK playerId=${player_id} name=harness-client-${slot}" "$log_dir/server.log"; then
    echo "Server log is missing JOIN_ACK for roster client ${slot}" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  if ! grep -q "PONG playerId=${player_id} id=harness-${slot}-1" "$log_dir/server.log"; then
    echo "Server log is missing first PONG for roster client ${slot}" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  if ! grep -q "SESSION_STATE playerId=${player_id} count=6" "$log_dir/server.log"; then
    echo "Server log is missing six-player SESSION_STATE for roster client ${slot}" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  if ! grep -q "CLIENT_SESSION_STATE count=6" "$log_dir/client-roster-${slot}.log"; then
    echo "Roster client ${slot} log is missing the shared six-player session view" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  if ! grep -q "CLIENT_PONG id=harness-${slot}-1" "$log_dir/client-roster-${slot}.log"; then
    echo "Roster client ${slot} log is missing first ping/pong" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  slot=$((slot + 1))
done

if ! grep -q "CLIENT_DISCONNECTED playerId=${player_ids[1]}" "$log_dir/server.log"; then
  echo "Server log is missing roster client 1 disconnect" | tee -a "$log_dir/roster-check.log" >&2
  exit 1
fi

slot=2
while [[ $slot -le 6 ]]; do
  player_id="${player_ids[$slot]}"
  if ! grep -q "PONG playerId=${player_id} id=harness-${slot}-2" "$log_dir/server.log"; then
    echo "Server log is missing post-disconnect PONG for roster client ${slot}" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  if ! grep -q "CLIENT_PONG id=harness-${slot}-2" "$log_dir/client-roster-${slot}.log"; then
    echo "Roster client ${slot} log is missing ping/pong after client 1 disconnected" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  if ! grep -q "CLIENT_SESSION_STATE_AFTER_LEAVE count=5" "$log_dir/client-roster-${slot}.log"; then
    echo "Roster client ${slot} session view after leave is not the remaining five joined clients" | tee -a "$log_dir/roster-check.log" >&2
    exit 1
  fi
  slot=$((slot + 1))
done

join_ack_count="$(grep -c "JOIN_ACK " "$log_dir/server.log" || true)"
if [[ "$join_ack_count" -ne 6 ]]; then
  echo "Server log has ${join_ack_count} JOIN_ACK lines; expected exactly 6 joined clients and no bot fill" | tee -a "$log_dir/roster-check.log" >&2
  exit 1
fi

{
  echo "HARNESS_ROSTER_CHECK_OK"
  slot=1
  while [[ $slot -le 6 ]]; do
    echo "player_${slot}=${player_ids[$slot]}"
    slot=$((slot + 1))
  done
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/roster-check.log"
