#!/usr/bin/env bash
# Prove the match HUD: 5-second round end, 10-second match end, score mapping,
# team colors, spectating, refused-action feedback, and phase labels.
# Also runs the existing checks through the client lobby check.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"
log="$log_dir/match-hud-check.log"

clock_scale="${ANTRAX_HARNESS_HUD_SCALE:-10}"
unset ANTRAX_HARNESS_CLOCK_SCALE ANTRAX_HARNESS_IDLE_SCALE

{
  echo "Antrax match HUD check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log"

fail() {
  echo "$1" | tee -a "$log" >&2
  exit 1
}

if [[ ! "$clock_scale" =~ ^[1-9][0-9]*$ ]] || [[ "$clock_scale" -gt 20 ]]; then
  fail "Invalid ANTRAX_HARNESS_HUD_SCALE: $clock_scale (expected 1 to 20)"
fi

echo "Running existing client lobby check" | tee -a "$log"
"$root/scripts/harness/run-client-lobby-check.sh" | tee -a "$log"
if ! grep -q "HARNESS_CLIENT_LOBBY_CHECK_OK" "$log_dir/client-lobby-check.log"; then
  fail "Client lobby check did not print HARNESS_CLIENT_LOBBY_CHECK_OK"
fi

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"
godot="$("$root/scripts/harness/resolve-godot.sh")"

trap '"$root/scripts/harness/stop-server.sh" || true' EXIT

ANTRAX_HARNESS_CLOCK_SCALE="$clock_scale" "$root/scripts/harness/start-server.sh" | tee -a "$log"

client_log="$log_dir/client-match-hud.log"
data_dir="$log_dir/godot-data-match-hud"
mkdir -p "$data_dir"
status=0
ANTRAX_HARNESS_MODE=match-hud ANTRAX_HARNESS_HUD_SCALE="$clock_scale" XDG_DATA_HOME="$data_dir" \
  timeout 240 "$godot" --headless --path "$root/client" >"$client_log" 2>&1 || status=$?
cp "$log_dir/server.log" "$log_dir/server-match-hud.log"
"$root/scripts/harness/stop-server.sh"

if [[ $status -ne 0 ]] || ! grep -qx "HARNESS_MATCH_HUD_OK" "$client_log"; then
  cat "$client_log" >&2 || true
  fail "Match HUD client failed (exit $status). See $client_log"
fi

for marker in \
  CLIENT_HUD_MAPPING \
  CLIENT_HUD_START \
  CLIENT_HUD_LIVE \
  CLIENT_HUD_TEAMS \
  CLIENT_HUD_LATE \
  CLIENT_HUD_REFUSE \
  CLIENT_HUD_SECURE \
  CLIENT_HUD_ROUND_END \
  CLIENT_HUD_RETURN_BODY \
  CLIENT_HUD_DEAD \
  CLIENT_HUD_SWAP \
  CLIENT_HUD_MATCH_END; do
  grep -q "$marker" "$client_log" || fail "Match HUD client did not print $marker"
  grep "$marker" "$client_log" | tee -a "$log"
done

if [[ "$clock_scale" != "1" ]]; then
  grep -qx "HARNESS_CLOCK phaseScale=$clock_scale idleScale=1" "$log_dir/server-match-hud.log" \
    || fail "HUD server did not print the clock scale"
fi

{
  echo "HARNESS_MATCH_HUD_CHECK_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log"
