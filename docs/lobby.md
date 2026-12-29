# Lobby

[Back to index](index.md)

This page records the lobby slice for Antrax. Joined players wait in a lobby sized for 3v3. Each side has up to three slots. The server assigns conquer or protect randomly when a match is about to start. After a match starts, a new join is accepted while a non-reserved slot is open, and that player is assigned a side immediately. The late join goes to the side with fewer players. Only on a tie does the server pick randomly among sides that still have an open slot. That player cannot play until the start of the next round. A late join cannot take a reserved slot. A player cannot change side. A player may clear ready until the match starts. During match start, round end, intermission, and match end, players may move and change ready, and may not fight. A match may start with at least 2 players. Sides must stay even at match start. An odd player count may join and stays in the lobby. A seventh join is refused. Empty slots stay empty. There are no in-game bots. All connected players must ready up. A lobby disconnect before a live round removes that player, and the remaining players stay in the lobby. A disconnect after match start holds that player, the match continues short-handed, and remaining players keep their sides. See [Match reconnect](reconnect.md).

Before any harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The merged session holds up to six joined clients on one dedicated server, with unique player ids and a shared session view. Empty slots stay empty. See [Session up to 3v3](session-up-to-3v3.md).

This slice adds the lobby on that session: side slots, server assignment of conquer or protect at match start, even-side start with at least 2 players, ready-up, clear ready, odd-count stay, seventh-join refusal, lobby disconnect removal, a late join after match start that fills the smaller side, and a disconnect after match start that leaves the match short-handed. Match and round phases are recorded in [Match and round phases](match-and-round-phases.md). The isometric arena is recorded in [Isometric arena](isometric-arena.md). The bomb plant is recorded in [Round objective](round-objective.md). Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). That combat slice is built. The late-join play restriction is enforced by the phase machine: a late join cannot play until the next round.

## Current lobby

See [Architecture](architecture.md), [Harness](harness.md), and [Session up to 3v3](session-up-to-3v3.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (UDP RPC)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Messages: `join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, `move`, `aim`, `arena`, `character`, `attack`, `skill`, `combat`, `bomb`, `bomb_throw`, `bomb_plant`, `bomb_defuse`, `error`
- `join_ack` returns a server-assigned `playerId`
- One dedicated server process is one session of currently joined players
- After join, those players are in the lobby until a match starts
- Six clients can stay connected at once. A seventh join is refused
- An odd player count may join and stays in the lobby
- Sides stay unassigned until a match is about to start
- The server assigns conquer or protect randomly at that moment
- After a match starts, a new join is accepted while a non-reserved slot is open
- That late join is assigned a side immediately, filling the side with fewer players, or either open side on a tie
- A player who joins after match start cannot play until the start of the next round
- A late join cannot take a reserved slot
- Display names must be unique. Idle timeout is 3 minutes
- A disconnect after match start holds that player. The old `playerId` stays reserved until the match ends. The match continues short-handed. Remaining players keep their sides
- A client cannot choose or change side
- All connected players must ready up. A player may clear ready until the match starts
- A match starts only with 2, 4, or 6 connected players, even sides, and every connected player ready
- A match does not start with 1, 3, or 5 players
- Empty slots stay empty. The lobby view does not list bots
- A lobby disconnect removes that player. The remaining players stay in the lobby
- A disconnect after match start holds that player. The match continues short-handed. Sides are not reassigned
- One-client check: `dotnet run --project src/Antrax.Cli -- check`
- Two-player session check: `dotnet run --project src/Antrax.Cli -- session-check`
- Six-client roster check: `dotnet run --project src/Antrax.Cli -- roster-check`
- Lobby check: `dotnet run --project src/Antrax.Cli -- lobby-check`

The live loop includes this lobby. The one-client, two-player, and six-client harnesses remain the connectivity checks.

## Scope

This slice covers:

- A lobby on one dedicated C# server session
- Up to three slots per side
- Server assignment of conquer or protect, randomly, when a match is about to start
- After a match starts, immediate side assignment for a join accepted while a non-reserved slot is open
- A late join fills the side with fewer players, and picks randomly among open sides only on a tie
- A player cannot change side
- A player may clear ready until the match starts
- A match start with at least 2 players
- Even sides only
- An odd player count may join and stays in the lobby
- A match still cannot start with 1, 3, or 5 players
- A seventh join is refused
- After a match starts, a new join is accepted while a non-reserved slot is open, and that player is assigned a side immediately
- A player who joins after match start cannot play until the start of the next round
- A late join cannot take a reserved slot
- No in-game bots
- All connected players must ready up
- A lobby disconnect before a live round removes that player, and the remaining players stay in the lobby
- A disconnect after match start holds that player, the match continues short-handed, and remaining players keep their sides
- The existing one-client, two-player, and six-client harnesses remaining green

This slice does not cover:

- Match and round phases, which are recorded in [Match and round phases](match-and-round-phases.md)
- Round timer, score, side swap, or return to lobby after a match
- The isometric arena, which is recorded in [Isometric arena](isometric-arena.md)
- Implementing combat. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md)
- The bomb objective, which is recorded in [Round objective](round-objective.md)
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project

A legal match start is 1v1, 2v2, or 3v3. Those starts follow from 3v3, a minimum of 2 players, and even sides.

## Lobby

One running dedicated server process is one session. After join, the players in that session are in the lobby until a match starts.

The lobby is sized for 3v3. Conquer has up to three slots. Protect has up to three slots. Six joined humans is the full lobby. A seventh concurrent join is refused.

The session may still hold one joined client. A match may not start with one player. The minimum to start is 2 players.

The server stays authoritative. Clients send intent. The server owns player ids, who is in the lobby, side assignment, ready state, and whether a match may start.

## Slots and sides

The two sides are conquer and protect.

Each side has up to three slots. A slot holds one joined player, or it stays empty.

When fewer than six players are in the lobby, the unused slots stay empty. The server does not add a player to fill a slot.

A short-handed lobby may have one occupied slot on each side, two occupied slots on each side, or three occupied slots on each side. A 2v1 split is not a legal lobby for a match start.

Until a match is about to start, joined players have no side. Slots fill only after that assignment.

## Server assigns conquer or protect

The server assigns each lobby player to conquer or protect. A client does not choose its side.

The assigned side is lobby state owned by the server. Clients may read that assignment. They may not set it.

The server assigns sides randomly when a match is about to start. A match is about to start when every connected player is ready, the connected count is at least 2, and that count is even. Until that moment, lobby players stay unassigned.

A player cannot change side. After assignment, the side stays with that player for this lobby handoff. This slice does not swap sides.

## Join after match start

After a match starts, a new join is accepted while a non-reserved slot is open and a side still has an open slot. A late join cannot take a reserved slot. The server assigns that player conquer or protect immediately. The client does not choose the side.

The late join goes to the side with fewer players. Only on a tie does the server pick randomly among sides that still have an open slot. Each side still has at most three slots. The join is refused when no side has an open slot. The seventh-join refusal stays.

A 1v1 match plus one late join becomes 2v1 on the smaller side. That 2v1 is correct. The server does not refuse it and does not reassign existing players.

A player who joins after the match has started cannot play until the start of the next round. The phase machine enforces that restriction. See [Match and round phases](match-and-round-phases.md).

A seventh join is still refused after a match has started. The six connected players stay in the started match.

## Minimum players and even sides

A match may start with at least 2 players. Sides must stay even.

For this lobby slice, that means:

- Two connected players may start. That is the 1v1 case.
- Four connected players may start. That is the 2v2 case.
- Six connected players may start. That is the full 3v3 case.
- One connected player may not start.
- Three or five connected players may not start, because sides would be uneven.
- The lobby does not create extra players to make the sides even.

One, three, or five joined clients may still exist as lobby membership, including after a disconnect. Those counts may join. They stay in the lobby. They are not a match start.

The lobby does not refuse a join because the current count is odd.

## Seventh join

The lobby holds at most six joined clients.

A seventh concurrent join is refused. The server replies with `error`. The six joined players stay in the lobby.

## No in-game bots

The lobby contains only joined human clients. A development harness client is a test process, not an in-game bot.

When fewer than six clients are joined, the empty slots stay empty. The server does not add a bot player, a bot name, or a bot `playerId` to fill a side toward 3v3.

Empty slots do not ready up. A bot does not ready up for a missing human. Only connected players ready up.

## Ready-up

All connected players must ready up.

A match starts from the lobby only when every player currently connected in that lobby has readied, the connected count is at least 2, and the sides are even. Display names must be unique among currently joined players.

If any connected player has not readied, the lobby does not start a match. The players stay in the lobby.

Ready-up is per connected player. The server records whether each connected player is ready. A client does not mark another player ready.

A player may clear ready until the match starts. After the match starts, ready-up for that start is finished. During match start, round end, intermission, and match end, players may move and change ready, and may not fight. See [Match and round phases](match-and-round-phases.md) and [Combat, input, and death](combat-input-death.md).

After a lobby disconnect, the remaining connected players are the set that must ready up.

## Lobby disconnect before a live round

A lobby disconnect before a live round removes that player. The remaining players stay in the lobby.

The disconnected player leaves lobby membership. The remaining connected players stay connected. The lobby does not end because one player dropped.

If that disconnect leaves fewer than 2 players, or leaves uneven sides, the remaining players stay in the lobby and a match does not start.

If that disconnect leaves an even count of at least 2, and every remaining connected player is already ready, the match may start.

This rule applies in the lobby, before a match starts.

## Disconnect after match start

A player who disconnects after match start is held. The old `playerId` stays reserved until the match ends. The match continues short-handed. Remaining players keep their sides. The server does not reassign sides on that disconnect. Reconnect uses `reconnectToken` and resumes from the next round. See [Match reconnect](reconnect.md).

The same short-handed continue applies during a live round. A disconnect in a live round is a death: the bomb drops and items are lost. A side emptied by disconnects loses that round by elimination, except that emptying protect after a plant does not end the round. See [Match and round phases](match-and-round-phases.md).

## Protocol for this slice

Keep the live UDP RPC path. Later match code can extend `Antrax.Protocol`.

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `ready` | Mark this joined player ready. Requires a prior join. |
| Client → server | `unready` | Clear this joined player's ready flag until the match starts. Requires a prior join. |
| Client → server | `lobby` | Ask for the current lobby view. Requires a prior join. |
| Server → client | `lobby_state` | Reply with `phase` and the players currently in the lobby. |

`lobby_state` carries `phase` (`lobby` or `started`) and a `players` array. Each entry has `playerId`, `name`, `ready`, and `side`. `side` is omitted until the server assigns conquer or protect. Assignment happens at match start, and again immediately when a player joins after the match has started.

A successful `ready` or `unready` replies with `lobby_state`.

The server remains the source of side assignment, ready state, and match-start eligibility. A client must not be trusted to assign a side, to set another player's ready state, or to declare that a match may start. The server rejects a client-supplied `playerId`, `side`, `ready`, or `phase`.

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, and `error` keep their current meaning. `session_state` still lists each joined player's `playerId` and `name`. Existing harnesses still succeed.

A client that has not joined does not take lobby actions. The server replies with `error`, using the same "join required" rule as ping.

A seventh join receives `error` with `lobby is full`. That connection does not join.

## Compatibility with the current harness

`dotnet run --project src/Antrax.Cli -- check` still succeeds.

That check still means: one client connects, receives `join_ack`, completes ping/pong, and the run prints `HARNESS_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- session-check` still succeeds.

That check still means: the one-client check stays green, two headless clients join the same server at once, both receive different `playerId` values, both stay connected, both read the same session view, and one disconnect leaves the other client able to ping/pong. A passing run prints `HARNESS_SESSION_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- roster-check` still succeeds.

That check still means: the one-client and two-player checks stay green, six headless clients join the same server at once, all six receive different `playerId` values, all six stay connected, all six read the same session view of those six players, and one disconnect leaves the other five connected. A passing run prints `HARNESS_ROSTER_CHECK_OK`.

The harness remains a development harness. It is not an in-game bot.

## What the harness proves

The headless harness proves all of the following, with no editor and no human at the machine:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. The existing two-player session check still passes: two clients join one dedicated server, receive different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other able to ping/pong. `HARNESS_SESSION_CHECK_OK`.
3. The existing six-client roster check still passes: six clients join one dedicated server, receive six different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other five able to ping/pong. `HARNESS_ROSTER_CHECK_OK`.
4. The server assigns conquer or protect. Clients do not choose sides. Assignment happens when a match is about to start, and immediately when a player joins after the match has started.
5. Each side has at most three slots. Empty slots stay empty. No bot fills a slot.
6. A match may start with 2, 4, or 6 connected players when sides are even and every connected player has readied.
7. A match does not start with 1 connected player, or with 3 or 5 connected players.
8. A match does not start while any connected player has not readied.
9. A player may clear ready until the match starts.
10. An odd player count may join, ready, and stay in the lobby.
11. A seventh join is refused. The six joined players stay in the lobby.
12. After a match starts, a late join is accepted while a non-reserved slot is open, fills the smaller side or either open side on a tie, and leaves the side counts differing by at most one. A 1v1 start plus one late join is 2v1. The filled roster is 3v3. A seventh join after that start is still refused. A late join cannot take a reserved slot.
13. A lobby disconnect before a live round removes that player. The remaining players stay in the lobby.
14. A disconnect after match start holds that player. The match continues short-handed, and the remaining player keeps the assigned side.
15. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

A passing even-side ready-up run, a late join after match start that fills the smaller side, a seventh-join refusal, a short-handed disconnect after match start, and a lobby disconnect that leaves the remaining players in the lobby, is the proof that this lobby slice is done. Match and round phases are recorded in [Match and round phases](match-and-round-phases.md). Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Combat is not built in this slice. The late-join play restriction is enforced by the phase machine.

Run that proof with:

```bash
dotnet run --project src/Antrax.Cli -- lobby-check
```

A passing run prints `HARNESS_LOBBY_CHECK_OK`. The one-client check still prints `HARNESS_CHECK_OK`. The two-player session check still prints `HARNESS_SESSION_CHECK_OK`. The six-client roster check still prints `HARNESS_ROSTER_CHECK_OK`.

## Open details

Combat is recorded in [Combat, input, and death](combat-input-death.md). Skill effects are recorded in [Character skills](character-skills.md). The bomb plant is recorded in [Round objective](round-objective.md).

A lobby disconnect still issues a new `playerId` on the next join. During a match, the old `playerId` stays reserved until the match ends. Display names must be unique. Idle timeout is 3 minutes. See [Match reconnect](reconnect.md).

Live-round disconnect, the 180-second timer, protect win if that timer expires before a successful plant is secured, side swap after 2 rounds, first to 3, and return to lobby are recorded in [Match and round phases](match-and-round-phases.md). The bomb plant is recorded in [Round objective](round-objective.md) and is built. Late join after match start fills the smaller side, or either open side on a tie. A 1v1 start plus one late join is 2v1, and that 2v1 is correct.

## Related pages

- [Match reconnect](reconnect.md)
- [Match and round phases](match-and-round-phases.md)
- [Isometric arena](isometric-arena.md)
- [Round objective](round-objective.md)
- [Combat, input, and death](combat-input-death.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
