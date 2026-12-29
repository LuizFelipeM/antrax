# Match reconnect

[Back to index](index.md)

This page records match reconnect for Antrax. The server knows a returning player by a reconnect token issued at join. Display name alone does not identify a reconnect. The protocol field is `reconnectToken`.

Reconnect exists only during a match. A lobby disconnect still removes that player. Idle timeout is 3 minutes, and an idle timeout uses the same disconnect rules as any other leave.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

Until this slice, a disconnect after match start removed that player, a retry was a new join with a new `playerId`, and a match retry came back only as a late joiner. This page records the settled reconnect rules that replace those match-disconnect rules.

Lobby rules stay in [Lobby](lobby.md). Match phases stay in [Match and round phases](match-and-round-phases.md). The client join screen stays in [Client lobby](client-lobby.md).

## Settled rules

- The server issues `reconnectToken` at join. The same player is known by that token, not by display name alone.
- The old `playerId` stays reserved until the match ends.
- Reconnect exists only during a match. The player resumes from the next round.
- Only cash returns. Nothing else.
- A disconnect is a death in the round. The bomb drops and items are lost.
- Idle timeout is 3 minutes.
- A lobby disconnect still removes the player.
- A late join cannot take a reserved slot.
- A server restart drops the hold.
- Held cash is discarded if the player never returns before the match ends.
- Late joiners still start with 400.

This slice does not implement character skills, the item store, or economy earnings. Cash hold is a server stub until the store exists. The reconnect path restores held cash when that amount exists. Late joiners start with 400 on that same stub.

## Token

A successful `join_ack` returns `reconnectToken` with `playerId`.

The windowed client keeps that token in memory for the current process. The client never retries on its own. A later Join after a lost connection sends the saved `reconnectToken` on `join`.

`reconnectToken` is accepted only on `join`. The server refuses it on any other message.

A join without a valid held token is a new join. If a match is running, that new join is a late join when a non-reserved slot is open.

The token is never logged.

## Match disconnect

A disconnect during match start, a live round, round end, intermission, or match end holds that player.

- The `playerId`, side, and display name stay reserved until the match ends.
- The match continues short-handed. Remaining connected players keep their sides.
- During a live round, that disconnect is a death. The bomb drops if that player carried it. A plant or defuse that player was holding is interrupted. Items would be lost; the item store is not built yet.
- A side emptied by that death still loses by elimination, except that emptying protect after a plant does not end the round.
- `session_state`, `lobby_state`, and `sides` list currently connected players. The reserved slot still occupies roster capacity and that player's side.

A reserved name stays taken until the match ends. A late join cannot take the reserved slot or the reserved `playerId`.

## Reconnect

Reconnect is a `join` that carries the held `reconnectToken` while that match is still running.

- The player returns with the reserved `playerId`, side, and display name.
- Held cash returns. Health, position, items, bomb carry, and other round state do not.
- The player cannot play the current round. Play resumes from the next round, the same wait as a late join.
- A token whose hold has ended is ignored, and the join is a new join.

A lobby join after a lobby disconnect is a new join with a new `playerId`.

## Match end, restart, and cash

When the match ends and players return to the lobby, reserved holds drop. A player who never returned loses the held cash. Connected players keep no leftover match cash after the match, matching the later economy discard.

A server restart drops every hold, because holds live only in that server process.

The cash stub starts a match player and a late joiner at 400. Earnings, purchases, and the cash maximum stay out of this slice.

## Idle timeout

A connection that sends no protocol message for 3 minutes is closed. A lobby idle timeout removes that player. A match idle timeout holds that player with the match disconnect rules above.

## Protocol

Keep the live UDP RPC path. The join payload gains optional `reconnectToken`. The join acknowledgement gains `reconnectToken`. That payload change uses protocol version 2.

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `join` | Join with `name`, optional `joinCode`, and optional `reconnectToken` |
| Server → client | `join_ack` | Confirm the join and return `playerId` and `reconnectToken` |

The server remains the source of the token, the reserved slot, held cash, and whether a reconnect is allowed.

## What this slice does not cover

- Character skills
- The item store
- Economy earnings
- Automatic client retry
- Persisting a hold across a server restart

## Related pages

- [Lobby](lobby.md)
- [Match and round phases](match-and-round-phases.md)
- [Client lobby](client-lobby.md)
- [Combat, input, and death](combat-input-death.md)
- [Round objective](round-objective.md)
- [Tests](tests.md)
- [Architecture](architecture.md)
