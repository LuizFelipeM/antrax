#!/usr/bin/env bash
# Prove the windowed client lobby: join-screen values, roster, ready and unready,
# lobby-to-arena switch, late join, return to lobby, join code, refused joins,
# unreachable server, lost connection, and retry.
# Also runs the existing checks through the match check.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"
log="$log_dir/client-lobby-check.log"

unset ANTRAX_JOIN_CODE
clock_scale="${ANTRAX_HARNESS_TEST_SCALE:-10}"
unset ANTRAX_HARNESS_CLOCK_SCALE ANTRAX_HARNESS_IDLE_SCALE

{
  echo "Antrax client lobby check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log"

fail() {
  echo "$1" | tee -a "$log" >&2
  exit 1
}

echo "Running existing match check" | tee -a "$log"
"$root/scripts/harness/run-match-check.sh" | tee -a "$log"
if ! grep -q "HARNESS_MATCH_CHECK_OK" "$log_dir/match-check.log"; then
  fail "Match check did not print HARNESS_MATCH_CHECK_OK"
fi

"$root/scripts/harness/ensure-tools.sh" | tee -a "$log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"
godot="$("$root/scripts/harness/resolve-godot.sh")"

cleanup() {
  "$root/scripts/harness/stop-server.sh" || true
}
trap cleanup EXIT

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

run_client() {
  local role="$1"
  local client_log="$2"
  local data_dir="$3"
  mkdir -p "$data_dir"
  ANTRAX_HARNESS_MODE=client-lobby \
    ANTRAX_HARNESS_ROLE="$role" \
    XDG_DATA_HOME="$data_dir" \
    timeout 180 "$godot" --headless --path "$root/client" \
    >"$client_log" 2>&1
}

require_ok() {
  local label="$1"
  local client_log="$2"
  if ! grep -q "HARNESS_CLIENT_LOBBY_OK" "$client_log"; then
    cat "$client_log" >&2 || true
    fail "Client lobby ${label} did not print HARNESS_CLIENT_LOBBY_OK"
  fi
}

require_marker() {
  local client_log="$1"
  local marker="$2"
  grep -q "$marker" "$client_log" || fail "$client_log is missing $marker"
  echo "$marker" >>"$log"
}

refuse_start() {
  local label="$1"
  shift
  local refuse_log="$log_dir/server-client-lobby-${label}.log"
  set +e
  env "$@" timeout 8 dotnet run --project "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --no-build \
    >"$refuse_log" 2>&1
  local status=$?
  set -e
  if [[ $status -eq 0 ]] || grep -q "SERVER_READY" "$refuse_log"; then
    cat "$refuse_log" >&2 || true
    fail "Server started for ${label}"
  fi
  if [[ "$label" == "loopback-short" ]] && grep -Fq "ANTRAX_JOIN_CODE=short" "$refuse_log"; then
    fail "Server start log for ${label} contained the join code"
  fi
  echo "CLIENT_LOBBY_REFUSE_START ${label}" | tee -a "$log"
}

dotnet build "$root/src/Antrax.Protocol/Antrax.Protocol.csproj" -c Debug --nologo | tee -a "$log"
dotnet build "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --nologo | tee -a "$log"
dotnet build "$root/client/Antrax.Client.csproj" -c Debug --nologo | tee -a "$log"

refuse_start loopback-short ANTRAX_HOST=127.0.0.1 ANTRAX_PORT="$ANTRAX_PORT" ANTRAX_JOIN_CODE=short
refuse_start public-missing ANTRAX_HOST=0.0.0.0 ANTRAX_PORT="$ANTRAX_PORT" ANTRAX_JOIN_CODE=
unset ANTRAX_JOIN_CODE

"$root/scripts/harness/start-server.sh" | tee -a "$log"
main_log="$log_dir/client-client-lobby-main.log"
run_client main "$main_log" "$log_dir/godot-data-client-lobby-main" || true
require_ok main "$main_log"
require_marker "$main_log" "CLIENT_LOBBY_VALIDATION"
require_marker "$main_log" "CLIENT_LOBBY_UNREACHABLE"
require_marker "$main_log" "CLIENT_LOBBY_JOIN"
require_marker "$main_log" "CLIENT_LOBBY_ROSTER"
require_marker "$main_log" "CLIENT_LOBBY_READY once=1"
require_marker "$main_log" "CLIENT_LOBBY_UNREADY"
require_marker "$main_log" "CLIENT_LOBBY_ODD"
require_marker "$main_log" "CLIENT_LOBBY_OVERLAP"
require_marker "$main_log" "CLIENT_LOBBY_FIVE"
require_marker "$main_log" "CLIENT_LOBBY_FULL"
require_marker "$main_log" "CLIENT_LOBBY_RETRY"
ready_count="$(grep -c "LOBBY_READY " "$log_dir/server.log" || true)"
if [[ "$ready_count" -ne 4 ]]; then
  fail "Ready toggle sent ${ready_count} ready changes; expected two ready and two unready changes"
fi
cp "$log_dir/server.log" "$log_dir/server-client-lobby-main.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log"

ANTRAX_HARNESS_CLOCK_SCALE="$clock_scale" "$root/scripts/harness/start-server.sh" | tee -a "$log"
match_log="$log_dir/client-client-lobby-match.log"
run_client match "$match_log" "$log_dir/godot-data-client-lobby-match" || true
require_ok match "$match_log"
require_marker "$match_log" "CLIENT_LOBBY_ARENA"
require_marker "$match_log" "CLIENT_LOBBY_LATE"
require_marker "$match_log" "CLIENT_LOBBY_RETURN"
if ! grep -q "RETURN_LOBBY" "$log_dir/server.log"; then
  fail "Match server log is missing RETURN_LOBBY"
fi
cp "$log_dir/server.log" "$log_dir/server-client-lobby-match.log"
"$root/scripts/harness/stop-server.sh" | tee -a "$log"

drop_dir="$log_dir/client-lobby-drop-rendezvous"
rm -rf "$drop_dir"
mkdir -p "$drop_dir"
"$root/scripts/harness/start-server.sh" | tee -a "$log"
drop_log="$log_dir/client-client-lobby-drop.log"
mkdir -p "$log_dir/godot-data-client-lobby-drop"
ANTRAX_HARNESS_MODE=client-lobby \
  ANTRAX_HARNESS_ROLE=drop \
  ANTRAX_RENDEZVOUS_DIR="$drop_dir" \
  XDG_DATA_HOME="$log_dir/godot-data-client-lobby-drop" \
  timeout 90 "$godot" --headless --path "$root/client" \
  >"$drop_log" 2>&1 &
drop_pid=$!
if ! wait_for_log "$drop_log" "CLIENT_LOBBY_DROP_JOINED"; then
  cat "$drop_log" >&2 || true
  fail "Drop client did not join"
fi
"$root/scripts/harness/stop-server.sh" | tee -a "$log"
touch "$drop_dir/server-stopped"
if ! wait_for_log "$drop_log" "CLIENT_LOBBY_LOST"; then
  cat "$drop_log" >&2 || true
  fail "Drop client did not report a lost connection"
fi
"$root/scripts/harness/start-server.sh" | tee -a "$log"
touch "$drop_dir/server-back"
set +e
wait "$drop_pid"
drop_status=$?
set -e
if [[ $drop_status -ne 0 ]]; then
  cat "$drop_log" >&2 || true
  fail "Drop client failed (exit $drop_status)"
fi
require_ok drop "$drop_log"
require_marker "$drop_log" "CLIENT_LOBBY_DROP_RETRY"
"$root/scripts/harness/stop-server.sh" | tee -a "$log"

join_code="lobby-$(python3 -c 'import secrets; print(secrets.token_hex(8))')"
export ANTRAX_JOIN_CODE="$join_code"
"$root/scripts/harness/start-server.sh" | tee -a "$log"
if grep -Fq "$join_code" "$log_dir/server.log"; then
  fail "Server log contained the join code"
fi
code_log="$log_dir/client-client-lobby-code.log"
run_client code "$code_log" "$log_dir/godot-data-client-lobby-code" || true
require_ok code "$code_log"
require_marker "$code_log" "CLIENT_LOBBY_CODE_MISSING"
require_marker "$code_log" "CLIENT_LOBBY_CODE_WRONG"
require_marker "$code_log" "CLIENT_LOBBY_CODE_OK"
require_marker "$code_log" "CLIENT_LOBBY_CODE_FIELD_REFUSED"
if grep -Fq "$join_code" "$log_dir/server.log" || grep -Fq "$join_code" "$code_log"; then
  fail "Join code leaked into a client-lobby log"
fi
if ! grep -q "JOIN_REFUSED .* reason=join-code" "$log_dir/server.log"; then
  fail "Server log is missing a join-code refusal"
fi
cp "$log_dir/server.log" "$log_dir/server-client-lobby-code.log"
unset ANTRAX_JOIN_CODE
"$root/scripts/harness/stop-server.sh" | tee -a "$log"

{
  echo "HARNESS_CLIENT_LOBBY_CHECK_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log"
