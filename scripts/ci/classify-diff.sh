#!/usr/bin/env bash
# Classify a pull request or push diff for CI skip decisions.
# CI has no task prompt, so classification uses the changed files only.
# Unit and end-to-end tests run when the diff touches src/, client/, tests/,
# scripts/tests/, Antrax.slnx, Directory.Build.props, or global.json.
# The full harness is never a default CI check.
# Analysis still skips only when the diff changes no code file.
# Usage: ./scripts/ci/classify-diff.sh [base] [head]
# With no args, reads the GitHub Actions event range.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root"

skip_analysis=false
skip_tests=false
changed_files=""
reason=""

is_documentation_path() {
  local path="$1"
  case "$path" in
    README.md) return 0 ;;
    docs/*.md) return 0 ;;
    .cursor/skills/*) return 0 ;;
    .agents/skills/*) return 0 ;;
    .cursor/agents/code-review.md) return 0 ;;
    .cursor/rules/pre-pr-review.mdc) return 0 ;;
  esac
  return 1
}

is_test_path() {
  local path="$1"
  case "$path" in
    src/*) return 0 ;;
    client/*) return 0 ;;
    tests/*) return 0 ;;
    scripts/tests/*) return 0 ;;
    Antrax.slnx) return 0 ;;
    Directory.Build.props) return 0 ;;
    global.json) return 0 ;;
  esac
  return 1
}

emit() {
  echo "CI_CLASSIFY_FILES<<EOF"
  if [[ -n "$changed_files" ]]; then
    printf '%s\n' "$changed_files"
  fi
  echo "EOF"
  echo "skip_analysis=$skip_analysis"
  echo "skip_tests=$skip_tests"
  echo "reason=$reason"
  if [[ -n "${GITHUB_OUTPUT:-}" ]]; then
    {
      echo "skip_analysis=$skip_analysis"
      echo "skip_tests=$skip_tests"
      echo "reason=$reason"
    } >>"$GITHUB_OUTPUT"
  fi
}

fail_closed() {
  skip_analysis=false
  skip_tests=false
  reason="$1"
  echo "CI classification failed closed: $reason" >&2
  emit
  exit 0
}

ensure_commit() {
  local rev="$1"
  if git cat-file -e "${rev}^{commit}" 2>/dev/null; then
    return 0
  fi
  git fetch --no-tags origin "$rev" >/dev/null 2>&1 || return 1
  git cat-file -e "${rev}^{commit}" 2>/dev/null
}

diff_mode="three-dot"
base=""
head=""

if [[ $# -eq 2 ]]; then
  base="$1"
  head="$2"
elif [[ $# -eq 0 ]]; then
  event="${GITHUB_EVENT_NAME:-${ANTRAX_CI_EVENT:-}}"
  if [[ "$event" == "pull_request" ]]; then
    base="${ANTRAX_CI_PR_BASE:-}"
    head="${ANTRAX_CI_PR_HEAD:-}"
    diff_mode="three-dot"
  elif [[ "$event" == "push" ]]; then
    before="${ANTRAX_CI_PUSH_BEFORE:-}"
    head="${ANTRAX_CI_SHA:-${GITHUB_SHA:-HEAD}}"
    if [[ -z "$before" || "$before" == "0000000000000000000000000000000000000000" ]]; then
      git fetch --no-tags origin master >/dev/null 2>&1 || true
      if git rev-parse --verify origin/master >/dev/null 2>&1; then
        base="$(git merge-base origin/master "$head" 2>/dev/null || git rev-parse origin/master)"
        diff_mode="three-dot"
      else
        fail_closed "push has no before commit and origin/master is missing"
      fi
    else
      base="$before"
      diff_mode="two-dot"
    fi
  else
    if git rev-parse --verify origin/master >/dev/null 2>&1; then
      base="origin/master"
      head="HEAD"
      diff_mode="three-dot"
    else
      fail_closed "no base and head were given"
    fi
  fi
else
  echo "usage: $0 [base] [head]" >&2
  exit 1
fi

if [[ -z "$base" || -z "$head" ]]; then
  fail_closed "base or head commit is missing"
fi

if ! ensure_commit "$base" || ! ensure_commit "$head"; then
  fail_closed "could not resolve base $base or head $head"
fi

if [[ "$diff_mode" == "two-dot" ]]; then
  if ! changed_files="$(git diff --name-only --no-renames "$base" "$head")"; then
    fail_closed "git diff $base $head failed"
  fi
else
  if ! changed_files="$(git diff --name-only --no-renames "$base...$head")"; then
    fail_closed "git diff $base...$head failed"
  fi
fi

has_code=false
has_test_path=false

if [[ -n "$changed_files" ]]; then
  while IFS= read -r path; do
    [[ -z "$path" ]] && continue
    if is_test_path "$path"; then
      has_test_path=true
    fi
    if is_documentation_path "$path"; then
      continue
    fi
    has_code=true
  done <<<"$changed_files"
fi

if [[ "$has_code" == false ]]; then
  skip_analysis=true
else
  skip_analysis=false
fi

if [[ "$has_test_path" == false ]]; then
  skip_tests=true
else
  skip_tests=false
fi

if [[ "$skip_tests" == true && "$skip_analysis" == true ]]; then
  reason="diff changes no code file and touches no test path"
elif [[ "$skip_tests" == true ]]; then
  reason="diff touches no test path"
elif [[ "$skip_analysis" == true ]]; then
  reason="test path change runs the unit and end-to-end tests"
else
  reason="test path change runs static analysis and the unit and end-to-end tests"
fi

emit
