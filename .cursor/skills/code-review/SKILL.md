---
name: code-review
description: Reviews an Antrax change before a pull request is opened or updated. The code-review agent runs the gates, scores 13 categories from 1 to 5 or N/A against the diff, cites only changed evidence for a 5, and reports whether the pass bar is met. Use when preparing a PR, updating a PR, or when asked to review the current change.
---

# Code review

Only the `code-review` agent may run this skill and score the change. The author of the change must not score their own work.

The `code-review` agent is pinned to Composer 2.5 standard (`composer-2.5[fast=false]`). Do not launch it with a model override. If the reviewer runs on any other model, the run is invalid. It must not score the change and must not count as the last review for a pull request.

Review the diff against the pull request base, usually `origin/master`. Every score is about that diff. Score from the diff plus just enough surrounding context in the files the diff touches. Read a named spec or contract page when the task cites it. Leave unrelated unchanged files out of scoring. Do not open or update a pull request from this skill.

The last run of this skill is the review whose results must be copied into the pull request description. That copy is required.

This agent is a leaf. Score the change yourself. Do not delegate scoring. Do not fetch the network. Do not consult a ticket tracker as part of scoring. Never invent a file path or line number that you did not inspect.

## Pass bar

The change may proceed to a pull request only when all of these are true:

- Every gate is `PASS`: analysis, tests, docs, scope, and commits
- There are no critical findings
- Every applicable scored category is at least 4 out of 5
- N/A is allowed only where this skill allows it, and N/A does not fail the pass bar
- Every numeric score has the required citation
- Every score of 5 cites only evidence that is inside the diff, or uses the written docs-only meaning of 5 for `logic_edge_cases`

A skipped analysis gate or a skipped tests gate counts as `PASS` only when the skip rule below allows that skip. A missing run that the skip rule does not allow is `FAIL`.

Do not run `dotnet run --project src/Antrax.Cli -- all-checks` or the individual harness checks during review unless the task prompt explicitly asks for the full harness.

A score of 1 or 2, or any critical finding, is far from good enough and must be fixed before the pull request opens. A score of 3 also fails the bar. A missing citation caps that category at 4 and fails the pass bar. A 5 that cites unchanged code, or a check that was already green on the base branch, is invalid. Record that category as at most 4 and print `REVIEW_FAIL`. Repeat the review after fixes until the bar is met.

The overall score is the rounded average of the numeric scores. Show that average in the report. Pass or fail still follows this pass bar. A high average cannot hide any applicable category below 4.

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

These gates are pass or fail. Score the 13 categories from 1 to 5 or N/A. A green gate does not earn a category score of 5.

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

Score the change against `git diff <base>...HEAD`. Read surrounding context in a touched file when that context is needed to judge the changed lines. A cited file and line earns a 5 only when that line is added or edited in the diff. A cited check earns a 5 only when the diff adds or changes that check, and the new or changed check would fail if the bug in this diff existed.

Citing unchanged code cannot earn a 5. Citing a check that was already green on the base branch cannot earn a 5. Those citations may support a gate result. They may also support a score of 4 or lower when the report says the line or check is unchanged.

If the diff has no code for a category, the evidence must say `no code in this diff for this criterion` and cite the diff that shows it. The same evidence may say category in place of criterion. That category cannot score 5 unless the written meaning of 5 for that category allows a docs-only diff. Only `logic_edge_cases` allows that docs-only 5, under the conditions written for that category.

A later docs-only commit does not skip inspection of code that is still in the pull request diff against the base.

Cite inspected evidence as `path/to/file.ext:LINE` with a path relative to the repo root. Never invent a citation.

## Score meanings

Use these meanings for every numeric score:

- 1: Critical issues. Blocks merge.
- 2: Significant concerns. Should fix before merge.
- 3: Acceptable. Minor improvements possible. A 3 still fails the Antrax pass bar.
- 4: Good. Solid work, with small polish opportunities.
- 5: Exceptional. Exemplary, and only with in-diff evidence or the written docs-only 5 for `logic_edge_cases`.

A 4 remains the ceiling when the diff has no code for that category and the evidence says `no code in this diff for this criterion`, except where `logic_edge_cases` allows a docs-only 5.

## N/A

Mark a category `N/A` only when that category cannot apply to this diff. Write a one-sentence reason. If the category could apply, score it.

`test_coverage` is never `N/A`. Always score Test Coverage & Testability from the diff. Do not skip it because the tests gate was skipped, and do not leave it blank for a later audit.

A backend or docs diff that touches no client UI, HUD, lobby screen, input, or player-visible string marks `accessibility_i18n` as `N/A`.

A diff that adds no dependency marks `dependencies` as `N/A` unless the diff changes how existing dependencies are used in a way that category covers. Prefer scoring when the diff touches project files or package references.

If the diff touches no player data, logs, join code, or secrets, `privacy` may be `N/A` with a one-sentence reason. A secret or join code in the diff is never `N/A` and is a critical finding.

`N/A` is excluded from the overall average. `N/A` does not fail the pass bar.

## Code rubric

Score each category with an integer from 1 to 5, or `N/A` when this skill allows it. `correctness` is not a category. A vague claim that the change does what it says is not a score.

| Id | Category | What to inspect in an Antrax diff |
| --- | --- | --- |
| `logic_edge_cases` | Logic & Edge Cases | Claimed contract, named cases, null states, off-by-one, invariants on failure, match, round, bomb, and lobby rules beyond the happy path. Absorbs the former `behavior` criterion. |
| `security` | Security | Client-supplied ids, counts, names, and other protocol input; join-code logging; secrets; identity takeover; session-state injection. Absorbs the former `trust_boundary` criterion. Use OWASP ideas only where they fit a Godot client and TCP JSON protocol. |
| `clarity` | Code Clarity & Maintainability | Names that match Antrax language, focused functions, comments that explain why, and a clean split across client, server, and protocol. |
| `performance` | Performance & Scalability | Work on the simulation tick or message path, blocking the game loop, unbounded allocations in hot paths, and bounds as the session grows toward the current six-client cap. |
| `test_coverage` | Test Coverage & Testability | Checks the diff adds or changes that would fail if the bug existed. Absorbs the former `failing_test` criterion. Always scored. |
| `error_handling` | Error Handling & Resilience | Bad input, disconnects, parse failures, unknown or out-of-order protocol messages. Absorbs the former `error_paths` criterion. |
| `dependencies` | Dependencies & Third-Party Libraries | New NuGet, Godot, or tool dependencies: justification, pinning where the repo already pins, and license fit. |
| `architecture` | Architecture & Design Patterns | Godot client, dedicated C# server, shared `src/Antrax.Protocol`, and developer CLI. Server stays authoritative. Clients send intent. |
| `concurrency` | Concurrency & Thread Safety | Shared session, lobby, match, arena, combat, and bomb state across join, leave, disconnect, late join, and concurrent clients. Absorbs the former `state_concurrency` criterion. |
| `accessibility_i18n` | Accessibility & Internationalization | Client UI, HUD, lobby screen, input, and player-visible strings, scored only when the diff touches those. |
| `privacy` | Compliance & Data Privacy | Display names, player ids, join codes, and connection logs. In-game cash is game state. |
| `duplication` | Code Duplication | Copied logic that should be shared, and premature abstraction. |
| `observability` | Observability & Debuggability | Structured logs useful for diagnosing a session, with appropriate levels, and quiet hot paths. |

### `logic_edge_cases`

Inspect whether the changed code meets the claimed contract, including the cases the spec or task names. Look at null or missing states, off-by-one bounds, invariants preserved on failure, and match, round, bomb, and lobby rules beyond the happy path.

When a diff touches in-game cash, store purchases, or saved cash, score the game-rule correctness here.

- 5: Cited lines inside the diff show the changed code meets the claimed contract, including the cases the spec or task names. A docs-only 5 is allowed only when the claim is the changed document or review rule itself, the citation is a changed line in that diff, and the evidence also says `no code in this diff for this criterion`.
- 4: The changed main path is right, or the diff has no logic or edge-case code and the evidence says so. One named edge is unproven, or a docs-only diff does not meet the docs-only 5.
- 3: The changed behavior can be argued only by reading. No changed check covers the claimed contract.
- 2: The claimed behavior is missing from the diff, or the diff contradicts it.
- 1: The diff does different or wrong behavior.

### `security`

Inspect whether the changed code trusts client-supplied ids, counts, names, or other protocol input beyond the current contract. The join code must stay out of logs. The diff must contain no secrets. Injection or desync of another player's session, identity takeover, or session-state injection is critical.

When a diff touches in-game cash, store purchases, or saved cash, score cheating and trust here.

- 5: Cited lines inside the diff do not trust client-supplied ids, counts, names, or other protocol input beyond the current contract, keep the join code out of logs, and add no secret. A docs-only diff cannot score 5.
- 4: One unchecked input in the diff is named and the impact is low, or the diff has no protocol trust-boundary code and the evidence says `no code in this diff for this criterion`.
- 3: Validation in the diff exists and is incomplete.
- 2: Changed client handling can change another player's session view.
- 1: Changed client handling can take over identity or inject session state.

### `clarity`

Inspect names against Antrax language: conquer, protect, plant, defuse, sides, and player ids. Functions stay focused. Comments explain why when needed. Client, server, and protocol keep their own responsibilities.

- 5: Cited lines inside the diff use Antrax names, keep functions focused, and keep client, server, and protocol responsibilities separate. A docs-only diff cannot score 5.
- 4: The changed names and structure are clear, or the diff has no code for this category and the evidence says `no code in this diff for this criterion`. One named polish item may remain if the citation names it.
- 3: The changed code works, and a reader must reconstruct intent from scattered names or mixed responsibilities.
- 2: Changed names or structure hide the match rule, the protocol field, or the owner of the state.
- 1: The changed code is unreadable, or it leaks client, server, or protocol concerns across that split.

### `performance`

Inspect work on the simulation tick or message path. Look for growth that scales badly, blocking the game loop, unbounded allocations in hot paths, or missing bounds as the session grows toward the current six-client cap. This project has no web pagination or cache layer to demand.

- 5: Cited lines inside the diff keep tick and message work bounded for the current six-client session, and they keep the game loop free of new blocking work. A docs-only diff cannot score 5.
- 4: The changed path stays within the current session cap, or the diff has no tick, message-path, or allocation code and the evidence says `no code in this diff for this criterion`. One named cost may remain if the citation names it.
- 3: The changed path works at the current size, and growth toward six clients is unexamined.
- 2: The changed tick or message path allocates without bound, or it blocks the game loop under the current session cap.
- 1: The changed path cannot keep up with the current session, or it stalls the dedicated server or the Godot client.

### `test_coverage`

Always score this category from the diff. Never mark it `N/A`. Never skip it because tests were skipped or because a later audit might replace the section. Keep the detailed findings for this category in a clearly delimited `## Test Coverage & Testability` block.

- 5: A check added or changed in the diff would fail if the bug in this diff existed, and the report names that check and its output. A check that was already green on the base branch cannot earn this 5. A docs-only diff cannot score 5.
- 4: The existing unit and end-to-end tests stay green, and the report cites the gap between those unchanged tests and the claimed contract. This is the highest score when the diff adds no check that would fail for the bug. When the tests gate was skipped because the diff touches no test path, this 4 is allowed when the report cites that skip and the gap between the unrun tests and the claimed contract.
- 3: A check is green, and it does not exercise the claimed behavior of the diff.
- 2: No check covers the claimed behavior of the diff.
- 1: A required check fails, or the claim cannot be tested.

### `error_handling`

Inspect bad input, disconnects, parse failures, and unknown or out-of-order protocol messages. The changed path should reject, report, or end safely. Errors are surfaced without leaking secrets.

- 5: Cited lines inside the diff reject, report, or safely end on bad input, disconnects, parse failures, or unknown or out-of-order protocol messages that the changed code can hit, without leaking secrets. A docs-only diff cannot score 5.
- 4: The changed failures are handled, or the diff has no error-path code and the evidence says `no code in this diff for this criterion`. One named gap may remain if the citation names that gap.
- 3: Changed failures are logged or ignored, and the contract for those failures is unclear.
- 2: A changed failure path crashes, hangs, or reports success.
- 1: The changed code can fail and has no failure handling.

### `dependencies`

Inspect new NuGet, Godot, or tool dependencies. They need a reason, a pin where the repo already pins, and a license that fits this repo. Score this category when the diff touches project files or package references.

- 5: Cited lines inside the diff add or change a dependency with a stated reason, a pin that matches how this repo already pins, and a compatible license. A docs-only diff cannot score 5.
- 4: The changed dependency is justified and compatible, or the diff changes dependency usage without a new package and the evidence cites that usage. One named pin or license note may remain if the citation names it.
- 3: A new or changed dependency works, and the reason, pin, or license is only partly recorded.
- 2: The diff adds an unpinned, unused, or license-unclear dependency that the build now requires.
- 1: The diff adds a dependency that breaks the build, pulls a secret, or cannot be used under this repo's license.

Mark `N/A` when the diff adds or changes no dependency and does not change dependency usage.

### `architecture`

Inspect the existing split: Godot client, dedicated C# server, shared `src/Antrax.Protocol`, and developer CLI. The server stays authoritative. Clients send intent. Domain and match rules stay off the client. Coupling stays inside that split.

- 5: Cited lines inside the diff keep the server authoritative, keep clients sending intent, and keep domain and match rules off the client. A docs-only diff cannot score 5.
- 4: The changed design follows the existing split, or the diff has no architecture code and the evidence says `no code in this diff for this criterion`. One named coupling may remain if the citation names it.
- 3: The changed code works, and a responsibility sits on the wrong side of the client, server, or protocol split.
- 2: The diff moves a domain or match rule into the client, or it lets a client write authoritative state.
- 1: The diff breaks the dedicated-server authority, or it collapses the client, server, and protocol split.

### `concurrency`

Inspect shared session, lobby, match, arena, combat, and bomb state across join, leave, disconnect, late join, and concurrent clients. Name and bound a race or stale-state risk.

- 5: Cited lines inside the diff keep shared session state consistent across join, leave, disconnect, late join, and concurrent clients that the change can affect. A docs-only diff cannot score 5.
- 4: One race or stale-state risk in the diff is named and bounded, or the diff has no state or concurrency code and the evidence says `no code in this diff for this criterion`.
- 3: The diff updates shared state in more than one place, and no invariant in the diff is cited.
- 2: A changed disconnect or second-client path can desync the session.
- 1: The diff makes session state wrong for the claimed roster.

### `accessibility_i18n`

Score this category only when the diff touches client UI, HUD, lobby screen, input, or player-visible strings. Check keyboard and gamepad-portable controls where the project already requires them, readable contrast for team colors, and strings that the HUD spec says are player-visible.

- 5: Cited lines inside the diff keep required keyboard and gamepad-portable controls, readable team-color contrast, and the player-visible strings the HUD spec names. A docs-only diff cannot score 5.
- 4: The changed UI, input, or player-visible string is usable, or the diff touches UI and one named polish item remains with a citation. When the diff touches no UI, input, or player-visible string, mark `N/A` with a one-sentence reason.
- 3: The changed UI or string is present, and a required control, contrast, or player-visible string is only partly met.
- 2: The changed UI drops a required control, hides a player-visible string the HUD spec names, or makes team colors unreadable.
- 1: The changed UI or input cannot be used with the project's required controls, or it shows the wrong player-visible state.

### `privacy`

Inspect display names, player ids, join codes, and connection logs. Sensitive values stay out of logs. This game has no payment data, legal identity documents, or real-money ledger. The planned in-game cash economy is game state. When a diff touches in-game cash, store purchases, or saved cash, score game-rule correctness under `logic_edge_cases` and cheating or trust under `security`. Use `privacy` only for player data and secrets.

- 5: Cited lines inside the diff keep display names, player ids, join codes, and connection logs free of leaked secrets, and they log only what a session diagnosis needs. A docs-only diff cannot score 5.
- 4: The changed player data or logs stay within the current contract, or the diff has player data or logs and one named low-impact gap remains with a citation. When the diff touches no player data, logs, join code, or secrets, mark `N/A` with a one-sentence reason.
- 3: The changed logs or player fields work, and a sensitive value is only partly redacted.
- 2: The diff logs a join code, a secret, or another player's private session field.
- 1: The diff exposes a secret or join code, or it lets one client read another player's private session data.

A secret or join code in the diff is never `N/A` and is a critical finding.

### `duplication`

Inspect copied logic that should be shared, and also premature abstraction. Duplication can be the better call when a shared helper would be the wrong abstraction. Say so when that is the case.

- 5: Cited lines inside the diff share logic that already has one owner, and they leave a copy in place when sharing would be the wrong abstraction. A docs-only diff cannot score 5.
- 4: The changed code avoids a harmful copy, or the diff has no duplication or abstraction change and the evidence says `no code in this diff for this criterion`. One named copy may remain if the citation names it.
- 3: The diff copies a rule that already lives in one place, and the copy is small enough to follow.
- 2: The diff copies a match, protocol, or session rule that can now drift from its owner.
- 1: The diff copies a rule and then changes one copy, so the two paths disagree.

### `observability`

Inspect structured logs useful for diagnosing a session, with appropriate levels, and no noisy logs on hot paths. This repo has no production tracing stack to require.

- 5: Cited lines inside the diff add or keep session logs that name the event, the player id when needed, and a level that stays quiet on the tick and message path. A docs-only diff cannot score 5.
- 4: The changed logs are enough to diagnose the changed session path, or the diff has no logging code and the evidence says `no code in this diff for this criterion`. One named gap may remain if the citation names it.
- 3: The changed path logs, and the message or level makes a session hard to follow.
- 2: The changed failure or session path is silent, or a hot path now logs on every tick or message.
- 1: The changed logs hide a failure, leak a secret, or flood the session log so diagnosis is impossible.

## Measurement

Score from the diff plus just enough surrounding context in touched files.

For every category scoring below 5 and not `N/A`, write a one-to-two sentence justification, cite `path:line` from the inspected revision with a repo-relative path, and propose one concrete suggestion per finding.

Compute the overall score as the rounded average of numeric scores. Exclude `N/A`. Show the average. Round half away from zero to the nearest integer. Pass or fail still follows the Antrax pass bar.

List strengths separately from critical issues.

## Citation rule

Every score from 1 to 5 must include a citation. A missing citation caps that category at 4 and fails the pass bar. An `N/A` mark needs its one-sentence reason and does not need a numeric citation.

A score of 5 must cite a file and line that the diff adds or edits, a check output from a check the diff adds or changes, or the docs-only statement allowed by `logic_edge_cases`. Any other citation cannot earn a 5.

For every citation, the report must say `in_diff: yes` or `in_diff: no`. A 5 with `in_diff: no`, other than an allowed docs-only 5 for `logic_edge_cases`, is invalid.

## Critical findings

Critical findings include: a failed gate, a secret in the diff, a join code leaked in the diff, a change that implements the wrong slice, a docs claim that is false, client input that can take over another player's identity or session state, a change that can corrupt match or session state, a production-breaking failure even if some other category scored higher, any category scored 1 or 2, a missing citation on any numeric score, or a 5 whose citation is outside the diff and is not an allowed docs-only 5. Skipping analysis or the tests when the skip rule does not allow that skip is a failed gate. Running the full harness when the task did not explicitly ask for it is a failed tests gate.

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

6. Score only that change. Read surrounding context in touched files when needed. Unchanged files cannot be the evidence for a 5. Still inspect docs, scope, and commits when the tests are skipped or the task is a specification task.
7. Mark each gate `PASS` or `FAIL`. Score every category from 1 to 5, or `N/A` when this skill allows it. Always score `test_coverage`. Cite evidence for every numeric score, and mark each citation `in_diff: yes` or `in_diff: no`. For every category below 5 and not `N/A`, write the justification and one concrete suggestion. Compute the overall score. List strengths. List each finding with severity `critical`, `far`, or `note`.
8. Write the result to `logs/review/latest.md` using the report shape below.
9. Print `REVIEW_PASS` only when the pass bar is met. Otherwise print `REVIEW_FAIL`.
10. Return the full report. The agent that later opens or updates the pull request must paste that last report into the pull request description. The pasted block must include every category score or `N/A`, the cited evidence, whether each citation is inside the diff, the overall score, every critical finding or an explicit statement that there were none, and `REVIEW_PASS` or `REVIEW_FAIL`.

## Report shape

```markdown
# Code review

reviewer: code-review agent
base: origin/master
head: <commit sha>
task_kind: implementation or specification
diff_files: <files changed against the base>
overall_score: <rounded average of numeric scores> (N/A excluded)

## Gates

| Gate | Result |
| --- | --- |
| analysis | PASS, FAIL, or PASS (skipped: specification task, diff changes no code) |
| tests | PASS, FAIL, or PASS (skipped: diff touches no test path) |
| docs | PASS or FAIL |
| scope | PASS or FAIL |
| commits | PASS or FAIL |

## Scores

| Category | Score | Evidence | In diff |
| --- | --- | --- | --- |
| logic_edge_cases | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| security | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| clarity | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| performance | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| test_coverage | N | file:line, check output, or no code in this diff for this criterion | yes or no |
| error_handling | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| dependencies | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| architecture | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| concurrency | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| accessibility_i18n | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| privacy | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| duplication | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |
| observability | N or N/A | file:line, check output, no code in this diff for this criterion, or N/A reason | yes or no |

overall: <same rounded average>

## Detailed findings

### logic_edge_cases
- score, justification, citation, and one suggestion when below 5

### security
- score, justification, citation, and one suggestion when below 5

### clarity
- score, justification, citation, and one suggestion when below 5

### performance
- score, justification, citation, and one suggestion when below 5

## Test Coverage & Testability

- score for `test_coverage`, the named check and output when scoring 5, or the cited gap when scoring 4 or lower

### error_handling
- score, justification, citation, and one suggestion when below 5

### dependencies
- score or N/A, justification, citation, and one suggestion when below 5

### architecture
- score, justification, citation, and one suggestion when below 5

### concurrency
- score, justification, citation, and one suggestion when below 5

### accessibility_i18n
- score or N/A, justification, citation, and one suggestion when below 5

### privacy
- score or N/A, justification, citation, and one suggestion when below 5

### duplication
- score, justification, citation, and one suggestion when below 5

### observability
- score, justification, citation, and one suggestion when below 5

## Strengths

- strength, with a citation when one was inspected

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

The author fixes every critical finding and every category scored 1 or 2. The author also fixes any category scored 3, any failed gate, any missing citation, and any 5 whose citation is outside the diff. Then the `code-review` agent runs this skill again. The author does not rescore the change. Do not open or update the pull request until the new run prints `REVIEW_PASS`.

After `REVIEW_PASS`, the pull request description must include the last run: every category score or `N/A`, the cited evidence, whether each citation is inside the diff, the overall score, the critical findings or `None.`, and `REVIEW_PASS`. A description that leaves those results out does not meet the rule.
