#!/usr/bin/env bash
# Install Godot 4.8 .NET and the .NET 10 SDK when they are missing.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
tools_dir="${ANTRAX_TOOLS_DIR:-$HOME/.local}"
godot_dir="$tools_dir/opt/godot-4.8"
godot_bin="$godot_dir/Godot_v4.8-stable_mono_linux.x86_64"
godot_link="$tools_dir/bin/godot"
godot_version="4.8-stable"
godot_zip="Godot_v4.8-stable_mono_linux_x86_64.zip"
godot_url="https://github.com/godotengine/godot/releases/download/${godot_version}/${godot_zip}"
godot_sha512="1f1c74707951bb597000bdeaabf5b2ce3df30db558abb5c6a8acd626893bd2cce17b53bca544e1f5ef7431e24670195220e77c236cf4c6eb84e07b0dd337ca6c"

export PATH="$tools_dir/bin:$PATH"

need_cmd() {
  command -v "$1" >/dev/null 2>&1
}

install_dotnet() {
  if need_cmd dotnet; then
    local ver
    ver="$(dotnet --version)"
    echo "dotnet already installed: $ver"
    return
  fi

  echo "Installing .NET SDK 10..."
  if need_cmd apt-get; then
    sudo apt-get update -qq
    sudo DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends dotnet-sdk-10.0
  else
    echo "ensure-tools: dotnet is missing and apt-get is unavailable. Install the .NET 10 SDK, then retry." >&2
    exit 1
  fi
}

install_godot_runtime_libs() {
  if need_cmd apt-get; then
    sudo DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
      unzip ca-certificates curl \
      libfontconfig1 libgl1 libxcursor1 libxinerama1 libxrandr2 libxi6 libx11-6 >/dev/null
  fi
}

install_godot() {
  if [[ -n "${GODOT:-}" && -x "${GODOT}" ]]; then
    echo "Using GODOT=$GODOT"
    return
  fi

  if need_cmd godot; then
    echo "godot already on PATH: $(command -v godot) ($(godot --version 2>/dev/null | head -n1))"
    return
  fi

  if [[ -x "$godot_bin" ]]; then
    mkdir -p "$tools_dir/bin"
    ln -sfn "$godot_bin" "$godot_link"
    echo "godot already installed: $godot_bin"
    return
  fi

  echo "Installing Godot ${godot_version} .NET (linux x86_64)..."
  install_godot_runtime_libs

  local tmp
  tmp="$(mktemp -d)"
  trap 'rm -rf "$tmp"' RETURN

  curl -fsSL -o "$tmp/$godot_zip" "$godot_url"
  local actual
  actual="$(sha512sum "$tmp/$godot_zip" | awk '{print $1}')"
  if [[ "$actual" != "$godot_sha512" ]]; then
    echo "ensure-tools: Godot zip checksum mismatch" >&2
    echo "expected $godot_sha512" >&2
    echo "actual   $actual" >&2
    exit 1
  fi

  unzip -q "$tmp/$godot_zip" -d "$tmp/extract"
  mkdir -p "$tools_dir/opt" "$tools_dir/bin"
  rm -rf "$godot_dir"
  mv "$tmp/extract/Godot_v4.8-stable_mono_linux_x86_64" "$godot_dir"
  chmod +x "$godot_bin"
  ln -sfn "$godot_bin" "$godot_link"
  echo "Installed Godot to $godot_bin"
}

install_dotnet
install_godot

if ! need_cmd dotnet; then
  echo "ensure-tools: dotnet is still missing" >&2
  exit 1
fi

if [[ -n "${GODOT:-}" && -x "${GODOT}" ]]; then
  :
elif need_cmd godot; then
  :
else
  echo "ensure-tools: godot is still missing" >&2
  exit 1
fi

echo "dotnet $(dotnet --version)"
if [[ -n "${GODOT:-}" && -x "${GODOT}" ]]; then
  echo "godot $("$GODOT" --version)"
else
  echo "godot $(godot --version)"
fi
