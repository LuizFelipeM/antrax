# Commit guardrails

[Back to index](index.md)

Every commit in this repo must follow [Conventional Commits](https://www.conventionalcommits.org/).

## Required format

```text
<type>(<optional-scope>): <subject>
```

Allowed types:

- `feat`
- `fix`
- `docs`
- `chore`
- `refactor`
- `test`
- `ci`
- `build`
- `perf`
- `style`

Examples that pass:

```text
feat(harness): add headless client-server check
docs: document how to run the harness
chore(git): enforce conventional commit messages
```

Examples that fail:

```text
added harness
WIP
update files
Initial commit
```

A local `commit-msg` hook rejects a failing message before the commit is created. GitHub Actions also checks commit messages on push and pull request, so a skipped local hook still fails the PR.

Git-generated `Merge ...` and `Revert ...` subjects are allowed so ordinary `git merge` and `git revert` keep working.

## Install the hook

From the repo root:

```bash
./scripts/install-git-hooks.sh
```

That sets `core.hooksPath` to `.githooks`, which is tracked in the repo. `./scripts/harness/run-check.sh`, `./scripts/harness/run-session-check.sh`, `./scripts/harness/run-roster-check.sh`, `./scripts/harness/run-lobby-check.sh`, `./scripts/harness/run-phase-check.sh`, `./scripts/harness/run-arena-check.sh`, and `./scripts/analysis/run-analysis.sh` also install the hook, so the normal agent harness and analysis paths cannot skip it.

Confirm it is active:

```bash
git config --get core.hooksPath
```

Expected output: `.githooks`

## What the hook checks

The hook reads the first non-empty, non-comment line of the commit message and requires:

1. An allowed type
2. An optional scope in parentheses
3. An optional `!` for a breaking change
4. A colon, a space, and a non-empty subject

It does not rewrite the message. It rejects the commit and prints the expected format.

## Do not skip the hook

`git commit --no-verify` bypasses local hooks. Do not use it in normal agent work. CI still checks the messages on the pull request.
