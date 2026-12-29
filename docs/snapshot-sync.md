# Snapshot sync

[Back to index](index.md)

This page records how the windowed client and the dedicated server keep movement, shots, and the bomb from teleporting. The live byte pipe is still TCP newline JSON. The dedicated server also listens for UDP RPC on the same port. The windowed client has not switched to that UDP path.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The old windowed loop sent `move`, waited for a snapshot, then sent `aim`, waited again, then polled `arena` and `bomb`. Bodies, projectiles, and the bomb jumped to each reply. The server still owns every position. The client now sends intent without waiting for the previous snapshot, the server pushes snapshots on its ~20 ms arena tick, and the client interpolates remote bodies, projectiles, and the bomb between those snapshots.

## Transport boundary

Client and server game code call session operations. They do not open `TcpClient`, construct `LineChannel`, or depend on Godot `MultiplayerAPI`.

| Piece | Role |
| --- | --- |
| `IGameClient` | Join, request, send intent, and read the snapshot buffer |
| `IMessageChannel` / `IMessageListener` | Send, receive, and accept one connection |
| `TcpGameClient` / `TcpMessageTransport` | Current live TCP JSON adapter |
| `UdpGameClient` / `UdpMessageTransport` | UDP RPC adapter used by UDP tests |
| `SnapshotBuffer` | Client apply path for poll replies and server pushes |

`GameSession`, arena, combat, and bomb rules stay free of transport types. Framing, `NoDelay`, JSON encoding, and idle read timeouts stay inside the TCP adapter. UDP framing, LiteNetLib delivery, the auth handshake, and AES-256-GCM stay inside `src/Antrax.Rpc`.

Each outbound call is tagged `reliable` or `unreliable ordered`. Join, ready, attack, skill, bomb actions, and refusals are reliable. Move, aim, and snapshot pushes are unreliable ordered. The TCP adapter still sends every class reliably. The UDP adapter honors the tag. A live UDP `move` or `aim` does not wait for an arena reply. Query methods still work.

The TCP adapter may still wait for one query reply at a time. That wait is not a game rule. The windowed client sends `move`, `aim`, and `attack` with `SendIntentAsync` and does not wait for a snapshot before the next input.

End-to-end tests and harness clients use `IGameClient`. The current TCP end-to-end path stays in place. UDP end-to-end tests open `UdpGameClient` against the same C# server. Default tests still start the C# server and do not start Godot.

## Authority

The server stays authoritative. A client still cannot set its own position. A `move` still carries WASD. An `aim` still carries aim. The server still refuses `client cannot set position` and the other current cheat strings.

Join-code rules stay as they are. Transport connection identity stays separate from Antrax `playerId`. Player ids are still not reused.

## Tick snapshots

While a match is in progress, each arena tick pushes an `arena` snapshot and a `bomb` snapshot to every joined client. Those messages set `push` to true and carry the server `tick`. A request/reply reader skips pushed snapshots so a poll still reads the reply to the last request.

The bomb stays `none` through match start. The first live-round push carries `floor` at the spawn point, so a client that does not poll still sees the bomb on the floor at round start.

Query messages still work. Harness checks can still send `move` and read an `arena` reply.

A snapshot with a tick older than the one already held is ignored.

## Client interpolation

The windowed client stores the last two arena snapshots and the last two bomb snapshots. Each frame it draws:

- the local body at the latest server position
- remote bodies between the previous and current snapshots
- projectiles between those snapshots
- the bomb between those snapshots

The interpolation delay is 20 ms, one arena tick. The client does not predict the local character in this slice.

## UDP RPC beside TCP

`Antrax.Server` binds UDP on the same host and port as TCP. A UDP client pins `SERVER_FINGERPRINT` before it sends the join code. Loopback tests read that fingerprint from the local server start. Coordinates on the UDP wire are 32-bit floats. The idle timeout stays 2 minutes. The server assigns `playerId` only after a UDP join succeeds. TCP still assigns `playerId` when the connection is accepted.

The windowed Godot client, the CLI, and Docker still use TCP. This page does not describe a TCP cutover.

## What this slice does not do

- Godot RPC
- A Godot dedicated server
- Client prediction
- A change to the after-plant elimination rule
- Switching the windowed client, CLI, or Docker publish path from TCP to UDP

## Related pages

- [Architecture](architecture.md)
- [Isometric arena](isometric-arena.md)
- [Combat, input, and death](combat-input-death.md)
- [Round objective](round-objective.md)
- [Tests](tests.md)
