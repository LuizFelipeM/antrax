# Match and round phases

[Back to index](index.md)

This page records the server-authoritative phase machine for Antrax. The lobby starts a match. The server then runs match start, live rounds, round end, intermission, match end, and return to lobby.

The settled phases are lobby, match start, round live, round end, intermission, match end, and return to lobby. Match start lasts 30 seconds. Intermission lasts 30 seconds. A live round lasts 180 seconds. Protect wins if that timer expires before a successful plant is secured. A round also ends on the bomb objective or on full elimination. If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round. If round-end events happen together, objective wins, then elimination, then timer. The bomb plant is recorded in [Round objective](round-objective.md). Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Skill effects are recorded in [Character skills](character-skills.md). Friendly fire is off. During match start, round end, intermission, and match end, players may move and change ready, and may not fight. A disconnect after match start holds that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment. The old `playerId` stays reserved until the match ends. Reconnect uses `reconnectToken` and resumes from the next round. See [Match reconnect](reconnect.md). Sides swap after 2 rounds. Spawns follow the new role after the swap. Dead players stay dead until the round ends. The match is first to 3 round wins. After a match starts, a late joiner is accepted while a non-reserved slot is open, assigned a side immediately, fills the smaller side or either open side on a tie, and cannot play until the next round. A late join cannot take a reserved slot. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A seventh concurrent join is refused. Crystal claim is no longer the settled objective. The bomb is built. The phase check proves the timer end.

During match start, round end, intermission, and match end, players may move and change ready, and may not fight. A disconnect after match start holds that player. The match continues short-handed. Remaining players keep their sides. Sides swap after 2 rounds. The match is first to 3 round wins. After match end, players return to the lobby.

Display names must be unique. Idle timeout is 3 minutes. Protocol message names are `phase`, `timer`, `sides`, and `score`.

Before any harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The lobby puts joined players on a 3v3 lobby, has the server assign conquer or protect, and starts a match only when at least 2 connected players have even sides and every connected player has readied. See [Lobby](lobby.md).

This slice adds the phase machine that takes over after that lobby start: match start, live rounds, round end, intermission, side swap, late join, match end, and return to lobby. Camera, movement, and role spawns are recorded in [Isometric arena](isometric-arena.md). Each player's camera is semi-fixed: it follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Skill effects are recorded in [Character skills](character-skills.md). The bomb plant is recorded in [Round objective](round-objective.md). Crystal claim is no longer the settled objective.

## Starting point

See [Architecture](architecture.md), [Harness](harness.md), [Session up to 3v3](session-up-to-3v3.md), and [Lobby](lobby.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (UDP RPC)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Messages: `join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, `move`, `aim`, `arena`, `character`, `attack`, `skill`, `combat`, `bomb`, `bomb_throw`, `bomb_plant`, `bomb_defuse`, `error`
- `join_ack` returns a server-assigned `playerId`
- One dedicated server process is one session of currently joined players
- Six clients can stay connected at once and read the same session view
- A two-client join still works
- `session_state` lists each joined player's `playerId` and `name`
- Empty slots stay empty. The session view does not list bots
- A seventh concurrent join is refused. See [Lobby](lobby.md)
- Lobby start is recorded in [Lobby](lobby.md)
- One-client check: `dotnet run --project src/Antrax.Cli -- check`
- Two-player session check: `dotnet run --project src/Antrax.Cli -- session-check`
- Six-client roster check: `dotnet run --project src/Antrax.Cli -- roster-check`
- Lobby check: `dotnet run --project src/Antrax.Cli -- lobby-check`
- Phase check: `dotnet run --project src/Antrax.Cli -- phase-check`
- Arena check: `dotnet run --project src/Antrax.Cli -- arena-check`
- Combat check: `dotnet run --project src/Antrax.Cli -- combat-check`
- Bomb check: `dotnet run --project src/Antrax.Cli -- bomb-check`
- Match check: `dotnet run --project src/Antrax.Cli -- match-check`

The live loop includes the lobby, these phases, the isometric arena, combat, and the bomb plant.

## Scope

This slice covers:

- A server-authoritative phase machine with lobby, match start, round live, round end, intermission, match end, and return to lobby
- Match start from the lobby rules already recorded
- Match start lasting 30 seconds
- Intermission lasting 30 seconds
- A live-round timer of 180 seconds
- Protect wins the round if that timer expires before a successful plant is secured
- A round also ends on the bomb objective or on full elimination
- If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round
- If round-end events happen together, objective wins, then elimination, then timer
- Ready changes with no fighting during match start, round end, intermission, and match end
- A disconnect after match start that holds that player, continues the match short-handed, and leaves remaining players on their current sides
- Sides swap after 2 rounds have been played
- Spawns follow the new role after the swap
- Dead players stay dead until the round ends
- Friendly fire is off
- During match start, round end, intermission, and match end, players may move and change ready, and may not fight
- The match is first to 3 round wins, then return to lobby
- A late joiner accepted while a non-reserved slot is open, assigned immediately to the side with fewer players, random only on a tie, and unable to play until the next round
- A late join cannot take a reserved slot
- A 1v1 start plus one late join is 2v1, and that 2v1 is correct
- A seventh concurrent join is refused
- Unique display names and a 3-minute idle timeout
- Protocol messages `phase`, `timer`, `sides`, and `score`
- The existing one-client, two-player, six-client, and lobby harnesses remaining green

This slice does not cover:

- Implementing the bomb. The bomb plant is recorded in [Round objective](round-objective.md)
- Health values, damage values, speed values, skill effects, or character names
- Changing the isometric arena. Camera, movement, and role spawns are recorded in [Isometric arena](isometric-arena.md)
- Implementing combat. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md)
- Inventing character health or damage
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project

A legal match start remains 1v1, 2v2, or 3v3.

## Server authority

The dedicated C# server owns the phase, the timers, side assignment, the side swap, round and match score, who may play, and who may fight.

Clients send intent. A client does not choose the phase, start or stop a timer, declare a round winner, declare a match winner, assign a side, or mark fight permission.

## Phases

| Phase | What it is |
| --- | --- |
| Lobby | Players wait. Match start uses the lobby rules. |
| Match start | The match has begun. Round wins start at 0. This phase lasts 30 seconds. |
| Round live | The current round is in play. The 180-second timer runs. Fighting is allowed. |
| Round end | The server has closed the round and awarded it. |
| Intermission | The match continues. This phase lasts 30 seconds. |
| Match end | One team has reached 3 round wins. |
| Return to lobby | Players leave the finished match and wait in the lobby again. |

The server moves through those phases in this order:

1. Players wait in the lobby.
2. When the lobby start rules are met, the server enters match start for 30 seconds.
3. The server enters round live for the first round.
4. A settled round-end event moves the server to round end.
5. If neither team has 3 round wins, the server enters intermission for 30 seconds, then round live for the next round.
6. If a team has 3 round wins, the server enters match end.
7. After match end, the server returns players to the lobby.

Round live, round end, and intermission repeat until match end. After 2 rounds have been played, the next round uses swapped sides.

`lobby_state.phase` stays `lobby` or `started` so the lobby harness keeps its current meaning. The detailed match phase is on the `phase` message.

## Lobby

The lobby phase uses the rules in [Lobby](lobby.md).

A match does not start from the lobby while the connected count is 1, 3, or 5, or while any connected player has not readied.

On return to lobby, ready flags clear and sides unassign. The next match starts only when the lobby start rules are met again.

## Match start

The server enters match start from the lobby only when every connected player has readied, the connected count is at least 2, and the sides are even.

At match start, both teams have 0 round wins. Sides are the sides assigned for this match. No round has been played yet. Match start lasts 30 seconds. Then the first live round starts.

During match start, players may move and change ready, and may not fight. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Movement uses the arena slice in [Isometric arena](isometric-arena.md).

Players who were in the lobby at match start may play the first round on their assigned sides. A player who joins after the match has started follows the late-join rule below.

## Round live

A live round is one contest on the shared map. Conquer plants a bomb to gather the crystals. Protect stops that plant. See [Round objective](round-objective.md).

The live round lasts 180 seconds. The server owns that timer. The timer runs while the round is live and no bomb is planted. Protect wins if that timer expires before a successful plant is secured. If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round.

During a live round:

- Each playing player is on conquer or protect for the current round.
- Spawns follow the current role. After the side swap, spawns follow the new role. Conquer spawns at x = -24. Protect spawns at x = 24. Each side has three slots at y = -6, 0, and 6. See [Isometric arena](isometric-arena.md).
- The conquer team tries to plant a bomb to gather the crystals. The protect team tries to stop that plant.
- A dead player stays dead until the round ends.
- A player may not change ready.
- A disconnect is a death in the round. The bomb drops and items are lost. The player is held, and the old `playerId` stays reserved until the match ends. The round continues short-handed while that side still has a living player. Before a plant, a side emptied by disconnects loses by elimination. After a plant, emptying protect does not end the round. Remaining players keep their sides.
- A player who joined after match start cannot play until the next round.

How players move and aim is recorded in [Isometric arena](isometric-arena.md). Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it. How they fight, the first kit, friendly fire, and death are recorded in [Combat, input, and death](combat-input-death.md). Players may fight during a live round. Skill effects are recorded in [Character skills](character-skills.md). This phase records that a round is live, timed, and closed only by a settled round-end event. The bomb-plant method is recorded in [Round objective](round-objective.md). The first phase proof ends a live round when the 180-second timer expires. Elimination and objective ends are built.

## Round end

The server ends a live round when any one of these happens:

- The bomb objective ends the round.
- One side is fully eliminated.
- The 180-second round timer expires before a successful plant is secured.

When the timer expires before a successful plant is secured, protect wins the round.

Conquer plants a bomb to gather the crystals. Protect stops that plant. A finished 40-second secure after a successful plant ends the round for conquer. A defuse ends the round for protect. Protect eliminating the other team before the plant also ends the round for protect. The plant, secure, and defuse rules are recorded in [Round objective](round-objective.md). Crystal claim is no longer the settled objective.

Before a plant, full elimination still ends the round. The side that is not fully eliminated wins the round. After a plant, eliminating protect does not end the round. Protect can still defuse. Conquer wins when the bomb stays secure. Combat death is recorded in [Combat, input, and death](combat-input-death.md). A player dies when health reaches 0. Friendly fire is off.

If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round. The 180-second timer does not end that planted round by itself. The bomb slice produces those events.

If two settled round-end events happen together, the server uses this order: objective, then elimination, then timer.

The server awards the round to the winner and adds 1 to that team's round wins. A round has one winner.

If a team then has 3 round wins, the server enters match end. Otherwise the server enters intermission.

During round end, players may move and change ready, and may not fight.

Round end lasts 5 seconds and match end lasts 10 seconds. The `timer` message reports their remaining seconds. See [Match HUD](match-hud.md).

## Timer

Match start lasts 30 seconds. Intermission lasts 30 seconds. A live round lasts 180 seconds.

Protect wins the round if the timer expires before a successful plant is secured.

If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round.

The `timer` message reports the remaining whole seconds of the current timed phase. Untimed phases report 0, and so does a live round after the bomb is planted.

The server is the clock. A client does not declare that a timer has expired.

## Objective and elimination as round-end events

A round ends on the bomb objective or on full elimination, as well as on timer expiry before a successful plant is secured.

This slice records those end events and the settled winners:

- Timer expiry before a successful plant is secured: protect wins.
- The 40-second secure after a successful plant finishes: conquer wins.
- Protect defuses the planted bomb: protect wins.
- Protect eliminates the other team before the plant: protect wins.
- One side fully eliminated before a plant: the other side wins.
- Conquer fully eliminated after a plant: protect wins.
- Protect fully eliminated after a plant: the round stays live. Protect can still defuse. Conquer wins when the bomb stays secure.

If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round.

Before a plant, full elimination still ends a round.

If round-end events happen together, objective wins, then elimination, then timer.

The bomb is built. Health, damage, and elimination are built. The phase check proves the timer end. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). The bomb plant is recorded in [Round objective](round-objective.md). Combat and the objective use the round-end events on this page. They must not invent a different timer length or a different timer winner. Crystal claim is no longer the settled objective.

## Death until round end

A dead player stays dead until the round ends.

Death does not remove that player from the match. The player remains on the assigned side. That player does not return to play during the same live round. That player does not fight while dead. See [Combat, input, and death](combat-input-death.md).

When the round ends, the stay-dead rule for that round is over. At the next live round, players who are still in the match spawn for the current role. Conquer spawns at x = -24. Protect spawns at x = 24. Each side has three slots at y = -6, 0, and 6. See [Isometric arena](isometric-arena.md). This page records that spawns follow the current role, including the new role after the swap.

## Disconnect after match start

A disconnect after match start holds that player. The old `playerId` stays reserved until the match ends. The match continues short-handed. Remaining players keep their sides. Reconnect uses `reconnectToken` and resumes from the next round. See [Match reconnect](reconnect.md).

That rule covers match start, round live, round end, intermission, and match end. The remaining connected players stay in the match. The match does not return to the lobby because one player dropped. The server does not add a bot to replace the disconnected player. The server does not move a remaining player to the other side. A late join cannot take the reserved slot.

During a live round, that live round still ends on the bomb objective, on full elimination, or on the 180-second timer. Protect still wins if the timer expires before a successful plant is secured. If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round. If round-end events happen together, objective wins, then elimination, then timer.

After match end, players return to the lobby. A lobby disconnect after that return uses the lobby disconnect rule: remove that player and stay in the lobby. See [Lobby](lobby.md).

## Late join

After a match starts, a new join is accepted while a non-reserved slot is open. The server assigns that player a side immediately. That player cannot play until the next round. A late join cannot take a reserved slot.

The late join goes to the side with fewer players. Only on a tie does the server pick randomly among sides that still have an open slot. Each side still has at most three slots. A 1v1 match plus one late join becomes 2v1 on the smaller side. That 2v1 is correct.

A seventh concurrent join is refused.

## Side swap

Sides swap after 2 rounds have been played.

After round 1 and round 2, each player who stays in the match changes between conquer and protect. Round 3 and later rounds use the swapped sides.

A late joiner who already has a side swaps with that side after 2 rounds, the same as the other players on that side.

## Intermission

After a round ends, if neither team has 3 round wins, the server enters intermission for 30 seconds.

During intermission, players may move and change ready, and may not fight.

If 2 rounds have been played, the side swap happens before the next live round.

A late joiner who could not play the previous round may play the next live round after intermission, on the side the server assigned.

## Match end

The match is first to 3 round wins.

When one team reaches 3 round wins, the server enters match end. During match end, players may move and change ready, and may not fight. Players then return to the lobby.

First to 3 can happen on round 3, 4, or 5. After 2 rounds, the highest possible score is 2, so the match does not end before the side swap. With timer-only round ends, protect wins rounds 1 and 2, sides swap, and the team that started on conquer can then reach 3.

## Return to lobby

After match end, players return to the lobby.

Round wins from that match do not carry into the next match. Ready flags clear. Sides unassign until the next match start.

## Names, ids, and idle timeout

Display names must be unique among currently joined players and reserved match holds. A join that repeats a name already in the session is refused.

A lobby disconnect still issues a new `playerId` on the next join. During a match, the old `playerId` stays reserved until the match ends.

A connection that sends no protocol message for 3 minutes is closed. A lobby idle timeout removes that player. A match idle timeout holds that player with the same rules as any other match disconnect.

## Protocol for this slice

Keep the live UDP RPC path.

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `phase` | Ask for the current match phase. Requires a prior join. |
| Server → client | `phase` | Reply with `phase`, `canFight`, and `round`. |
| Client → server | `timer` | Ask for remaining seconds. Requires a prior join. |
| Server → client | `timer` | Reply with `timer`. |
| Client → server | `sides` | Ask for current sides. Requires a prior join. |
| Server → client | `sides` | Reply with players, sides, `canPlay`, and `swapped`. |
| Client → server | `score` | Ask for round wins. Requires a prior join. |
| Server → client | `score` | Reply with `conquerScore` and `protectScore` for the current sides. |

The server remains the source of phase, timer, side, swap, score, round winner, and match winner. A client must not be trusted to set those.

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, and `error` keep their current meaning. Existing harnesses still succeed.

A client that has not joined does not take match actions. The server replies with `error`, using the same "join required" rule as ping.

## Compatibility with the current harness

`dotnet run --project src/Antrax.Cli -- check` still succeeds and prints `HARNESS_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- session-check` still succeeds and prints `HARNESS_SESSION_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- roster-check` still succeeds and prints `HARNESS_ROSTER_CHECK_OK`.

That check still means: the one-client check stays green, two headless clients join the same server at once, both receive different `playerId` values, both stay connected, both read the same session view, and one disconnect leaves the other client able to ping/pong. A passing run prints `HARNESS_SESSION_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- roster-check` must still succeed after this slice is implemented.

That check still means: the one-client and two-player checks stay green, six headless clients join the same server at once, all six receive different `playerId` values, all six stay connected, all six read the same session view of those six players, and one disconnect leaves the other five connected. A passing run prints `HARNESS_ROSTER_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- lobby-check` must still succeed after this slice is implemented.

That check still means: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. A passing run prints `HARNESS_LOBBY_CHECK_OK`.

The implementation step may update harness scripts so those paths still prove the same rules. It must also keep the harness able to prove the phase machine. The bomb plant is recorded in [Round objective](round-objective.md) and is not implemented by the phase step. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md) and are not implemented by the phase step. The bomb check proves the objective ends. The first phase proof must still use the settled timer winner: protect wins if the timer expires before a successful plant is secured.

The harness remains a development harness. It is not an in-game bot.

## What the harness proves

The headless harness proves all of the following, with no editor and no human at the machine:

1. The existing one-client check still passes.
2. The existing two-player session check still passes.
3. The existing six-client roster check still passes.
4. The existing lobby check still passes.
5. After a legal lobby start, the server moves through match start into a live round.
6. Match start lasts 30 seconds. Intermission lasts 30 seconds. A live round uses a 180-second timer. If that timer expires before a successful plant is secured, protect wins the round.
7. During match start and intermission, a player may change ready. During a live round, ready is rejected. Fighting is not allowed outside a live round.
8. A disconnect after match start holds that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment.
9. After 2 rounds, sides swap.
10. The match ends when one team reaches 3 round wins. Players then return to the lobby.
11. After a match starts, a late joiner is accepted while a non-reserved slot is open, assigned a side immediately, fills the smaller side or either open side on a tie, and cannot play until the next round. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A late join cannot take a reserved slot.
12. Display names must be unique. Idle timeout is 3 minutes. During a match the old `playerId` stays reserved until the match ends.
13. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

This page still records the settled bomb-plant and combat round-end rules: a round also ends on the bomb objective or on full elimination; if the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round; if round-end events happen together, objective wins, then elimination, then timer; a dead player stays dead until the round ends; friendly fire is off; spawns for the next round follow the new role; a seventh concurrent join is refused. Those rules stay. The bomb plant itself is recorded in [Round objective](round-objective.md). Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). The phase check proves the timer end. The bomb is built.

Run that proof with:

```bash
dotnet run --project src/Antrax.Cli -- phase-check
```

A passing run prints `HARNESS_PHASE_CHECK_OK`. The earlier checks still print their own success lines.

That check uses a test-only clock speedup. The game timings on this page stay the same in game seconds, and production runs in real time. See [Harness](harness.md).

A passing phase run that shows lobby start, a timed live round, protect win if the timer expires before a successful plant is secured, short-handed continue after a live-round disconnect with no side reassignment, swap after 2 rounds, first to 3, late join waiting until the next round, unique names, unused player ids, idle timeout, and return to lobby is the proof that this phase slice is done. The bomb is proved by the bomb check. Combat is proved by the combat check. The phase check proves the timer end. Elimination and objective ends are built. The planted-round continuation and the simultaneous-event order stay recorded on this page.

## Open details

These stay for later slices. This slice does not invent them:

- Skill effects are recorded in [Character skills](character-skills.md)
- Final map art, which stays open on [Isometric arena](isometric-arena.md)

Match start lasting 30 seconds, intermission lasting 30 seconds, movement and ready changes with no fighting during match start, round end, intermission, and match end, protocol names `phase`, `timer`, `sides`, and `score`, unique display names, a reserved match `playerId` until match end, and idle timeout of 3 minutes are settled. Later specs must ask for the still-open details before implementation. They do not change the 180-second timer, the protect win if that timer expires before a successful plant is secured, the planted-round continuation, the simultaneous-event order, the seventh-join refusal, the smaller-side late join, the 2v1 roster after a 1v1 start plus one late join, post-start disconnect hold with no side reassignment, friendly fire off, or the phase list on this page. Crystal claim is no longer the settled objective. Match reconnect is recorded in [Match reconnect](reconnect.md).

A seventh concurrent join is refused. That rule is settled.

## Related pages

- [Match reconnect](reconnect.md)
- [Match HUD](match-hud.md)
- [Round objective](round-objective.md)
- [Combat, input, and death](combat-input-death.md)
- [Isometric arena](isometric-arena.md)
- [Lobby](lobby.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
