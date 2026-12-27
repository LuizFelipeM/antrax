# Isometric arena

[Back to index](index.md)

This page specifies the isometric arena slice for Antrax. It does not implement the arena.

The isometric camera is required before the first playable match. There is no placeholder camera. Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it. Players share one map. Spawns are fixed per role. After the side swap, spawns follow the new role. Movement is WASD. Aim is the mouse. Controls are Battlerite-style and gamepad-portable. LMB is the basic attack. RMB, Q, E, R, and F are reserved skill inputs. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). Character names, health values, damage values, speed values, and skill effects stay open. The server stays authoritative. Clients send intent.

Before any later harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The lobby puts joined players on a 3v3 lobby, has the server assign conquer or protect randomly when a match is about to start, and starts a match only when at least 2 connected players have even sides and every connected player has readied. See [Lobby](lobby.md).

The phase spec takes over after that lobby start: match start, live rounds, round end, intermission, side swap, late join, match end, and return to lobby. See [Match and round phases](match-and-round-phases.md).

This spec adds the shared arena those live rounds use: the required isometric camera, the semi-fixed camera that follows the player's character and moves toward the mouse direction, one shared map, role spawns, WASD movement, mouse aim, and the reserved skill input map. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). Character names, health values, damage values, speed values, and skill effects stay open. The bomb plant is specified in [Round objective](round-objective.md). Crystal claim is no longer the settled objective.

## Starting point on master

Read this against the live lobby, the six-client session, and the phase spec already on master. See [Architecture](architecture.md), [Harness](harness.md), [Session up to 3v3](session-up-to-3v3.md), [Lobby](lobby.md), and [Match and round phases](match-and-round-phases.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (TCP newline JSON)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Current messages: `join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, `error`
- `join_ack` returns a server-assigned `playerId`
- One dedicated server process is one session of currently joined players
- After join, those players are in the lobby until a match starts
- Six clients can stay connected at once. A seventh join is refused
- The server assigns conquer or protect randomly when a match is about to start
- After a match starts, a late join fills the side with fewer players, or either open side on a tie
- A 1v1 start plus one late join is 2v1, and that 2v1 is correct
- A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides
- `session_state` lists each joined player's `playerId` and `name`
- Empty slots stay empty. The session view does not list bots
- Lobby is recorded in [Lobby](lobby.md). It is built on master
- Match and round phases are recorded in [Match and round phases](match-and-round-phases.md). They are implemented
- One-client check: `./scripts/harness/run-check.sh`
- Two-player session check: `./scripts/harness/run-session-check.sh`
- Six-client roster check: `./scripts/harness/run-roster-check.sh`
- Lobby check: `./scripts/harness/run-lobby-check.sh`
- Phase check: `./scripts/harness/run-phase-check.sh`

Until this slice is implemented, the live loop is the lobby plus match and round phases. This arena is specified. It is not built yet.

## Scope

This slice covers:

- An isometric camera required before the first playable match, with no placeholder camera
- Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it
- One shared map
- Spawns fixed per role
- After the side swap, spawns that follow the new role
- WASD movement
- Mouse aim
- Battlerite-style, gamepad-portable controls, with LMB as the basic attack and RMB, Q, E, R, and F as reserved skill inputs
- Server authority, with clients sending intent
- The existing one-client, two-player, six-client, and lobby harnesses remaining green

This slice does not cover:

- Implementing the arena in this docs change
- Implementing combat. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md)
- Character names, health values, damage values, speed values, or skill effects
- The bomb plant, which is specified in [Round objective](round-objective.md)
- Pickup distance, throw controls, throw distance, and exact bomb-site positions
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project
- Changing the lobby rules recorded in [Lobby](lobby.md)

A legal match start remains 1v1, 2v2, or 3v3. Those starts follow from 3v3, a minimum of 2 players, and even sides.

## Server authority

The dedicated C# server stays authoritative. Clients send intent.

The server owns who is in the match, side assignment, which role a player currently holds, where a player may spawn for that role, player positions, and whether a player may play.

A client does not set another player's position, choose a spawn, assign a side, or declare that a late joiner may play during the current round. The client sends movement intent from WASD, aim intent from the mouse, and the reserved skill inputs. The server applies those intents under the current phase and role rules.

## Isometric camera

The isometric camera is required before the first playable match.

The first playable match uses that isometric camera. A placeholder camera is not allowed for that match.

Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it.

That maximum distance is the character remaining visible on one edge. This page does not invent a numeric max distance.

Camera angle and camera height stay open.

## Shared map

Players in a live round share one map.

The map is the shared arena those rounds use. The round objective is a bomb plant on that map. The map has two bomb sites. See [Round objective](round-objective.md). Map size, map art, and collision stay open. Exact bomb-site positions stay open, because those positions depend on map size. This page does not invent a layout.

## Spawns

Spawns are fixed per role. Conquer has a spawn side. Protect has a spawn side.

A player who plays a live round spawns on the spawn side for the current role.

Exact spawn coordinates stay open.

## Spawns after the swap

Sides swap after 2 rounds have been played. See [Match and round phases](match-and-round-phases.md).

After that swap, spawns follow the new role. The player who was conquer becomes protect and spawns on the protect spawn side. The player who was protect becomes conquer and spawns on the conquer spawn side.

The server performs that role change and that spawn. A client does not keep the old spawn side.

## Movement and aim

Movement is WASD.

Aim is the mouse.

Speed is per character. Exact speed values stay open on [Combat, input, and death](combat-input-death.md). This page records the movement and aim inputs only.

## Controls

Controls are Battlerite-style and gamepad-portable.

| Input | Role on this page |
| --- | --- |
| WASD | Movement |
| Mouse | Aim |
| LMB | Basic attack |
| RMB | Skill input |
| Q | Skill input |
| E | Skill input |
| R | Skill input |
| F | Skill input |

LMB is the basic attack. RMB, Q, E, R, and F are skill inputs.

Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). The first kit is one basic attack. The other skill slots are the input map, not a full kit yet. Character names, health values, damage values, speed values, and skill effects stay open.

Gamepad-portable means the same control roles must be portable to a gamepad. This page does not name gamepad buttons.

## Relation to the lobby

The lobby remains the wait before a match. See [Lobby](lobby.md).

That lobby page records a 3v3 lobby, up to three slots per side, random server assignment of conquer or protect when a match is about to start, a match start with at least 2 players, even sides at match start, no in-game bots, ready-up for every connected player, and a lobby disconnect before a match starts that removes that player and leaves the remaining players in the lobby. After a match starts, a late join fills the smaller side, or either open side on a tie. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A disconnect after match start removes that player, continues the match short-handed, and does not reassign sides.

This arena slice uses the sides that lobby start already assigns. A player who is still in the lobby is not playing a live round on this map.

This page does not change those lobby rules. How the server splits players across conquer and protect stays as [Lobby](lobby.md) currently records it.

## Relation to match and round phases

The phase machine remains the match clock and the phase list. See [Match and round phases](match-and-round-phases.md).

That phase page records lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if that timer expires before a successful plant is secured. A round also ends on the bomb objective or on full elimination. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated. If round-end events happen together, objective wins, then elimination, then timer. Dead players stay dead until the round ends. The match is first to 3 round wins. After match end, players return to the lobby.

A live round is one contest on the shared map. Conquer plants a bomb to gather the crystals. Protect stops that plant. That contest uses this shared map and the required isometric camera. See [Round objective](round-objective.md).

During a live round, each playing player is on conquer or protect. Spawns follow the current role. After the side swap, spawns follow the new role, as this page records.

During match start, round end, intermission, and match end, players may move and change ready, and may not fight. See [Combat, input, and death](combat-input-death.md) and [Match and round phases](match-and-round-phases.md). Speed stays per character and stays open. This page does not invent a movement number.

## Late join

After a match starts, a late join is accepted while fewer than six players are connected. The late join goes to the side with fewer players. Only on a tie does the server pick randomly among sides that still have an open slot. That player cannot play until the next round.

A 1v1 match plus one late join becomes 2v1 on the smaller side. That 2v1 is correct. See [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md).

The late joiner is in the match and has a side. During the current live round, that player does not play on this map. When the next round goes live, that player may play and spawns for the current role.

A seventh concurrent join remains refused. See [Match and round phases](match-and-round-phases.md).

## Disconnect after match start

A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment.

See [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md).

A lobby disconnect before a live round still uses the lobby rule: remove that player and stay in the lobby. See [Lobby](lobby.md). After match end, players return to the lobby, and a later lobby disconnect uses that lobby rule.

## Protocol for this slice

Keep the current TCP newline JSON framing. Later match code can extend `Antrax.Protocol`.

This spec does not name new message types. The later implementation step may add messages so a joined client can send movement, aim, and skill-input intent, and so arena state can be read. Those names are open until that step.

The server remains the source of positions, spawns, sides, and who may play. A client must not be trusted to set those.

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, and `error` keep their current meaning. Existing harnesses must still succeed after this slice is implemented.

A client that has not joined does not take arena actions. The server replies with `error`, using the same "join required" rule as ping.

## Compatibility with the current harness

`./scripts/harness/run-check.sh` must still succeed after this slice is implemented.

That check still means: one client connects, receives `join_ack`, completes ping/pong, and the run prints `HARNESS_CHECK_OK`.

`./scripts/harness/run-session-check.sh` must still succeed after this slice is implemented.

That check still means: the one-client check stays green, two headless clients join the same server at once, both receive different `playerId` values, both stay connected, both read the same session view, and one disconnect leaves the other client able to ping/pong. A passing run prints `HARNESS_SESSION_CHECK_OK`.

`./scripts/harness/run-roster-check.sh` must still succeed after this slice is implemented.

That check still means: the one-client and two-player checks stay green, six headless clients join the same server at once, all six receive different `playerId` values, all six stay connected, all six read the same session view of those six players, and one disconnect leaves the other five connected. A passing run prints `HARNESS_ROSTER_CHECK_OK`.

`./scripts/harness/run-lobby-check.sh` must still succeed after this slice is implemented.

That check still means: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. A passing run prints `HARNESS_LOBBY_CHECK_OK`.

The implementation step may update harness scripts so those paths still prove the same rules. It must also extend the harness so the arena slice can be proved as far as a headless run allows. Combat numbers are not required for that first arena proof, because character names, health values, damage values, speed values, and skill effects stay open. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md).

The harness remains a development harness. It is not an in-game bot.

## What the later implementation step must prove

The implementation step for this spec must prove all of the following with a headless harness, with no editor and no human at the machine, except where a camera check needs a later documented method:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. The existing two-player session check still passes: two clients join one dedicated server, receive different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other able to ping/pong. `HARNESS_SESSION_CHECK_OK`.
3. The existing six-client roster check still passes: six clients join one dedicated server, receive six different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other five able to ping/pong. `HARNESS_ROSTER_CHECK_OK`.
4. The existing lobby check still passes: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. `HARNESS_LOBBY_CHECK_OK`.
5. A live round uses the isometric camera. A placeholder camera is not the first playable match camera. Each player's camera is semi-fixed: it follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it.
6. Players in that live round share one map.
7. Playing players spawn on the spawn side for the current role. After the side swap, they spawn for the new role.
8. Movement intent is WASD. Aim intent is the mouse. The server stays authoritative. Clients send intent.
9. LMB is the basic-attack input. RMB, Q, E, R, and F are skill inputs. This step does not require invented health values, damage values, speed values, skill effects, or character names. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md).
10. A late join fills the smaller side, or either open side on a tie, and cannot play until the next round. A 1v1 start plus one late join is 2v1, and that 2v1 is correct.
11. A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides.
12. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

A passing arena run that shows shared-map play, role spawns, spawn-side change after the swap, WASD and mouse intent, reserved skill inputs, the semi-fixed camera that follows the player's character and moves toward the mouse direction, late-join wait until the next round, and short-handed continue after a post-start disconnect is the proof that this arena slice is done. Character names, health, damage, speed, skill effects, map size, spawn coordinates, camera angle, camera height, collision, and map art stay open.

## Open details

These are unstated. Do not treat them as settled rules in this slice:

- Map size
- Spawn coordinates
- Speed values for each character, which stay open on [Combat, input, and death](combat-input-death.md)
- Camera angle or height
- Collision
- Map art
- Character names, health values, basic-attack damage values, and skill effects, which stay open on [Combat, input, and death](combat-input-death.md)
- Gamepad button names
- New protocol message names for movement, aim, skill inputs, and arena state
- Pickup distance, throw controls, throw distance, and exact bomb-site positions, which stay open on [Round objective](round-objective.md)

Map size, spawn coordinates, per-character speed values, camera angle or height, collision, and map art are open on purpose. A later implementation must not invent those values as settled rules. They do not change the required isometric camera, the semi-fixed camera that follows the player's character and moves toward the mouse direction, the shared map, role spawns, WASD, mouse aim, the skill inputs, movement and ready changes outside a live round, no fighting outside a live round, or server authority on this page. The camera limit is the character remaining visible on one edge. This page does not invent a numeric max distance. Exact bomb-site positions stay open and depend on map size.

## Related pages

- [Combat, input, and death](combat-input-death.md)
- [Match and round phases](match-and-round-phases.md)
- [Round objective](round-objective.md)
- [Lobby](lobby.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
