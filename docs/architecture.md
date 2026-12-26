# Architecture

[Back to index](index.md)

Antrax currently has three pieces: a Godot client, a dedicated C# server, and a shared C# protocol library.

## Language choices

- **Server:** C#, as requested for the dedicated game server.
- **Client:** C# in Godot 4. The client language was open. C# keeps shared match code in one language, so the first harness can reuse the same message types and TCP framing on both sides.
- **Shared protocol:** `src/Antrax.Protocol`, referenced by both the server and the Godot client.

GDScript remains available later for client-only presentation code if that becomes useful. Shared match messages should stay in C# while the server is C#.

## Processes

```
Godot 4 C# client  -- TCP newline JSON -->  C# dedicated server
        ^                                         |
        |                                         |
        +----- join_ack / pong / session_state ---+
```

Default endpoint: `127.0.0.1:17777`

Override with `ANTRAX_HOST` and `ANTRAX_PORT`.

## Protocol

Messages are one JSON object per line.

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `join` | Ask to enter the server |
| Server → client | `join_ack` | Confirm the join and assign `playerId` |
| Client → server | `ping` | Round-trip probe with an `id` |
| Server → client | `pong` | Echo the same `id` |
| Client → server | `session` | Ask for the current session view. Requires a prior join |
| Server → client | `session_state` | Reply with the players currently in the session |
| Server → client | `error` | Reject an unknown or out-of-order message |

This is a development protocol, not the final match protocol. Later match code can extend the same shared library.

One running dedicated server is one session. After a successful join, the player is in that session until the connection closes. `session_state` lists each joined player's `playerId` and `name`. Six clients can stay connected at once and read the same membership. A two-client join still works. Empty slots stay empty. See [Two-player session](two-player-session.md) and [Session up to 3v3](session-up-to-3v3.md). Master does not yet refuse a seventh concurrent join. The settled rule is that a seventh concurrent join is refused. See [Match and round phases](match-and-round-phases.md).

The lobby is specified in [Lobby](lobby.md). That spec covers up to three slots per side, server assignment of conquer or protect, ready-up for all connected players, a minimum of 2 players, even sides only, no in-game bots, and lobby disconnect removal before a live round. It is not implemented on master yet.

The match phases are specified in [Match and round phases](match-and-round-phases.md). That spec covers the server-authoritative phase machine: lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if the timer expires. A disconnect after match start removes that player, continues the match short-handed, and leaves remaining players on their current sides. Sides swap after 2 rounds. The match is first to 3. A late joiner is assigned to the side with fewer players, or randomly on a tie, and cannot play until the next round. A seventh concurrent join is refused. It is not implemented on master yet.

The next slice is specified in [Isometric arena](isometric-arena.md). That spec covers the required isometric camera, one shared map, spawns fixed per role, spawns that follow the new role after the swap, WASD movement, mouse aim, and Battlerite-style gamepad-portable controls. LMB is the basic attack. RMB, Q, E, R, and F are reserved skill inputs. The server stays authoritative. Clients send intent. It is not implemented on master yet. Combat kit, the claim method, health, and damage are still later slices. Map size, spawn coordinates, move speed, camera angle or height, collision, and map art stay open.

## Why the server is not a Godot process

The first dedicated server is a plain C# console app. Agents can `dotnet build` and `dotnet run` it without a Godot export. The client still runs inside Godot, which is the process that must prove the game client can talk to the server.

A later Godot dedicated-server export can sit beside this, but it is not required for the current check.

## Tooling versions

- Godot 4.8 .NET (`4.8.stable.mono`)
- .NET SDK 10, required by Godot 4.8
- Target framework `net10.0`

See [Harness](harness.md) for install and run commands.
