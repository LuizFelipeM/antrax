# Client lobby

[Back to index](index.md)

This page records how a person joins and waits in the windowed Antrax client. It covers the join screen, the join code, the lobby view, ready and unready, connection failures, and the return to the lobby after a match. The rules the server already enforces are recorded in [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md).

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to build and run the client from source.

## Purpose

The windowed client in `client/scripts/ArenaPlay.cs` opens on the join screen, waits in the lobby view, and returns to the join screen after a refused join or a dropped connection. Shared lobby logic lives in `client/scripts/ClientLobbySession.cs`.

## Scope

This slice covers:

- A join screen for the display name, server address, port, and join code
- A join code that the server checks before accepting a join
- A lobby view with the roster and ready flags
- One control to ready up and clear ready
- Recovery from a refused join or a lost connection
- Switching between the lobby view and the arena

This slice does not cover:

- The in-match display, such as score, timers, results, and window size
- The update rate, smoothing, idle detection, and server logging during a match
- Creating the online server, which is a later step
- Matchmaking, accounts, or in-game bots

## Launch

Players use Windows and Linux. Portable client downloads for both systems bundle the .NET runtime, so players do not install the .NET SDK or Godot. See [Packages](packages.md). Public GitHub pre-releases wait for a later approved step.

The first solo test runs a local server and several client windows on one machine. Local and online server starts use the Ubuntu-based Docker image in [Server Docker image](docker.md). The first playtest with friends runs online against a small paid cloud server in São Paulo. Creating that cloud server is a later step.

The windowed client always opens on the join screen. The join screen shows the commit the build came from.

## Join screen

| Detail | Rule |
| --- | --- |
| Fields | Display name, server address, port, and join code |
| Prefill | `ANTRAX_CLIENT_NAME`, `ANTRAX_HOST`, `ANTRAX_PORT`, and `ANTRAX_JOIN_CODE` when set. Otherwise a random `player-` name, `127.0.0.1`, `17777`, and an empty join code. A developer launch may also set `ANTRAX_FINGERPRINT` as a pin for that run |
| Packaged default address | Packaged builds keep `127.0.0.1` and `17777` unless `ANTRAX_HOST` or `ANTRAX_PORT` override them. A later approved release may put a playtest server address into the build |
| Invalid launch port | The screen shows the invalid value and asks for a valid one |
| Display name | Trim surrounding spaces and require 1 to 16 characters. The server still decides whether the name is free |
| Server address | An IP address or a host name |
| Port | A whole number from 1 to 65535 |
| Join code | A masked field. Surrounding spaces are trimmed. It may be left empty for a local server that has no code |
| Server fingerprint | Not typed on the join screen. After the handshake signature checks out, the client saves the fingerprint for that host and port. The saved file holds the host, port, public fingerprint, and the build id from that handshake. Stopping and starting the same server keeps that fingerprint, so a later join still matches. When the client and server present the same build id, a later different fingerprint, from a different server identity, is refused before Join and never sends the join code. When the build ids differ, the client clears the saved fingerprint for that host and port, accepts the new fingerprint, saves it, and continues the join. A saved record from before this change has no build id, so the next join treats it as a version mismatch, clears it, and pins the live fingerprint. After that save, a matching build id still refuses a later fingerprint change. A loopback join may pin the fingerprint from the local server start |
| Join | Click Join, or press Enter in any field |
| While connecting | The button reads "Connecting..." and the fields are locked |
| Time limit | 5 seconds to connect and receive `join_ack` |
| Remembering values | Join-screen values are kept while the window is open. The client saves the server fingerprint per host and port |
| Game input | Keys and clicks on this screen never reach movement, attack, skills, picks, or the bomb |

The 16-character name limit applies only to the join screen. The server keeps its current name rules, so existing harness names still work. The server compares names exactly, so `Ana` and `ana` are different names.

## Join code

The online server requires a join code.

| Detail | Rule |
| --- | --- |
| Server setting | `ANTRAX_JOIN_CODE`, read when the server starts |
| Length | At least 8 characters after trimming. The server refuses to start with a shorter code. An empty or blank value counts as unset |
| Network servers | A server bound to any address other than loopback refuses to start without a code |
| Local servers | A server bound to loopback without a code accepts joins as before and ignores any `joinCode` on `join`. If a code is set, it is enforced |
| Client request | The client sends the code in `joinCode` on `join`, and omits the field when the join code field is empty |
| Comparison | Surrounding spaces are trimmed on both sides. The rest must match exactly, including case |
| Order | The server checks the code before lobby capacity and the display name |
| Refusal | A missing or wrong code gets `error` with `invalid join code`. The server then closes that connection |
| Secrecy | The code is never logged, returned in a reply, committed to the repo, or put into a packaged build. Headless checks generate a throwaway code at run time |

A refused connection does not join. The client opens a new connection for each retry.

The live windowed client uses encrypted UDP RPC. The join code still keeps out people who find the server address. The server presents its build id in the signed handshake. When that build id matches the client, the client checks the saved server fingerprint before it sends the join code. When the build ids differ, the join continues and the player is not asked to type a fingerprint.

## Lobby view

The lobby view appears whenever the server reports the lobby phase.

| Detail | Rule |
| --- | --- |
| Title | "Lobby" with the player count, such as "3 / 6" |
| Roster | One list in `playerId` order. There are no team columns, because sides are unassigned until the match starts |
| Each row | Display name and "Ready" or "Not ready". The local player is marked "(you)" |
| Empty slots | Not listed |
| Leave | A Leave button closes the connection and returns to the join screen. Closing the window also leaves |
| Refresh | The client sends `lobby` 4 times a second while in the lobby |
| Other traffic | While in the lobby the client sends only `lobby`, `ready`, and `unready`. Game input in the lobby view is ignored |
| Layout | A plain centered panel that fits 640 by 360 and scales with the window |

The status line describes what the lobby is waiting for:

| Situation | Status line |
| --- | --- |
| 1 player | "Waiting for another player" |
| 3 or 5 players | "Need one more player for even teams" |
| 2, 4, or 6 players, one not ready | "Waiting for 1 player to ready up" |
| 2, 4, or 6 players, several not ready | "Waiting for N players to ready up" |

The status line only describes the server's state. The server alone decides when the match starts.

## Ready and unready

| Detail | Rule |
| --- | --- |
| Button | "Ready" when the local player is not ready, and "Unready" when that player is ready |
| Key | Enter toggles the same way. One press sends one message, and holding Enter sends nothing more |
| Input action | `lobby_ready`, bound to Enter |
| Message | `ready` or `unready`, chosen from the last state the server reported |
| While waiting | The button is disabled and Enter is ignored until the reply arrives. The view then shows what the server returns |
| Focus | Clicking the button does not leave it focused, so the next Enter press toggles once |
| After joining | The Enter press that submitted the join screen does not also ready the player |
| Refused change | The client sends `lobby` again and shows the server's state |
| During a match | No ready control is shown, and Enter does nothing |

The server still accepts ready changes during match start, round end, intermission, and match end. Those changes do not affect the match, so the client does not offer them.

## Failures and retry

After a failure the client closes the connection, clears the previous match from the screen, and shows the join screen with the previous values and the reason. The player presses Join to try again. The client never retries on its own.

| Failure | Message shown |
| --- | --- |
| Server unreachable, or no `join_ack` within 5 seconds | "Could not reach the server at ADDRESS:PORT" |
| Fingerprint mismatch | "Server fingerprint does not match" |
| Unreadable saved fingerprint | "Could not read the saved server fingerprint" |
| `invalid join code` | "Wrong or missing join code". The join code field is selected |
| `lobby is full` | "The lobby is full (6 players)" |
| `name already in use` | "That name is already in use". The name field is selected |
| Any other join error | "Could not join: " followed by the server's reason |
| Connection lost after joining | "Connection to the server was lost" |

- A connection is lost when the socket closes or fails, when a reply cannot be read, or when a request gets no reply within 5 seconds.
- The server closes an idle connection without a separate message, so an idle timeout shows the lost-connection message.
- After a lobby disconnect, a retry is a new join with a new `playerId`.
- After a match disconnect, a retry that still has the saved `reconnectToken` reconnects as the same player and resumes from the next round. A retry without that token is a late join when a non-reserved slot is open. See [Match reconnect](reconnect.md).
- If the server has not yet noticed an earlier connection drop, a quick retry can be refused with `name already in use`. During a match the reserved name stays taken until the match ends. The player can wait and retry with `reconnectToken`, or change the name for a late join when a slot is open.

## Moving between lobby and match

| Event | What the client does |
| --- | --- |
| `lobby_state` reports `started` | Hides the lobby view, clears queued input, and starts the arena loop |
| A late join | The first `lobby_state` reports `started`, so the client goes straight to the arena |
| The arena state reports `lobby` | Stops the arena loop, clears queued input and leftover bodies, sends `lobby`, and shows the lobby view. In-match motion is recorded in [Snapshot sync](snapshot-sync.md) |
| Return to lobby | Players stay connected with the same name and `playerId`. Everyone shows "Not ready" |

The lobby leaves room above its panel for a one-line result from the last match. The [Match HUD](match-hud.md) owns that line.

## Protocol

This slice uses the live UDP RPC path and adds no message types.

| Message | Use |
| --- | --- |
| `join` | Join with `name`, the optional `joinCode` field, and optional `reconnectToken` |
| `join_ack` | Learn the local `playerId` and `reconnectToken` |
| `lobby` and `lobby_state` | Read the roster, ready flags, and whether a match has started |
| `ready` and `unready` | Set or clear the local player's ready flag |
| `arena` | Its existing `phase` shows when a match has returned to the lobby |
| `error` | Report a refused join or ready change |

`joinCode` is accepted only on `join`. The server refuses it on any other message with `error` and `joinCode is only allowed on join`. The server never sends `joinCode` back.

The server remains the source of membership, ready state, sides, and match start. The client sends intent and displays what the server reports.

## Harness

The lobby logic lives in `ClientLobbySession`, which both the windowed client and the headless check drive. Run `dotnet run --project src/Antrax.Cli -- client-lobby-check`. That check proves:

1. Joining from the join screen values, and rejecting an empty or too-long name and an invalid port.
2. The roster, ready flags, and each status line.
3. Ready and unready, with one message per press. A lobby refresh and a ready change may start together and still leave the client in the lobby.
4. The switch from the lobby to the arena, a late join going straight to the arena, and the return to the lobby.
5. A server with a join code accepts the right code and refuses a missing or wrong code.
6. A server bound beyond loopback refuses to start without a join code.
7. A full lobby, a taken name, an unreachable server, and a lost connection each return to the join screen with the right message.
8. A retry after a failure joins again.

The check is chained into `dotnet run --project src/Antrax.Cli -- all-checks`. Run that suite only when someone explicitly asks for the full harness. A passing run prints `HARNESS_CLIENT_LOBBY_CHECK_OK`. Ordinary checks use [Tests](tests.md). The existing checks keep passing because their servers listen on loopback without a join code. Those checks clear any inherited join code. See [Harness](harness.md).

## Open details

- Gamepad button for `lobby_ready`
- The online server setup, which is a later step

## Related pages

- [Lobby](lobby.md)
- [Match reconnect](reconnect.md)
- [Match and round phases](match-and-round-phases.md)
- [Isometric arena](isometric-arena.md)
- [Combat, input, and death](combat-input-death.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
- [Packages](packages.md)
- [Server Docker image](docker.md)
