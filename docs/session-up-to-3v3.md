# Session up to 3v3

[Back to index](index.md)

This page records the connectivity slice that sizes one dedicated server session for up to 3v3. It does not implement the game.

One dedicated C# server holds a session of as many as six joined clients at once. A later match may start short-handed with at least 2 players, and sides must stay even. Empty roster slots stay empty. There are no in-game bots. The one-client and two-player session harnesses stay green.

Before any harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The two-player session puts two clients on one dedicated server with unique player ids and a shared session view. A full first match is 3v3, which needs six humans in that same session. This slice sizes the session for that roster, keeps a two-client join working, and leaves lobby assignment for the next spec. See [Lobby](lobby.md).

## Current session

See [Architecture](architecture.md) and [Harness](harness.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (UDP RPC)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Messages: `join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `error`
- `join_ack` returns a server-assigned `playerId`
- One dedicated server process is one session of currently joined players
- Six clients can stay connected at once and read the same session view
- A two-client join still works
- `session_state` lists each joined player's `playerId` and `name`
- Empty slots stay empty. The session view does not list bots
- One-client check: `dotnet run --project src/Antrax.Cli -- check`
- Two-player session check: `dotnet run --project src/Antrax.Cli -- session-check`
- Six-client roster check: `dotnet run --project src/Antrax.Cli -- roster-check`

The live loop includes this six-client session. The one-client harness remains the first check. The two-player session check remains the short-handed join check.

## Scope

This slice covers:

- One session on one dedicated C# server, sized for up to 3v3
- Up to six clients joined to that session at the same time
- A two-client join that still works
- A unique `playerId` for every joined player in that session
- Every joined client kept connected after join
- A shared session view that every joined client can read
- Roster context for a later match: short-handed start with at least 2 players, even sides only, no in-game bots
- The existing one-client and two-player session harnesses remaining green

This slice does not cover:

- Lobby slots, server side assignment, or ready-up
- Rejecting a join because the current player count is odd
- A match start, rounds, timer, score, or return to lobby
- Combat, movement, camera, spawns, or the bomb objective. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md), and the bomb in [Round objective](round-objective.md)
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project

A later match is 3v3. It may start short-handed with at least 2 players. Sides must stay even, so a legal later start is 1v1, 2v2, or 3v3. Those roster rules explain why this session must hold two, four, and six humans, and why empty slots stay empty. Side assignment, ready-up, and the even-side start check are specified in [Lobby](lobby.md). They are not behavior this slice implements.

## Session

One running dedicated server process is one session.

A player is in the session after a successful `join` / `join_ack` on an open UDP session.

The session is sized for up to 3v3. That means six joined clients at once is the full roster. The session holds those six players. It also still holds two joined clients, because a later short-handed match may start as 1v1.

The session view lists every player currently in the session. When six clients are joined, the view lists those six players. When two clients are joined, the view lists those two players.

The server stays authoritative. Clients send intent. The server owns player ids, who is in the session, and the session view.

## Short-handed roster and even sides

A later match may start with fewer than six humans. The minimum is 2 players. Sides must stay even.

For this session slice, that means:

- Two joined clients remain a valid session. That is the 1v1 case.
- Four joined clients are a valid session. That is the 2v2 case.
- Six joined clients are a valid full 3v3 session.
- One, three, or five joined clients may exist as session membership, including after a disconnect. Starting a match with an uneven count is specified in [Lobby](lobby.md). This slice does not refuse those joins.
- The session does not create extra players to complete a side.

This slice does not assign conquer or protect, and it does not split the session into sides.

## No in-game bots

The session contains only joined human clients. A development harness client is a test process, not an in-game bot.

When fewer than six clients are joined, the empty places stay empty. The server does not add a bot player, a bot name, or a bot `playerId` to fill the roster toward 3v3.

The session view lists only currently joined clients.

## Unique player ids

The server assigns `playerId`. A client does not choose its own id.

Each `join_ack` for a successful join includes that `playerId`.

While several players are in the same session, their `playerId` values are all different. That holds for two joined clients and for six joined clients.

Ids are integers, matching the current protocol field. The assignment scheme stays an implementation detail, as long as concurrent joined players never share an id.

A reconnect after a dropped connection is a new join. Whether the server reuses the old id is open. Concurrent uniqueness still holds.

## Joined clients kept connected

After the clients have joined, their UDP sessions stay open.

Each joined client can send `ping` and receive `pong` while the other clients remain joined. One client's ping/pong does not drop another client.

If one client disconnects, every remaining client stays connected and can still complete ping/pong. That holds after a two-client session loses one player, and after a six-client session loses one player. Lobby disconnect rules are specified in [Lobby](lobby.md). This slice only requires that one drop does not take the other players down.

The server does not need an idle timeout for this slice. A connection stays in the session until that connection closes or the server stops.

## Shared session view

Every joined client can read the same session membership.

The session view contains, for each player currently in the session:

- `playerId`
- the `name` sent on that player's `join`

When six clients are joined, all six views list those same six players.

When two clients are joined, both views list those same two players.

When only one client is joined, the view lists that one player.

A client that has not joined does not receive a session view. The server replies with `error`, using the same "join required" rule as ping.

The view is connectivity state only. It has no sides, ready flags, score, positions, or round phase. It does not list bots.

## Protocol for this slice

Keep the live UDP RPC path and the current message types. Later match code can extend `Antrax.Protocol`.

This slice does not add a new message type. `session` and `session_state` already carry the shared view.

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `session` | Ask for the current session view. Requires a prior join on this connection. |
| Server → client | `session_state` | Reply with the players currently in the session. |

`session_state` carries a `players` array. Each entry has `playerId` and `name`. The array lists every currently joined player, including a full roster of six.

Example request after join:

```json
{"type":"session"}
```

Example reply while two players are joined:

```json
{"type":"session_state","players":[{"playerId":1,"name":"harness-client-a"},{"playerId":2,"name":"harness-client-b"}]}
```

When six players are joined, `players` contains six entries with six different `playerId` values.

Order inside `players` is not significant. Joined clients must see the same set of `playerId` values and the same names for those ids.

`join`, `join_ack`, `ping`, `pong`, and `error` keep their current meaning. A successful `join_ack` still has `ok: true` and a `playerId`. A `pong` still echoes the ping `id`.

Unknown types still get `error`.

An implementation may also push `session_state` when membership changes, if the one-client ping/pong check and the two-player session check still pass.

## Compatibility with the current harness

`dotnet run --project src/Antrax.Cli -- check` still succeeds.

That check still means: one client connects, receives `join_ack`, completes ping/pong, and the run prints `HARNESS_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- session-check` still succeeds.

That check still means: the one-client check stays green, two headless clients join the same server at once, both receive different `playerId` values, both stay connected, both read the same session view, and one disconnect leaves the other client able to ping/pong. A passing run prints `HARNESS_SESSION_CHECK_OK`.

The harness also runs six headless clients against the same server at once. The harness remains a development harness. It is not an in-game bot.

## What the harness proves

The headless harness proves all of the following, with no editor and no human at the machine:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. The existing two-player session check still passes: two clients join one dedicated server, receive different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other able to ping/pong. `HARNESS_SESSION_CHECK_OK`.
3. Six clients can connect to one dedicated server at the same time and all six receive a successful `join_ack`.
4. Those six `join_ack` messages carry six different `playerId` values.
5. While all six clients stay connected, each client can complete ping/pong.
6. Each of the six joined clients can request `session` and receive `session_state` listing all six players, with the same six unique ids and names.
7. One of those six clients disconnecting leaves the other five connected and able to complete ping/pong.
8. The session view lists only joined clients. No bot player is added to fill empty slots toward 3v3.
9. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

A passing two-client run plus a passing six-client run is the proof that this session slice is done. Lobby rules are recorded in [Lobby](lobby.md). Match and round phases are recorded in [Match and round phases](match-and-round-phases.md). Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md).

Run that proof with:

```bash
dotnet run --project src/Antrax.Cli -- roster-check
```

A passing run prints `HARNESS_ROSTER_CHECK_OK`. The one-client check still prints `HARNESS_CHECK_OK`. The two-player session check still prints `HARNESS_SESSION_CHECK_OK`.

## Open details

These are unstated. Do not treat them as settled rules in this slice:

- Whether player ids are reused after a disconnect
- Whether display names must be unique
- An idle or heartbeat timeout

The seventh-join case is settled in [Lobby](lobby.md): a seventh concurrent join is refused. This session slice still only requires holding up to six clients. An odd player count may join and stays in the lobby. Lobby slot, side assignment, ready-up, even-side start, and lobby disconnect rules are recorded in [Lobby](lobby.md). Match and round phases are recorded in [Match and round phases](match-and-round-phases.md). Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Later slices settle those open details: display names must be unique, idle timeout is 3 minutes, a lobby disconnect still issues a new `playerId`, and during a match the old `playerId` stays reserved until the match ends. See [Match reconnect](reconnect.md).

## Related pages

- [Lobby](lobby.md)
- [Match and round phases](match-and-round-phases.md)
- [Isometric arena](isometric-arena.md)
- [Round objective](round-objective.md)
- [Combat, input, and death](combat-input-death.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
- [Match reconnect](reconnect.md)
