---
name: code-review
description: Reviews an Antrax change before a pull request is opened or updated. Runs static analysis, scores the review rubric from 1 to 5, and reports whether the pass bar is met. Use when preparing a PR, updating a PR, or when asked to review the current change.
---

# Code review

Review the current Antrax change and return rubric scores. Do not open or update a pull request from this skill.

The last run of this skill is the review whose results must be copied into the pull request description. That copy is required, not optional.

## Pass bar

The change may proceed to a pull request only when all of these are true:

- There are no critical findings
- Every rubric criterion scores at least 4 out of 5

A score of 1 or 2, or any critical finding, is far from good enough and must be fixed before the pull request opens. A score of 3 also fails the bar. Repeat the review after fixes until the bar is met.

## Rubric

Score each criterion with an integer from 1 to 5.

| Id | Criterion | What 5 means |
| --- | --- | --- |
| `correctness` | The change does what it claims, with no obvious bug in client, server, protocol, scripts, or docs behavior |
| `static_analysis` | `./scripts/analysis/run-analysis.sh` passes, and new C# stays consistent with the analyzers and `dotnet format` |
| `verification` | Existing harness checks still pass when the change can affect them, and the change has a way to prove itself |
| `security` | No secrets, no unsafe trust of client input beyond the current protocol, no surprise network or credential use |
| `docs` | Wiki-ready docs match the change, the index links new pages, and the .NET 10 SDK prerequisite stays visible |
| `scope` | The change stays inside the requested task and does not implement later match slices by accident |
| `commits` | Every new commit is a Conventional Commit, and the commit-msg hook still rejects a non-conforming message |

Critical findings include: a failing analysis or harness check, a broken Conventional Commits hook, a secret in the diff, a change that implements the wrong slice, or a docs claim that is false.

## Steps

1. Install the commit hook: `./scripts/install-git-hooks.sh`
2. Confirm a non-conforming subject is still rejected:

   ```bash
   printf 'added files\n' > /tmp/antrax-bad-commit-msg.txt
   .githooks/commit-msg /tmp/antrax-bad-commit-msg.txt
   ```

   That command must exit non-zero.

3. Run static analysis:

   ```bash
   ./scripts/analysis/run-analysis.sh
   ```

   A passing run prints `ANALYSIS_OK`.

4. If the change touches C#, harness scripts, or protocol behavior, also run:

   ```bash
   ./scripts/harness/run-check.sh
   ./scripts/harness/run-session-check.sh
   ```

   Docs-only or review-tooling changes still need the harness when those files change. If only docs, skills, rules, or analysis scripts changed, still run both harness checks before a pull request update so the existing loop stays green.

5. Read the diff against the pull request base, usually `origin/master`. Review client, server, protocol, scripts, docs, skills, rules, and the agent definition.
6. Score every rubric criterion. List each finding with severity `critical`, `far`, or `note`.
7. Write the result to `logs/review/latest.md` using the report shape below.
8. Print `REVIEW_PASS` only when the pass bar is met. Otherwise print `REVIEW_FAIL`.
9. Return the full report. The agent that later opens or updates the pull request must paste that last report into the pull request description. The pasted block must include every rubric score, every critical finding or an explicit statement that there were none, and `REVIEW_PASS` or `REVIEW_FAIL`.

## Report shape

```markdown
# Code review

base: origin/master
analysis: ANALYSIS_OK or FAIL
harness_one_client: HARNESS_CHECK_OK or FAIL or SKIPPED
harness_session: HARNESS_SESSION_CHECK_OK or FAIL or SKIPPED
hook_rejects_bad_message: yes or no

## Scores

| Criterion | Score |
| --- | --- |
| correctness | N |
| static_analysis | N |
| verification | N |
| security | N |
| docs | N |
| scope | N |
| commits | N |

## Findings

- severity: critical|far|note — description

## Critical findings

None.
or
- description of each critical finding

## Pass bar

REVIEW_PASS or REVIEW_FAIL
```

`logs/` is gitignored. Keep the report in the agent reply as well.

## After a failed review

Fix every critical finding and every criterion scored 1 or 2. Also fix any criterion scored 3, because the pass bar requires at least 4. Then run this skill again. Do not open or update the pull request until the new run prints `REVIEW_PASS`.

After `REVIEW_PASS`, the pull request description must include the last run: every rubric score, the critical findings or `None.`, and `REVIEW_PASS`. A description that leaves those results out does not meet the rule.
