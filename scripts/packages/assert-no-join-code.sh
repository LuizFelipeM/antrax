#!/usr/bin/env bash
# Fail if a package tree or archive contains a join-code value.
# Usage: ./scripts/packages/assert-no-join-code.sh path [path...]
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "usage: $0 path [path...]" >&2
  exit 1
fi

scan_file() {
  local file="$1"
  if grep -a -F -q "ANTRAX_JOIN_CODE=" "$file" 2>/dev/null; then
    echo "assert-no-join-code: $file contains ANTRAX_JOIN_CODE=" >&2
    return 1
  fi
  if grep -a -E -q '"joinCode"[[:space:]]*:[[:space:]]*"[^"]+"' "$file" 2>/dev/null; then
    echo "assert-no-join-code: $file contains a joinCode value" >&2
    return 1
  fi
  return 0
}

scan_path() {
  local path="$1"
  if [[ -d "$path" ]]; then
    local file
    while IFS= read -r -d '' file; do
      scan_file "$file"
    done < <(find "$path" -type f -print0)
    return
  fi

  if [[ ! -f "$path" ]]; then
    echo "assert-no-join-code: missing $path" >&2
    exit 1
  fi

  case "$path" in
    *.zip)
      local tmp
      tmp="$(mktemp -d)"
      unzip -q "$path" -d "$tmp"
      scan_path "$tmp"
      rm -rf "$tmp"
      ;;
    *.tar.gz|*.tgz)
      local tmp
      tmp="$(mktemp -d)"
      tar -xzf "$path" -C "$tmp"
      scan_path "$tmp"
      rm -rf "$tmp"
      ;;
    *)
      scan_file "$path"
      ;;
  esac
}

for path in "$@"; do
  scan_path "$path"
done

echo "PACKAGE_JOIN_CODE_ABSENT"
