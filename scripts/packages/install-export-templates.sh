#!/usr/bin/env bash
# Download the Godot 4.8 .NET export templates and check their SHA-512 checksum.
# Optional first argument: path to an already downloaded .tpz file.
set -euo pipefail

godot_version="4.8-stable"
templates_name="Godot_v4.8-stable_mono_export_templates.tpz"
templates_url="https://github.com/godotengine/godot/releases/download/${godot_version}/${templates_name}"
templates_sha512="50110c0834c8a5bd183aba85842d6836798084f22f25874d8289f2a4605e2192b732aba35d9298deb46314765f36f8461526fa655f0660fc58495535b130992c"
templates_dir="${ANTRAX_EXPORT_TEMPLATES_DIR:-$HOME/.local/share/godot/export_templates/4.8.stable.mono}"

need_cmd() {
  command -v "$1" >/dev/null 2>&1
}

if ! need_cmd curl || ! need_cmd unzip || ! need_cmd sha512sum; then
  echo "install-export-templates: curl, unzip, and sha512sum are required" >&2
  exit 1
fi

work="$(mktemp -d)"
cleanup() {
  rm -rf "$work"
}
trap cleanup EXIT

archive="$work/$templates_name"
if [[ $# -ge 1 && -n "${1:-}" ]]; then
  cp "$1" "$archive"
else
  echo "Downloading $templates_name"
  curl -fL --retry 4 --retry-delay 4 -o "$archive" "$templates_url"
fi

actual="$(sha512sum "$archive" | awk '{print $1}')"
if [[ "$actual" != "$templates_sha512" ]]; then
  echo "install-export-templates: export templates checksum mismatch" >&2
  echo "expected $templates_sha512" >&2
  echo "actual   $actual" >&2
  exit 1
fi
echo "Export templates checksum matched"

unzip -q "$archive" -d "$work/extract"
if [[ ! -d "$work/extract/templates" ]]; then
  echo "install-export-templates: templates folder missing from the archive" >&2
  exit 1
fi

mkdir -p "$(dirname "$templates_dir")"
rm -rf "$templates_dir"
mv "$work/extract/templates" "$templates_dir"

if [[ ! -f "$templates_dir/version.txt" ]]; then
  echo "install-export-templates: installed templates are missing version.txt" >&2
  exit 1
fi

echo "Installed export templates to $templates_dir"
echo "version=$(tr -d '\n' <"$templates_dir/version.txt")"
