# Antrax documentation

This folder is the project wiki source. Every page is plain Markdown with relative links, so the same files can be read in the repo, copied to a GitHub wiki, or published as a static docs site without a rewrite.

Start here, then follow the page that matches the job.

## Index

| Page | What it covers |
| --- | --- |
| [Game concept](game-concept.md) | High-level idea for Antrax and what exists today |
| [Architecture](architecture.md) | Client, dedicated server, and shared protocol |
| [Two-player session](two-player-session.md) | Two clients on one dedicated server, unique ids, and a shared session view |
| [Session up to 3v3](session-up-to-3v3.md) | One session sized for up to six clients, short-handed even rosters, and no in-game bots |
| [Lobby](lobby.md) | Lobby slots, random server side assignment at match start, ready-up, even-side start, smaller-side late join, disconnect after start, and lobby disconnect removal |
| [Client lobby](client-lobby.md) | Windowed client join screen, join code, lobby view, ready toggle, and retry after a failure |
| [Match and round phases](match-and-round-phases.md) | Lobby, match start, live rounds, the 180-second timer, side swap, late join, first to 3, and return to lobby |
| [Isometric arena](isometric-arena.md) | Shared 40 by 24 meter map, role spawns, screen-relative WASD, mouse aim, the isometric semi-fixed camera, and reserved skill inputs |
| [Round objective](round-objective.md) | Bomb sites, pickup, throw, 3.2-second plant, 40-second secure, 10-second defuse, interrupts, and round-end order |
| [Combat, input, and death](combat-input-death.md) | Brakk, Vexa, and Oryn, character picks, basic attacks, hit detection, cover, death, and elimination |
| [Match HUD](match-hud.md) | Score, timer, round and match results, team identification, refused-action feedback, the waiting view, and window size |
| [Harness](harness.md) | How an agent builds, starts the server, runs the one-client, two-player, six-client, lobby, phase, arena, combat, bomb, match, client-lobby, and match-HUD checks, and finds logs |
| [Commit guardrails](commits.md) | Conventional Commits rule, hook install, and rejected examples |
| [Code review](code-review.md) | Static analysis, harness skip unless the diff touches server, client, harness scripts, or the project files those checks build, specification-task analysis skip, the matching CI skip from changed files, code rubric scored from the diff, pass bar, code-review agent loop, and required review results in the pull request description |
| [Publishing](publishing.md) | How to deploy these pages as a wiki later |

## Fast path for agents

Before running the harness, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

1. Install the commit hook: `./scripts/install-git-hooks.sh`
2. Run static analysis: `./scripts/analysis/run-analysis.sh`
3. Run every harness check once: `./scripts/harness/run-all-checks.sh`
4. Before opening or updating a pull request, have the `code-review` agent run the [code review](code-review.md) loop, proceed only on `REVIEW_PASS`, and put that last review run in the pull request description
5. Read logs in `logs/harness/` and `logs/analysis/`

The one-client check installs missing tools, builds the C# projects, starts the dedicated server, runs the Godot client headless, and fails if connect + join ack + ping/pong does not succeed. The session check keeps that path green, then proves two headless clients can join one server at once. The roster check keeps both of those paths green, then proves six headless clients can join one server at once. The lobby check keeps those paths green, then proves assignment, ready-up, clear ready, even-side start, odd-count stay, seventh-join refusal, smaller-side late join after match start, short-handed disconnect after match start, and lobby disconnect removal. The phase check keeps those paths green, then proves match start, the 180-second timer, protect win on timer expiry, intermission, side swap, first to 3, return to lobby, late-join wait, unique names, unused player ids, idle timeout, and short-handed continue after a live-round disconnect. The arena check keeps those paths green, then proves the shared map, role spawns, screen-relative WASD and mouse intent, wall and cover collision, the isometric semi-fixed camera, late-join wait on the map, spawn change after the swap, and short-handed continue after a post-start disconnect. The combat check keeps those paths green, then proves character picks, each basic attack, cover blocking, friendly fire off, death, and elimination. The bomb check keeps those paths green, then proves bomb pickup, throw, plant, defuse, interrupts, drops, and secure. The match check keeps those paths green, then plays a full 1v1 match and a full 3v3 match from the lobby back to the lobby. The client lobby check keeps those paths green, then proves the join screen, lobby view, ready and unready, the join code, and retry after a failure. The match HUD check keeps those paths green, then proves round-end and match-end timing, score mapping, team colors, spectating, and refused-action feedback.

## Repo map

- `client/` — Godot 4 C# client
- `src/Antrax.Server/` — dedicated C# game server
- `src/Antrax.Protocol/` — shared C# match protocol
- `scripts/harness/` — agent commands
- `scripts/analysis/` — static analysis command
- `docs/` — this documentation
- `.githooks/commit-msg` — Conventional Commits enforcement
- `.cursor/skills/code-review/` — review skill
- `.cursor/agents/code-review.md` — review agent
- `.cursor/rules/pre-pr-review.mdc` — pre-PR review rule
