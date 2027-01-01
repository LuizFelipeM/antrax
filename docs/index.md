# Antrax documentation

This folder is the project wiki source. Every page is plain Markdown with relative links, so the same files can be read in the repo, copied to a GitHub wiki, or published as a static docs site without a rewrite.

Start here, then follow the page that matches the job.

## Index

| Page | What it covers |
| --- | --- |
| [Game concept](game-concept.md) | High-level idea for Antrax and what exists today |
| [Architecture](architecture.md) | Client, dedicated server, shared protocol, live UDP RPC, transport boundary, and developer CLI |
| [Contract and seams](contract-and-seams.md) | Reserved protocol names, snapshot fields, playtest files, HUD slots, closed match pipelines, and the message handler table |
| [Snapshot sync](snapshot-sync.md) | Server-push snapshots, input that does not wait, interpolation, and the live UDP RPC transport |
| [Two-player session](two-player-session.md) | Two clients on one dedicated server, unique ids, and a shared session view |
| [Session up to 3v3](session-up-to-3v3.md) | One session sized for up to six clients, short-handed even rosters, and no in-game bots |
| [Lobby](lobby.md) | Lobby slots, random server side assignment at match start, ready-up, even-side start, smaller-side late join, match disconnect hold, and lobby disconnect removal |
| [Match reconnect](reconnect.md) | Reconnect token, reserved player id until match end, next-round resume, held cyber credits, and the 3-minute idle timeout |
| [Client lobby](client-lobby.md) | Windowed client join screen, join code, lobby view, ready toggle, and retry after a failure |
| [Godot RPC facade](godot-rpc-facade.md) | Godot node calls for Antrax UDP RPC, delivery modes, and sender peer id. The live client uses UDP RPC through `IGameClient` |
| [Packages](packages.md) | Windows and Linux client downloads, the Ubuntu server package, and how to build and run them |
| [Server Docker image](docker.md) | Ubuntu-based image for local and online server starts, with the join code passed in at start |
| [Match and round phases](match-and-round-phases.md) | Lobby, match start, live rounds, the 180-second timer, side swap, late join, first to 3, and return to lobby |
| [Isometric arena](isometric-arena.md) | Shared 64 by 42 meter Kiln map, role spawns, screen-relative WASD, mouse aim, the isometric semi-fixed camera, LMB and RMB basic attacks, and skill inputs |
| [Wall line of sight](wall-line-of-sight.md) | Sight from the local character or watched teammate, progressive body clip, camera wall fade, and bomb sight |
| [Wall face shading](wall-face-shading.md) | Different gray shades on wall faces so edges, corners, and joined walls read, with no edge lines and no wall texture |
| [Character models](character-models.md) | Quaternius bodies, aim facing, idle, walk, walk during a moving attack, death, the separate missing-clip fallback, and the 1.5 world scale |
| [Round objective](round-objective.md) | Bomb sites, pickup, throw, 3.2-second plant, 40-second secure, 10-second defuse, interrupts, bomb visibility, and round-end order |
| [Combat, input, and death](combat-input-death.md) | Brakk, Vexa, and Oryn, character picks, LMB and RMB basic attacks, hit detection, cover, death, and elimination |
| [Character skills](character-skills.md) | Settled RMB basic attacks, Q, E, SPACE, and F kits, passives, cover rules, and adjustable playtest numbers |
| [Economy and item store](economy-and-item-store.md) | Cyber credits, the buy phase, the shared catalog, item effects, and `playtest.json` |
| [Match HUD](match-hud.md) | Score, timer, round and match results, team identification, refused-action feedback, the waiting view, and window size |
| [Tests](tests.md) | Default unit and end-to-end tests, what they cover, and the explicit full-harness command |
| [Harness](harness.md) | How an agent builds, starts the server, runs the one-client, two-player, six-client, lobby, phase, arena, combat, bomb, match, client-lobby, and match-HUD checks, and finds logs |
| [Commit guardrails](commits.md) | Conventional Commits rule, hook install, and rejected examples |
| [Code review](code-review.md) | Static analysis, tests skip unless the diff touches server, client, tests, or the project files those checks build, specification-task analysis skip, the matching CI skip from changed files, 13 categories scored from the diff or marked N/A, overall score, pass bar of 4, code-review agent loop, and required review results in the pull request description |
| [Developer CLI](cli.md) | One C# CLI for analysis, tests, harness, packages, Docker, and wiki export |
| [Publishing](publishing.md) | How to deploy these pages as a wiki later |

## Fast path for agents

Before running analysis or the tests, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to build the client. The default tests do not start Godot.

1. Install the commit hook: `dotnet run --project src/Antrax.Cli -- install-git-hooks`
2. Run static analysis: `dotnet run --project src/Antrax.Cli -- analysis`
3. Run the unit and end-to-end tests: `dotnet run --project src/Antrax.Cli -- tests`
4. Before opening or updating a pull request, have the `code-review` agent run the [code review](code-review.md) loop, proceed only on `REVIEW_PASS`, and put that last review run in the pull request description
5. Read logs in `logs/tests/` and `logs/analysis/`

The unit tests cover session, roster, lobby, phases, arena, combat, RMB basic-attack stats, bomb, bomb visibility, wall line of sight, wall face shading, match, reconnect, client lobby, a saved fingerprint after a server restart, a matching build id that still refuses a changed fingerprint, a build-id mismatch that re-pins the server, a legacy saved fingerprint with no build id that is cleared and pinned again, match HUD, the centered skill-bar icon row, overhead health after a partial hit, and skill-bar icon lookup, character standing pose and Brakk shield-guard offsets, contract seams, snapshot interpolation, and UDP RPC codec rules without starting Godot. The end-to-end tests start the dedicated server on UDP and cover join, ping, ready-up, the first live round, a refused client-set position, a pushed snapshot without a poll, a standing Brakk whose aim changes while position stays, a join code, fingerprint pin, a restart that keeps the saved fingerprint, a later fingerprint change, a matching build id that still refuses that change, a build-id mismatch that clears the saved fingerprint, a legacy saved fingerprint with no build id that is cleared and pinned again, unused player ids after a lobby disconnect, match reconnect with `reconnectToken`, a reserved slot that a late join cannot take, the 3-minute idle timeout, version mismatch, a dropped snapshot that does not stall an attack, Filed Edge raising RMB Steady Shot damage, and protect hiding and revealing the bomb. Run `dotnet run --project src/Antrax.Cli -- all-checks` only when someone explicitly asks for the full harness.

## Repo map

- `client/` — Godot 4 C# client
- `src/Antrax.Server/` — dedicated C# game server
- `src/Antrax.Protocol/` — shared C# match protocol
- `src/Antrax.Rpc/` — shared UDP RPC codec, auth, encryption, and adapters
- `src/Antrax.Cli/` — developer CLI for analysis, tests, harness, packages, Docker, and wiki export
- `tests/` — unit and end-to-end tests
- `Dockerfile` — Ubuntu-based server image
- `docs/` — this documentation
- `.githooks/commit-msg` — Conventional Commits enforcement
- `.cursor/skills/code-review/` — review skill
- `.cursor/agents/code-review.md` — review agent
- `.cursor/rules/pre-pr-review.mdc` — pre-PR review rule
