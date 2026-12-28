#!/usr/bin/env bash
# Static analysis for the C# client, server, protocol, and tests.
# Uses the .NET 10 SDK: recommended analyzers, warn-as-error, and dotnet format.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
log_dir="${ANTRAX_ANALYSIS_LOG_DIR:-$root/logs/analysis}"
mkdir -p "$log_dir"

{
  echo "Antrax static analysis"
  echo "started_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} >"$log_dir/analysis.log"

"$root/scripts/install-git-hooks.sh" | tee -a "$log_dir/analysis.log"
"$root/scripts/harness/ensure-tools.sh" | tee -a "$log_dir/analysis.log"

export PATH="${ANTRAX_TOOLS_DIR:-$HOME/.local}/bin:$PATH"

if ! command -v dotnet >/dev/null 2>&1; then
  echo "analysis: dotnet is missing. Install a .NET 10 SDK." | tee -a "$log_dir/analysis.log" >&2
  exit 1
fi

echo "Building with recommended .NET analyzers and warnings as errors" | tee -a "$log_dir/analysis.log"
dotnet build "$root/Antrax.slnx" -c Debug --nologo \
  /p:EnableNETAnalyzers=true \
  /p:AnalysisLevel=latest-recommended \
  /p:EnforceCodeStyleInBuild=true \
  /p:TreatWarningsAsErrors=true \
  | tee -a "$log_dir/analysis.log"

echo "Verifying dotnet format" | tee -a "$log_dir/analysis.log"
dotnet format "$root/Antrax.slnx" --verify-no-changes --verbosity minimal \
  | tee -a "$log_dir/analysis.log"

{
  echo "ANALYSIS_OK"
  echo "finished_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "logs=$log_dir"
} | tee -a "$log_dir/analysis.log"
