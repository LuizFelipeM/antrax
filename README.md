# Antrax

Godot 4 multiplayer game with a dedicated C# server.

Documentation entry point: [docs/index.md](docs/index.md)

## Prerequisites

Before running the harness, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Agent quick start

```bash
./scripts/install-git-hooks.sh
./scripts/analysis/run-analysis.sh
./scripts/harness/run-check.sh
```

`run-check.sh` builds the server and client, runs one headless connect + join ack + ping/pong round-trip, and exits non-zero if that loop fails.

```bash
./scripts/harness/run-session-check.sh
```

`run-session-check.sh` keeps that one-client check green, then runs two headless clients against one dedicated server. Logs land in `logs/harness/`.

```bash
./scripts/harness/run-roster-check.sh
```

`run-roster-check.sh` keeps the one-client and two-player checks green, then runs six headless clients against one dedicated server.

```bash
./scripts/harness/run-lobby-check.sh
```

`run-lobby-check.sh` keeps those checks green, then proves lobby assignment, ready-up, clear ready, even-side start, odd-count stay, seventh-join refusal, smaller-side late join after match start, short-handed disconnect after match start, and lobby disconnect removal.

```bash
./scripts/harness/run-phase-check.sh
```

`run-phase-check.sh` keeps those checks green, then proves match start, the 180-second timer, protect win on timer expiry, intermission, side swap, first to 3, return to lobby, late-join wait, unique names, unused player ids, idle timeout, and short-handed continue after a live-round disconnect.

```bash
./scripts/harness/run-arena-check.sh
```

`run-arena-check.sh` keeps those checks green, then proves the shared map, role spawns, screen-relative WASD and mouse intent, wall and cover collision, the isometric semi-fixed camera, late-join wait on the map, spawn change after the swap, and short-handed continue after a post-start disconnect.

```bash
./scripts/harness/run-combat-check.sh
```

`run-combat-check.sh` keeps those checks green, then proves character picks, each basic attack, cover blocking, friendly fire off, death, and elimination.

```bash
./scripts/harness/run-bomb-check.sh
```

`run-bomb-check.sh` keeps those checks green, then proves bomb pickup, throw, plant, defuse, interrupts, drops, and secure.

```bash
./scripts/harness/run-match-check.sh
```

`run-match-check.sh` keeps those checks green, then plays a full 1v1 match and a full 3v3 match from the lobby back to the lobby.

```bash
./scripts/harness/run-client-lobby-check.sh
```

`run-client-lobby-check.sh` keeps those checks green, then proves the join screen, lobby view, ready and unready, the join code, and retry after a failure.

```bash
./scripts/harness/run-match-hud-check.sh
```

`run-match-hud-check.sh` keeps those checks green, then proves the match HUD.

```bash
./scripts/harness/run-all-checks.sh
```

`run-all-checks.sh` runs every check above once. CI and the code-review harness gate use this command only when the diff touches `src/`, `client/`, `scripts/harness/`, `Antrax.slnx`, `Directory.Build.props`, or `global.json`. Every other change skips the harness, including workflow files, review rules, and documentation. A classifier failure still runs the harness. CI skips analysis only when the diff changes no code file. Conventional Commits still run. The phase, arena, combat, bomb, match, client-lobby, and match-HUD checks use a test-only clock speedup that production never uses.

Before opening or updating a pull request, have the `code-review` agent run the review loop in [docs/code-review.md](docs/code-review.md) and put the last review run results in the pull request description.

Details: [docs/harness.md](docs/harness.md), [docs/code-review.md](docs/code-review.md), and [docs/commits.md](docs/commits.md).
