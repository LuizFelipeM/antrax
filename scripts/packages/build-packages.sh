#!/usr/bin/env bash
# Build portable Windows and Linux client packages and a self-contained
# Ubuntu linux-x64 server. Does not publish a GitHub release.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_PACKAGE_LOG_DIR:-$root/logs/packages}"
dist="$root/dist"
stage="$dist/stage"
mkdir -p "$log_dir" "$stage"

{
  echo "Antrax package build"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/packages.log"

"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/packages.log"

if ! command -v zip >/dev/null 2>&1; then
  echo "build-packages: zip is required to write Antrax-windows-x64.zip" >&2
  exit 1
fi

if [[ -n "${ANTRAX_EXPORT_TEMPLATES_TPZ:-}" ]]; then
  "$root/scripts/packages/install-export-templates.sh" "$ANTRAX_EXPORT_TEMPLATES_TPZ" | tee -a "$log_dir/packages.log"
else
  "$root/scripts/packages/install-export-templates.sh" | tee -a "$log_dir/packages.log"
fi

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"
godot="$("$root/scripts/harness/resolve-godot.sh")"

commit="$(git -C "$root" rev-parse HEAD)"
echo "commit=$commit" | tee -a "$log_dir/packages.log"
export AntraxBuildCommit="$commit"

if [[ -n "${ANTRAX_JOIN_CODE:-}" ]]; then
  echo "build-packages: refusing to package while ANTRAX_JOIN_CODE is set" >&2
  exit 1
fi

rm -rf "$stage" "$dist/Antrax-windows-x64.zip" "$dist/Antrax-linux-x64.tar.gz" "$dist/Antrax-server-linux-x64.tar.gz"
mkdir -p "$stage/windows-x64" "$stage/linux-x64" "$stage/server-linux-x64"

echo "Importing the Godot project" | tee -a "$log_dir/packages.log"
"$godot" --headless --path "$root/client" --import >>"$log_dir/packages.log" 2>&1

echo "Exporting Windows x64 client" | tee -a "$log_dir/packages.log"
"$godot" --headless --path "$root/client" --export-release "Windows x64" "$stage/windows-x64/Antrax.exe" >>"$log_dir/packages.log" 2>&1

echo "Exporting Linux x64 client" | tee -a "$log_dir/packages.log"
"$godot" --headless --path "$root/client" --export-release "Linux x64" "$stage/linux-x64/Antrax.x86_64" >>"$log_dir/packages.log" 2>&1

echo "Publishing Ubuntu linux-x64 server" | tee -a "$log_dir/packages.log"
dotnet publish "$root/src/Antrax.Server/Antrax.Server.csproj" \
  -c Release \
  -r linux-x64 \
  --self-contained true \
  -p:PublishTrimmed=false \
  -p:InvariantGlobalization=true \
  -p:DebugType=None \
  -p:DebugSymbols=false \
  -o "$stage/server-linux-x64" \
  --nologo | tee -a "$log_dir/packages.log"

require_file() {
  if [[ ! -e "$1" ]]; then
    echo "build-packages: missing $1" >&2
    echo "See $log_dir/packages.log" >&2
    exit 1
  fi
}

require_file "$stage/windows-x64/Antrax.exe"
require_file "$stage/windows-x64/Antrax.pck"
require_file "$stage/linux-x64/Antrax.x86_64"
require_file "$stage/linux-x64/Antrax.pck"
require_file "$stage/server-linux-x64/Antrax.Server"

if ! compgen -G "$stage/windows-x64/data_Antrax.Client_*" >/dev/null; then
  echo "build-packages: Windows export is missing the data_Antrax.Client folder" >&2
  exit 1
fi
if ! compgen -G "$stage/linux-x64/data_Antrax.Client_*" >/dev/null; then
  echo "build-packages: Linux export is missing the data_Antrax.Client folder" >&2
  exit 1
fi

chmod +x "$stage/linux-x64/Antrax.x86_64" "$stage/server-linux-x64/Antrax.Server"

"$root/scripts/packages/assert-no-join-code.sh" "$stage/windows-x64" "$stage/linux-x64" "$stage/server-linux-x64" | tee -a "$log_dir/packages.log"

(
  cd "$stage/windows-x64"
  zip -qry "$dist/Antrax-windows-x64.zip" .
)
tar -C "$stage/linux-x64" -czf "$dist/Antrax-linux-x64.tar.gz" .
tar -C "$stage/server-linux-x64" -czf "$dist/Antrax-server-linux-x64.tar.gz" .

"$root/scripts/packages/assert-no-join-code.sh" \
  "$dist/Antrax-windows-x64.zip" \
  "$dist/Antrax-linux-x64.tar.gz" \
  "$dist/Antrax-server-linux-x64.tar.gz" | tee -a "$log_dir/packages.log"

{
  echo "PACKAGE_BUILD_OK"
  echo "windows=$dist/Antrax-windows-x64.zip"
  echo "linux=$dist/Antrax-linux-x64.tar.gz"
  echo "server=$dist/Antrax-server-linux-x64.tar.gz"
  echo "commit=$commit"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/packages.log"
