# Code review

[Back to index](index.md)

This page is how an agent runs static analysis and the pre-PR review loop. The default review gate is analysis plus the unit and end-to-end tests. The review does not run the full harness unless the task explicitly asks for it. On a specification task the review skips analysis only when the diff changes no code.

Before running analysis or the tests, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to build the client. The default tests do not start Godot.

## Static analysis

From the repo root:

```bash
dotnet run --project src/Antrax.Cli -- analysis
```

That command:

1. Installs the Conventional Commits hook
2. Installs the .NET 10 SDK and Godot 4.8 .NET if they are missing
3. Builds `Antrax.slnx` with the recommended .NET analyzers, code-style checks in the build, and warnings as errors
4. Runs `dotnet format Antrax.slnx --verify-no-changes`
5. Succeeds only if both steps succeed

A passing run prints `ANALYSIS_OK` and exits `0`. Logs go to `logs/analysis/analysis.log`.

The analyzer settings also live in `Directory.Build.props`, so a normal `dotnet build` of the client, server, protocol, or tests uses the same recommended analyzers. `.editorconfig` is the format source for `dotnet format`.

No paid analysis service is used. The tools come with the .NET 10 SDK.

## Review skill, agent, and rule

| Piece | Path | Role |
| --- | --- | --- |
| Skill | `.cursor/skills/code-review/SKILL.md` | Defines the gates, the diff rule, the code rubric, the citation rule, and the pass bar |
| Agent | `.cursor/agents/code-review.md` | The only reviewer that may score the change |
| Rule | `.cursor/rules/pre-pr-review.mdc` | Forces the `code-review` agent to run before a pull request is opened or updated, and requires the last review results in the pull request description |

The author of the change must not score their own work. The skill is the source of the rubric and the pass bar. The agent must follow the skill. The rule tells every agent to withhold the pull request until the bar is met, and to put the last review run into the pull request description.

## Task kind

The reviewer classifies the task from the task prompt and `git diff <base>...HEAD` before running analysis.

A specification task is a docs or spec change whose prompt asks to write or update a specification, design, or documentation, and whose diff contains no gameplay, protocol, server, client, test, or harness code. If the diff includes implementation code, or changes any code file, treat the task as an implementation task.

An implementation task keeps the current analysis gate.

## Test scope

The reviewer runs `dotnet run --project src/Antrax.Cli -- tests` when the diff touches server code, client code, test code, or the project files those checks build:

- `src/`
- `client/`
- `tests/`
- `Antrax.slnx`
- `Directory.Build.props`
- `global.json`

`src/` holds the server, protocol, and developer CLI sources and project files. `client/` holds the Godot client, `client/Antrax.Client.csproj`, and `client/Antrax.Client.sln`. Analysis builds `Antrax.slnx`. `Directory.Build.props` and `global.json` are the shared build files those checks use.

Everything else skips the tests, including workflow files, review rules, review skills, the review agent, and documentation. The classifier lives in the CLI under `src/`, so a CLI change runs the tests. If test-scope classification fails, the review runs the tests.

The local analysis skip stays a specification-task rule. The tests skip does not use that task kind.

CI in `.github/workflows/harness.yml` classifies each pull request and push from the changed files only. It has no task prompt. CI runs the unit and end-to-end tests only when the diff touches a path in the list above. Every other change skips the tests, including workflow files, review rules, and documentation. A classifier failure still runs the tests. CI never runs the full harness. CI skips analysis only when the diff changes no code file. The Conventional Commits job still runs.

Run `dotnet run --project src/Antrax.Cli -- all-checks` only when someone explicitly asks.

## Gates

Analysis, tests, docs, scope, and commits are pass or fail. They are not scored from 1 to 5. A green gate does not earn a code score of 5.

| Gate | Pass means |
| --- | --- |
| `analysis` | On an implementation task, or whenever the diff changes a code file, `dotnet run --project src/Antrax.Cli -- analysis` prints `ANALYSIS_OK`. On a specification task whose diff changes no code file, analysis is skipped and the gate is `PASS` with `skipped: specification task, diff changes no code` |
| `tests` | When the diff touches `src/`, `client/`, `tests/`, `Antrax.slnx`, `Directory.Build.props`, or `global.json`, or when test-scope classification fails, `dotnet run --project src/Antrax.Cli -- tests` prints `UNIT_TESTS_OK`, `E2E_TESTS_OK`, and `TESTS_OK`. When the diff touches none of those paths, the tests are skipped and the gate is `PASS` with `skipped: diff touches no test path` |
| `docs` | Wiki-ready docs match the change, including the .NET 10 SDK prerequisite |
| `scope` | The change stays inside the requested task |
| `commits` | Conventional Commits hold, and the hook still rejects a bad message |

A failed gate is a critical finding.

Skip analysis only when the task is a specification task and the diff changes no code file. Static analysis builds the code. If the spec diff changes no code, analysis of unchanged code is wasteful. If any code file changes, run analysis. Skip the tests only when the diff touches none of the test paths above, and test-scope classification did not fail. A skipped tests gate still requires the docs, scope, and commits inspection, the rubric, and the pass bar.

## Diff rule

Each code score is about the diff against the base branch. A 5 must cite a file and line that the diff adds or edits, or a check that the diff adds or changes. Citing unchanged code, or a check that was already green on the base branch, cannot earn a 5.

If the diff has no code for a criterion, the evidence must say `no code in this diff for this criterion`. That score cannot be 5 unless the written meaning of 5 for that criterion allows a docs-only diff. The skill allows that docs-only 5 only for `behavior`, and only when the claim is the changed document or review rule itself.

## Pass bar

A change may go to a pull request only when:

- Every gate is `PASS`. A skipped analysis or tests gate counts as `PASS` only when the skip rule allows that skip
- There are no critical findings
- Every code criterion scores at least 4 out of 5
- Every score has the required citation
- Every score of 5 cites only evidence inside the diff, or uses the written docs-only meaning of 5

A score of 1 or 2, or any critical finding, is far from good enough and must be fixed before the pull request opens. A score of 3 also fails the bar. A missing citation caps that criterion at 4 and fails the pass bar. A 5 that cites unchanged code, or a check that was already green on the base branch, also fails the pass bar. Repeat until the `code-review` agent prints `REVIEW_PASS`.

## Code rubric

Each criterion is scored from 1 to 5. The skill writes the meaning of every score, including when a docs-only diff may score 5. A vague `correctness` score is not used.

| Id | Criterion |
| --- | --- |
| `behavior` | Behavior against the claimed contract, judged from the diff |
| `error_paths` | Error paths and invalid input, judged from the diff |
| `state_concurrency` | State and concurrency, judged from the diff |
| `trust_boundary` | Protocol trust boundaries, judged from the diff |
| `failing_test` | Tests added or changed by the diff that would fail if the bug existed |

Every score needs a citation. The report must say whether that citation is inside the diff.

## Pre-PR loop

1. Finish the change on the working branch.
2. Ask the `code-review` agent to run the review. Do not score the change as the author.
3. Read `logs/review/latest.md` and the scores, evidence, diff markers, and findings in the review reply.
4. If the result is `REVIEW_FAIL`, fix every critical finding, every failed gate, every missing citation, every 5 whose citation is outside the diff, and every criterion below 4, then run the loop again.
5. Open or update the pull request only after `REVIEW_PASS`.
6. Put the last `code-review` agent run in the pull request description. This is required. The description must include every rubric score from that run, the cited evidence for every score, whether each citation is inside the diff, every critical finding or an explicit statement that there were none, and `REVIEW_PASS` or `REVIEW_FAIL`.

Do not merge from this loop.

## Related pages

- [Tests](tests.md)
- [Harness](harness.md)
- [Commit guardrails](commits.md)
- [Architecture](architecture.md)
