# Architecture

[Back to index](index.md)

Antrax currently has a Godot client, a dedicated C# server, a shared C# protocol library, a shared UDP RPC library, and a developer CLI.

## Language choices

- **Server:** C#, as requested for the dedicated game server.
- **Client:** C# in Godot 4. The client language was open. C# keeps shared match code in one language, so the first harness can reuse the same message types on both sides.
- **Shared protocol:** `src/Antrax.Protocol`, referenced by both the server and the Godot client.
- **Shared UDP RPC:** `src/Antrax.Rpc`, referenced by the server, the Godot client, the CLI, and the tests. The live path is encrypted UDP RPC.

GDScript remains available later for client-only presentation code if that becomes useful. Shared match messages should stay in C# while the server is C#.

## Processes

```
Godot 4 C# client  -- IGameClient / encrypted UDP RPC -->  C# dedicated server
        ^                                                      |
        |                                                      |
        +----- join_ack / tick snapshots / query replies ------+
```

Default endpoint: `127.0.0.1:17777`. Port `17777` is UDP.

A direct server start still reads `ANTRAX_HOST` and `ANTRAX_PORT`. Developer commands pass `--host` and `--port`. See [Developer CLI](cli.md).

Portable Windows and Linux client packages, and the Ubuntu server package, are recorded in [Packages](packages.md). Players of those client packages do not install the .NET SDK or Godot. Local and online server starts use the Ubuntu-based Docker image in [Server Docker image](docker.md). The packaged server targets Ubuntu. Alpine is out of the current packaging step. The client is not containerized.

## Protocol

The live windowed client, harness clients, default end-to-end tests, CLI, and Docker path use encrypted UDP RPC. Game code talks through `IGameClient` and `IMessageChannel`. UDP join uses an auth handshake, ECDSA server identity, a pinned server fingerprint, and AES-256-GCM. On start the server prints `SERVER_FINGERPRINT` and `SERVER_BUILD`. The server identity is saved on first start and reused on later starts of that same server. Players join with the server address and the join code. The client and server share the join-screen build id. The server presents that build id in the signed handshake before Join. When the build ids match, the client saves the first fingerprint it sees for that host and port, then refuses a later change. A mismatch stops before Join and never sends the join code. When the build ids differ, the client clears the saved fingerprint for that host and port, accepts the new fingerprint, and saves it. A saved record with no build id is treated the same way on the next join. A loopback join may pin the fingerprint from the local server start. See [Client lobby](client-lobby.md) and [Snapshot sync](snapshot-sync.md).

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `join` | Ask to enter the server. Optional `joinCode` when the server requires a join code. Optional `reconnectToken` to reclaim a match hold |
| Server → client | `join_ack` | Confirm the join and assign `playerId` and `reconnectToken` |
| Client → server | `ping` | Round-trip probe with an `id` |
| Server → client | `pong` | Echo the same `id` |
| Client → server | `session` | Ask for the current session view. Requires a prior join |
| Server → client | `session_state` | Reply with the players currently in the session |
| Client → server | `ready` | Mark this joined player ready. Requires a prior join |
| Client → server | `unready` | Clear this joined player's ready flag until the match starts |
| Client → server | `lobby` | Ask for the current lobby view. Requires a prior join |
| Server → client | `lobby_state` | Reply with lobby phase, ready flags, and sides after assignment |
| Client → server | `phase` | Ask for the current match phase. Requires a prior join |
| Server → client | `phase` | Reply with the current phase, fight permission, and round |
| Client → server | `timer` | Ask for remaining seconds. Requires a prior join |
| Server → client | `timer` | Reply with remaining seconds of the current timed phase |
| Client → server | `sides` | Ask for current sides. Requires a prior join |
| Server → client | `sides` | Reply with sides, late-join play permission, and whether sides have swapped |
| Client → server | `score` | Ask for round wins. Requires a prior join |
| Server → client | `score` | Reply with conquer and protect round wins for the current sides |
| Client → server | `move` | Send WASD intent. Requires a prior join |
| Client → server | `aim` | Send mouse aim. Requires a prior join |
| Client → server | `arena` | Ask for current server positions. Requires a prior join |
| Server → client | `arena` | Reply with server positions, aim, who is on the map, and combat state. During a match the server also pushes this snapshot on each arena tick |
| Client → server | `character` | Pick a character during match start. Requires a prior join |
| Client → server | `attack` | Fire the LMB basic attack. Requires a prior join |
| Client → server | `skill` | Send the RMB basic attack or a skill input. Requires a prior join |
| Client → server | `combat` | Ask for current combat state. Requires a prior join |
| Server → client | `combat` | Reply with characters, health, cooldowns, projectiles, and the last round end |
| Client → server | `bomb` | Ask for current bomb state. Requires a prior join |
| Client → server | `bomb_throw` | Throw the carried bomb. Requires a prior join |
| Client → server | `bomb_plant` | Hold or release a plant. Requires a prior join |
| Client → server | `bomb_defuse` | Hold or release a defuse. Requires a prior join |
| Server → client | `bomb` | Reply with bomb state, plant or defuse progress, secure time, and the last round end. During a match the server also pushes this snapshot on each arena tick |
| Client → server | `cyber credits` | Ask for visible cash. Requires a prior join |
| Server → client | `cyber credits` | Reply with the viewer's cash, save preview, and teammate cash |
| Client → server | `purchases` | Buy, sell, undo, or give an item. Requires a prior join |
| Server → client | `purchases` | Reply with the updated store view |
| Client → server | `items` | Ask for visible items and the catalog. Requires a prior join |
| Server → client | `items` | Reply with visible items, catalog prices, and item effects |
| Server → client | `error` | Reject an unknown or out-of-order message |

This is a development protocol, not the final match protocol. Later match code can extend the same shared library.

One running dedicated server is one session. After a successful join, the player is in that session until the connection closes. A match disconnect holds the reserved `playerId` until the match ends. `session_state` lists each connected player's `playerId` and `name`. Six roster places can be occupied at once, including reserved holds. A two-client join still works. Empty slots stay empty. A seventh concurrent join is refused. See [Two-player session](two-player-session.md), [Session up to 3v3](session-up-to-3v3.md), [Lobby](lobby.md), and [Match reconnect](reconnect.md).

The windowed client join screen, lobby view, and join code are recorded in [Client lobby](client-lobby.md). The in-match display is recorded in [Match HUD](match-hud.md).

The live lobby is recorded in [Lobby](lobby.md). Match reconnect is recorded in [Match reconnect](reconnect.md). The match phases are recorded in [Match and round phases](match-and-round-phases.md). The isometric arena is recorded in [Isometric arena](isometric-arena.md). The round objective is recorded in [Round objective](round-objective.md). Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Skill effects are recorded in [Character skills](character-skills.md). The economy and item store are recorded in [Economy and item store](economy-and-item-store.md). Wall line of sight is recorded in [Wall line of sight](wall-line-of-sight.md). Wall face shading is recorded in [Wall face shading](wall-face-shading.md). Reserved names and closed match pipelines are recorded in [Contract and seams](contract-and-seams.md).

## Why the server is not a Godot process

The first dedicated server is a plain C# console app. Agents can `dotnet build` and `dotnet run` it without a Godot export. The client still runs inside Godot, which is the process that must prove the game client can talk to the server.

A later Godot dedicated-server export can sit beside this, but it is not required for the current check.

## Tooling versions

- Godot 4.8 .NET (`4.8.stable.mono`)
- .NET SDK 10, required by Godot 4.8
- Target framework `net10.0`

See [Tests](tests.md) for the default checks, [Harness](harness.md) for the explicit full-harness commands, [Packages](packages.md) for the portable downloads, and [Server Docker image](docker.md) for the Ubuntu server image.
