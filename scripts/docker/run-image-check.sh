#!/usr/bin/env bash
# Build the Ubuntu server image, start it with a passed-in join code, and prove
# a matching join is accepted. This check is not part of the default tests.
# Usage: ./scripts/docker/run-image-check.sh
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_DOCKER_LOG_DIR:-$root/logs/docker}"
image="${ANTRAX_DOCKER_IMAGE:-antrax-server}"
name="antrax-server-check"
port=17777
mkdir -p "$log_dir"

{
  echo "Antrax Ubuntu server image check"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/image-check.log"

if ! command -v docker >/dev/null 2>&1; then
  echo "run-image-check: docker is required" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi

if ! command -v python3 >/dev/null 2>&1; then
  echo "run-image-check: python3 is required" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi

if [[ -n "${ANTRAX_JOIN_CODE:-}" ]]; then
  echo "run-image-check: refusing to build while ANTRAX_JOIN_CODE is set in the environment" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi

cleanup() {
  docker rm -f "$name" >/dev/null 2>&1 || true
}
trap cleanup EXIT

echo "Building $image" | tee -a "$log_dir/image-check.log"
docker build -t "$image" "$root" | tee -a "$log_dir/image-check.log"

os_release="$(docker run --rm --entrypoint cat "$image" /etc/os-release)"
printf '%s\n' "$os_release" | tee -a "$log_dir/image-check.log"
if ! printf '%s\n' "$os_release" | grep -q '^ID=ubuntu$'; then
  echo "run-image-check: image is not Ubuntu-based" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi
if printf '%s\n' "$os_release" | grep -qi alpine; then
  echo "run-image-check: Alpine is out of this step" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi

image_env="$(docker image inspect "$image" --format '{{range .Config.Env}}{{println .}}{{end}}')"
printf '%s\n' "$image_env" | tee -a "$log_dir/image-check.log"
if printf '%s\n' "$image_env" | grep -q '^ANTRAX_JOIN_CODE='; then
  echo "run-image-check: join code is baked into the image environment" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi

image_tar="$log_dir/image-rootfs.tar"
rootfs="$(mktemp -d)"
rm -f "$image_tar"
container_id="$(docker create "$image")"
docker export "$container_id" -o "$image_tar"
docker rm "$container_id" >/dev/null
tar -xf "$image_tar" -C "$rootfs"
if [[ ! -x "$rootfs/opt/antrax/Antrax.Server" ]]; then
  echo "run-image-check: image is missing Antrax.Server" | tee -a "$log_dir/image-check.log" >&2
  rm -rf "$rootfs" "$image_tar"
  exit 1
fi
if find "$rootfs" \( -name 'Antrax.exe' -o -name 'Antrax.x86_64' -o -name 'Antrax.pck' \) | grep -q .; then
  echo "run-image-check: image contains a client download" | tee -a "$log_dir/image-check.log" >&2
  rm -rf "$rootfs" "$image_tar"
  exit 1
fi
"$root/scripts/packages/assert-no-join-code.sh" "$rootfs/opt/antrax" | tee -a "$log_dir/image-check.log"
rm -rf "$rootfs" "$image_tar"

if docker ps --format '{{.Names}}' | grep -Fxq "$name"; then
  docker rm -f "$name" >/dev/null
fi

echo "Starting without a join code" | tee -a "$log_dir/image-check.log"
set +e
docker run --rm --name "$name" -p "${port}:${port}" "$image" >"$log_dir/refuse-missing.log" 2>&1
missing_status=$?
set -e
cat "$log_dir/refuse-missing.log" >>"$log_dir/image-check.log"
if [[ "$missing_status" -eq 0 ]]; then
  echo "run-image-check: image started without a join code" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi
if ! grep -q "ANTRAX_JOIN_CODE is required when the server is bound beyond loopback" "$log_dir/refuse-missing.log"; then
  echo "run-image-check: missing join code did not refuse the start" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi

join_code="$(python3 - <<'PY'
import secrets
print("chk-" + secrets.token_hex(8))
PY
)"

echo "Starting with a passed-in join code" | tee -a "$log_dir/image-check.log"
docker run -d --name "$name" \
  -e ANTRAX_JOIN_CODE="$join_code" \
  -p "${port}:${port}" \
  "$image" >/dev/null

ready=0
for _ in $(seq 1 50); do
  if docker logs "$name" 2>/dev/null | grep -q "SERVER_READY"; then
    ready=1
    break
  fi
  if ! docker ps --format '{{.Names}}' | grep -Fxq "$name"; then
    echo "run-image-check: container exited before SERVER_READY" | tee -a "$log_dir/image-check.log" >&2
    docker logs "$name" | tee -a "$log_dir/image-check.log" >&2 || true
    exit 1
  fi
  sleep 0.1
done
if [[ "$ready" -ne 1 ]]; then
  echo "run-image-check: timed out waiting for SERVER_READY" | tee -a "$log_dir/image-check.log" >&2
  docker logs "$name" | tee -a "$log_dir/image-check.log" >&2 || true
  exit 1
fi

docker logs "$name" >"$log_dir/server.log" 2>&1
if grep -F -q "$join_code" "$log_dir/server.log"; then
  echo "run-image-check: server log contains the join code" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi
if ! grep -q "SERVER_READY host=0.0.0.0 port=${port}" "$log_dir/server.log"; then
  echo "run-image-check: server did not listen on 0.0.0.0:${port}" | tee -a "$log_dir/image-check.log" >&2
  cat "$log_dir/server.log" | tee -a "$log_dir/image-check.log" >&2
  exit 1
fi

python3 - "$port" "$join_code" <<'PY' | tee -a "$log_dir/image-check.log"
import json
import socket
import sys

port = int(sys.argv[1])
join_code = sys.argv[2]

def request(payload):
    sock = socket.create_connection(("127.0.0.1", port), 5)
    try:
        sock.sendall((json.dumps(payload) + "\n").encode("utf-8"))
        line = sock.makefile("r", encoding="utf-8").readline()
        return json.loads(line)
    finally:
        sock.close()

missing = request({"type": "join", "name": "missing-code"})
if missing.get("type") != "error" or missing.get("error") != "invalid join code":
    raise SystemExit(f"missing join code was not refused: {missing}")

wrong = request({"type": "join", "name": "wrong-code", "joinCode": "wrong-code"})
if wrong.get("type") != "error" or wrong.get("error") != "invalid join code":
    raise SystemExit(f"wrong join code was not refused: {wrong}")

accepted = request({"type": "join", "name": "docker-check", "joinCode": join_code})
if accepted.get("type") != "join_ack" or not accepted.get("playerId"):
    raise SystemExit(f"matching join code was not accepted: {accepted}")

print("JOIN_WITH_PASSED_IN_CODE_OK")
PY

{
  echo "DOCKER_SERVER_CHECK_OK"
  echo "image=$image"
  echo "port=$port"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/image-check.log"
