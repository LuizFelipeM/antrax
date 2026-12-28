#!/usr/bin/env bash
# Play a full 1v1 match and a full 3v3 match from the lobby back to the lobby:
# a secure win, an elimination win, the side swap, a defuse win, and match end.
# Also runs the existing checks through the bomb check.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"
log="$log_dir/match-check.log"

# Movement and combat stay in real time, so the phase clock runs at 6.
clock_scale="${ANTRAX_HARNESS_MATCH_SCALE:-6}"
unset ANTRAX_HARNESS_CLOCK_SCALE ANTRAX_HARNESS_IDLE_SCALE

{
  echo "Antrax match check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log"

fail() {
  echo "$1" | tee -a "$log" >&2
  exit 1
}

# Above 8, the real-time walk and fight can outlast the live round.
if [[ ! "$clock_scale" =~ ^[1-8]$ ]]; then
  fail "Invalid ANTRAX_HARNESS_MATCH_SCALE: $clock_scale (expected 1 to 8)"
fi

echo "Running existing bomb check" | tee -a "$log"
"$root/scripts/harness/run-bomb-check.sh" | tee -a "$log"
if ! grep -q "HARNESS_BOMB_CHECK_OK" "$log_dir/bomb-check.log"; then
  fail "Bomb check did not print HARNESS_BOMB_CHECK_OK"
fi

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"
godot="$("$root/scripts/harness/resolve-godot.sh")"

trap '"$root/scripts/harness/stop-server.sh" || true' EXIT

require_line() {
  local file="$1" line="$2"
  grep -qxF "$line" "$file" || fail "$file is missing: $line"
  echo "$line" >>"$log"
}

run_match() {
  local label="$1" players="$2"
  shift 2
  local mode="match-$label"
  local client_log="$log_dir/client-$mode.log"
  local server_log="$log_dir/server-$mode.log"
  local data_dir="$log_dir/godot-data-$mode"
  local started=$SECONDS
  mkdir -p "$data_dir"

  ANTRAX_HARNESS_CLOCK_SCALE="$clock_scale" "$root/scripts/harness/start-server.sh" | tee -a "$log"
  local status=0
  ANTRAX_HARNESS_MODE="$mode" ANTRAX_HARNESS_MATCH_SCALE="$clock_scale" XDG_DATA_HOME="$data_dir" \
    timeout "$((180 + 300 / clock_scale))" "$godot" --headless --path "$root/client" >"$client_log" 2>&1 || status=$?
  cp "$log_dir/server.log" "$server_log"
  "$root/scripts/harness/stop-server.sh"

  if [[ $status -ne 0 ]] || ! grep -qx "HARNESS_MATCH_OK" "$client_log"; then
    cat "$client_log" >&2 || true
    fail "Match client $mode failed (exit $status). See $client_log and $server_log"
  fi

  local marker
  for marker in \
    CLIENT_MATCH_LOBBY \
    CLIENT_MATCH_CONTROL_REJECTED \
    CLIENT_MATCH_START \
    CLIENT_MATCH_PICKS \
    "CLIENT_MATCH_PLANT match=$label round=1 site=A" \
    "CLIENT_MATCH_ROUND match=$label round=1 winner=conquer cause=objective score=1-0" \
    "CLIENT_MATCH_ROUND match=$label round=2 winner=conquer cause=elimination score=2-0" \
    "CLIENT_MATCH_SWAP match=$label round=3 score=0-2" \
    "CLIENT_MATCH_PLANT match=$label round=3 site=B" \
    "CLIENT_MATCH_END match=$label round=3 winner=protect cause=objective score=0-3" \
    CLIENT_MATCH_RETURN_LOBBY \
    CLIENT_MATCH_REMATCH \
    "$@"; do
    grep -qF "$marker" "$client_log" || fail "Match client $mode did not print $marker"
    grep -F "$marker" "$client_log" | tee -a "$log"
  done

  if [[ "$clock_scale" != "1" ]]; then
    require_line "$server_log" "HARNESS_CLOCK phaseScale=$clock_scale idleScale=1"
  fi

  # Round end and match end can pass between two client reads, so the server log proves the result.
  require_line "$server_log" "PHASE phase=round_live round=2 canFight=True conquerScore=1 protectScore=0 winner=conquer cause=objective"
  require_line "$server_log" "PHASE phase=round_live round=3 canFight=True conquerScore=0 protectScore=2 winner=conquer cause=elimination"
  require_line "$server_log" "PHASE phase=match_end round=3 canFight=False conquerScore=0 protectScore=3 winner=protect cause=objective"
  require_line "$server_log" "MATCH_END conquerScore=0 protectScore=3"
  require_line "$server_log" "RETURN_LOBBY"
  require_line "$server_log" "PHASE phase=return_to_lobby round=3 canFight=False conquerScore=0 protectScore=3 winner=protect cause=objective"
  if grep -qE '^PHASE phase=[a-z_]+ round=([4-9]|[1-9][0-9]+)' "$server_log"; then
    fail "$server_log shows a round after match end"
  fi
  if grep -q '^IDLE_TIMEOUT' "$server_log"; then
    fail "$server_log shows an idle timeout"
  fi

  local half=$((players / 2))
  local starts
  starts="$(grep -cxF "MATCH_START count=$players conquer=$half protect=$half" "$server_log" || true)"
  [[ "$starts" == "2" ]] || fail "$server_log shows $starts even match starts, expected 2"

  echo "MATCH_DURATION match=$label seconds=$((SECONDS - started))" | tee -a "$log"
}

match_started=$SECONDS
run_match 1v1 2
run_match 3v3 6 \
  CLIENT_MATCH_HANDOFF \
  "CLIENT_MATCH_PARTIAL match=3v3 alive=2" \
  "CLIENT_MATCH_PARTIAL match=3v3 alive=1" \
  CLIENT_MATCH_DROP

{
  echo "MATCH_CHECK_SECONDS $((SECONDS - match_started))"
  echo "HARNESS_MATCH_CHECK_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log"
