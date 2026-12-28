#!/usr/bin/env bash
# Build and run the default unit and end-to-end tests.
# Does not start Godot and does not run the full harness.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_TEST_LOG_DIR:-$root/logs/tests}"
mkdir -p "$log_dir"

{
  echo "Antrax unit and end-to-end tests"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/tests.log"

"$root/scripts/install-git-hooks.sh" | tee -a "$log_dir/tests.log"
"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/tests.log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"

if ! command -v dotnet >/dev/null 2>&1; then
  echo "tests: dotnet is missing. Install a .NET 10 SDK." | tee -a "$log_dir/tests.log" >&2
  exit 1
fi

echo "Building Antrax.slnx" | tee -a "$log_dir/tests.log"
dotnet build "$root/Antrax.slnx" -c Debug --nologo | tee -a "$log_dir/tests.log"

export ANTRAX_SERVER_DLL="$root/src/Antrax.Server/bin/Debug/net10.0/Antrax.Server.dll"

echo "Running unit tests" | tee -a "$log_dir/tests.log"
dotnet test "$root/tests/Antrax.UnitTests/Antrax.UnitTests.csproj" -c Debug --nologo --no-build \
  --logger "console;verbosity=minimal" | tee -a "$log_dir/tests.log"
echo "UNIT_TESTS_OK" | tee -a "$log_dir/tests.log"

echo "Running end-to-end tests" | tee -a "$log_dir/tests.log"
dotnet test "$root/tests/Antrax.EndToEndTests/Antrax.EndToEndTests.csproj" -c Debug --nologo --no-build \
  --logger "console;verbosity=minimal" | tee -a "$log_dir/tests.log"
echo "E2E_TESTS_OK" | tee -a "$log_dir/tests.log"

{
  echo "TESTS_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/tests.log"
