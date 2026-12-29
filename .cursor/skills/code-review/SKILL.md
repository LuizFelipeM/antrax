---
name: code-review
description: Reviews an Antrax change before a pull request is opened or updated. The code-review agent runs the gates, scores the code rubric from 1 to 5 against the diff, cites only changed evidence for a 5, and reports whether the pass bar is met. Use when preparing a PR, updating a PR, or when asked to review the current change.
---

# Code review

Only the `code-review` agent may run this skill and score the change. The author of the change must not score their own work.

Review the diff against the pull request base, usually `origin/master`. Every code score is about that diff. Do not open or update a pull request from this skill.

The last run of this skill is the review whose results must be copied into the pull request description. That copy is required, not optional.

## Pass bar

The change may proceed to a pull request only when all of these are true:

- Every gate is `PASS`: analysis, tests, docs, scope, and commits
- There are no critical findings
- Every code criterion scores at least 4 out of 5
- Every score has the required citation
- Every score of 5 cites only evidence that is inside the diff, or uses the written docs-only meaning of 5 for that criterion

A skipped analysis gate or a skipped tests gate counts as `PASS` only when the skip rule below allows that skip. A missing run that the skip rule does not allow is `FAIL`.

Do not run `dotnet run --project src/Antrax.Cli -- all-checks` or the individual harness checks during review unless the task prompt explicitly asks for the full harness.

A score of 1 or 2, or any critical finding, is far from good enough and must be fixed before the pull request opens. A score of 3 also fails the bar. A missing citation caps that criterion at 4 and fails the pass bar. A 5 that cites unchanged code, or a check that was already green on the base branch, is invalid. Record that criterion as at most 4 and print `REVIEW_FAIL`. Repeat the review after fixes until the bar is met.

## Task kind

Classify the task before running analysis. Use the task prompt and `git diff <base>...HEAD`. Record the result as `task_kind: implementation` or `task_kind: specification`. Classify test scope from that same diff.

A **specification task** is a docs or spec change whose prompt asks to write or update a specification, design, or documentation, and whose diff contains no gameplay, protocol, server, client, test, or harness code.

Treat the task as an **implementation task** when any of these is true:

- The diff includes implementation code
- The diff changes a code file
- The prompt asks to implement, fix, or change gameplay, protocol, server, client, tests, harness, analysis, or CI
- The prompt and the diff do not both support a specification task

Implementation code and code files include: files under `client/`, `src/` (including the developer CLI), and `tests/`; C# sources; project and solution files; Godot project and scene files; `Directory.Build.props`, `global.json`, and `.editorconfig`; `.githooks/`; and `.github/workflows/`. Review skills, the review agent, the pre-PR rule, and Markdown under `docs/` or `README.md` are documentation for this classification.

If the diff includes implementation code, treat the task as an implementation task, even when the prompt asked for a specification.

A later docs-only commit does not turn an implementation pull request into a specification task while code is still in the diff against the base.

## Test scope

The tests gate is separate from the analysis gate and from the specification-task analysis skip.

Run `dotnet run --project src/Antrax.Cli -- tests` when `git diff <base>...HEAD` touches server code, client code, test code, or the project files those checks build:

- `src/`
- `client/`
- `tests/`
- `Antrax.slnx`
- `Directory.Build.props`
- `global.json`

`src/` holds the server, protocol, and developer CLI sources and project files. `client/` holds the Godot client, `client/Antrax.Client.csproj`, and `client/Antrax.Client.sln`. Analysis builds `Antrax.slnx`. `Directory.Build.props` and `global.json` are the shared build files those checks use.

Everything else skips the tests, including workflow files, review rules, review skills, the review agent, and documentation. The classifier lives in the CLI under `src/`, so a CLI change runs the tests. A later commit that touches none of those paths does not drop a tests run when an earlier path in the same diff against the base still requires it.

If test-scope classification fails, run the tests.

The local review may classify that scope with `dotnet run --project src/Antrax.Cli -- classify-diff <base> <head>` and read `skip_tests`. Do not use that command's `skip_analysis` for the local analysis gate. The local analysis rule stays: skip analysis only when the task is a specification task and the diff changes no code file.

CI in `.github/workflows/harness.yml` classifies the pull request or push from the changed files only, because a workflow run has no task prompt. It runs the unit and end-to-end tests only when the diff touches a path in the list above. Every other change skips the tests, including workflow files, review rules, and documentation. A classifier failure still runs the tests. CI never runs the full harness. CI skips analysis only when the diff changes no code file. Conventional Commits still run.

The full harness stays in the repo. Run `dotnet run --project src/Antrax.Cli -- all-checks` only when someone explicitly asks.

## Gates

These are pass or fail. They are not quality scores, and they are not scored from 1 to 5. A green gate does not earn a code score of 5.

| Gate | Pass means |
| --- | --- |
| `analysis` | On an implementation task, or when the diff changes any code file: `dotnet run --project src/Antrax.Cli -- analysis` prints `ANALYSIS_OK`. On a specification task whose diff changes no code file: the analysis command is not run, the report says `skipped: specification task, diff changes no code`, and the gate is `PASS`. |
| `tests` | When the diff touches `src/`, `client/`, `tests/`, `Antrax.slnx`, `Directory.Build.props`, or `global.json`, or when test-scope classification fails: `dotnet run --project src/Antrax.Cli -- tests` prints `UNIT_TESTS_OK`, `E2E_TESTS_OK`, and `TESTS_OK`. When the diff touches none of those paths: the unit and end-to-end tests are not run, the report says `skipped: diff touches no test path`, and the gate is `PASS`. |
| `docs` | Wiki-ready docs match the change, the index links new pages, and the .NET 10 SDK prerequisite stays visible |
| `scope` | The change stays inside the requested task and does not implement later match slices by accident |
| `commits` | Every new commit is a Conventional Commit, and the commit-msg hook still rejects a non-conforming message |

A failed gate is a critical finding.

Skip analysis only when the task is a specification task and the diff changes no code file. Static analysis builds the code. If the spec diff changes no code, analysis of unchanged code is wasteful. If any code file changes, run analysis.

Skip the tests only when the diff touches none of the test paths listed above, and test-scope classification did not fail.

On a specification task, or when the tests are skipped, still inspect docs, scope, and commits. Still read the diff and score the rubric.

## Diff rule

Score the change against `git diff <base>...HEAD`. A cited file and line earns a 5 only when that line is added or edited in the diff. A cited check earns a 5 only when the diff adds or changes that check, and the new or changed check would fail if the bug in this diff existed.

Citing unchanged code cannot earn a 5. Citing a check that was already green on the base branch cannot earn a 5. Those citations may support a gate result. They may also support a score of 4 or lower when the report says the line or check is unchanged.

If the diff has no code for a criterion, the evidence must say `no code in this diff for this criterion` and cite the diff that shows it. That criterion cannot score 5 unless the written meaning of 5 for that criterion allows a docs-only diff.

A later docs-only commit does not skip inspection of code that is still in the pull request diff against the base.

## Code rubric

Score each criterion with an integer from 1 to 5. `correctness` is not a criterion. A vague claim that the change does what it says is not a score.

| Id | Criterion |
| --- | --- |
| `behavior` | Behavior against the claimed contract, judged from the diff |
| `error_paths` | Error paths and invalid input, judged from the diff |
| `state_concurrency` | State and concurrency, judged from the diff |
| `trust_boundary` | Protocol trust boundaries, judged from the diff |
| `failing_test` | Tests added or changed by the diff that would fail if the bug existed |

### `behavior`

- 5: Cited lines inside the diff show the changed code meets the claimed contract, including the cases the spec or task names. A docs-only 5 is allowed only when the claim is the changed document or review rule itself, the citation is a changed line in that diff, and the evidence also says `no code in this diff for this criterion`.
- 4: The changed main path is right, or the diff has no behavior code and the evidence says so. One named edge is unproven, or a docs-only diff does not meet the docs-only 5.
- 3: The changed behavior can be argued only by reading. No changed check covers the claimed contract.
- 2: The claimed behavior is missing from the diff, or the diff contradicts it.
- 1: The diff does different or wrong behavior.

### `error_paths`

- 5: Cited lines inside the diff reject, report, or safely end on bad input, disconnects, or parse failures that the changed code can hit. A docs-only diff cannot score 5.
- 4: The changed failures are handled, or the diff has no error-path code and the evidence says `no code in this diff for this criterion`. One named gap may remain if the citation names that gap.
- 3: Changed failures are logged or ignored, and the contract for those failures is unclear.
- 2: A changed failure path crashes, hangs, or reports success.
- 1: The changed code can fail and has no failure handling.

### `state_concurrency`

- 5: Cited lines inside the diff keep shared session state consistent across join, leave, and concurrent clients that the change can affect. A docs-only diff cannot score 5.
- 4: One race or stale-state risk in the diff is named and bounded, or the diff has no state or concurrency code and the evidence says `no code in this diff for this criterion`.
- 3: The diff updates shared state in more than one place, and no invariant in the diff is cited.
- 2: A changed disconnect or second-client path can desync the session.
- 1: The diff makes session state wrong for the claimed roster.

### `trust_boundary`

- 5: Cited lines inside the diff do not trust client-supplied ids, counts, or names beyond the current contract. A docs-only diff cannot score 5.
- 4: One unchecked input in the diff is named and the impact is low, or the diff has no protocol trust-boundary code and the evidence says `no code in this diff for this criterion`.
- 3: Validation in the diff exists and is incomplete.
- 2: Changed client handling can change another player's session view.
- 1: Changed client handling can take over identity or inject session state.

### `failing_test`

- 5: A check added or changed in the diff would fail if the bug in this diff existed, and the report names that check and its output. A check that was already green on the base branch cannot earn this 5. A docs-only diff cannot score 5.
- 4: The existing unit and end-to-end tests stay green, and the report cites the gap between those unchanged tests and the claimed contract. This is the highest score when the diff adds no check that would fail for the bug. When the tests gate was skipped because the diff touches no test path, this 4 is allowed when the report cites that skip and the gap between the unrun tests and the claimed contract.
- 3: A check is green, and it does not exercise the claimed behavior of the diff.
- 2: No check covers the claimed behavior of the diff.
- 1: A required check fails, or the claim cannot be tested.

## Citation rule

Every score from 1 to 5 must include a citation. A missing citation caps that criterion at 4 and fails the pass bar.

A score of 5 must cite a file and line that the diff adds or edits, a check output from a check the diff adds or changes, or the docs-only statement allowed by that criterion's written 5. Any other citation cannot earn a 5.

For every citation, the report must say `in_diff: yes` or `in_diff: no`. A 5 with `in_diff: no`, other than an allowed docs-only 5 for `behavior`, is invalid.

## Critical findings

Critical findings include: a failed gate, a secret in the diff, a change that implements the wrong slice, a docs claim that is false, client input that can take over another player's identity or session state, a missing citation on any score, or a 5 whose citation is outside the diff and is not an allowed docs-only 5. Skipping analysis or the tests when the skip rule does not allow that skip is a failed gate. Running the full harness when the task did not explicitly ask for it is a failed tests gate.

## Steps

1. Install the commit hook: `dotnet run --project src/Antrax.Cli -- install-git-hooks`
2. Confirm a non-conforming subject is still rejected:

   ```bash
   printf 'added files\n' > /tmp/antrax-bad-commit-msg.txt
   .githooks/commit-msg /tmp/antrax-bad-commit-msg.txt
   ```

   That command must exit non-zero.

3. Read the task prompt and `git diff <base>...HEAD`, usually against `origin/master`. Classify the task as `implementation` or `specification`. List the files the diff changes. Classify test scope from those files. You may run `dotnet run --project src/Antrax.Cli -- classify-diff <base> HEAD` and use `skip_tests`. If that classification fails, run the tests. Do not run `dotnet run --project src/Antrax.Cli -- all-checks` unless the task prompt explicitly asks for the full harness.
4. Run static analysis unless the skip rule allows skipping it:

   ```bash
   dotnet run --project src/Antrax.Cli -- analysis
   ```

   A passing run prints `ANALYSIS_OK`. On a specification task whose diff changes no code file, do not run this command. Record `analysis` as `PASS` with `skipped: specification task, diff changes no code`. If any code file changes, run analysis and wait for `ANALYSIS_OK`.

5. Run the unit and end-to-end tests unless the test-scope skip allows skipping them:

   ```bash
   dotnet run --project src/Antrax.Cli -- tests
   ```

   Wait for `TESTS_OK` when the diff touches a test path, or when test-scope classification fails. When the diff touches none of those paths, do not run `dotnet run --project src/Antrax.Cli -- tests`. Record `tests` as `PASS` with `skipped: diff touches no test path`. Do not run the full harness as part of this gate.

6. Score only that change. Unchanged files may be read for context, and they cannot be the evidence for a 5. Still inspect docs, scope, and commits when the tests are skipped or the task is a specification task.
7. Mark each gate `PASS` or `FAIL`. Score every code criterion from 1 to 5. Cite evidence for every score, and mark each citation `in_diff: yes` or `in_diff: no`. List each finding with severity `critical`, `far`, or `note`.
8. Write the result to `logs/review/latest.md` using the report shape below.
9. Print `REVIEW_PASS` only when the pass bar is met. Otherwise print `REVIEW_FAIL`.
10. Return the full report. The agent that later opens or updates the pull request must paste that last report into the pull request description. The pasted block must include every score, the cited evidence, whether each citation is inside the diff, every critical finding or an explicit statement that there were none, and `REVIEW_PASS` or `REVIEW_FAIL`.

## Report shape

```markdown
# Code review

reviewer: code-review agent
base: origin/master
head: <commit sha>
task_kind: implementation or specification
diff_files: <files changed against the base>

## Gates

| Gate | Result |
| --- | --- |
| analysis | PASS, FAIL, or PASS (skipped: specification task, diff changes no code) |
| tests | PASS, FAIL, or PASS (skipped: diff touches no test path) |
| docs | PASS or FAIL |
| scope | PASS or FAIL |
| commits | PASS or FAIL |

## Scores

| Criterion | Score | Evidence | In diff |
| --- | --- | --- | --- |
| behavior | N | file:line, check output, or no code in this diff for this criterion | yes or no |
| error_paths | N | file:line, check output, or no code in this diff for this criterion | yes or no |
| state_concurrency | N | file:line, check output, or no code in this diff for this criterion | yes or no |
| trust_boundary | N | file:line, check output, or no code in this diff for this criterion | yes or no |
| failing_test | N | file:line, check output, or no code in this diff for this criterion | yes or no |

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

The author fixes every critical finding and every criterion scored 1 or 2. The author also fixes any criterion scored 3, any failed gate, any missing citation, and any 5 whose citation is outside the diff. Then the `code-review` agent runs this skill again. The author does not rescore the change. Do not open or update the pull request until the new run prints `REVIEW_PASS`.

After `REVIEW_PASS`, the pull request description must include the last run: every score, the cited evidence, whether each citation is inside the diff, the critical findings or `None.`, and `REVIEW_PASS`. A description that leaves those results out does not meet the rule.
