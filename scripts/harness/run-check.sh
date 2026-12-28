#!/usr/bin/env bash
# Build and run the headless client-server round-trip check.
# Exits 0 only when the client connects, receives join_ack, and completes ping/pong.
set -euo pipefail

unset ANTRAX_JOIN_CODE

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
mkdir -p "$log_dir"

{
  echo "Antrax harness check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/check.log"

cleanup() {
  "$root/scripts/harness/stop-server.sh" || true
}
trap cleanup EXIT

"$root/scripts/install-git-hooks.sh" | tee -a "$log_dir/check.log"
"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/check.log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"

dotnet build "$root/src/Antrax.Protocol/Antrax.Protocol.csproj" -c Debug --nologo | tee -a "$log_dir/check.log"
dotnet build "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --nologo | tee -a "$log_dir/check.log"
dotnet build "$root/client/Antrax.Client.csproj" -c Debug --nologo | tee -a "$log_dir/check.log"

"$root/scripts/harness/start-server.sh" | tee -a "$log_dir/check.log"
"$root/scripts/harness/run-client.sh" | tee -a "$log_dir/check.log"

if ! grep -q "JOIN_ACK" "$log_dir/server.log"; then
  echo "Server log is missing JOIN_ACK" | tee -a "$log_dir/check.log" >&2
  exit 1
fi

if ! grep -q "PONG" "$log_dir/server.log"; then
  echo "Server log is missing PONG" | tee -a "$log_dir/check.log" >&2
  exit 1
fi

if ! grep -q "HARNESS_OK" "$log_dir/client.log"; then
  echo "Client log is missing HARNESS_OK" | tee -a "$log_dir/check.log" >&2
  exit 1
fi

{
  echo "HARNESS_CHECK_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/check.log"
