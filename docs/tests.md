# Tests

[Back to index](index.md)

Ordinary checks run static analysis plus the unit and end-to-end tests. The full harness stays in the repo and runs only when someone explicitly asks for it.

## Prerequisites

Before running the tests, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. The unit tests compile the Godot client, so Godot .NET must be present to build. The tests do not start Godot.

`dotnet run --project src/Antrax.Cli -- ensure-tools` can install missing tools on this Linux path.

## Default command

From the repo root:

```bash
dotnet run --project src/Antrax.Cli -- tests
```

That command:

1. Installs the Conventional Commits hook
2. Installs the .NET 10 SDK and Godot 4.8 .NET if they are missing
3. Builds `Antrax.slnx`
4. Runs the unit tests in `tests/Antrax.UnitTests`
5. Runs the end-to-end tests in `tests/Antrax.EndToEndTests`
6. Prints `UNIT_TESTS_OK`, `E2E_TESTS_OK`, and `TESTS_OK`

A passing run exits `0`. Logs go to `logs/tests/tests.log`.

CI and the code-review tests gate use this command when the diff touches `src/`, `client/`, `tests/`, `Antrax.slnx`, `Directory.Build.props`, or `global.json`. `src/` includes the developer CLI. Every other change skips the tests, including workflow files, review rules, and documentation. A classifier failure still runs the tests. CI skips analysis only when the diff changes no code file. Conventional Commits still run. CI and ordinary review do not run `dotnet run --project src/Antrax.Cli -- all-checks`.

## Unit tests

The unit tests cover server and client rules without starting Godot and without a live server.

| Area | What the tests prove |
| --- | --- |
| Session and roster | Two players share a session, a disconnect removes only that player, six players fill the roster, a seventh join is refused, and names stay unique |
| Lobby | Sides stay unassigned until start, ready can be cleared, odd counts stay in the lobby, even counts start, a late join fills a side and waits, a lobby disconnect removes that player, and a match disconnect holds the reserved slot |
| Reconnect | A match reconnect with `reconnectToken` returns the reserved `playerId`, resumes from the next round, restores held cyber credits, drops items lost on a live-round disconnect, a name alone does not reconnect, a late join cannot take a reserved slot, a lobby disconnect still removes the player, and idle timeout is 3 minutes |
| Phases | Match start leads into a live round, protect wins on timer expiry, sides swap after 2 rounds, first to 3 returns to the lobby, and round end lasts 5 seconds |
| Arena | Role spawns, screen-relative WASD, the 0.6 m movement circle staying outside walls and Kiln walls, the 1.5 world scale, the match camera halfway between the earlier and closer views, late-join wait, and spawns after the swap |
| Kiln map | Map size, unblocked spawns, both sites reachable from both spawns, a Kiln wall blocking movement and a shot, bomb pickup needing a clear line, and plant/defuse on A and B |
| Wall line of sight | A wall hides a body until line of sight, a peeking body reveals progressively, sight follows the local body, death hold, and watched teammate, dropped and thrown bombs need sight, carried and planted bombs keep side rules, outer rims block sight, only the wall between the camera and the local character fades, the fade shader does not cut a hole, and collision stays unchanged |
| Wall face shading | Top faces are lightest, east-west and north-south sides differ, every wall type uses the same face shades, the fade material keeps those face shades, and the wall shader has no texture and no edge lines |
| Combat | Character picks, fallback assignment, friendly fire off, cover blocking a shot, a walking shot launching from the resolve-tick pose, range staying measured from that launch point, a shot's final pose on the finishing snapshot, elimination, the next-round health reset, a cast range mark following the caster, Blood Sword drawing with a visible radius, basic-attack and death clips that fall back without a capsule, and opaque Brakk, Vexa, and Oryn body materials |
| Character playback | A moving attack keeps the walk cycle, a moving body without an attack walks, a still local snapshot does not drop walk before the hold ends, standing still may idle, and leg bones stay on walk while the upper body stays off that blend |
| Cast range marks | LMB shows no mark, RMB and skills with cast time and reach show a mark only for the caster, the mark hides when the cast executes, and listed cast times stay unchanged |
| RMB basic attack | Filed Edge raises Steady Shot and Blood Sword damage, ability power and skill cooldown reduction leave RMB unchanged, Crystal Vest reduces Steady Shot, Strike Tuner shortens Steady Shot, Range Bead extends Steady Shot, and Flamestrike still uses ability power |
| Character skills | Settled slots, SPACE instead of R, live-round refusal, Blood Sword cover, Ignite, Flamestrike over cover, War Shout shields, refused-skill plant interrupt, playtest numbers without a rebuild, and a Heroic Charge push into cover or an outer wall that leaves both players outside and able to move |
| Bomb | Floor spawn, conquer pickup, plant interrupt, secure, defuse, a drop on carrier death, that eliminating protect after a plant does not end the round, protect hiding a carried bomb, protect seeing a dropped or planted bomb, conquer still seeing every bomb state, and no bomb arrow |
| Match | A timer match can reach first to 3 and return to a cleared lobby |
| Client lobby | Join-screen validation, lobby status lines, a saved fingerprint that stays with its host and port, a restart of the same server that still joins, a matching build id that still refuses a different identity, a build-id mismatch that clears the saved fingerprint and joins, and a legacy saved fingerprint with no build id that is cleared and pinned again |
| Match HUD | Score mapping, the swap-safe score read, round results, team colors, refused-action feedback, spectating a living teammate, the circular floor ring under each living player, that the floor ring depth-tests so the body can hide the far arc, the skill and passive icon row centered on the 1280 HUD, the overhead health fraction matching current health over max health after a partial hit, and skill-bar icons matched by the current displayed names, including Blood Sword |
| Character standing pose | Standing aim yaw turns the whole body, waist yaw stays zero, and Brakk's shield-guard offset does not accumulate when the clip writes no shoulder rotation |
| Economy and store | Starting cash, buy, undo, sell, give, save bonus, cash cap, death item loss, defense math, hidden enemy items during the buy phase, the skills roster ignoring `playtest.json` character stats, and one shared assist reward |
| Contract and seams | Reserved protocol names, playtest file ownership, handler registration, snapshot skill fields, and the empty arena item fill |
| Snapshot sync | Delivery tags, ignored late ticks, interpolation of remote bodies, remote projectiles, and the bomb, local shots drawn on the latest snapshot, and a dropped projectile omitted from the next sample |
| UDP RPC | Byte round-trip, method ids, seal and fingerprint checks, saved fingerprints per host and port, the shared join-screen build id, a saved server identity that keeps the same fingerprint, nonce reorder, and local cheat refusals |
| Developer CLI | `server-start` replaces `docker-start`, help lists `--join-code` / `-jc`, `--build`, and `--recreate`, and those start flags choose a rebuild or a container recreate |

Protocol helpers for the map, characters, bomb sites, Kiln walls, and round-end order are also covered.

## End-to-end tests

The end-to-end tests start the dedicated server and open the UDP RPC adapter. They do not start Godot. One live-round check keeps a standing Brakk in place while aim moves, so the client still receives a still position and a changing aim point.

The default path covers join, ping/pong, session view, a refused client-set position, ready-up, match start, the first live round, a move, intent sent without waiting for the previous snapshot, bomb state, score, and the midpoint match camera with unchanged world meters. It also covers a pushed arena and bomb snapshot without a poll. That check waits until a live-round push shows the bomb on the floor, because match-start pushes still carry `none`. It also covers a duplicate name, a seventh join, a join code, unused player ids after a lobby disconnect, match reconnect with `reconnectToken`, a reserved slot that a late join cannot take, and the 3-minute idle timeout.

The same UDP suite also covers live move and aim without an arena reply, join-code refusal, a first handshake that accepts the server fingerprint, a restart that keeps the saved identity and fingerprint, a later fingerprint change that never sends the join code, a matching build id that still refuses a changed fingerprint, a build-id mismatch that clears the saved fingerprint and joins, a legacy saved fingerprint with no build id that is cleared and pinned again, protocol version mismatch, a truncated hello that does not stop a later join, a dropped unreliable snapshot that does not stall a reliable attack, a Filed Edge buy that raises RMB Steady Shot from 28 to 30, a live move that still raises `attackCount` while the local body is drawn from the latest snapshot, Brakk LMB resolving without a cast wait, Blood Sword still waiting about 0.5 s before the projectile appears, a capture that the join code and display name are not on the wire, and bomb visibility on a live match: protect hides a carried bomb, protect sees a dropped bomb, conquer still sees every bomb state, the server still reports the carried bomb to protect, and no client draws the bomb arrow. Unit tests still cover protect seeing a planted bomb.

The end-to-end suite also covers wall line of sight as a view rule: a live snapshot still reports both bodies and the floor bomb, a client still cannot set a position, a Kiln wall still blocks sight and collision, and the camera wall fade leaves collision unchanged.

The end-to-end suite also covers wall face shading as a view rule: a live match still blocks collision and sight on a Kiln wall, and the client fade shader still shades faces without a texture or a cutaway hole.

The end-to-end suite also invokes the developer CLI. It requires `help` to list `server-start`, `--join-code`, `-jc`, `--build`, and `--recreate`, and it requires `docker-start` to be an unknown command.

The end-to-end server uses the Debug clock speedup so match start stays short. Production still runs in real time.

## Full harness

The Ubuntu server image check in [Server Docker image](docker.md) is also outside the default tests. Run `dotnet run --project src/Antrax.Cli -- docker-check` when that image needs to be proved.

Run the full harness only when someone explicitly asks:

```bash
dotnet run --project src/Antrax.Cli -- all-checks
```

That command still runs every Godot harness check once and prints `HARNESS_ALL_CHECKS_OK`. See [Harness](harness.md).

## Related pages

- [Code review](code-review.md)
- [Harness](harness.md)
- [Packages](packages.md)
- [Server Docker image](docker.md)
- [Architecture](architecture.md)
