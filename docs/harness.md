# Harness

[Back to index](index.md)

The harness lets an agent build, run, and test the client-server loop with no editor and no human at the machine.

## Prerequisites

Before running the harness, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

`./scripts/harness/ensure-tools.sh` can install missing tools on this Linux path. That helper still needs the SDK, not only a runtime.

Static analysis for the C# projects is a separate command: `./scripts/analysis/run-analysis.sh`. See [Code review](code-review.md).

## All checks

The code-review harness gate and CI run every check once only when the diff touches `src/`, `client/`, `scripts/harness/`, `Antrax.slnx`, `Directory.Build.props`, or `global.json`. `src/` is the server and protocol, including `src/Antrax.Server/Antrax.Server.csproj` and `src/Antrax.Protocol/Antrax.Protocol.csproj`. `client/` is the Godot client, including `client/Antrax.Client.csproj` and `client/Antrax.Client.sln`. Analysis builds `Antrax.slnx`. The harness builds those three project files. `Directory.Build.props` and `global.json` are the shared build files those checks use. Every other change skips this suite, including workflow files, review rules, and documentation. A classifier failure still runs the harness. CI still skips analysis only when the diff changes no code file. Conventional Commits still run. When CI or the review does run the harness, it uses:

```bash
./scripts/harness/run-all-checks.sh
```

That command runs `./scripts/harness/run-match-hud-check.sh` once. Each check in the chain runs the check before it, so the one-client, two-player, six-client, lobby, phase, arena, combat, bomb, match, client-lobby, and match-HUD checks each run one time. The command then requires every check's success line and prints `HARNESS_ALL_CHECKS_OK`.

## One command

From the repo root:

```bash
./scripts/harness/run-check.sh
```

That command:

1. Installs the Conventional Commits hook
2. Installs Godot 4.8 .NET and the .NET 10 SDK if they are missing
3. Builds the protocol, server, and client
4. Starts the dedicated server
5. Runs the Godot client headless
6. Succeeds only if the client connects, receives `join_ack`, and completes `ping`/`pong`
7. Stops the server

A passing run prints `HARNESS_CHECK_OK` and exits `0`. Any missed round-trip exits non-zero.

This command still covers one client. Keep it as the connectivity smoke check.

## Two-player session check

From the repo root:

```bash
./scripts/harness/run-session-check.sh
```

That command:

1. Runs `./scripts/harness/run-check.sh` and requires `HARNESS_CHECK_OK`
2. Starts one dedicated server
3. Launches two headless Godot clients at once, named `harness-client-a` and `harness-client-b`
4. Requires both `join_ack` messages to carry different `playerId` values
5. Requires each client to stay connected and complete ping/pong while the other remains joined
6. Requires each client to read the same `session_state` listing those two players
7. Disconnects client A and requires client B to stay connected, complete ping/pong, and read a session view that lists only client B
8. Stops the server

A passing run prints `HARNESS_SESSION_CHECK_OK` and exits `0`.

The one-client command remains:

```bash
./scripts/harness/run-check.sh
```

See [Two-player session](two-player-session.md) for the connectivity rules this check proves.

## Six-client roster check

From the repo root:

```bash
./scripts/harness/run-roster-check.sh
```

That command:

1. Runs `./scripts/harness/run-session-check.sh`, which runs the one-client check
2. Requires `HARNESS_CHECK_OK` and `HARNESS_SESSION_CHECK_OK`
3. Starts one dedicated server
4. Launches six headless Godot clients at once, named `harness-client-1` through `harness-client-6`
5. Requires all six `join_ack` messages to carry different `playerId` values
6. Requires each client to stay connected and complete ping/pong while the other five remain joined
7. Requires each client to read the same `session_state` listing those six players and no extra bot players
8. Disconnects client 1 and requires the other five to stay connected, complete ping/pong, and read a session view that lists only those five joined clients
9. Stops the server

A passing run prints `HARNESS_ROSTER_CHECK_OK` and exits `0`.

The one-client and two-player commands remain:

```bash
./scripts/harness/run-check.sh
./scripts/harness/run-session-check.sh
```

See [Session up to 3v3](session-up-to-3v3.md) for the connectivity rules this check proves. This roster check does not prove seventh-join refusal. The settled rule is that a seventh concurrent join is refused. The lobby check proves that refusal.

## Lobby check

From the repo root:

```bash
./scripts/harness/run-lobby-check.sh
```

That command:

1. Runs `./scripts/harness/run-roster-check.sh`, which runs the earlier checks
2. Requires `HARNESS_CHECK_OK` and `HARNESS_SESSION_CHECK_OK`
3. Requires `HARNESS_ROSTER_CHECK_OK`
4. Starts one dedicated server
5. Launches two headless Godot clients, proves sides stay unassigned, rejects a client-chosen side, proves ready-up and clear ready, then requires an even-side 1v1 start with server-assigned conquer and protect
6. Starts a new server, joins three clients, has them all ready, and requires them to stay in the lobby
7. Starts a new server, joins five clients, has them all ready, and requires them to stay in the lobby
8. Starts a new server, joins four clients, has them all ready, and requires an even-side 2v2 start
9. Starts a new server, joins six clients, has them all ready, and requires an even-side 3v3 start
10. Starts a new server, joins six clients, and requires a seventh join to be refused while those six stay in the lobby
11. Starts a new server, starts a 1v1 match, accepts four late joins that each fill the smaller side or either open side on a tie, requires the side counts to differ by at most one after each late join, requires the filled roster to be 3v3, and requires a seventh join after that start to be refused
12. Starts a new server, starts a 1v1 match, disconnects one player, and requires the remaining player to stay in the started match with the same side
13. Starts a new server, joins two clients, disconnects one, and requires the remaining client to stay in the lobby
14. Stops the server

A passing run prints `HARNESS_LOBBY_CHECK_OK` and exits `0`.

The earlier commands remain:

```bash
./scripts/harness/run-check.sh
./scripts/harness/run-session-check.sh
./scripts/harness/run-roster-check.sh
```

See [Lobby](lobby.md) for the lobby rules this check proves.

## Phase check

From the repo root:

```bash
./scripts/harness/run-phase-check.sh
```

That command:

1. Runs `./scripts/harness/run-lobby-check.sh` and requires `HARNESS_LOBBY_CHECK_OK`
2. Starts one dedicated server
3. Requires a duplicate display name to be refused, and requires a reconnect to receive a new player id
4. Starts a new server, joins one idle client, and requires the 2-minute idle timeout to close that connection
5. Starts a new server, starts a 1v1 match, waits until the first live round, disconnects one player, and requires the remaining player to stay in the match with the same side and win that round by elimination
6. Starts a new server, runs a 1v1 match through match start, live rounds, intermission, side swap after 2 rounds, first to 3, and return to lobby
7. During that match, requires match start to last 30 seconds, a live round timer near 180 seconds, protect to win round 1 on timer expiry, ready changes during match start and intermission, ready rejection during a live round, and a late join that cannot play until the next round
8. Stops the server

A passing run prints `HARNESS_PHASE_CHECK_OK` and exits `0`.

The earlier commands remain:

```bash
./scripts/harness/run-check.sh
./scripts/harness/run-session-check.sh
./scripts/harness/run-roster-check.sh
./scripts/harness/run-lobby-check.sh
```

See [Match and round phases](match-and-round-phases.md) for the phase rules this check proves. The phase check proves the timer end. The bomb is built.

## Arena check

From the repo root:

```bash
./scripts/harness/run-arena-check.sh
```

That command:

1. Runs `./scripts/harness/run-phase-check.sh` and requires `HARNESS_PHASE_CHECK_OK`
2. Runs a headless Godot client that proves the classic isometric camera, the semi-fixed follow, and a stable camera while a slightly off-center cursor is held
3. Starts one dedicated server, starts a 1v1 match, and requires both players to spawn on the shared map for the current role, move with screen-relative WASD so W moves up the screen, aim with the mouse, stop at cover and at the outer walls, and reject a client-set position
4. Starts a new server, starts a 1v1 match, late-joins a third client, requires that late join to stay off the map until the next round, then requires that player to spawn on the next round
5. Starts a new server, runs a 1v1 match through 2 rounds, and requires both players to spawn for the new role after the side swap
6. Starts a new server, starts a 1v1 match, disconnects one player, and requires the remaining player to stay on the map with the same side and win that round by elimination
7. Stops the server

A passing run prints `HARNESS_ARENA_CHECK_OK` and exits `0`.

The earlier commands remain:

```bash
./scripts/harness/run-check.sh
./scripts/harness/run-session-check.sh
./scripts/harness/run-roster-check.sh
./scripts/harness/run-lobby-check.sh
./scripts/harness/run-phase-check.sh
```

See [Isometric arena](isometric-arena.md) for the arena rules this check proves. The camera proof runs the Godot client headless and checks yaw 45 degrees, 30 degrees down, height 18 meters, character follow, mouse follow up to the edge-visibility limit for the whole body, and a still cursor that settles short of the edge. The bomb is built.

## Combat check

From the repo root:

```bash
./scripts/harness/run-combat-check.sh
```

That command:

1. Runs `./scripts/harness/run-arena-check.sh` and requires `HARNESS_ARENA_CHECK_OK`
2. Starts one dedicated server and one headless Godot client that opens four connections for a 2v2 match
3. Requires the server to reject unjoined and client-set combat state
4. Proves character picks, the duplicate refusal, the fallback and late-join assignments, and the reserved skill inputs
5. Measures each character's speed and proves range, cooldown, cover blocking, friendly fire off, and each attack's damage
6. Proves death, elimination, the next-round reset, and elimination of a side emptied by disconnects
7. Stops the server

A passing run prints `HARNESS_COMBAT_CHECK_OK` and exits `0`. See [Combat, input, and death](combat-input-death.md) for the rules this check proves.

## Bomb check

From the repo root:

```bash
./scripts/harness/run-bomb-check.sh
```

That command:

1. Runs `./scripts/harness/run-combat-check.sh` and requires `HARNESS_COMBAT_CHECK_OK`
2. Starts one dedicated server and one headless Godot client that opens four connections for a 2v2 match
3. Requires the server to reject unjoined and client-set bomb state
4. Proves the bomb spawn, the C and G inputs, pickup, throw range, handoff, the thrower's re-pickup lock, and cover stopping a throw
5. Proves plant and defuse interrupts, that damage does not interrupt, and a defuse win
6. Proves a drop on carrier death, a plant on site B, and elimination after a plant
7. Proves a drop on carrier disconnect and an interrupted defuse on defuser disconnect
8. Starts a second server with a 1v1 match and proves that a planted round outlasts the 180-second timer, that the secure wins for conquer, and that an unfinished plant loses to the timer
9. Stops the server

A passing run prints `HARNESS_BOMB_CHECK_OK` and exits `0`. See [Round objective](round-objective.md) for the rules this check proves.

## Match check

From the repo root:

```bash
./scripts/harness/run-match-check.sh
```

That command:

1. Runs `./scripts/harness/run-bomb-check.sh` and requires `HARNESS_BOMB_CHECK_OK`
2. Starts one dedicated server and one headless Godot client that opens two connections for a 1v1 match
3. Requires a clean lobby, rejects client-set match state, and starts an even match with character picks
4. Plays three rounds: a secure win on site A, an elimination win, and a defuse win on site B after the side swap
5. At each round start, requires every player to see the same phase, sides, and score, and to spawn for the current role at full health with the bomb on its spawn
6. After rounds 1 and 2, requires the expected winner, cause, and score, and refuses fighting during intermission
7. Requires the match to end 3-0 and return the same players to a cleared lobby, then starts a new match
8. Starts a second server and plays the same match as 3v3 with six connections, adding a bomb handoff, a round that continues until the last enemy dies, and a bomb dropped on carrier death
9. Stops the server

The check waits for each phase to change. Round end and match end can pass between two client reads, so the script also requires the final result in the server log. `MATCH_CHECK_SECONDS` records how long the two matches took.

A passing run prints `HARNESS_MATCH_CHECK_OK` and exits `0`. See [Match and round phases](match-and-round-phases.md) for the match rules this check proves.

## Client lobby check

From the repo root:

```bash
./scripts/harness/run-client-lobby-check.sh
```

That command:

1. Runs `./scripts/harness/run-match-check.sh` and requires `HARNESS_MATCH_CHECK_OK`
2. Requires a loopback server to refuse a join code shorter than 8 characters, and a server bound beyond loopback to refuse to start without a join code
3. Starts one loopback server without a join code and drives `ClientLobbySession` through join-screen validation, an unreachable server, the lobby roster and status lines, ready and unready, overlapping lobby refresh and ready, a full lobby, a taken name, and retry
4. Starts a scaled server and proves the switch from the lobby to the arena, a late join going straight to the arena, and the return to the lobby
5. Stops the server under a joined client and requires the lost-connection message, then retries
6. Starts a loopback server with a throwaway join code and proves a missing or wrong code is refused, the right code is accepted, and `joinCode` is refused on any other message
7. Stops the server

A passing run prints `HARNESS_CLIENT_LOBBY_CHECK_OK` and exits `0`. The existing checks clear any inherited `ANTRAX_JOIN_CODE`. See [Client lobby](client-lobby.md) for the rules this check proves.

## Match HUD check

From the repo root:

```bash
./scripts/harness/run-match-hud-check.sh
```

That command:

1. Runs `./scripts/harness/run-client-lobby-check.sh` and requires `HARNESS_CLIENT_LOBBY_CHECK_OK`
2. Starts one dedicated server and one headless Godot client that opens connections for a 2v2 match
3. Requires round end to last 5 seconds and match end to last 10 seconds on the server clock
4. Requires the player's team score to stay on the left across the side swap
5. Requires the round label and timer in each phase, including the secure countdown after a plant
6. Requires each round-end cause to show the right result, and match end to show the winner
7. Requires teammates and enemies to get the right colors, names, and facing
8. Requires a dead player and a late joiner to watch a living teammate and return to their own body at the next round
9. Requires a refused pick and a refused plant to show their reason, and `move` errors to show nothing
10. Stops the server

A passing run prints `HARNESS_MATCH_HUD_CHECK_OK` and exits `0`. See [Match HUD](match-hud.md) for the rules this check proves.

## Test-only clock

The phase, arena, combat, bomb, match, client-lobby, and match-HUD checks speed up the server clock in scenarios that wait through match phases or the idle timeout. Game timings stay the same in game seconds: match start is still 30, a live round 180, round end 5, intermission 30, match end 10, and the idle timeout 120.

| Variable | Effect | Harness default |
| --- | --- | --- |
| `ANTRAX_HARNESS_CLOCK_SCALE` | Speeds up the match phase clock and the plant, defuse, and secure timers | 10 |
| `ANTRAX_HARNESS_IDLE_SCALE` | Speeds up the idle timeout | 20 |

Only a Debug server build honors these variables. Without them the server runs in real time, and a Release build ignores them. A scaled server prints `HARNESS_CLOCK`. Arena movement and combat always run in real time, and the arena movement scenario uses the default real-time clock. The combat check uses a phase scale of 4, overridable with `ANTRAX_HARNESS_COMBAT_SCALE`. The bomb check uses 4 for its main match and 10 for its timer match, overridable with `ANTRAX_HARNESS_BOMB_SCALE` and `ANTRAX_HARNESS_BOMB_TIMER_SCALE`. The bomb throw runs in real time. The match check uses 6, overridable from 1 to 8 with `ANTRAX_HARNESS_MATCH_SCALE`. The client lobby check uses 10 for the return-to-lobby scenario, overridable with `ANTRAX_HARNESS_TEST_SCALE`. The match HUD check uses 10, overridable from 1 to 20 with `ANTRAX_HARNESS_HUD_SCALE`.

Override the defaults with `ANTRAX_HARNESS_TEST_SCALE` and `ANTRAX_HARNESS_TEST_IDLE_SCALE`. Set both to `1` to run in real time.

## Install tools only

```bash
./scripts/harness/ensure-tools.sh
```

Recorded versions used for the first harness:

- Godot `4.8.stable.mono.official`
- .NET SDK `10.0.116`

`ensure-tools.sh` puts Godot at `~/.local/opt/godot-4.8/` and links `~/.local/bin/godot`. Override the binary with the `GODOT` environment variable.

## Start the server

```bash
./scripts/harness/start-server.sh
```

The server listens on `127.0.0.1:17777` by default. It prints `SERVER_READY` when it is accepting connections.

Stop it with:

```bash
./scripts/harness/stop-server.sh
```

## Run the client check

Start the server first, then:

```bash
./scripts/harness/run-client.sh
```

The client runs as:

```bash
godot --headless --path client
```

It prints `HARNESS_OK` after a successful join ack and pong. `run-client.sh` fails if that marker is missing or Godot exits non-zero.

## Logs

Harness logs go to `logs/harness/`:

| File | Contents |
| --- | --- |
| `logs/harness/check.log` | Full `run-check.sh` output |
| `logs/harness/session-check.log` | Full `run-session-check.sh` output |
| `logs/harness/roster-check.log` | Full `run-roster-check.sh` output |
| `logs/harness/lobby-check.log` | Full `run-lobby-check.sh` output |
| `logs/harness/phase-check.log` | Full `run-phase-check.sh` output |
| `logs/harness/arena-check.log` | Full `run-arena-check.sh` output |
| `logs/harness/combat-check.log` | Full `run-combat-check.sh` output |
| `logs/harness/bomb-check.log` | Full `run-bomb-check.sh` output |
| `logs/harness/match-check.log` | Full `run-match-check.sh` output |
| `logs/harness/client-lobby-check.log` | Full `run-client-lobby-check.sh` output |
| `logs/harness/match-hud-check.log` | Full `run-match-hud-check.sh` output |
| `logs/harness/client-match-hud.log` | Headless Godot match HUD client |
| `logs/harness/server-match-hud.log` | Server log from the match HUD check |
| `logs/harness/server.log` | Dedicated server stdout/stderr |
| `logs/harness/client.log` | Headless Godot client stdout/stderr for the one-client check |
| `logs/harness/client-a.log` | Headless Godot client A for the two-player session check |
| `logs/harness/client-b.log` | Headless Godot client B for the two-player session check |
| `logs/harness/client-roster-1.log` … `client-roster-6.log` | Headless Godot clients for the six-client roster check |
| `logs/harness/client-lobby-a.log` | Headless Godot lobby client A for even-side start |
| `logs/harness/client-lobby-b.log` | Headless Godot lobby client B for even-side start |
| `logs/harness/client-lobby-odd-1.log` … `client-lobby-odd-3.log` | Headless Godot clients for the three-player stay |
| `logs/harness/client-lobby-odd5-1.log` … `client-lobby-odd5-5.log` | Headless Godot clients for the five-player stay |
| `logs/harness/client-lobby-quad-1.log` … `client-lobby-quad-4.log` | Headless Godot clients for the 2v2 start |
| `logs/harness/client-lobby-hex-1.log` … `client-lobby-hex-6.log` | Headless Godot clients for the 3v3 start |
| `logs/harness/client-lobby-cap-1.log` … `client-lobby-cap-7.log` | Headless Godot clients for the seventh-join refusal |
| `logs/harness/client-lobby-hold-a.log` | Headless Godot lobby client A that stays after a 1v1 start for the late-join check |
| `logs/harness/client-lobby-hold-b.log` | Headless Godot lobby client B that stays after a 1v1 start for the late-join check |
| `logs/harness/client-lobby-late-1.log` … `client-lobby-late-4.log` | Headless Godot clients that join after match start and fill the smaller side |
| `logs/harness/client-lobby-late-7.log` | Headless Godot client whose seventh join after match start is refused |
| `logs/harness/client-lobby-dropstart-a.log` | Headless Godot client that disconnects after match start |
| `logs/harness/client-lobby-dropstart-b.log` | Headless Godot client that stays in the short-handed started match |
| `logs/harness/client-lobby-drop-a.log` | Headless Godot lobby client that disconnects |
| `logs/harness/client-lobby-drop-b.log` | Headless Godot lobby client that stays after the disconnect |
| `logs/harness/client-phase-name-a.log` | Headless Godot client that holds a unique display name |
| `logs/harness/client-phase-name-b.log` | Headless Godot client whose duplicate name is refused |
| `logs/harness/client-phase-id-a.log` | Headless Godot client that proves player ids are not reused |
| `logs/harness/client-phase-idle-a.log` | Headless Godot client that proves the 2-minute idle timeout |
| `logs/harness/client-phase-drop-a.log` | Headless Godot client that disconnects during a live round |
| `logs/harness/client-phase-drop-b.log` | Headless Godot client that stays after a live-round disconnect |
| `logs/harness/client-phase-clock-a.log` | Headless Godot phase client A for the full match clock |
| `logs/harness/client-phase-clock-b.log` | Headless Godot phase client B for the full match clock |
| `logs/harness/client-phase-late-1.log` | Headless Godot client that joins during a live round and waits until the next round |
| `logs/harness/client-arena-camera.log` | Headless Godot client that proves the isometric semi-fixed camera |
| `logs/harness/client-arena-play-a.log` | Headless Godot arena client A for spawn, WASD, aim, cover, and walls |
| `logs/harness/client-arena-play-b.log` | Headless Godot arena client B for spawn, WASD, and aim |
| `logs/harness/client-arena-late-hold-a.log` | Headless Godot arena client A that stays after a 1v1 start for the late-join map check |
| `logs/harness/client-arena-late-hold-b.log` | Headless Godot arena client B that stays after a 1v1 start for the late-join map check |
| `logs/harness/client-arena-late-1.log` | Headless Godot client that joins during a live round and stays off the map until the next round |
| `logs/harness/client-arena-swap-a.log` | Headless Godot arena client A for spawn change after the side swap |
| `logs/harness/client-arena-swap-b.log` | Headless Godot arena client B for spawn change after the side swap |
| `logs/harness/client-arena-drop-a.log` | Headless Godot arena client that disconnects during a live round |
| `logs/harness/client-arena-drop-b.log` | Headless Godot arena client that stays after a live-round disconnect |
| `logs/harness/client-combat.log` | Headless Godot combat client |
| `logs/harness/server-combat.log` | Server log from the combat check |
| `logs/harness/client-bomb.log`, `logs/harness/client-bomb-timer.log` | Headless Godot bomb clients |
| `logs/harness/server-bomb.log`, `logs/harness/server-bomb-timer.log` | Server logs from the bomb check |
| `logs/harness/client-match-1v1.log`, `logs/harness/client-match-3v3.log` | Headless Godot match clients |
| `logs/harness/server-match-1v1.log`, `logs/harness/server-match-3v3.log` | Server logs from the match check |
| `logs/harness/server.pid` | Background server pid, if the server is running |

`logs/` is gitignored.

## Environment variables

| Variable | Default | Meaning |
| --- | --- | --- |
| `ANTRAX_HOST` | `127.0.0.1` | Server bind / client connect host |
| `ANTRAX_PORT` | `17777` | TCP port |
| `ANTRAX_LOG_DIR` | `logs/harness` | Log directory |
| `GODOT` | unset | Optional path to the Godot .NET binary |
| `ANTRAX_TOOLS_DIR` | `~/.local` | Where `ensure-tools.sh` installs Godot |
| `ANTRAX_CLIENT_NAME` | `harness-client` | Join name. The session check sets `harness-client-a` and `harness-client-b`. The roster check sets `harness-client-1` through `harness-client-6`. The lobby check sets names such as `harness-lobby-a` |
| `ANTRAX_JOIN_CODE` | unset | Server join code. Required when the server is bound beyond loopback. Existing harness checks clear an inherited value |
| `ANTRAX_HARNESS_MODE` | unset | Set to `session` for the two-player path, `roster` for the six-client path, `lobby` for the lobby path, `phase` for the phase path, `arena` for the arena path, `combat` for the combat path, `bomb` and `bomb-timer` for the bomb paths, `match-1v1` and `match-3v3` for the match paths, `client-lobby` for the client lobby path, or `match-hud` for the match HUD path |
| `ANTRAX_HARNESS_ROLE` | unset | `a` or `b` when `ANTRAX_HARNESS_MODE=session`; `1` through `6` when `ANTRAX_HARNESS_MODE=roster`; lobby roles such as `start-a`, `odd-1`, `odd5-1`, `quad-1`, `hex-1`, `cap-7`, `hold-a`, `late-1`, `late-7`, `dropstart-b`, or `drop-b` when `ANTRAX_HARNESS_MODE=lobby`; phase roles such as `clock-a`, `clock-b`, `late-1`, `name-a`, `name-b`, `id-a`, `idle-a`, `drop-a`, or `drop-b` when `ANTRAX_HARNESS_MODE=phase`; arena roles such as `play-a`, `play-b`, `camera`, `late-hold-a`, `late-hold-b`, `late-1`, `swap-a`, `swap-b`, `drop-a`, or `drop-b` when `ANTRAX_HARNESS_MODE=arena` |
| `ANTRAX_RENDEZVOUS_DIR` | unset | Directory the session, roster, or lobby clients use to wait for each other |

## Failure checks

The check fails if any of these happen:

- A .NET 10 SDK is missing. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100
- Godot .NET is missing, so the client cannot run
- Tools cannot be installed or found
- A C# project fails to build
- The server never prints `SERVER_READY`
- The client cannot connect
- `join_ack` is missing or not ok
- `pong` does not echo the ping id
- Client or server logs lack the success markers

The two-player session check also fails if:

- The one-client check does not print `HARNESS_CHECK_OK`
- Either session client fails to join, ping, or read `session_state`
- The two `join_ack` messages share a `playerId`
- The two session views do not list the same two players
- Client A disconnecting drops client B or blocks B's later ping/pong

The six-client roster check also fails if:

- The one-client check does not print `HARNESS_CHECK_OK`
- The two-player session check does not print `HARNESS_SESSION_CHECK_OK`
- Any of the six roster clients fails to join, ping, or read `session_state`
- The six `join_ack` messages do not carry six different `playerId` values
- The six session views do not list the same six joined players
- The session view lists a player that did not join, including a bot fill toward 3v3
- Client 1 disconnecting drops any remaining client or blocks that client's later ping/pong
- After that disconnect, a remaining client does not see a session view of exactly the five still-joined clients

The lobby check also fails if:

- The one-client check does not print `HARNESS_CHECK_OK`
- The two-player session check does not print `HARNESS_SESSION_CHECK_OK`
- The six-client roster check does not print `HARNESS_ROSTER_CHECK_OK`
- Sides are assigned before a match is about to start
- A client can choose a side
- Ready-up or clear ready does not update lobby state
- Two ready players do not start an even 1v1 with one conquer and one protect
- Four ready players do not start an even 2v2 with two conquer and two protect
- Six ready players do not start an even 3v3 with three conquer and three protect
- Three ready players start a match or leave the lobby
- Five ready players start a match or leave the lobby
- A seventh join succeeds, or the six joined players leave the lobby
- A join after match start is refused while fewer than six players are connected
- A late join after match start receives no side
- A late join leaves the side counts differing by more than one
- A late join does not fill the smaller side when the sides are uneven
- The filled late-join roster is not 3v3
- A seventh join after match start succeeds
- A disconnect after match start drops the remaining player, reassigns that player's side, or ends the started match
- A lobby disconnect drops the remaining player or leaves the disconnected player in the lobby

The phase check also fails if:

- The lobby check does not print `HARNESS_LOBBY_CHECK_OK`
- A duplicate display name is accepted
- A player id is reused after a disconnect
- An idle client stays connected after 2 minutes
- A live-round disconnect drops the remaining player, reassigns that player's side, or ends the match
- Match start does not lead into a live round
- Round 1 does not award a protect win when the timer expires
- Sides do not swap after 2 rounds
- The match does not return to the lobby after first to 3
- A late join can play during the current round

The arena check also fails if:

- The phase check does not print `HARNESS_PHASE_CHECK_OK`
- The camera is not classic isometric, or a placeholder camera is used
- The semi-fixed camera does not follow the character and move toward the mouse
- A still cursor drifts the camera, or the character body leaves the screen at the maximum
- Playing players do not spawn on the current role side
- WASD intent or mouse aim is ignored, or a client can set position
- W does not move the character up the screen
- A player crosses an outer wall or a cover block
- A late join plays on the map during the current round
- Spawns do not follow the new role after the side swap
- A post-start disconnect drops the remaining player, reassigns that player's side, or ends the match

The combat check also fails if:

- The arena check does not print `HARNESS_ARENA_CHECK_OK`
- A client can set combat state or act before joining
- A duplicate or second pick is accepted, or the fallback assigns the wrong character
- A character moves at the wrong speed or deals the wrong damage
- An attack passes through cover, damages a teammate, or ignores range or cooldown
- A dead player can act, or elimination does not end the round
- The next round does not reset health and cooldowns

The bomb check also fails if:

- The combat check does not print `HARNESS_COMBAT_CHECK_OK`
- A client can set bomb state or act before joining
- The bomb spawns in the wrong place, or the wrong player picks it up
- A throw ignores its range or cover
- A plant or defuse survives an interrupt, or damage interrupts one
- A dead or disconnected carrier keeps the bomb
- A round ends with the wrong winner or cause

The match check also fails if:

- The bomb check does not print `HARNESS_BOMB_CHECK_OK`
- `ANTRAX_HARNESS_MATCH_SCALE` is not a whole number from 1 to 8
- A round starts with the wrong spawns, health, characters, or bomb
- Players see different match state
- A round ends with the wrong winner, cause, or score
- Sides, spawns, or score do not follow the side swap
- The match does not end 3-0 and return to a cleared lobby
- A new match cannot start after the return to lobby

The client lobby check also fails if:

- The match check does not print `HARNESS_MATCH_CHECK_OK`
- An empty or too-long name, or an invalid port, is accepted on the join screen
- The roster, ready flags, or a status line do not match the lobby state
- Ready or unready sends more than one message for one press
- The client does not switch to the arena when the match starts, a late join does not go straight to the arena, or the client does not return to the lobby
- A missing or wrong join code is accepted, or a right code is refused
- A server bound beyond loopback starts without a join code
- A full lobby, a taken name, an unreachable server, or a lost connection does not return to the join screen with the right message
- A retry after a failure does not join again
- The join code appears in a server or client log

The match HUD check also fails if:

- The client lobby check does not print `HARNESS_CLIENT_LOBBY_CHECK_OK`
- `ANTRAX_HARNESS_HUD_SCALE` is not a whole number from 1 to 20
- Round end does not last 5 seconds or match end does not last 10 seconds on the server clock
- The player's team score does not stay on the left across the side swap
- The round label or timer is wrong in a phase, including the secure countdown after a plant
- A round-end cause shows the wrong result, or match end does not show the winner
- Teammates and enemies do not get the right colors, names, or facing
- A dead player or a late joiner does not watch a living teammate, or does not return to their own body at the next round
- A refused pick or a refused plant does not show its reason, or a `move` error shows a reason

## Manual loop

```bash
./scripts/install-git-hooks.sh
./scripts/harness/ensure-tools.sh
./scripts/harness/start-server.sh
./scripts/harness/run-client.sh
./scripts/harness/stop-server.sh
```

Prefer `./scripts/harness/run-check.sh` for the one-client path, `./scripts/harness/run-session-check.sh` when proving the two-player session, `./scripts/harness/run-roster-check.sh` when proving the six-client roster, `./scripts/harness/run-lobby-check.sh` when proving the lobby, `./scripts/harness/run-phase-check.sh` when proving match and round phases, `./scripts/harness/run-arena-check.sh` when proving the isometric arena, `./scripts/harness/run-combat-check.sh` when proving combat, `./scripts/harness/run-bomb-check.sh` when proving the bomb, `./scripts/harness/run-match-check.sh` when proving a full match, `./scripts/harness/run-client-lobby-check.sh` when proving the client lobby, `./scripts/harness/run-match-hud-check.sh` when proving the match HUD, and `./scripts/harness/run-all-checks.sh` to run every check once.
