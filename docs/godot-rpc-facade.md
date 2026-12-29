# Godot RPC facade

[Back to index](index.md)

This page records the Godot node facade for Antrax UDP RPC. The live windowed client still joins over TCP newline JSON. A later cutover can point the lobby and arena at this facade.

Before any client build, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to build the client.

## Purpose

Game scripts can call named remote methods, choose reliable, unreliable, or unreliable-ordered delivery, and read the sender peer id. Those calls stay close to Godot remote calls. Packets are Antrax bytes. The facade does not use Godot `SceneMultiplayer`, `ENetMultiplayerPeer`, or stock Godot `[Rpc]` on the wire.

## Call surface

`client/scripts/AntraxRpcNode.cs` is the Godot node. It forwards to `AntraxRpcFacade`, which calls `IAntraxRpcPeer`. When `src/Antrax.Rpc` is present, the client defines `ANTRAX_RPC` and `AntraxRpcPeerBinding` adapts `AntraxRpcPeer`. The binding calls `Rpc` and `RpcId` with a method id, delivery, and payload bytes from `RpcCodec`. Inbound method ids map onto the current message names, including `join_ack`. This project does not add a second codec. The UDP project reference stays with the shared RPC change, so both edits can merge.

| Godot idea | Facade |
| --- | --- |
| Named remote method | `Join`, `ReadyUp`, `Move`, `Aim`, `Attack`, and the other current message names. `ReadyUp` sends `ready`, because Godot `Node.Ready` is the ready signal |
| `rpc` / `rpc_id` | `CallRemote` and `CallRemoteId`. Godot `Node.Rpc` is unused |
| Transfer mode | `AntraxRpcDelivery.Reliable`, `Unreliable`, or `UnreliableOrdered` |
| `get_remote_sender_id()` | `GetRemoteSenderId()` |
| Server peer id 1 | `AntraxRpcNode.ServerPeerId` |
| `CallLocal` | Always false. Clients talk to the server |

Move and aim use unreliable ordered delivery. Every other current client call uses reliable delivery. A caller that asks for a different mode on a pinned method is refused. `CallRemote` sends only methods with an empty payload. Join, move, aim, attack, and the other argument calls use the named methods.

`GetRemoteSenderId()` returns the transport peer id of the current inbound call. It is not an Antrax `playerId`.

## Live client

`ClientLobbySession` still constructs `TcpGameClient`. `ArenaPlay` still sends intent through that session. The join screen, lobby, and arena scenes do not instance `AntraxRpcNode`. Default tests still start the C# server on TCP and do not start Godot.

The facade does not listen on UDP, does not run the auth handshake, and does not encrypt. Those pieces belong to the shared RPC project and a later live-path cutover.
