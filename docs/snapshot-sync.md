# Snapshot sync

[Back to index](index.md)

This page records how the windowed client and the dedicated server keep movement, shots, and the bomb from teleporting. The live byte pipe is encrypted UDP RPC on port `17777`.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The old windowed loop sent `move`, waited for a snapshot, then sent `aim`, waited again, then polled `arena` and `bomb`. Bodies, projectiles, and the bomb jumped to each reply. The server still owns every position. The client now sends intent without waiting for the previous snapshot, the server pushes snapshots on its ~20 ms arena tick, and the client draws the local body and that player's projectiles from the latest snapshot while interpolating remote bodies, other projectiles, and the bomb between those snapshots.

## Transport boundary

Client and server game code call session operations. They do not open sockets, construct packet frames, or depend on Godot `MultiplayerAPI`.

| Piece | Role |
| --- | --- |
| `IGameClient` | Join, request, send intent, and read the snapshot buffer |
| `IMessageChannel` / `IMessageListener` | Send, receive, and accept one connection |
| `UdpGameClient` / `UdpMessageTransport` | Live UDP RPC adapter |
| `SnapshotBuffer` | Client apply path for poll replies and server pushes |

`GameSession`, arena, combat, and bomb rules stay free of transport types. UDP framing, LiteNetLib delivery, the auth handshake, and AES-256-GCM stay inside `src/Antrax.Rpc`.

Each outbound call is tagged `reliable` or `unreliable ordered`. Join, ready, attack, skill, bomb actions, and refusals are reliable. Move, aim, and snapshot pushes are unreliable ordered. The UDP adapter honors the tag. A live `move` or `aim` does not wait for an arena reply. Query methods still work.

The windowed client sends `move`, `aim`, and `attack` with `SendIntentAsync` and does not wait for a snapshot before the next input.

End-to-end tests and harness clients use `IGameClient` and open `UdpGameClient`. Default tests still start the C# server and do not start Godot.

## Authority

The server stays authoritative. A client still cannot set its own position. A `move` still carries WASD. An `aim` still carries aim. The server still refuses `client cannot set position` and the other current cheat strings.

Join-code rules stay as they are. Transport connection identity stays separate from Antrax `playerId`. A lobby disconnect still issues a new `playerId` on the next join. During a match, the old `playerId` stays reserved until the match ends, and reconnect uses `reconnectToken`. See [Match reconnect](reconnect.md).

## Tick snapshots

While a match is in progress, each arena tick pushes an `arena` snapshot and a `bomb` snapshot to every joined client. Those messages set `push` to true and carry the server `tick`. A request/reply reader skips pushed snapshots so a poll still reads the reply to the last request.

The bomb stays `none` through match start. The first live-round push carries `floor` at the spawn point, so a client that does not poll still sees the bomb on the floor at round start.

Query messages still work. Harness checks can send `move` and then query `arena`.

A snapshot with a tick older than the one already held is ignored.

## Client interpolation

The windowed client stores the last two arena snapshots and the last two bomb snapshots. Each frame it draws:

- the local body at the latest server position
- the local player's projectiles at those same latest positions
- remote bodies between the previous and current snapshots
- other projectiles between those snapshots
- the bomb between those snapshots

A projectile that reaches max range or an impact stays in one snapshot at that final pose, then the next snapshot omits it. The client draws that final pose, then drops the mesh as soon as the latest arena snapshot no longer lists that projectile, including on the per-frame draw.

The interpolation delay is 20 ms, one arena tick. The client does not predict the local character in this slice.

## UDP RPC

`Antrax.Server` binds UDP `17777`. A UDP client checks the server fingerprint before it sends the join code when the client and server present the same build id. The first successful handshake for a host and port saves that fingerprint. The same server keeps that fingerprint across a stop and start. A later different fingerprint is refused while the build ids match. A build-id mismatch, or a saved record with no build id, clears the saved fingerprint for that host and port and pins the new fingerprint. Loopback tests and a loopback join may read `SERVER_FINGERPRINT` from the local server start. Coordinates on the UDP wire are 32-bit floats. The idle timeout is 3 minutes. The server assigns `playerId` only after a UDP join succeeds. A match reconnect returns the reserved `playerId` when `reconnectToken` matches a hold. The handshake build id is the join-screen commit, and that ServerHello field uses protocol version 3.

The windowed Godot client, the CLI, and Docker use this UDP path.

## What this slice does not do

- Godot `SceneMultiplayer` RPC
- A Godot dedicated server
- Client prediction
- A change to the after-plant elimination rule
- Opening the São Paulo firewall or publishing a release

## Related pages

- [Architecture](architecture.md)
- [Isometric arena](isometric-arena.md)
- [Combat, input, and death](combat-input-death.md)
- [Round objective](round-objective.md)
- [Tests](tests.md)
