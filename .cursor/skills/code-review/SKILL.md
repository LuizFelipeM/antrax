---
name: code-review
description: Reviews an Antrax change before a pull request is opened or updated. The code-review agent runs the gates, scores the code rubric from 1 to 5 with cited evidence, and reports whether the pass bar is met. Use when preparing a PR, updating a PR, or when asked to review the current change.
---

# Code review

Only the `code-review` agent may run this skill and score the change. The author of the change must not score their own work.

Review the diff against the pull request base, usually `origin/master`. Do not open or update a pull request from this skill.

The last run of this skill is the review whose results must be copied into the pull request description. That copy is required, not optional.

## Pass bar

The change may proceed to a pull request only when all of these are true:

- Every gate is `PASS`: analysis, harness, docs, scope, and commits
- There are no critical findings
- Every code criterion scores at least 4 out of 5
- Every score has the required citation

A score of 1 or 2, or any critical finding, is far from good enough and must be fixed before the pull request opens. A score of 3 also fails the bar. A missing citation caps that criterion at 4 and fails the pass bar, even if the written number is 5. Repeat the review after fixes until the bar is met.

## Gates

These are pass or fail. They are not quality scores, and they are not scored from 1 to 5.

| Gate | Pass means |
| --- | --- |
| `analysis` | `./scripts/analysis/run-analysis.sh` prints `ANALYSIS_OK` |
| `harness` | `./scripts/harness/run-check.sh` prints `HARNESS_CHECK_OK` and `./scripts/harness/run-session-check.sh` prints `HARNESS_SESSION_CHECK_OK` |
| `docs` | Wiki-ready docs match the change, the index links new pages, and the .NET 10 SDK prerequisite stays visible |
| `scope` | The change stays inside the requested task and does not implement later match slices by accident |
| `commits` | Every new commit is a Conventional Commit, and the commit-msg hook still rejects a non-conforming message |

A failed gate is a critical finding.

## Code rubric

Score each criterion with an integer from 1 to 5. `correctness` is not a criterion. A vague claim that the change does what it says is not a score.

| Id | Criterion |
| --- | --- |
| `behavior` | Behavior against the claimed contract |
| `error_paths` | Error paths and invalid input |
| `state_concurrency` | State and concurrency |
| `trust_boundary` | Protocol trust boundaries |
| `failing_test` | Tests that would fail if the bug existed |

### `behavior`

- 5: Cited paths show the change meets the claimed contract, including the cases the spec or task names.
- 4: The main path is right. One named edge is unproven, and the citation names that edge.
- 3: The main path can be argued only by reading. No check covers the claimed contract.
- 2: The claimed behavior is missing, or the diff contradicts it.
- 1: The change does different or wrong behavior.

### `error_paths`

- 5: Cited code rejects, reports, or safely ends on bad input, disconnects, and parse failures that this change can hit.
- 4: The main failures are handled. One named gap remains, and the citation names that gap.
- 3: Failures are logged or ignored, and the contract for those failures is unclear.
- 2: A likely failure path crashes, hangs, or reports success.
- 1: The change can fail and has no failure handling.

### `state_concurrency`

- 5: Cited code keeps shared session state consistent across join, leave, and concurrent clients that this change can affect.
- 4: One race or stale-state risk is named and bounded by a citation.
- 3: Shared state is updated in more than one place, and no invariant is cited.
- 2: A disconnect or a second client can desync the session.
- 1: Session state is wrong for the claimed roster.

### `trust_boundary`

- 5: Cited protocol handling does not trust client-supplied ids, counts, or names beyond the current contract.
- 4: One unchecked input is named, and the impact is low.
- 3: Validation exists and is incomplete.
- 2: Client input can change another player's session view.
- 1: Client input can take over identity or inject session state.

### `failing_test`

- 5: A cited check would fail if the bug existed, and the report names that check and its output.
- 4: The existing harness stays green, and the report cites the gap between that harness and the claimed contract.
- 3: A check is green, and it does not exercise the claimed behavior.
- 2: No check covers the claimed behavior.
- 1: A required check fails, or the claim cannot be tested.

## Citation rule

A score of 5 is allowed only when the report cites a file and line, a check output, or an explicit statement that the diff has no code for that criterion.

Every score from 1 to 5 must include a citation. A missing citation caps that criterion at 4 and fails the pass bar. If the written score is 5 and the citation is missing, record the score as 4 and print `REVIEW_FAIL`.

A docs-only or review-tooling diff can still pass. Each code criterion must then say `no code in this diff` and cite the diff that shows it. If the pull request diff against the base contains C#, scripts, or protocol code, the reviewer must inspect that code. A later docs-only commit does not skip that inspection.

## Critical findings

Critical findings include: a failed gate, a secret in the diff, a change that implements the wrong slice, a docs claim that is false, client input that can take over another player's identity or session state, or a missing citation on any score.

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

4. Run both harness checks before a pull request update:

   ```bash
   ./scripts/harness/run-check.sh
   ./scripts/harness/run-session-check.sh
   ```

5. Read the diff against the pull request base, usually `origin/master`. Review client, server, protocol, scripts, docs, skills, rules, and the agent definition.
6. Mark each gate `PASS` or `FAIL`. Score every code criterion from 1 to 5. Cite evidence for every score. List each finding with severity `critical`, `far`, or `note`.
7. Write the result to `logs/review/latest.md` using the report shape below.
8. Print `REVIEW_PASS` only when the pass bar is met. Otherwise print `REVIEW_FAIL`.
9. Return the full report. The agent that later opens or updates the pull request must paste that last report into the pull request description. The pasted block must include every score, the cited evidence, every critical finding or an explicit statement that there were none, and `REVIEW_PASS` or `REVIEW_FAIL`.

## Report shape

```markdown
# Code review

reviewer: code-review agent
base: origin/master
head: <commit sha>

## Gates

| Gate | Result |
| --- | --- |
| analysis | PASS or FAIL |
| harness | PASS or FAIL |
| docs | PASS or FAIL |
| scope | PASS or FAIL |
| commits | PASS or FAIL |

## Scores

| Criterion | Score | Evidence |
| --- | --- | --- |
| behavior | N | file:line, check output, or no code in this diff |
| error_paths | N | file:line, check output, or no code in this diff |
| state_concurrency | N | file:line, check output, or no code in this diff |
| trust_boundary | N | file:line, check output, or no code in this diff |
| failing_test | N | file:line, check output, or no code in this diff |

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

The author fixes every critical finding and every criterion scored 1 or 2. The author also fixes any criterion scored 3, any failed gate, and any missing citation. Then the `code-review` agent runs this skill again. The author does not rescore the change. Do not open or update the pull request until the new run prints `REVIEW_PASS`.

After `REVIEW_PASS`, the pull request description must include the last run: every score, the cited evidence, the critical findings or `None.`, and `REVIEW_PASS`. A description that leaves those results out does not meet the rule.
