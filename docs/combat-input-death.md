# Combat, input, and death

[Back to index](index.md)

This page specifies combat, the input map, and death for Antrax. It does not implement combat.

Controls stay Battlerite-style and gamepad-portable: WASD, mouse aim, LMB basic attack, and skills on RMB, Q, E, R, and F. The first kit is one basic attack. The first playable match has 3 characters. Health, basic-attack damage, speed, and skills are per character. This page does not invent health, damage, speed, skill effects, or character names. Friendly fire is off. Dead players stay dead until the round ends. One side fully eliminated ends the round. During match start, round end, intermission, and match end, players may move and change ready, and may not fight. Server authority stays with the C# server. Clients send intent.

Before any later harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The lobby puts joined players on a 3v3 lobby, has the server assign conquer or protect randomly when a match is about to start, and starts a match only when at least 2 connected players have even sides and every connected player has readied. See [Lobby](lobby.md).

The phase machine takes over after that lobby start: match start, live rounds, round end, intermission, side swap, late join, match end, and return to lobby. See [Match and round phases](match-and-round-phases.md).

The arena page records the shared map those live rounds use: the required isometric camera, the semi-fixed camera, role spawns, WASD movement, and mouse aim. See [Isometric arena](isometric-arena.md). That arena is implemented.

This spec adds the combat, input, and death rules those live rounds use. Health numbers, basic-attack damage numbers, speed numbers, skill effects, and character names stay open. The bomb plant is specified in [Round objective](round-objective.md). Crystal claim is no longer the settled objective.

## Starting point on master

Read this against the live lobby, the six-client session, the recorded match phases, the recorded arena, and the round-objective spec. See [Architecture](architecture.md), [Harness](harness.md), [Session up to 3v3](session-up-to-3v3.md), [Lobby](lobby.md), [Match and round phases](match-and-round-phases.md), [Isometric arena](isometric-arena.md), and [Round objective](round-objective.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (TCP newline JSON)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Current messages: `join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, `move`, `aim`, `arena`, `error`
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
- Lobby is recorded in [Lobby](lobby.md). It is built
- Match and round phases are recorded in [Match and round phases](match-and-round-phases.md). They are implemented
- The isometric arena is recorded in [Isometric arena](isometric-arena.md). It is implemented
- The bomb plant is specified in [Round objective](round-objective.md). It is not implemented yet. Crystal claim is no longer the settled objective
- One-client check: `./scripts/harness/run-check.sh`
- Two-player session check: `./scripts/harness/run-session-check.sh`
- Six-client roster check: `./scripts/harness/run-roster-check.sh`
- Lobby check: `./scripts/harness/run-lobby-check.sh`
- Phase check: `./scripts/harness/run-phase-check.sh`
- Arena check: `./scripts/harness/run-arena-check.sh`

Until this slice is implemented, the live loop is the lobby, match and round phases, and the isometric arena. Connectivity, lobby start, those phases, and the arena are built. The bomb plant and this combat spec are specified. They are not built yet. The first phase proof ends a round on the timer only.

## Scope

This slice covers:

- Battlerite-style, gamepad-portable controls: WASD, mouse aim, LMB basic attack, and skill inputs on RMB, Q, E, R, and F
- A first kit of one basic attack
- RMB, Q, E, R, and F as the reserved skill input map, not a full kit yet
- A first playable match with 3 characters
- Health, basic-attack damage, speed, and skills that are per character
- Friendly fire off
- Dead players who stay dead until the round ends
- One side fully eliminated ending the round
- During match start, round end, intermission, and match end, players may move and change ready, and may not fight
- Server authority on the C# server, with clients sending intent
- The existing one-client, two-player, six-client, lobby, phase, and arena harnesses remaining green

This slice does not cover:

- Implementing combat in this docs change
- Invented health, damage, speed, skill effects, or character names
- A full skill kit beyond the first basic attack
- Implementing the bomb plant, which is specified in [Round objective](round-objective.md)
- Pickup distance, throw controls, throw distance, and exact bomb-site positions, which stay open on [Round objective](round-objective.md)
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project
- Changing the lobby rules recorded in [Lobby](lobby.md)

A legal match start remains 1v1, 2v2, or 3v3. Those starts follow from 3v3, a minimum of 2 players, and even sides.

## Server authority

The dedicated C# server stays authoritative. Clients send intent.

The server owns who may fight, health, damage, death, whether a hit is friendly fire, who is still alive on a side, and whether one side is fully eliminated.

A client does not set another player's health, declare a hit, declare a death, declare friendly fire, or declare that a side is fully eliminated. The client sends movement intent from WASD, aim intent from the mouse, basic-attack intent from LMB, and the reserved skill inputs. The server applies those intents under the current phase, role, and death rules.

## Controls

Controls stay Battlerite-style and gamepad-portable.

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

LMB is the basic attack. RMB, Q, E, R, and F are the skill inputs.

Gamepad-portable means the same control roles must be portable to a gamepad. This page does not name gamepad buttons.

Screen-relative WASD movement and mouse aim are also specified on [Isometric arena](isometric-arena.md). W moves up the screen. This page records the combat use of that same input map.

## First kit

The first kit is one basic attack.

That basic attack is on LMB. The other skill slots are the input map. They are not a full kit yet.

This page does not invent what the basic attack does beyond being the first kit's attack, and it does not invent skill effects for RMB, Q, E, R, or F.

## Characters

The first playable match has 3 characters.

Health, basic-attack damage, speed, and skills are per character. There will be multiple characters. The first playable match uses those 3.

This page does not invent character names. It does not invent health values, basic-attack damage values, speed values, or skill effects.

Speed is per character. A single shared move-speed number is not the settled rule. The number for each character stays open.

When a player chooses a character, and whether two players may choose the same character, stay open.

## Fighting only during a live round

Players fight during a live round.

During match start, round end, intermission, and match end, players may move and change ready, and may not fight.

A client may still send combat intent during those phases. The server does not apply a fight then. Movement during those phases uses the WASD rule. This page does not invent a movement number. Speed stays per character and stays open. See [Isometric arena](isometric-arena.md) and [Match and round phases](match-and-round-phases.md).

A late joiner who cannot play until the next round does not fight during the current live round. See [Match and round phases](match-and-round-phases.md).

A dead player does not fight. See death until the round ends, below.

## Friendly fire

Friendly fire is off.

An attack from a player does not damage a teammate on the same side. The server applies that rule. A client does not declare that a hit is friendly fire.

This page does not invent how the server identifies a teammate beyond the sides already assigned for the match.

## Death until the round ends

Dead players stay dead until the round ends.

Death does not remove that player from the match. The player remains on the assigned side. That player does not return to play during the same live round. That player does not fight while dead.

When the round ends, the stay-dead rule for that round is over. At the next live round, players who are still in the match spawn for the current role. See [Match and round phases](match-and-round-phases.md) and [Isometric arena](isometric-arena.md).

The server owns who is dead. A client does not mark itself alive after death.

How health reaches death stays open until the per-character health and damage numbers are set. This page does not invent those numbers.

## Full elimination

One side fully eliminated ends the round.

The side that is not fully eliminated wins that round. Full elimination is a settled round-end event, alongside the objective and the round timer. See [Match and round phases](match-and-round-phases.md).

A dead player still counts as a member of that side until the round ends. That player stays dead. The side is fully eliminated when every playing player on that side is dead.

A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides. See [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md). This page does not treat a disconnect as a combat death.

Whether a side with no remaining connected playing players ends the round as full elimination stays open.

A late joiner who cannot play until the next round is not a playing player of the current live round. That player does not keep a side from being fully eliminated during the current live round, and that player is not eliminated by that live round.

## Relation to the lobby

The lobby remains the wait before a match. See [Lobby](lobby.md).

That lobby page records a 3v3 lobby, up to three slots per side, random server assignment of conquer or protect when a match is about to start, a match start with at least 2 players, even sides at match start, no in-game bots, ready-up for every connected player, and a lobby disconnect before a match starts that removes that player and leaves the remaining players in the lobby. After a match starts, a late join fills the smaller side, or either open side on a tie. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A disconnect after match start removes that player, continues the match short-handed, and does not reassign sides.

Players in the lobby are not fighting a live round. This page does not change those lobby rules.

## Relation to match and round phases

The phase machine remains the match clock and the phase list. See [Match and round phases](match-and-round-phases.md).

That phase page records lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if that timer expires before a successful plant is secured. A round also ends on the bomb objective or on full elimination. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated. If round-end events happen together, objective wins, then elimination, then timer. Dead players stay dead until the round ends. The match is first to 3 round wins. After match end, players return to the lobby.

A live round is the phase in which players may fight. During match start, round end, intermission, and match end, players may move and change ready, and may not fight.

Full elimination ends the round. The side that is not fully eliminated wins the round. How health reaches death stays open until character numbers are set.

The phase page records that a round also ends on the bomb objective. The bomb plant is specified in [Round objective](round-objective.md). This combat spec does not invent pickup distance, throw controls, throw distance, or exact site positions. Crystal claim is no longer the settled objective.

## Relation to the isometric arena

The arena remains the shared map, camera, spawns, movement, and aim. See [Isometric arena](isometric-arena.md).

That arena page records the required isometric camera, the semi-fixed camera, one shared map, role spawns, WASD movement, mouse aim, and the same Battlerite-style input map. LMB is the basic attack. RMB, Q, E, R, and F are skill inputs.

Speed is per character. Exact speed values stay open. The arena slice uses one temporary shared speed of 6 meters per second until those character speeds are set.

## Protocol for this slice

Keep the current TCP newline JSON framing. Later match code can extend `Antrax.Protocol`.

This spec does not name new message types. The later implementation step may add messages so a joined client can send basic-attack and skill-input intent, and so health, death, and elimination state can be read. Those names are open until that step.

The server remains the source of health, damage, death, friendly fire, who may fight, and whether a side is fully eliminated. A client must not be trusted to set those.

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, and `error` keep their current meaning. Existing harnesses must still succeed after this slice is implemented.

A client that has not joined does not take combat actions. The server replies with `error`, using the same "join required" rule as ping.

## Compatibility with the current harness

`./scripts/harness/run-check.sh` must still succeed after this slice is implemented.

That check still means: one client connects, receives `join_ack`, completes ping/pong, and the run prints `HARNESS_CHECK_OK`.

`./scripts/harness/run-session-check.sh` must still succeed after this slice is implemented.

That check still means: the one-client check stays green, two headless clients join the same server at once, both receive different `playerId` values, both stay connected, both read the same session view, and one disconnect leaves the other client able to ping/pong. A passing run prints `HARNESS_SESSION_CHECK_OK`.

`./scripts/harness/run-roster-check.sh` must still succeed after this slice is implemented.

That check still means: the one-client and two-player checks stay green, six headless clients join the same server at once, all six receive different `playerId` values, all six stay connected, all six read the same session view of those six players, and one disconnect leaves the other five connected. A passing run prints `HARNESS_ROSTER_CHECK_OK`.

`./scripts/harness/run-lobby-check.sh` must still succeed after this slice is implemented.

That check still means: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. A passing run prints `HARNESS_LOBBY_CHECK_OK`.

`./scripts/harness/run-phase-check.sh` must still succeed after this slice is implemented.

That check still means: match start, the 180-second timer, protect win if that timer expires before a successful plant is secured, intermission, side swap, first to 3, return to lobby, late-join wait, unique names, unused player ids, idle timeout, and short-handed continue after a live-round disconnect. A passing run prints `HARNESS_PHASE_CHECK_OK`. The first phase proof still ends a round on the timer only until this combat slice and the bomb plant are implemented.

`./scripts/harness/run-arena-check.sh` must still succeed after this slice is implemented.

That check still means: the shared map, role spawns, WASD and mouse intent, the isometric semi-fixed camera, late-join wait on the map, spawn change after the swap, and short-handed continue after a post-start disconnect. A passing run prints `HARNESS_ARENA_CHECK_OK`.

The implementation step may update harness scripts so those paths still prove the same rules. It must also extend the harness so the combat slice can be proved as far as a headless run allows. Health values, damage values, speed values, skill effects, and character names are not required for that first combat proof, because those details stay open. The combat proof must not invent those numbers.

The harness remains a development harness. It is not an in-game bot.

## What the later implementation step must prove

The implementation step for this spec must prove all of the following with a headless harness, with no editor and no human at the machine:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. The existing two-player session check still passes: two clients join one dedicated server, receive different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other able to ping/pong. `HARNESS_SESSION_CHECK_OK`.
3. The existing six-client roster check still passes: six clients join one dedicated server, receive six different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other five able to ping/pong. `HARNESS_ROSTER_CHECK_OK`.
4. The existing lobby check still passes: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. `HARNESS_LOBBY_CHECK_OK`.
5. The existing phase check still passes: match start, the 180-second timer, protect win if that timer expires before a successful plant is secured, intermission, side swap, first to 3, return to lobby, late-join wait, unique names, unused player ids, idle timeout, and short-handed continue after a live-round disconnect. `HARNESS_PHASE_CHECK_OK`.
6. The existing arena check still passes: the shared map, role spawns, WASD and mouse intent, the isometric semi-fixed camera, late-join wait on the map, spawn change after the swap, and short-handed continue after a post-start disconnect. `HARNESS_ARENA_CHECK_OK`.
7. Controls stay Battlerite-style and gamepad-portable: WASD, mouse aim, LMB basic attack, and skills on RMB, Q, E, R, and F.
8. The first kit is one basic attack. RMB, Q, E, R, and F are the skill input map, not a full kit yet.
9. The first playable match has 3 characters. Health, basic-attack damage, speed, and skills are per character. The implementation does not invent health, damage, speed, skill effects, or character names.
10. Friendly fire is off.
11. A dead player stays dead until the round ends.
12. One side fully eliminated ends the round. The side that is not fully eliminated wins the round.
13. During match start, round end, intermission, and match end, players may move and change ready, and may not fight.
14. Server authority stays with the C# server. Clients send intent.
15. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

A passing combat run that shows the first-kit basic attack, reserved skill inputs, per-character stats without invented numbers, friendly fire off, stay-dead until round end, team elimination, movement and ready changes outside a live round, and no fighting outside a live round is the proof that this combat slice is done. Health, damage, speed, skill effects, and character names stay open.

## Open details

These are unstated. Do not treat them as settled rules in this slice:

- Character names
- Health values for each character
- Basic-attack damage values for each character
- Speed values for each character
- Skill effects
- Skills beyond the first basic attack
- What the LMB basic attack does beyond being the first kit's attack, including range, timing, and hit shape
- When a player chooses a character
- Whether two players may choose the same character
- Gamepad button names
- New protocol message names for combat intent, health, death, and elimination
- Whether a side with no remaining connected playing players ends the round as full elimination
- Pickup distance, throw controls, throw distance, and exact bomb-site positions, which stay open on [Round objective](round-objective.md)
- Final map art, which stays open on [Isometric arena](isometric-arena.md)

Character names, health, basic-attack damage, speed, and skill effects are open on purpose. A later implementation must not invent those as settled rules. They do not change the Battlerite-style input map, the first kit of one basic attack, the 3 characters, per-character stats, friendly fire off, stay-dead until the round ends, full elimination ending the round, movement and ready changes outside a live round, no fighting outside a live round, or server authority on this page.

## Related pages

- [Round objective](round-objective.md)
- [Isometric arena](isometric-arena.md)
- [Match and round phases](match-and-round-phases.md)
- [Lobby](lobby.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
