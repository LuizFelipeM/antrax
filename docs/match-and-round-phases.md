# Match and round phases

[Back to index](index.md)

This page specifies the server-authoritative phase machine for Antrax. It does not implement the phases.

The settled phases are lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if that timer expires before a successful plant is secured. A round also ends on the bomb objective or on full elimination. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated. If round-end events happen together, objective wins, then elimination, then timer. The bomb plant is specified in [Round objective](round-objective.md). Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). Character names, health values, damage values, speed values, and skill effects stay open. Friendly fire is off. During match start, round end, intermission, and match end, players may move and change ready, and may not fight. A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment. Sides swap after 2 rounds. Spawns follow the new role after the swap. Dead players stay dead until the round ends. The match is first to 3 round wins. After a match starts, a late joiner is accepted while fewer than six players are connected, assigned a side immediately, fills the smaller side or either open side on a tie, and cannot play until the next round. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A seventh concurrent join is refused. Crystal claim is no longer the settled objective.

Before any later harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The lobby spec puts joined players on a 3v3 lobby, has the server assign conquer or protect, and starts a match only when at least 2 connected players have even sides and every connected player has readied. See [Lobby](lobby.md).

This spec adds the phase machine that takes over after that lobby start: match start, live rounds, round end, intermission, side swap, late join, match end, and return to lobby. Camera, movement, and role spawns are specified in [Isometric arena](isometric-arena.md). Each player's camera is semi-fixed: it follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). Character names, health values, damage values, speed values, and skill effects stay open. The bomb plant is specified in [Round objective](round-objective.md). Crystal claim is no longer the settled objective.

## Starting point on master

Read this against the six-client session and the lobby spec already on master. See [Architecture](architecture.md), [Harness](harness.md), [Session up to 3v3](session-up-to-3v3.md), and [Lobby](lobby.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (TCP newline JSON)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Current messages: `join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `error`
- `join_ack` returns a server-assigned `playerId`
- One dedicated server process is one session of currently joined players
- Six clients can stay connected at once and read the same session view
- A two-client join still works
- `session_state` lists each joined player's `playerId` and `name`
- Empty slots stay empty. The session view does not list bots
- A seventh concurrent join is refused. See [Lobby](lobby.md)
- Lobby start is recorded in [Lobby](lobby.md)
- One-client check: `./scripts/harness/run-check.sh`
- Two-player session check: `./scripts/harness/run-session-check.sh`
- Six-client roster check: `./scripts/harness/run-roster-check.sh`
- Lobby check: `./scripts/harness/run-lobby-check.sh`

Until this slice is implemented, the live loop remains the lobby. The lobby is built. These phases are specified. They are not built yet.

## Scope

This slice covers:

- A server-authoritative phase machine with lobby, match start, round live, round end, intermission, match end, and return to lobby
- Match start from the lobby rules already specified
- A live-round timer of 180 seconds
- Protect wins the round if that timer expires before a successful plant is secured
- A round also ends on the bomb objective or on full elimination
- If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated
- If round-end events happen together, objective wins, then elimination, then timer
- A disconnect after match start removes that player, continues the match short-handed, and leaves remaining players on their current sides
- Sides swap after 2 rounds have been played
- Spawns follow the new role after the swap
- Dead players stay dead until the round ends
- Friendly fire is off
- During match start, round end, intermission, and match end, players may move and change ready, and may not fight
- The match is first to 3 round wins
- A late joiner is accepted after the match starts while fewer than six players are connected, assigned a side immediately, fills the smaller side or either open side on a tie, and cannot play until the next round. A 1v1 start plus one late join is 2v1, and that 2v1 is correct
- A seventh concurrent join is refused
- After match end, players return to the lobby
- The existing one-client, two-player, six-client, and lobby harnesses remaining green

This slice does not cover:

- Implementing the phases in this docs change
- Implementing the bomb. The bomb plant is specified in [Round objective](round-objective.md)
- Health values, damage values, speed values, skill effects, or character names
- Implementing the isometric arena. Camera, movement, and role spawns are specified in [Isometric arena](isometric-arena.md)
- Implementing combat. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md)
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project

A legal match start remains 1v1, 2v2, or 3v3. Those starts follow from 3v3, a minimum of 2 players, and even sides.

## Server authority

The dedicated C# server owns the phase, the round timer, side assignment, the side swap, round and match score, who is dead, and who may play.

Clients send intent. A client does not choose the phase, start or stop the timer, declare a round winner, declare a match winner, assign a side, or mark itself alive after death.

The server stays the source of truth for every phase transition named on this page.

## Phases

The settled phases are:

| Phase | What it is |
| --- | --- |
| Lobby | Players wait. Match start uses the lobby rules. |
| Match start | The match has begun. Round wins start at 0. The first live round follows. |
| Round live | The current round is in play. The 180-second timer runs. |
| Round end | The server has closed the round and awarded it. |
| Intermission | The match continues. The next live round has not started yet. |
| Match end | One team has reached 3 round wins. |
| Return to lobby | Players leave the finished match and wait in the lobby again. |

The server moves through those phases in this order:

1. Players wait in the lobby.
2. When the lobby start rules are met, the server enters match start.
3. The server enters round live for the first round.
4. A settled round-end event moves the server to round end.
5. If neither team has 3 round wins, the server enters intermission, then round live for the next round.
6. If a team has 3 round wins, the server enters match end.
7. After match end, the server returns players to the lobby.

Round live, round end, and intermission repeat until match end. After 2 rounds have been played, the next round uses swapped sides.

## Lobby

The lobby phase uses the rules in [Lobby](lobby.md).

The lobby is sized for 3v3. The server assigns conquer or protect. A match may start with at least 2 players. Sides must stay even. Empty slots stay empty. There are no in-game bots. All connected players must ready up. A lobby disconnect before a live round removes that player, and the remaining players stay in the lobby.

A match does not start from the lobby while the connected count is 1, 3, or 5, or while any connected player has not readied.

This page does not change those lobby start rules.

## Match start

The server enters match start from the lobby only when the lobby start rules are met: every connected player has readied, the connected count is at least 2, and the sides are even.

At match start, both teams have 0 round wins. Sides are the sides assigned for this match. No round has been played yet.

The first round then goes live. How long match start lasts before that first live round is open.

During match start, players may move and change ready, and may not fight. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). This page does not invent a movement number.

Players who were in the lobby at match start play that first round on their assigned sides. A player who joins after the match has started follows the late-join rule below.

## Round live

A live round is one contest on the shared map. Conquer plants a bomb to gather the crystals. Protect stops that plant. See [Round objective](round-objective.md).

The live round lasts 180 seconds. The server owns that timer. The timer runs while the round is live. Protect wins if that timer expires before a successful plant is secured. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated.

During a live round:

- Each playing player is on conquer or protect for the current round.
- Spawns follow the current role. After the side swap, spawns follow the new role.
- The conquer team tries to plant a bomb to gather the crystals. The protect team tries to stop that plant.
- A dead player stays dead until the round ends.
- A disconnect removes that player. The round continues short-handed. Remaining players keep their sides.
- A player who joined after match start cannot play until the next round. That player may play a later live round on the side the server assigned.

How players move and aim is specified in [Isometric arena](isometric-arena.md). Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it. How they fight, the first kit, friendly fire, and death are specified in [Combat, input, and death](combat-input-death.md). Players may fight during a live round. Character names, health values, damage values, speed values, and skill effects stay open. This phase records that a round is live, timed, and closed only by a settled round-end event. The bomb-plant method is specified in [Round objective](round-objective.md).

## Round end

The server ends a live round when any one of these happens:

- The bomb objective ends the round.
- One side is fully eliminated.
- The 180-second round timer expires before a successful plant is secured.

During round end, players may move and change ready, and may not fight.

When the timer expires before a successful plant is secured, protect wins the round.

Conquer plants a bomb to gather the crystals. Protect stops that plant. A finished 40-second secure after a successful plant ends the round for conquer. A defuse ends the round for protect. Protect eliminating the other team before the plant also ends the round for protect. The plant, secure, and defuse rules are specified in [Round objective](round-objective.md). Crystal claim is no longer the settled objective.

Full elimination still ends the round. The side that is not fully eliminated wins the round. Combat death is specified in [Combat, input, and death](combat-input-death.md). How health reaches death stays open until the per-character health and damage numbers are set. Friendly fire is off.

If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated. The 180-second timer does not end that planted round by itself.

The server awards the round to the winner and adds 1 to that team's round wins. A round has one winner.

If a team then has 3 round wins, the server enters match end. Otherwise the server enters intermission.

If round-end events happen together, objective wins, then elimination, then timer.

## Timer

The round timer is 180 seconds.

Protect wins the round if the timer expires before a successful plant is secured.

If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated.

The timer belongs to a live round. It does not run in the lobby, and it does not decide match end by itself. Match end is first to 3 round wins.

The server is the clock. A client does not declare that the timer has expired.

## Objective and elimination as round-end events

A round ends on the bomb objective or on full elimination, as well as on timer expiry before a successful plant is secured.

This spec records those end events and the settled winners:

- Timer expiry before a successful plant is secured: protect wins.
- The 40-second secure after a successful plant finishes: conquer wins.
- Protect defuses the planted bomb: protect wins.
- Protect eliminates the other team before the plant: protect wins.
- One side fully eliminated: the other side wins.

If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated.

Full elimination still ends a round.

If round-end events happen together, objective wins, then elimination, then timer.

This spec does not record character names, health values, or damage values. Those stay open. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). The bomb plant is specified in [Round objective](round-objective.md). That combat spec and that objective spec must use the round-end events on this page. They must not invent a different timer length or a different timer winner. Crystal claim is no longer the settled objective.

## Death until round end

A dead player stays dead until the round ends.

Death does not remove that player from the match. The player remains on the assigned side. That player does not return to play during the same live round. That player does not fight while dead. See [Combat, input, and death](combat-input-death.md).

When the round ends, the stay-dead rule for that round is over. At the next live round, players who are still in the match spawn for the current role. Exact spawn points stay open on [Isometric arena](isometric-arena.md). This page records that spawns follow the current role, including the new role after the swap.

## Disconnect after match start

A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment.

That rule covers match start, round live, round end, intermission, and match end. The remaining connected players stay in the match. The match does not return to the lobby because one player dropped. The server does not add a bot to replace the disconnected player. The server does not move a remaining player to the other side.

During a live round, that live round still ends on the bomb objective, on full elimination, or on the 180-second timer. Protect still wins if the timer expires before a successful plant is secured. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated. If round-end events happen together, objective wins, then elimination, then timer.

After match end, players return to the lobby. A lobby disconnect after that return uses the lobby disconnect rule: remove that player and stay in the lobby. See [Lobby](lobby.md).

## Late join

After a match starts, a new join is accepted while fewer than six players are connected. The server assigns that player a side immediately. That player cannot play until the next round.

The late joiner is in the match and has a side. During the current live round, that player does not play. When the next round goes live, that player may play on the assigned side.

The server chooses the side. A client does not choose it. The late join goes to the side with fewer players. Only on a tie does the server pick randomly among sides that still have an open slot. Each side still has at most three slots. A 1v1 match plus one late join becomes 2v1 on the smaller side. That 2v1 is correct. See [Lobby](lobby.md).

The session is sized for up to six clients. A seventh concurrent join is refused. That refusal applies in the lobby and after a match has started. The six connected players stay in the session. The refused client does not join, does not receive a side, and does not enter the match.

## Side swap

Sides swap after 2 rounds have been played.

After round 1 and round 2, each player who stays in the match changes between conquer and protect. The player who was conquer becomes protect. The player who was protect becomes conquer.

The swap happens after those 2 rounds, before the next live round. Round 3 and later rounds use the swapped sides.

A player cannot choose to keep the old side. The server performs the swap.

A late joiner who already has a side swaps with that side after 2 rounds, the same as the other players on that side.

## Spawns after the swap

Spawns follow the current role.

Before the swap, a player spawns on the spawn side for the role held in rounds 1 and 2. After the swap, that player spawns on the spawn side for the new role.

Exact spawn points stay open on [Isometric arena](isometric-arena.md). That page records the shared map and the fixed spawn side for each role. This page records the role rule only: spawns follow the new role after the swap.

## Intermission

After a round ends, if neither team has 3 round wins, the server enters intermission.

Intermission sits between round end and the next round live. Players stay in the match. The next live round has not started yet.

If 2 rounds have been played, the side swap happens before the next live round. Spawns for that next round follow the new role.

A late joiner who could not play the previous round may play the next live round after intermission, on the side the server assigned.

How long intermission lasts is open. During round end and intermission, players may move and change ready, and may not fight. The next live round still uses a 180-second timer.

## Match end

The match is first to 3 round wins.

When one team reaches 3 round wins, the server enters match end. That team wins the match. The other team does not continue to another round.

First to 3 can happen on round 3, 4, or 5. After 2 rounds, the highest possible score is 2, so the match does not end before the side swap. After the swap, later rounds use the swapped sides until one team reaches 3.

The server owns the score. A client does not declare match end.

During match end, players may move and change ready, and may not fight.

## Return to lobby

After match end, players return to the lobby.

The finished match is over. Round wins from that match do not carry into the next match. Players wait in the lobby again. A later match starts from that lobby under the lobby start rules.

A lobby disconnect after the return uses the lobby disconnect rule: remove that player and stay in the lobby.

Whether ready flags clear on the return, and whether sides are assigned again only at the next match start, stay with the lobby rules already specified and with the open lobby details that page still lists.

## Protocol for this slice

Keep the current TCP newline JSON framing. Later match code can extend `Antrax.Protocol`.

This spec does not name new message types. The later implementation step may add messages so a joined client can read the current phase, timer, sides, and score. Those names are open until that step.

The server remains the source of phase, timer, side, swap, death, round winner, and match winner. A client must not be trusted to set those.

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, and `error` keep their current meaning. Existing harnesses must still succeed after this slice is implemented.

A client that has not joined does not take match actions. The server replies with `error`, using the same "join required" rule as ping.

## Compatibility with the current harness

`./scripts/harness/run-check.sh` must still succeed after this slice is implemented.

That check still means: one client connects, receives `join_ack`, completes ping/pong, and the run prints `HARNESS_CHECK_OK`.

`./scripts/harness/run-session-check.sh` must still succeed after this slice is implemented.

That check still means: the one-client check stays green, two headless clients join the same server at once, both receive different `playerId` values, both stay connected, both read the same session view, and one disconnect leaves the other client able to ping/pong. A passing run prints `HARNESS_SESSION_CHECK_OK`.

`./scripts/harness/run-roster-check.sh` must still succeed after this slice is implemented.

That check still means: the one-client and two-player checks stay green, six headless clients join the same server at once, all six receive different `playerId` values, all six stay connected, all six read the same session view of those six players, and one disconnect leaves the other five connected. A passing run prints `HARNESS_ROSTER_CHECK_OK`.

`./scripts/harness/run-lobby-check.sh` must still succeed after this slice is implemented.

That check still means: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. A passing run prints `HARNESS_LOBBY_CHECK_OK`.

The implementation step may update harness scripts so those paths still prove the same rules. It must also extend the harness so the phase machine can be proved. Combat numbers are not required for that first phase proof, because those details stay open. The bomb plant is specified in [Round objective](round-objective.md) and is not implemented by the phase step. The phase proof may use a later test event for objective or elimination only after those later specs define how those events are produced. The first phase proof must still use the settled timer winner: protect wins if the timer expires before a successful plant is secured.

The harness remains a development harness. It is not an in-game bot.

## What the later implementation step must prove

The implementation step for this spec must prove all of the following with a headless harness, with no editor and no human at the machine:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. The existing two-player session check still passes: two clients join one dedicated server, receive different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other able to ping/pong. `HARNESS_SESSION_CHECK_OK`.
3. The existing six-client roster check still passes: six clients join one dedicated server, receive six different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other five able to ping/pong. `HARNESS_ROSTER_CHECK_OK`.
4. The existing lobby check still passes: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. `HARNESS_LOBBY_CHECK_OK`.
5. After a legal lobby start, the server moves through match start into a live round.
6. A live round uses a 180-second timer. If that timer expires before a successful plant is secured, protect wins the round. If the bomb is planted, the round continues until the 40-second secure finishes, protect defuses, or the planted side is fully eliminated.
7. A live round also ends on the bomb objective or on full elimination, once those later specs define how those events are produced. If round-end events happen together, objective wins, then elimination, then timer. This spec does not require a character name, health value, or damage value. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). The bomb plant itself is specified in [Round objective](round-objective.md).
8. A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment.
9. After 2 rounds, sides swap. Spawns for the next round follow the new role.
10. A dead player stays dead until the round ends.
11. The match ends when one team reaches 3 round wins. Players then return to the lobby.
12. After a match starts, a late joiner is accepted while fewer than six players are connected, assigned a side immediately, fills the smaller side or either open side on a tie, and cannot play until the next round. A 1v1 start plus one late join is 2v1, and that 2v1 is correct.
13. A seventh concurrent join is refused. The six connected players stay in the session.
14. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

A passing phase run that shows lobby start, a timed live round, protect win if the timer expires before a successful plant is secured, planted-round continuation, the simultaneous-event order, short-handed continue after a post-start disconnect with no side reassignment, swap after 2 rounds, first to 3, late join to the side with fewer players and waiting until the next round, seventh-join refusal, and return to lobby is the proof that this phase slice is done. The bomb object, plant, and defuse stay for the later objective implementation. Character names, health, damage, speed, and skill effects stay for later steps. Combat, input, and death are specified in [Combat, input, and death](combat-input-death.md). During match start, round end, intermission, and match end, players may move and change ready, and may not fight.

## Open details

These are unstated. Do not treat them as settled rules in this slice:

- Pickup distance, throw controls, throw distance, and exact bomb-site positions, which stay open on [Round objective](round-objective.md)
- Character names, health values, basic-attack damage values, speed values, and skill effects
- How long match start lasts before the first live round
- How long intermission lasts
- New protocol message names for phase, timer, sides, and score
- Whether player ids are reused after a disconnect
- Whether display names must be unique
- An idle or heartbeat timeout
- Exact spawn points, which stay open on [Isometric arena](isometric-arena.md)
- Map size, spawn coordinates, camera angle or height, collision, and map art, which stay open on [Isometric arena](isometric-arena.md)
- Speed values for each character, which stay open on [Combat, input, and death](combat-input-death.md)
- Skills beyond the first basic attack, which stay open on [Combat, input, and death](combat-input-death.md)

Character names, health, damage, speed, skill effects, and intermission length are open on purpose. Later specs must ask for those details before implementation. They do not change the 180-second timer, the protect win if that timer expires before a successful plant is secured, the planted-round continuation, the simultaneous-event order, the seventh-join refusal, the smaller-side late join, the 2v1 roster after a 1v1 start plus one late join, post-start disconnect removal with no side reassignment, movement and ready changes outside a live round, no fighting outside a live round, or the phase list on this page. Crystal claim is no longer the settled objective.

A seventh concurrent join is refused. That rule is settled.

## Related pages

- [Round objective](round-objective.md)
- [Combat, input, and death](combat-input-death.md)
- [Isometric arena](isometric-arena.md)
- [Lobby](lobby.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
