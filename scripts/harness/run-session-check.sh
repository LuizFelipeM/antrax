#!/usr/bin/env bash
# Prove the two-player session slice with headless Godot clients.
# Also runs the existing one-client check first so that path stays green.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
rendezvous="$log_dir/session-rendezvous"
mkdir -p "$log_dir"

{
  echo "Antrax two-player session check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/session-check.log"

cleanup() {
  "$root/scripts/harness/stop-server.sh" || true
  if [[ -n "${pid_a:-}" ]] && kill -0 "$pid_a" 2>/dev/null; then
    kill "$pid_a" 2>/dev/null || true
  fi
  if [[ -n "${pid_b:-}" ]] && kill -0 "$pid_b" 2>/dev/null; then
    kill "$pid_b" 2>/dev/null || true
  fi
}
trap cleanup EXIT

echo "Running existing one-client harness check" | tee -a "$log_dir/session-check.log"
"$root/scripts/harness/run-check.sh" | tee -a "$log_dir/session-check.log"

if ! grep -q "HARNESS_CHECK_OK" "$log_dir/check.log"; then
  echo "One-client check did not print HARNESS_CHECK_OK" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/session-check.log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"

dotnet build "$root/src/Antrax.Protocol/Antrax.Protocol.csproj" -c Debug --nologo | tee -a "$log_dir/session-check.log"
dotnet build "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --nologo | tee -a "$log_dir/session-check.log"
dotnet build "$root/client/Antrax.Client.csproj" -c Debug --nologo | tee -a "$log_dir/session-check.log"

rm -rf "$rendezvous"
mkdir -p "$rendezvous" "$log_dir/godot-data-a" "$log_dir/godot-data-b"

"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/session-check.log"

godot="$("$root/scripts/harness/resolve-godot.sh")"

run_session_client() {
  local role="$1"
  local name="$2"
  local data_dir="$3"
  local client_log="$4"
  ANTRAX_HARNESS_MODE=session \
    ANTRAX_HARNESS_ROLE="$role" \
    ANTRAX_CLIENT_NAME="$name" \
    ANTRAX_RENDEZVOUS_DIR="$rendezvous" \
    XDG_DATA_HOME="$data_dir" \
    timeout 90 "$godot" --headless --path "$root/client" \
    >"$client_log" 2>&1
}

run_session_client a "harness-client-a" "$log_dir/godot-data-a" "$log_dir/client-a.log" &
pid_a=$!
run_session_client b "harness-client-b" "$log_dir/godot-data-b" "$log_dir/client-b.log" &
pid_b=$!

set +e
wait "$pid_a"
status_a=$?
set -e
touch "$rendezvous/a.left"

set +e
wait "$pid_b"
status_b=$?
set -e

if [[ $status_a -ne 0 ]] || ! grep -q "HARNESS_SESSION_OK" "$log_dir/client-a.log"; then
  echo "Client A session run failed (exit $status_a). See $log_dir/client-a.log" | tee -a "$log_dir/session-check.log" >&2
  cat "$log_dir/client-a.log" >&2 || true
  exit 1
fi

if [[ $status_b -ne 0 ]] || ! grep -q "HARNESS_SESSION_OK" "$log_dir/client-b.log"; then
  echo "Client B session run failed (exit $status_b). See $log_dir/client-b.log" | tee -a "$log_dir/session-check.log" >&2
  cat "$log_dir/client-b.log" >&2 || true
  exit 1
fi

player_a="$(awk -F= '/^playerId=/{print $2; exit}' "$rendezvous/a.joined")"
player_b="$(awk -F= '/^playerId=/{print $2; exit}' "$rendezvous/b.joined")"

if [[ -z "$player_a" || -z "$player_b" ]]; then
  echo "Missing playerId in session rendezvous files" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if [[ "$player_a" == "$player_b" ]]; then
  echo "Both clients received the same playerId=$player_a" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "JOIN_ACK playerId=${player_a} name=harness-client-a" "$log_dir/server.log"; then
  echo "Server log is missing JOIN_ACK for client A" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "JOIN_ACK playerId=${player_b} name=harness-client-b" "$log_dir/server.log"; then
  echo "Server log is missing JOIN_ACK for client B" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "PONG playerId=${player_a} id=harness-a-1" "$log_dir/server.log"; then
  echo "Server log is missing first PONG for client A" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "PONG playerId=${player_b} id=harness-b-1" "$log_dir/server.log"; then
  echo "Server log is missing first PONG for client B" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "SESSION_STATE playerId=${player_a} count=2" "$log_dir/server.log"; then
  echo "Server log is missing two-player SESSION_STATE for client A" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "SESSION_STATE playerId=${player_b} count=2" "$log_dir/server.log"; then
  echo "Server log is missing two-player SESSION_STATE for client B" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "CLIENT_DISCONNECTED playerId=${player_a}" "$log_dir/server.log"; then
  echo "Server log is missing client A disconnect" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "PONG playerId=${player_b} id=harness-b-2" "$log_dir/server.log"; then
  echo "Server log is missing post-disconnect PONG for client B" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "CLIENT_SESSION_STATE count=2" "$log_dir/client-a.log"; then
  echo "Client A log is missing the shared two-player session view" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "CLIENT_SESSION_STATE count=2" "$log_dir/client-b.log"; then
  echo "Client B log is missing the shared two-player session view" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

if ! grep -q "CLIENT_PONG id=harness-b-2" "$log_dir/client-b.log"; then
  echo "Client B log is missing ping/pong after client A disconnected" | tee -a "$log_dir/session-check.log" >&2
  exit 1
fi

{
  echo "HARNESS_SESSION_CHECK_OK"
  echo "player_a=$player_a"
  echo "player_b=$player_b"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/session-check.log"
