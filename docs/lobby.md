# Lobby

[Back to index](index.md)

This page specifies the lobby slice for Antrax. It does not implement the lobby.

Joined players wait in a lobby sized for 3v3. Each side has up to three slots. The server assigns conquer or protect. A match may start with at least 2 players. Sides must stay even. Empty slots stay empty. There are no in-game bots. All connected players must ready up. A lobby disconnect before a live round removes that player, and the remaining players stay in the lobby.

Before any later harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The merged session holds up to six joined clients on one dedicated server, with unique player ids and a shared session view. Empty slots stay empty. See [Session up to 3v3](session-up-to-3v3.md).

This spec adds the lobby on that session: side slots, server assignment of conquer or protect, even-side start with at least 2 players, ready-up, and lobby disconnect removal. Match and round phases are specified in [Match and round phases](match-and-round-phases.md). The isometric arena is specified in [Isometric arena](isometric-arena.md). Combat stays for a later spec.

## Starting point on master

Read this against the six-client session already on master. See [Architecture](architecture.md), [Harness](harness.md), and [Session up to 3v3](session-up-to-3v3.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (TCP newline JSON)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Current messages: `join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `error`
- `join_ack` returns a server-assigned `playerId`
- One dedicated server process is one session of currently joined players
- Six clients can stay connected at once and read the same session view
- A two-client join still works
- `session_state` lists each joined player's `playerId` and `name`
- Empty slots stay empty. The session view does not list bots
- Master does not yet refuse a seventh concurrent join. The settled rule is that a seventh concurrent join is refused. See [Match and round phases](match-and-round-phases.md)
- One-client check: `./scripts/harness/run-check.sh`
- Two-player session check: `./scripts/harness/run-session-check.sh`
- Six-client roster check: `./scripts/harness/run-roster-check.sh`

Until this slice is implemented, the live loop remains that six-client session. Master proves connectivity. It does not yet assign sides or wait for ready-up.

## Scope

This slice covers:

- A lobby on one dedicated C# server session
- Up to three slots per side
- Server assignment of conquer or protect
- A match start with at least 2 players
- Even sides only
- No in-game bots
- All connected players must ready up
- A lobby disconnect before a live round removes that player, and the remaining players stay in the lobby
- The existing one-client, two-player, and six-client harnesses remaining green

This slice does not cover:

- Implementing the lobby in this docs change
- Implementing match and round phases. Those phases are specified in [Match and round phases](match-and-round-phases.md)
- Implementing the isometric arena. Camera, movement, and spawns are specified in [Isometric arena](isometric-arena.md)
- Combat or the crystal objective
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project

A legal match start is 1v1, 2v2, or 3v3. Those starts follow from 3v3, a minimum of 2 players, and even sides.

## Lobby

One running dedicated server process is one session. After join, the players in that session are in the lobby until a later match step takes over.

The lobby is sized for 3v3. Conquer has up to three slots. Protect has up to three slots. Six joined humans is the full lobby.

The session may still hold one joined client. A match may not start with one player. The minimum to start is 2 players.

The server stays authoritative. Clients send intent. The server owns player ids, who is in the lobby, side assignment, ready state, and whether a match may start.

## Slots and sides

The two sides are conquer and protect.

Each side has up to three slots. A slot holds one joined player, or it stays empty.

When fewer than six players are in the lobby, the unused slots stay empty. The server does not add a player to fill a slot.

A short-handed lobby may have one occupied slot on each side, two occupied slots on each side, or three occupied slots on each side. A 2v1 split is not a legal lobby for a match start.

## Server assigns conquer or protect

The server assigns each lobby player to conquer or protect. A client does not choose its side.

The assigned side is lobby state owned by the server. Clients may read that assignment. They may not set it.

The method the server uses to split players across the two sides is open, as long as the server is the assigner and a legal match start has even sides.

## Minimum players and even sides

A match may start with at least 2 players. Sides must stay even.

For this lobby spec, that means:

- Two connected players may start. That is the 1v1 case.
- Four connected players may start. That is the 2v2 case.
- Six connected players may start. That is the full 3v3 case.
- One connected player may not start.
- Three or five connected players may not start, because sides would be uneven.
- The lobby does not create extra players to make the sides even.

One, three, or five joined clients may still exist as lobby membership, including after a disconnect. Those counts stay in the lobby. They are not a match start.

This slice records the even-side start check. Whether a join is refused while the current count is odd stays open. The session slice does not refuse those joins.

## No in-game bots

The lobby contains only joined human clients. A development harness client is a test process, not an in-game bot.

When fewer than six clients are joined, the empty slots stay empty. The server does not add a bot player, a bot name, or a bot `playerId` to fill a side toward 3v3.

Empty slots do not ready up. A bot does not ready up for a missing human. Only connected players ready up.

## Ready-up

All connected players must ready up.

A match starts from the lobby only when every player currently connected in that lobby has readied, the connected count is at least 2, and the sides are even.

If any connected player has not readied, the lobby does not start a match. The players stay in the lobby.

Ready-up is per connected player. The server records whether each connected player is ready. A client does not mark another player ready.

After a lobby disconnect, the remaining connected players are the set that must ready up.

## Lobby disconnect before a live round

A lobby disconnect before a live round removes that player. The remaining players stay in the lobby.

The disconnected player leaves lobby membership. The remaining connected players stay connected. The lobby does not end because one player dropped.

If that disconnect leaves fewer than 2 players, or leaves uneven sides, the remaining players stay in the lobby and a match does not start.

This rule applies in the lobby, before a live round. A disconnect after match start removes that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment. See [Match and round phases](match-and-round-phases.md).

## Protocol for this slice

Keep the current TCP newline JSON framing. Later match code can extend `Antrax.Protocol`.

This spec does not name new message types. The later implementation step may add messages so a joined client can ready up and so lobby state can be read. Those names are open until that step.

The server remains the source of side assignment, ready state, and match-start eligibility. A client must not be trusted to assign a side, to set another player's ready state, or to declare that a match may start.

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, and `error` keep their current meaning. Existing harnesses must still succeed after this slice is implemented.

A client that has not joined does not take lobby actions. The server replies with `error`, using the same "join required" rule as ping.

## Compatibility with the current harness

`./scripts/harness/run-check.sh` must still succeed after this slice is implemented.

That check still means: one client connects, receives `join_ack`, completes ping/pong, and the run prints `HARNESS_CHECK_OK`.

`./scripts/harness/run-session-check.sh` must still succeed after this slice is implemented.

That check still means: the one-client check stays green, two headless clients join the same server at once, both receive different `playerId` values, both stay connected, both read the same session view, and one disconnect leaves the other client able to ping/pong. A passing run prints `HARNESS_SESSION_CHECK_OK`.

`./scripts/harness/run-roster-check.sh` must still succeed after this slice is implemented.

That check still means: the one-client and two-player checks stay green, six headless clients join the same server at once, all six receive different `playerId` values, all six stay connected, all six read the same session view of those six players, and one disconnect leaves the other five connected. A passing run prints `HARNESS_ROSTER_CHECK_OK`.

The implementation step may update harness scripts so those paths still prove the same rules. It must also extend the harness so lobby assignment, even-side start, ready-up, and lobby disconnect removal can be proved.

The harness remains a development harness. It is not an in-game bot.

## What the later implementation step must prove

The implementation step for this spec must prove all of the following with a headless harness, with no editor and no human at the machine:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. The existing two-player session check still passes: two clients join one dedicated server, receive different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other able to ping/pong. `HARNESS_SESSION_CHECK_OK`.
3. The existing six-client roster check still passes: six clients join one dedicated server, receive six different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other five able to ping/pong. `HARNESS_ROSTER_CHECK_OK`.
4. The server assigns conquer or protect. Clients do not choose sides.
5. Each side has at most three slots. Empty slots stay empty. No bot fills a slot.
6. A match may start with 2, 4, or 6 connected players when sides are even and every connected player has readied.
7. A match does not start with 1 connected player, or with 3 or 5 connected players.
8. A match does not start while any connected player has not readied.
9. A lobby disconnect before a live round removes that player. The remaining players stay in the lobby.
10. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

A passing even-side ready-up run, plus a lobby disconnect that leaves the remaining players in the lobby, is the proof that this lobby slice is done. Match and round phases are specified in [Match and round phases](match-and-round-phases.md). Combat stays for a later step.

## Open details

These are unstated. Do not treat them as settled rules in this slice:

- How the server splits players across conquer and protect
- When the server assigns a side
- Whether a player may change side, or clear ready, after assignment or ready-up
- Whether a lobby refuses a join while sides would be uneven
- New protocol message names for ready-up and lobby state
- Whether player ids are reused after a disconnect
- Whether display names must be unique
- An idle or heartbeat timeout
- Combat, the crystal claim method, health, and damage

A seventh concurrent join is refused. That rule is specified in [Match and round phases](match-and-round-phases.md). It is not implemented on master yet.

Disconnect after match start, the 180-second timer, protect win on timer expiry, side swap after 2 rounds, first to 3, late join, seventh-join refusal, and return to lobby are specified in [Match and round phases](match-and-round-phases.md). Late join is assigned to the side with fewer players, or randomly on a tie, and that player cannot play until the next round.

## Related pages

- [Match and round phases](match-and-round-phases.md)
- [Isometric arena](isometric-arena.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
