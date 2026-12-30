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

The live windowed client, harness clients, default end-to-end tests, CLI, and Docker path use encrypted UDP RPC. Game code talks through `IGameClient` and `IMessageChannel`. UDP join uses an auth handshake, ECDSA server identity, a pinned server fingerprint, and AES-256-GCM. On start the server prints `SERVER_FINGERPRINT`. Players join with the server address and the join code. The client saves the first fingerprint it sees for that host and port, then refuses a later change. A mismatch stops before Join and never sends the join code. A loopback join may pin the fingerprint from the local server start. See [Client lobby](client-lobby.md) and [Snapshot sync](snapshot-sync.md).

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
| Client → server | `attack` | Fire the basic attack. Requires a prior join |
| Client → server | `skill` | Send a skill input. Requires a prior join |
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

The live lobby is recorded in [Lobby](lobby.md). That slice covers up to three slots per side, random server assignment of conquer or protect when a match is about to start, ready-up for all connected players, clear ready until the match starts, a minimum of 2 players, even sides only, odd-count stay, seventh-join refusal, no in-game bots, lobby disconnect removal before a live round, a late join after match start that fills the smaller side, and a disconnect after match start that holds the reserved slot and leaves the match short-handed with no side reassignment. A player who joins after match start cannot play until the start of the next round. A late join cannot take a reserved slot.

The economy and item store are recorded in [Economy and item store](economy-and-item-store.md). The match phases are recorded in [Match and round phases](match-and-round-phases.md). That slice covers the server-authoritative phase machine: lobby, match start, round live, round end, intermission, match end, and return to lobby. Match start lasts 30 seconds. Intermission lasts 30 seconds. A live round lasts 180 seconds. Protect wins if the timer expires before a successful plant is secured. If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round. A disconnect after match start holds that player, continues the match short-handed, and leaves remaining players on their current sides. Sides swap after 2 rounds. The match is first to 3. A late joiner fills the smaller side or either open side on a tie, and cannot play until the next round. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A seventh concurrent join is refused. Display names must be unique. Idle timeout is 3 minutes. The bomb is built. The phase check proves the timer end. Match reconnect is recorded in [Match reconnect](reconnect.md).

The isometric arena is recorded in [Isometric arena](isometric-arena.md). That slice covers the required isometric camera, the semi-fixed camera that follows the player's character and moves toward the mouse direction up to a maximum distance where the character is still visible on one edge, one shared 40 by 24 meter map, role spawns, screen-relative WASD movement, mouse aim, and Battlerite-style gamepad-portable controls. LMB is the basic attack. RMB, Q, E, SPACE, and F are skill inputs. The server stays authoritative. Clients send intent. The camera is classic isometric: 45 degrees yaw, 30 degrees down, height 18 meters. Conquer spawns at x = -16 and protect at x = 16. Each character moves at its own speed. The bomb is implemented.

The round objective is recorded in [Round objective](round-objective.md). That slice covers the settled bomb plant. Conquer plants a bomb to gather the crystals. Protect stops that. The bomb is a game object. The server spawns it on the floor. A conquer player picks it up by walking close, and can throw it for another player to carry. Only the carrier may plant. Plant takes 3.2 seconds. An interrupted plant resets to zero. After a successful plant, the bomb stays secure for 40 seconds. Any living protect player may defuse. Defuse takes 10 seconds. An interrupted defuse resets to zero. If the carrier dies before planting, the bomb drops and another living conquer player can pick it up. The map has two bomb sites, and conquer chooses one by planting at one of them. Sites A and B are at (4, 8) and (4, -8). Pickup is automatic within 1.5 m, G throws up to 6 m, and holding C plants or defuses. It is implemented. Crystal claim is no longer the settled objective.

Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Brakk, Vexa, and Oryn each have one basic attack on LMB. Players pick once at match start, with no duplicates on a team. Cover blocks attacks, friendly fire is off, dead players stay dead until the round ends, and full elimination ends the round. The server stays authoritative. Skill effects are recorded in [Character skills](character-skills.md).

## Why the server is not a Godot process

The first dedicated server is a plain C# console app. Agents can `dotnet build` and `dotnet run` it without a Godot export. The client still runs inside Godot, which is the process that must prove the game client can talk to the server.

A later Godot dedicated-server export can sit beside this, but it is not required for the current check.

## Tooling versions

- Godot 4.8 .NET (`4.8.stable.mono`)
- .NET SDK 10, required by Godot 4.8
- Target framework `net10.0`

See [Tests](tests.md) for the default checks, [Harness](harness.md) for the explicit full-harness commands, [Packages](packages.md) for the portable downloads, and [Server Docker image](docker.md) for the Ubuntu server image.
