# Round objective

[Back to index](index.md)

This page specifies the round objective for Antrax. It does not implement the bomb.

The settled objective is a bomb plant. Conquer plants a bomb to gather the crystals. Protect stops that. Crystal claim is no longer the settled rule. The bomb is a game object. The server spawns it on the floor. A conquer player picks it up by walking close, and can throw it for another player to carry. Only the carrier may plant. Plant takes 3.2 seconds. An interrupted plant resets to zero. After a successful plant, the bomb stays secure for 40 seconds. Any living protect player may defuse. Defuse takes 10 seconds. An interrupted defuse resets to zero. If the carrier dies before planting, the bomb drops and another living conquer player can pick it up. The map has two bomb sites, and conquer chooses one by planting at one of them. A round lasts 180 seconds. Protect wins if the timer expires before a successful plant is secured. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated. Full elimination still ends a round. If round-end events happen together, objective wins, then elimination, then timer. Pickup distance, throw controls, throw distance, and exact site positions stay open.

Before any later harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The lobby puts joined players on a 3v3 lobby, has the server assign conquer or protect randomly when a match is about to start, and starts a match only when at least 2 connected players have even sides and every connected player has readied. See [Lobby](lobby.md).

The phase machine takes over after that lobby start: match start, live rounds, round end, intermission, side swap, late join, match end, and return to lobby. See [Match and round phases](match-and-round-phases.md).

The arena page records the shared map, role spawns, WASD movement, mouse aim, and the required isometric camera those live rounds use. See [Isometric arena](isometric-arena.md). That arena is implemented.

This spec records how a live round is won on that map: conquer plants a bomb to gather the crystals, and protect stops that plant. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). Character names, health values, damage values, speed values, and skill effects stay open. This page does not invent those numbers.

## Starting point on master

Read this against the live lobby, the six-client session, the recorded match phases, and the recorded arena. See [Architecture](architecture.md), [Harness](harness.md), [Session up to 3v3](session-up-to-3v3.md), [Lobby](lobby.md), [Match and round phases](match-and-round-phases.md), and [Isometric arena](isometric-arena.md).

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
- Isometric arena is recorded in [Isometric arena](isometric-arena.md). It is implemented
- One-client check: `./scripts/harness/run-check.sh`
- Two-player session check: `./scripts/harness/run-session-check.sh`
- Six-client roster check: `./scripts/harness/run-roster-check.sh`
- Lobby check: `./scripts/harness/run-lobby-check.sh`
- Phase check: `./scripts/harness/run-phase-check.sh`
- Arena check: `./scripts/harness/run-arena-check.sh`

Until this slice is implemented, the live loop is the lobby, match and round phases, and the isometric arena. Connectivity, lobby start, those phases, and the arena are built. Combat, input, and death, and this objective are specified. They are not built yet. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). The first phase proof ends a round on the timer only.

## Scope

This slice covers:

- The settled bomb-plant objective, which replaces crystal claim
- Conquer plants a bomb to gather the crystals. Protect stops that
- The bomb as a game object that the server spawns on the floor
- Pickup by a conquer player who walks close
- Throw so another player can carry the bomb
- Only the carrier may plant
- Plant time of 3.2 seconds
- An interrupted plant that resets to zero
- A 40-second secure after a successful plant
- Defuse by any living protect player
- Defuse time of 10 seconds
- An interrupted defuse that resets to zero
- A drop if the carrier dies before planting, and pickup by another living conquer player
- Two bomb sites, with conquer choosing one by planting at one of them
- A 180-second round. Protect wins if that timer expires before a successful plant is secured
- After a successful plant, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated
- Full elimination still ends a round
- Simultaneous round-end order: objective, then elimination, then timer
- Server authority, with clients sending intent
- The existing one-client, two-player, six-client, lobby, phase, and arena harnesses remaining green

This slice does not cover:

- Implementing the bomb in this docs change
- Pickup distance, throw controls, throw distance, or exact site positions
- Implementing combat. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md)
- Character names, health values, damage values, speed values, or skill effects
- Implementing match and round phases. Those phases are recorded in [Match and round phases](match-and-round-phases.md)
- Changing the isometric arena. Camera, movement, and role spawns are recorded in [Isometric arena](isometric-arena.md)
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project
- Changing the lobby rules recorded in [Lobby](lobby.md)

A legal match start remains 1v1, 2v2, or 3v3. Those starts follow from 3v3, a minimum of 2 players, and even sides.

## Server authority

The dedicated C# server stays authoritative. Clients send intent.

The server owns the bomb as a game object: where it is, who carries it, whether it is planted, which site was planted, plant and defuse progress, the 40-second secure, who may pick up, plant, throw, or defuse, and which round-end event closed the round.

A client does not spawn the bomb, choose a carrier, declare a successful plant, declare a successful defuse, skip the 3.2-second plant, skip the 10-second defuse, skip the 40-second secure, or declare the round winner. The client may send pickup, throw, plant, and defuse intent under the rules on this page. The server applies those intents.

Crystal claim is not the settled objective. A client does not claim crystals by standing on a site.

## Bomb object

The bomb is a game object.

The server spawns it on the floor. This page records that spawn. It does not invent the spawn coordinates. Those stay open.

A live round uses that one bomb. Conquer needs the bomb in order to plant. Protect cannot gather the crystals with that bomb.

The server stays the source of bomb state. A client does not place the bomb by reporting a position.

## Pickup and throw

A conquer player picks the bomb up by walking close to it.

Pickup distance stays open. This page does not invent a distance.

The carrier can throw the bomb for another player to carry.

Throw controls and throw distance stay open. This page does not invent a throw input or a throw range.

After a throw, another player may become the carrier. This page records that handoff. It does not invent who may catch the throw beyond that settled wording.

## Plant

Only the carrier may plant.

Plant takes 3.2 seconds.

An interrupted plant resets to zero. A later plant starts again from zero. This page does not invent what counts as an interrupt beyond that reset rule.

Conquer chooses one of the two bomb sites by planting at one of them. A successful plant is a plant at a bomb site that finishes the 3.2 seconds.

The map has two bomb sites. Exact site positions stay open. This page does not invent coordinates, site names, or a site radius.

## Secure after plant

After a successful plant, the bomb stays secure for 40 seconds.

If that 40-second secure finishes, conquer wins the round. That finish is the settled objective win for conquer.

The server owns the secure timer. A client does not declare that the secure has finished.

## Defuse

Any living protect player may defuse.

Defuse takes 10 seconds.

An interrupted defuse resets to zero. A later defuse starts again from zero. This page does not invent what counts as an interrupt beyond that reset rule.

If protect defuses the planted bomb, protect wins the round. That defuse is the settled objective stop after a successful plant.

A dead protect player stays dead until the round ends, so that player is not a living protect player and may not defuse.

## Drop on carrier death

If the carrier dies before planting, the bomb drops.

Another living conquer player can pick it up.

A dead player stays dead until the round ends. The dead carrier does not keep the bomb and does not plant after death.

This page records the drop on death before planting. Pickup distance after that drop stays open, the same as the first pickup.

## Two bomb sites

The map has two bomb sites.

Conquer chooses one by planting at one of them.

A successful plant at one site is enough. Conquer does not plant at both sites in the same round.

Exact site positions stay open. This page does not invent those positions.

## Round timer and round end

A round lasts 180 seconds. See [Match and round phases](match-and-round-phases.md).

Protect wins if the timer expires before a successful plant is secured.

If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated. The 180-second timer does not end that planted round by itself.

The server is the clock. A client does not declare timer expiry, secure finish, or round end.

## Objective, elimination, and timer

A round ends on the bomb objective, on full elimination, or on the 180-second timer.

Settled winners:

- The 40-second secure after a successful plant finishes: conquer wins.
- Protect defuses the planted bomb: protect wins.
- Protect eliminates the other team before the plant: protect wins.
- One side is fully eliminated: the other side wins.
- The 180-second timer expires before a successful plant is secured: protect wins.

Full elimination still ends a round. After a successful plant, full elimination of the planted side also ends the round, as the continuation rule records.

If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated.

If round-end events happen together, objective wins, then elimination, then timer.

How health reaches death stays open until the per-character health and damage numbers are set. Combat death is specified in [Combat, input, and death](combat-input-death.md). This page records that full elimination still ends a round.

## Relation to the lobby

The lobby remains the wait before a match. See [Lobby](lobby.md).

That lobby page records a 3v3 lobby, up to three slots per side, random server assignment of conquer or protect when a match is about to start, a match start with at least 2 players, even sides at match start, no in-game bots, ready-up for every connected player, and a lobby disconnect before a match starts that removes that player and leaves the remaining players in the lobby. After a match starts, a late join fills the smaller side, or either open side on a tie. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A disconnect after match start removes that player, continues the match short-handed, and does not reassign sides.

This objective slice uses the sides that lobby start already assigns. A player who is still in the lobby is not planting or defusing in a live round.

This page does not change those lobby rules.

## Relation to match and round phases

The phase machine remains the match clock and the phase list. See [Match and round phases](match-and-round-phases.md).

That phase page records lobby, match start, round live, round end, intermission, match end, and return to lobby. Those phases are built. A live round lasts 180 seconds. A round ends on the bomb objective, on full elimination, or on the timer. Dead players stay dead until the round ends. The match is first to 3 round wins. After match end, players return to the lobby. The first phase proof ends a round on the timer only. The bomb is not built yet.

A live round is one contest on the shared map. Conquer tries to plant the bomb to gather the crystals. Protect tries to stop that plant.

During a live round, each playing player is on conquer or protect. Only the carrier may plant. Any living protect player may defuse.

The phase page records the same round-end order this page records: if events happen together, objective wins, then elimination, then timer. Protect wins if the timer expires before a successful plant is secured. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated.

## Relation to the isometric arena

Live rounds use the shared map and the required isometric camera. See [Isometric arena](isometric-arena.md).

Players move with WASD and aim with the mouse. A conquer player picks the bomb up by walking close. Walking is how that pickup happens. This page does not invent a separate pickup key.

The arena page records the first shared map. Exact bomb-site positions stay open here. This page does not place those sites as settled rules.

This page does not change the required isometric camera, the semi-fixed camera, role spawns, WASD, mouse aim, or the reserved skill inputs.

## Late join

After a match starts, a late join is accepted while fewer than six players are connected. The late join goes to the side with fewer players. Only on a tie does the server pick randomly among sides that still have an open slot. That player cannot play until the next round.

A 1v1 match plus one late join becomes 2v1 on the smaller side. That 2v1 is correct. See [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md).

The late joiner is in the match and has a side. During the current live round, that player does not play, does not carry the bomb, does not plant, and does not defuse. When the next round goes live, that player may play on the assigned side and may then act under the current role.

A seventh concurrent join remains refused. See [Match and round phases](match-and-round-phases.md).

## Disconnect after match start

A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment.

See [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md).

This page records the drop when the carrier dies before planting. It does not invent a separate disconnect drop beyond that death rule and the existing post-start disconnect removal.

During a live round, that live round still ends on the bomb objective, on full elimination, or on the 180-second timer, using the settled winners and the simultaneous-event order on this page.

A lobby disconnect before a live round still uses the lobby rule: remove that player and stay in the lobby. See [Lobby](lobby.md). After match end, players return to the lobby, and a later lobby disconnect uses that lobby rule.

## Protocol for this slice

Keep the current TCP newline JSON framing. Later match code can extend `Antrax.Protocol`.

This spec does not name new message types. The later implementation step may add messages so a joined client can send pickup, throw, plant, and defuse intent, and so bomb state can be read. Those names are open until that step.

The server remains the source of bomb state, plant and defuse progress, secure time, sites, and round winner. A client must not be trusted to set those.

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, and `error` keep their current meaning. Existing harnesses must still succeed after this slice is implemented.

A client that has not joined does not take bomb actions. The server replies with `error`, using the same "join required" rule as ping.

The phase protocol names `phase`, `timer`, `sides`, and `score` are recorded on [Match and round phases](match-and-round-phases.md). This page does not invent bomb message names.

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

That check still means: match start, the 180-second timer, protect win if that timer expires before a successful plant is secured, intermission, side swap, first to 3, return to lobby, late-join wait, unique names, unused player ids, idle timeout, and short-handed continue after a live-round disconnect. A passing run prints `HARNESS_PHASE_CHECK_OK`. The first phase proof still ends a round on the timer only until this objective is implemented.

`./scripts/harness/run-arena-check.sh` must still succeed after this slice is implemented.

That check still means: the shared map, role spawns, WASD and mouse intent, the isometric semi-fixed camera, late-join wait on the map, spawn change after the swap, and short-handed continue after a post-start disconnect. A passing run prints `HARNESS_ARENA_CHECK_OK`.

The implementation step may update harness scripts so those paths still prove the same rules. It must also extend the harness so the bomb-plant objective can be proved. Pickup distance, throw controls, throw distance, and exact site positions are not required for that first objective proof as invented numbers, because those details stay open. The proof may use a later documented method for walking close and for planting at a site only after those open values are settled, or it may prove the server rules without inventing those distances as settled game numbers.

The harness remains a development harness. It is not an in-game bot.

## What the later implementation step must prove

The implementation step for this spec must prove all of the following with a headless harness, with no editor and no human at the machine:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. The existing two-player session check still passes: two clients join one dedicated server, receive different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other able to ping/pong. `HARNESS_SESSION_CHECK_OK`.
3. The existing six-client roster check still passes: six clients join one dedicated server, receive six different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other five able to ping/pong. `HARNESS_ROSTER_CHECK_OK`.
4. The existing lobby check still passes: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. `HARNESS_LOBBY_CHECK_OK`.
5. The existing phase check still passes: match start, the 180-second timer, protect win if that timer expires before a successful plant is secured, intermission, side swap, first to 3, return to lobby, late-join wait, unique names, unused player ids, idle timeout, and short-handed continue after a live-round disconnect. `HARNESS_PHASE_CHECK_OK`.
6. The existing arena check still passes: the shared map, role spawns, WASD and mouse intent, the isometric semi-fixed camera, late-join wait on the map, spawn change after the swap, and short-handed continue after a post-start disconnect. `HARNESS_ARENA_CHECK_OK`.
7. Conquer plants a bomb to gather the crystals. Protect stops that. Crystal claim is not the objective.
8. The bomb is a game object. The server spawns it on the floor. A conquer player picks it up by walking close, and can throw it for another player to carry.
9. Only the carrier may plant. Plant takes 3.2 seconds. An interrupted plant resets to zero.
10. After a successful plant, the bomb stays secure for 40 seconds. If that secure finishes, conquer wins.
11. Any living protect player may defuse. Defuse takes 10 seconds. An interrupted defuse resets to zero. A successful defuse ends the round for protect.
12. If the carrier dies before planting, the bomb drops and another living conquer player can pick it up.
13. The map has two bomb sites. Conquer chooses one by planting at one of them.
14. A round lasts 180 seconds. Protect wins if the timer expires before a successful plant is secured.
15. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated.
16. Full elimination still ends a round. If round-end events happen together, objective wins, then elimination, then timer.
17. The later implementation must not invent pickup distance, throw controls, throw distance, or exact site positions as settled rules.
18. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

A passing objective run that shows server spawn on the floor, conquer pickup by walking close, throw for another carrier, plant only by the carrier in 3.2 seconds with reset on interrupt, 40-second secure, defuse by a living protect player in 10 seconds with reset on interrupt, drop on carrier death before plant, two bomb sites, protect win if the timer expires before a successful plant is secured, planted-round continuation, full elimination still ending the round, and the simultaneous-event order is the proof that this objective slice is done. Pickup distance, throw controls, throw distance, and exact site positions stay open.

## Open details

These are unstated. Do not treat them as settled rules in this slice:

- Pickup distance
- Throw controls
- Throw distance
- Exact site positions
- Bomb spawn coordinates on the floor
- New protocol message names for pickup, throw, plant, defuse, and bomb state
- Character names, health values, basic-attack damage values, speed values, and skill effects, which stay open on [Combat, input, and death](combat-input-death.md)
- What besides the settled interrupt-reset rule counts as interrupting a plant or a defuse

Pickup distance, throw controls, throw distance, and exact site positions are open on purpose. A later implementation must not invent those values as settled rules. They do not change the bomb-plant objective, the 3.2-second plant, the 40-second secure, the 10-second defuse, the reset-to-zero rules, the two bomb sites, the 180-second round, the planted-round continuation, full elimination still ending a round, or the simultaneous-event order on this page.

Crystal claim is no longer the settled objective.

## Related pages

- [Match and round phases](match-and-round-phases.md)
- [Isometric arena](isometric-arena.md)
- [Combat, input, and death](combat-input-death.md)
- [Lobby](lobby.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
