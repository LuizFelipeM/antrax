#!/usr/bin/env bash
# Start the dedicated C# server in the background and write logs/harness/server.log.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_LOG_DIR:-$root/logs/harness}"
pid_file="$log_dir/server.pid"
mkdir -p "$log_dir"

export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"

if [[ -f "$pid_file" ]] && kill -0 "$(cat "$pid_file")" 2>/dev/null; then
  echo "Server already running with pid $(cat "$pid_file")"
  exit 0
fi

dotnet build "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --nologo -v q

nohup dotnet run --project "$root/src/Antrax.Server/Antrax.Server.csproj" -c Debug --no-build \
  >"$log_dir/server.log" 2>&1 &
echo $! >"$pid_file"

for _ in $(seq 1 50); do
  if grep -q "SERVER_READY" "$log_dir/server.log" 2>/dev/null; then
    echo "Server ready on ${ANTRAX_HOST}:${ANTRAX_PORT} (pid $(cat "$pid_file"))"
    echo "Server log: $log_dir/server.log"
    exit 0
  fi
  if ! kill -0 "$(cat "$pid_file")" 2>/dev/null; then
    echo "Server failed to start. See $log_dir/server.log" >&2
    cat "$log_dir/server.log" >&2 || true
    exit 1
  fi
  sleep 0.1
done

echo "Timed out waiting for SERVER_READY. See $log_dir/server.log" >&2
exit 1
