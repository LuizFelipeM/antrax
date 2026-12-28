#!/usr/bin/env bash
# Build the Ubuntu server image if needed and start it in the foreground.
# The join code is required at start and is never baked into the image.
# Usage: ANTRAX_JOIN_CODE=at-least-8-chars ./scripts/docker/start-server.sh
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
image="${ANTRAX_DOCKER_IMAGE:-antrax-server}"
name="${ANTRAX_DOCKER_NAME:-antrax-server}"
port=17777

if ! command -v docker >/dev/null 2>&1; then
  echo "start-server: docker is required to start the Ubuntu server image" >&2
  exit 1
fi

join_code="${ANTRAX_JOIN_CODE-}"
join_code="${join_code#"${join_code%%[![:space:]]*}"}"
join_code="${join_code%"${join_code##*[![:space:]]}"}"
if [[ -z "$join_code" ]]; then
  echo "start-server: ANTRAX_JOIN_CODE is required and is passed in at start" >&2
  exit 1
fi
if [[ "${#join_code}" -lt 8 ]]; then
  echo "start-server: ANTRAX_JOIN_CODE must be at least 8 characters" >&2
  exit 1
fi

if docker ps -a --format '{{.Names}}' | grep -Fxq "$name"; then
  echo "start-server: a container named $name already exists. Stop it before starting another." >&2
  exit 1
fi

if ! docker image inspect "$image" >/dev/null 2>&1; then
  docker build -t "$image" "$root"
fi

echo "Starting $image as $name on host port $port"
echo "Pass the join code on the client join screen. The code is not printed here."

exec docker run --rm --name "$name" \
  -e ANTRAX_JOIN_CODE="$join_code" \
  -p "${port}:${port}" \
  "$image"
