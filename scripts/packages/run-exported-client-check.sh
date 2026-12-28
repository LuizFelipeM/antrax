#!/usr/bin/env bash
# Run the existing one-client round-trip against an exported client in headless mode.
# Usage:
#   ANTRAX_EXPORTED_CLIENT=path [ANTRAX_PACKAGED_SERVER=path] ./scripts/packages/run-exported-client-check.sh
# When ANTRAX_PACKAGED_SERVER is unset, the check starts the server from source.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_PACKAGE_LOG_DIR:-$root/logs/packages}"
mkdir -p "$log_dir"

client="${ANTRAX_EXPORTED_CLIENT:-}"
if [[ -z "$client" || ! -f "$client" ]]; then
  echo "run-exported-client-check: set ANTRAX_EXPORTED_CLIENT to the exported client binary" >&2
  exit 1
fi

unset ANTRAX_JOIN_CODE
export ANTRAX_HOST="${ANTRAX_HOST:-127.0.0.1}"
export ANTRAX_PORT="${ANTRAX_PORT:-17777}"

server_pid=""
cleanup() {
  if [[ -n "$server_pid" ]] && kill -0 "$server_pid" 2>/dev/null; then
    kill "$server_pid" 2>/dev/null || true
    wait "$server_pid" 2>/dev/null || true
  fi
  "$root/scripts/harness/stop-server.sh" >/dev/null 2>&1 || true
}
trap cleanup EXIT

if [[ -n "${ANTRAX_PACKAGED_SERVER:-}" ]]; then
  if [[ ! -f "$ANTRAX_PACKAGED_SERVER" ]]; then
    echo "run-exported-client-check: packaged server not found: $ANTRAX_PACKAGED_SERVER" >&2
    exit 1
  fi
  "$ANTRAX_PACKAGED_SERVER" >"$log_dir/exported-server.log" 2>&1 &
  server_pid=$!
else
  "$root/scripts/harness/start-server.sh" | tee "$log_dir/exported-server-start.log"
fi

ready=0
for _ in $(seq 1 50); do
  if [[ -n "${ANTRAX_PACKAGED_SERVER:-}" ]]; then
    if grep -q "SERVER_READY" "$log_dir/exported-server.log" 2>/dev/null; then
      ready=1
      break
    fi
    if [[ -n "$server_pid" ]] && ! kill -0 "$server_pid" 2>/dev/null; then
      echo "Packaged server failed to start. See $log_dir/exported-server.log" >&2
      cat "$log_dir/exported-server.log" >&2 || true
      exit 1
    fi
  elif grep -q "SERVER_READY" "$root/logs/harness/server.log" 2>/dev/null; then
    ready=1
    break
  fi
  sleep 0.1
done

if [[ "$ready" -ne 1 ]]; then
  echo "Timed out waiting for SERVER_READY" >&2
  exit 1
fi

chmod +x "$client" 2>/dev/null || true

run_exported_client() {
  "$client" --headless >"$log_dir/exported-client.log" 2>&1
}

set +e
if command -v timeout >/dev/null 2>&1 && timeout --version >/dev/null 2>&1; then
  timeout 60 "$client" --headless >"$log_dir/exported-client.log" 2>&1
  status=$?
else
  run_exported_client &
  client_pid=$!
  status=1
  for _ in $(seq 1 60); do
    if ! kill -0 "$client_pid" 2>/dev/null; then
      wait "$client_pid"
      status=$?
      break
    fi
    sleep 1
  done
  if kill -0 "$client_pid" 2>/dev/null; then
    kill "$client_pid" 2>/dev/null || true
    wait "$client_pid" 2>/dev/null || true
    status=124
  fi
fi
set -e

server_log="$log_dir/exported-server.log"
if [[ -z "${ANTRAX_PACKAGED_SERVER:-}" ]]; then
  server_log="$root/logs/harness/server.log"
fi

if [[ $status -eq 0 ]] \
  && grep -q "HARNESS_OK" "$log_dir/exported-client.log" \
  && grep -q "JOIN_ACK" "$server_log" \
  && grep -q "PONG" "$server_log"; then
  echo "EXPORTED_CLIENT_CHECK_OK"
  echo "client=$client"
  echo "logs=$log_dir"
  exit 0
fi

echo "Exported client check failed (exit $status). See $log_dir/exported-client.log" >&2
cat "$log_dir/exported-client.log" >&2 || true
exit 1
