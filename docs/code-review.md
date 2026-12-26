# Code review

[Back to index](index.md)

This page is how an agent runs static analysis and the pre-PR review loop. It does not replace the harness.

Before running analysis or the harness, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Static analysis

From the repo root:

```bash
./scripts/analysis/run-analysis.sh
```

That command:

1. Installs the Conventional Commits hook
2. Installs the .NET 10 SDK and Godot 4.8 .NET if they are missing
3. Builds `Antrax.slnx` with the recommended .NET analyzers, code-style checks in the build, and warnings as errors
4. Runs `dotnet format Antrax.slnx --verify-no-changes`
5. Succeeds only if both steps succeed

A passing run prints `ANALYSIS_OK` and exits `0`. Logs go to `logs/analysis/analysis.log`.

The analyzer settings also live in `Directory.Build.props`, so a normal `dotnet build` of the client, server, or protocol uses the same recommended analyzers. `.editorconfig` is the format source for `dotnet format`.

No paid analysis service is used. The tools come with the .NET 10 SDK.

## Review skill, agent, and rule

| Piece | Path | Role |
| --- | --- | --- |
| Skill | `.cursor/skills/code-review/SKILL.md` | Runs the review and returns rubric scores |
| Agent | `.cursor/agents/code-review.md` | Delegated reviewer that follows that skill |
| Rule | `.cursor/rules/pre-pr-review.mdc` | Forces the loop before a pull request is opened or updated, and requires the last review results in the pull request description |

The skill is the source of the rubric and the pass bar. The agent must follow the skill. The rule tells every agent to run that loop, to withhold the pull request until the bar is met, and to put the last review run into the pull request description.

## Pass bar

A change may go to a pull request only when:

- There are no critical findings
- Every rubric criterion scores at least 4 out of 5

A score of 1 or 2, or any critical finding, is far from good enough and must be fixed before the pull request opens. A score of 3 also fails the bar. Repeat until the review prints `REVIEW_PASS`.

## Rubric

Each criterion is scored from 1 to 5:

| Id | Criterion |
| --- | --- |
| `correctness` | The change does what it claims |
| `static_analysis` | Analysis passes and C# stays consistent with the analyzers and `dotnet format` |
| `verification` | Harness checks still pass when needed, and the change can be proved |
| `security` | No secrets or unsafe trust beyond the current protocol |
| `docs` | Wiki-ready docs match the change, including the .NET 10 SDK prerequisite |
| `scope` | The change stays inside the requested task |
| `commits` | Conventional Commits hold, and the hook still rejects a bad message |

## Pre-PR loop

1. Finish the change on the working branch.
2. Run the `code-review` skill, or ask the `code-review` agent to run it.
3. Read `logs/review/latest.md` and the scores in the review reply.
4. If the result is `REVIEW_FAIL`, fix every critical finding and every criterion below 4, then run the loop again.
5. Open or update the pull request only after `REVIEW_PASS`.
6. Put the last agent review run in the pull request description. This is required. The description must include every rubric score from that run, every critical finding or an explicit statement that there were none, and `REVIEW_PASS` or `REVIEW_FAIL`.

Do not merge from this loop.

## Related pages

- [Harness](harness.md)
- [Commit guardrails](commits.md)
- [Architecture](architecture.md)
