#!/usr/bin/env bash
# Run every harness check once. The match check chains each earlier check,
# so this suite calls it once and then requires every check's success line.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"

checks=(
  "check.log:HARNESS_CHECK_OK"
  "session-check.log:HARNESS_SESSION_CHECK_OK"
  "roster-check.log:HARNESS_ROSTER_CHECK_OK"
  "lobby-check.log:HARNESS_LOBBY_CHECK_OK"
  "phase-check.log:HARNESS_PHASE_CHECK_OK"
  "arena-check.log:HARNESS_ARENA_CHECK_OK"
  "combat-check.log:HARNESS_COMBAT_CHECK_OK"
  "bomb-check.log:HARNESS_BOMB_CHECK_OK"
  "match-check.log:HARNESS_MATCH_CHECK_OK"
  "client-lobby-check.log:HARNESS_CLIENT_LOBBY_CHECK_OK"
  "match-hud-check.log:HARNESS_MATCH_HUD_CHECK_OK"
)

for check in "${checks[@]}"; do
  rm -f "$log_dir/${check%%:*}"
done

"$root/scripts/harness/run-match-hud-check.sh"

for check in "${checks[@]}"; do
  file="${check%%:*}"
  marker="${check#*:}"
  if ! grep -qx "$marker" "$log_dir/$file"; then
    echo "$file is missing $marker" >&2
    exit 1
  fi
  echo "covered $marker"
done

echo "HARNESS_ALL_CHECKS_OK"
