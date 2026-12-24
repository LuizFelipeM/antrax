# Two-player session

[Back to index](index.md)

This page specifies the next connectivity slice for Antrax. It does not implement the game.

Two clients stay on one dedicated C# server, each with a unique player id, and both clients can read the same session view. The existing one-client ping/pong harness stays green. A later match may start with 2 players on even sides. This slice is connectivity only.

## Purpose

The merged harness proves one headless client can connect, join, and complete ping/pong. That loop has no shared session. This spec is the step that puts two players in one session on the dedicated server so a later match can start from a real two-client join.

## Starting point on master

Read this against the harness already on master. See [Architecture](architecture.md) and [Harness](harness.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (TCP newline JSON)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Current messages: `join`, `join_ack`, `ping`, `pong`, `error`
- `join_ack` already returns a server-assigned `playerId`
- The server can accept more than one TCP client and handle each connection on its own
- There is no shared session state and no session view
- The headless check still runs one client: `./scripts/harness/run-check.sh`

Until this slice is implemented, the live loop remains that one-client harness.

## Scope

This slice covers:

- Two clients connected to the same dedicated C# server at the same time
- A unique `playerId` for each joined player
- Both clients kept connected after join
- A shared session view that both clients can read
- The existing one-client ping/pong harness remaining green

This slice does not cover:

- Lobby slots, side assignment, or ready-up
- A match start, rounds, timer, score, or return to lobby
- Combat, movement, camera, spawns, or the crystal objective
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- A session sized for up to 3v3, which is the next spec after this slice is implemented
- Changing the server off C# or the client off the current Godot C# project

A later match may start with 2 players, and sides must stay even, so that first short-handed match is 1v1. Those match rules are context for why two clients matter. They are not behavior this slice implements.

## Session

One running dedicated server process is one session.

A player is in the session after a successful `join` / `join_ack` on an open TCP connection.

The session view lists every player currently in the session. For this slice the session must hold two joined clients at once. Capacity beyond two belongs to the later session spec.

The server stays authoritative. Clients send intent. The server owns player ids, who is in the session, and the session view.

## Unique player ids

The server assigns `playerId`. A client does not choose its own id.

Each `join_ack` for a successful join includes that `playerId`.

While two players are in the same session, their `playerId` values are different.

Ids are integers, matching the current protocol field. The assignment scheme (monotonic counter or another unique scheme) is an implementation detail, as long as concurrent joined players never share an id.

A reconnect after a dropped connection is a new join. Whether the server reuses the old id is open. Concurrent uniqueness still holds.

## Both clients kept connected

After both clients have joined, both TCP connections stay open.

Each joined client can send `ping` and receive `pong` while the other client remains joined. One client's ping/pong does not drop the other client.

If one client disconnects, the other client stays connected and can still complete ping/pong. Lobby disconnect rules belong to a later spec. This slice only requires that one drop does not take the other player down.

The server does not need an idle timeout for this slice. A connection stays in the session until that connection closes or the server stops.

## Shared session view

Both joined clients can read the same session membership.

The session view contains, for each player currently in the session:

- `playerId`
- the `name` sent on that player's `join`

When two clients are joined, both views list those same two players.

When only one client is joined, the view lists that one player.

A client that has not joined does not receive a session view. The server replies with `error`, using the same "join required" rule as ping.

The view is connectivity state only. It has no sides, ready flags, score, positions, or round phase.

## Protocol for this slice

Keep the current TCP newline JSON framing and the current message types. Later match code can extend `Antrax.Protocol`.

Add two messages:

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `session` | Ask for the current session view. Requires a prior join on this connection. |
| Server → client | `session_state` | Reply with the players currently in the session. |

`session_state` carries a `players` array. Each entry has `playerId` and `name`.

Example request after join:

```json
{"type":"session"}
```

Example reply while two players are joined:

```json
{"type":"session_state","players":[{"playerId":1,"name":"harness-client-a"},{"playerId":2,"name":"harness-client-b"}]}
```

Order inside `players` is not significant. Both clients must see the same set of `playerId` values and the same names for those ids.

`join`, `join_ack`, `ping`, `pong`, and `error` keep their current meaning. A successful `join_ack` still has `ok: true` and a `playerId`. A `pong` still echoes the ping `id`.

Unknown types still get `error`.

This spec uses a request/reply for the session view so the current one-client harness can keep sending `join`, reading `join_ack`, sending `ping`, and reading `pong` without a new unsolicited message on that path. An implementation may also push `session_state` when membership changes, if the one-client ping/pong check still passes.

## Compatibility with the current harness

`./scripts/harness/run-check.sh` must still succeed after this slice is implemented.

That check still means: one client connects, receives `join_ack`, completes ping/pong, and the run prints `HARNESS_CHECK_OK`.

The implementation step may update harness scripts so a one-client run still proves that path. It must also extend the harness so two headless clients can join the same server at once.

The first harness remains a development harness. It is not an in-game bot.

## What the later implementation step must prove

The implementation step for this spec must prove all of the following with a headless harness, with no editor and no human at the machine:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. Two clients can connect to one dedicated server at the same time and both receive a successful `join_ack`.
3. Those two `join_ack` messages carry different `playerId` values.
4. While both clients stay connected, each client can complete ping/pong.
5. Each joined client can request `session` and receive `session_state` listing both players, with the same two unique ids.
6. One client disconnecting leaves the other client connected and able to complete ping/pong.
7. Conventional Commits stay enforced, and the harness docs describe the new check.

A passing two-client run is the proof that this connectivity slice is done. Lobby, combat, and rounds stay for later steps.

## Open details

These are unstated. Do not treat them as settled rules in this slice:

- Whether player ids are reused after a disconnect
- Whether display names must be unique
- An idle or heartbeat timeout
- Session capacity above two clients
- Any lobby, side, ready-up, or match-start rule

Capacity above two is specified in the next session step. Lobby rules are specified after that.

## Related pages

- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
