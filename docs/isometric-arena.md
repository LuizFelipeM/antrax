# Isometric arena

[Back to index](index.md)

This page records the isometric arena slice for Antrax. The shared map, role spawns, WASD movement, mouse aim, and the required isometric camera are built.

The isometric camera is required before the first playable match. There is no placeholder camera. Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it. Players share one map. Spawns are fixed per role. After the side swap, spawns follow the new role. Movement is screen-relative WASD, so W moves up the screen. Aim is the mouse. Controls are Battlerite-style and gamepad-portable. LMB and RMB are basic attacks. Q, E, SPACE, and F are skill inputs. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Skill effects are recorded in [Character skills](character-skills.md). Each character moves at its own speed. The server stays authoritative. Clients send intent.

Before any harness run of this slice, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The lobby puts joined players on a 3v3 lobby, has the server assign conquer or protect randomly when a match is about to start, and starts a match only when at least 2 connected players have even sides and every connected player has readied. See [Lobby](lobby.md).

The phase machine takes over after that lobby start: match start, live rounds, round end, intermission, side swap, late join, match end, and return to lobby. See [Match and round phases](match-and-round-phases.md).

This slice adds the shared arena those live rounds use: the required isometric camera, the semi-fixed camera that follows the player's character and moves toward the mouse direction, one shared map, role spawns, WASD movement, mouse aim, and the reserved skill input map. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Skill effects are recorded in [Character skills](character-skills.md). The bomb plant is recorded in [Round objective](round-objective.md). Crystal claim is no longer the settled objective.

## Starting point

Read this against the live lobby, the six-client session, and the recorded match phases. See [Architecture](architecture.md), [Harness](harness.md), [Session up to 3v3](session-up-to-3v3.md), [Lobby](lobby.md), and [Match and round phases](match-and-round-phases.md).

- Godot 4 C# client in `client/`
- Dedicated C# server in `src/Antrax.Server/`
- Shared C# protocol in `src/Antrax.Protocol/` (UDP RPC)
- Default endpoint `127.0.0.1:17777`, overridable with `ANTRAX_HOST` and `ANTRAX_PORT`
- Messages: `join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, `move`, `aim`, `arena`, `character`, `attack`, `skill`, `combat`, `bomb`, `bomb_throw`, `bomb_plant`, `bomb_defuse`, `error`
- `join_ack` returns a server-assigned `playerId`
- One dedicated server process is one session of currently joined players
- After join, those players are in the lobby until a match starts
- Six clients can stay connected at once. A seventh join is refused
- The server assigns conquer or protect randomly when a match is about to start
- After a match starts, a late join fills the side with fewer players, or either open side on a tie
- A 1v1 start plus one late join is 2v1, and that 2v1 is correct
- A disconnect after match start holds that player. The match continues short-handed. Remaining players keep their sides
- `session_state` lists each joined player's `playerId` and `name`
- Empty slots stay empty. The session view does not list bots
- Lobby is recorded in [Lobby](lobby.md). It is built on master
- Match and round phases are recorded in [Match and round phases](match-and-round-phases.md). They are implemented
- One-client check: `dotnet run --project src/Antrax.Cli -- check`
- Two-player session check: `dotnet run --project src/Antrax.Cli -- session-check`
- Six-client roster check: `dotnet run --project src/Antrax.Cli -- roster-check`
- Lobby check: `dotnet run --project src/Antrax.Cli -- lobby-check`
- Phase check: `dotnet run --project src/Antrax.Cli -- phase-check`
- Arena check: `dotnet run --project src/Antrax.Cli -- arena-check`
- Combat check: `dotnet run --project src/Antrax.Cli -- combat-check`
- Bomb check: `dotnet run --project src/Antrax.Cli -- bomb-check`
- Match check: `dotnet run --project src/Antrax.Cli -- match-check`

The live loop includes the lobby, match and round phases, this arena, combat, and the bomb plant.

## Scope

This slice covers:

- An isometric camera required before the first playable match, with no placeholder camera
- Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it
- One shared map
- Spawns fixed per role
- After the side swap, spawns that follow the new role
- Screen-relative WASD movement
- Mouse aim
- Battlerite-style, gamepad-portable controls, with LMB and RMB as basic attacks and Q, E, SPACE, and F as skill inputs
- Server authority, with clients sending intent
- The existing one-client, two-player, six-client, lobby, and phase harnesses remaining green

This slice does not cover:

- Implementing combat. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md)
- Character names, health values, damage values, or skill effects
- Per-character speeds
- The bomb plant, which is recorded in [Round objective](round-objective.md)
- In-game bots
- Matchmaking, accounts, hosting, or public servers
- Changing the server off C# or the client off the current Godot C# project
- Changing the lobby rules recorded in [Lobby](lobby.md)

A legal match start remains 1v1, 2v2, or 3v3. Those starts follow from 3v3, a minimum of 2 players, and even sides.

## Server authority

The dedicated C# server stays authoritative. Clients send intent.

The server owns who is in the match, side assignment, which role a player currently holds, where a player may spawn for that role, player positions, and whether a player may play.

A client does not set another player's position, choose a spawn, assign a side, or declare that a late joiner may play during the current round. The client sends movement intent from WASD and aim intent from the mouse. LMB, RMB, and the skill inputs stay on the client input map. Combat is applied by the rules in [Combat, input, and death](combat-input-death.md). The server applies movement and aim under the current phase and role rules.

## Isometric camera

The isometric camera is required before the first playable match.

The first playable match uses that isometric camera. A placeholder camera is not allowed for that match.

The camera is isometric: 45 degrees yaw, 36 degrees down, height 21.5 meters. The view stays 13.25 meters tall. Those height and view values sit halfway between the camera from before the closer match camera and the closer camera that followed it. Yaw stays 45 degrees, pitch stays 36 degrees down, and ground circles stay ellipses wider than they are tall. World meters, speeds, ranges, hitboxes, and map geometry stay unchanged.

Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it.

That maximum distance is the character remaining visible on one edge. This page does not invent a numeric max distance.

The camera offset depends only on where the cursor sits on screen relative to the character-centered view. A cursor at the center keeps the character centered. As the cursor moves toward a screen edge, the offset grows in proportion, and a cursor on a screen edge reaches the maximum. A still cursor therefore gives a stable camera.

At the maximum, the whole character body stays on screen, including the head and sides of the body.

Aim uses the ground point that is actually under the cursor in the current camera view.

A windowed client with no harness mode opens the join screen, then this arena view after a match starts. The match HUD is recorded in [Match HUD](match-hud.md). Headless harness modes keep the existing check path.

## Shared map

Players in a live round share one map.

The live map is Kiln, a flat 64 by 42 meter plant/defuse map with flat colors and no final art. Conquer starts west, protect starts east, site A is north, and site B is south. The origin stays at the map center. One occupancy cell is 1 meter. Row 0 of that grid is y = 20, and column 0 is x = -32.

The round objective is a bomb plant on that map. The map has two bomb sites. See [Round objective](round-objective.md). Site A is at (9, 11) and site B is at (10, -16), each a circle with a 3.75 m radius.

## Collision

Outer walls sit on the map edge. Each outer wall is 0.6 m thick, 1.8 m tall, and centered on that edge.

The occupancy grid is the source of the walls. Adjacent wall cells merge into axis-aligned boxes. Those boxes include the extra thickness of the outer shell, so a body cannot walk into a drawn Kiln wall. The client draws that shell at 1.8 m, the same height as the 0.6 m outer rim. Interior walls are 3.6 m tall, so a standing 1.8 m body behind a wall stays hidden. Outer walls stay 0.6 m thick and 1.8 m tall, centered on the map edge. Lanes stay about 4 m wide, as drawn.

Movement collides a 0.6 m circle, the same radius as the combat hitbox. The drawn body radius is 0.525 m. A standing body is 1.8 m tall. The server keeps that 0.6 m circle outside the drawn outer walls and outside the Kiln walls, and it keeps the circle on the interior side of the outer walls. A circle may touch a wall face. A skill grab, push, or knockback uses that same circle, so a body cannot finish inside a wall. A client does not declare collision. The character bodies are recorded in [Character models](character-models.md).

Point checks such as whether a map point sits in a wall stay on the Kiln wall geometry. Shot range is unchanged. Interior walls still block movement and every attack that cover blocked before. Shared pathing in `ArenaRoute` walks around those walls for tests and harness clients.

The windowed client hides what those walls block from sight. See [Wall line of sight](wall-line-of-sight.md). The client shades each wall face so edges, corners, and joined walls read. See [Wall face shading](wall-face-shading.md). Collision stays on this page.

## Spawns

Spawns are fixed per role. Conquer spawns at x = -28. Protect spawns at x = 26. Each side has three slots at y = -3, 0, and 3.

A player who plays a live round spawns on the spawn side for the current role. Playing players on the same side take those slots in player-id order.

## Spawns after the swap

Sides swap after 2 rounds have been played. See [Match and round phases](match-and-round-phases.md).

After that swap, spawns follow the new role. The player who was conquer becomes protect and spawns on the protect spawn side. The player who was protect becomes conquer and spawns on the conquer spawn side.

The server performs that role change and that spawn. A client does not keep the old spawn side.

## Movement and aim

Movement is WASD.

Aim is the mouse.

Each character moves at its own speed, recorded in [Combat, input, and death](combat-input-death.md).

WASD movement is screen-relative under the 45 degree camera: W moves up the screen, S moves down, A moves left, and D moves right.

The client still sends only which WASD keys are held. The server turns that intent into a map direction using the fixed camera yaw, so movement stays server authoritative.

## Controls

Controls are Battlerite-style and gamepad-portable.

| Input | Role on this page |
| --- | --- |
| WASD | Screen-relative movement |
| Mouse | Aim |
| LMB | Basic attack |
| RMB | Basic attack |
| Q | Skill input |
| E | Skill input |
| SPACE | Skill input |
| F | Skill input |

LMB and RMB are basic attacks. Q, E, SPACE, and F are skill inputs.

Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). Skill effects are recorded in [Character skills](character-skills.md).

Gamepad-portable means the same control roles must be portable to a gamepad. This page does not name gamepad buttons.

## Relation to the lobby

The lobby remains the wait before a match. See [Lobby](lobby.md).

That lobby page records a 3v3 lobby, up to three slots per side, random server assignment of conquer or protect when a match is about to start, a match start with at least 2 players, even sides at match start, no in-game bots, ready-up for every connected player, and a lobby disconnect before a match starts that removes that player and leaves the remaining players in the lobby. After a match starts, a late join fills the smaller side, or either open side on a tie. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A disconnect after match start holds that player, continues the match short-handed, and does not reassign sides.

This arena slice uses the sides that lobby start already assigns. A player who is still in the lobby is not playing a live round on this map.

This page does not change those lobby rules. How the server splits players across conquer and protect stays as [Lobby](lobby.md) currently records it.

## Relation to match and round phases

The phase machine remains the match clock and the phase list. See [Match and round phases](match-and-round-phases.md).

That phase page records lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if that timer expires before a successful plant is secured. A round also ends on the bomb objective or on full elimination. If the bomb is planted, the round continues until the 40-second secure finishes or protect defuses. Eliminating protect after a plant does not end the round. If round-end events happen together, objective wins, then elimination, then timer. Dead players stay dead until the round ends. The match is first to 3 round wins. After match end, players return to the lobby.

A live round is one contest on the shared map. Conquer plants a bomb to gather the crystals. Protect stops that plant. That contest uses this shared map and the required isometric camera. See [Round objective](round-objective.md).

During a live round, each playing player is on conquer or protect. Spawns follow the current role. After the side swap, spawns follow the new role, as this page records.

During match start, round end, intermission, and match end, players may move and change ready, and may not fight. See [Combat, input, and death](combat-input-death.md) and [Match and round phases](match-and-round-phases.md).

## Late join

After a match starts, a late join is accepted while a non-reserved slot is open. The late join goes to the side with fewer players. Only on a tie does the server pick randomly among sides that still have an open slot. That player cannot play until the next round. A late join cannot take a reserved slot.

A 1v1 match plus one late join becomes 2v1 on the smaller side. That 2v1 is correct. See [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md).

The late joiner is in the match and has a side. During the current live round, that player does not play on this map. When the next round goes live, that player may play and spawns for the current role.

A seventh concurrent join remains refused. See [Match and round phases](match-and-round-phases.md).

## Disconnect after match start

A disconnect after match start holds that player. The match continues short-handed. Remaining players keep their sides. There is no side reassignment. Reconnect uses `reconnectToken` and resumes from the next round. See [Match reconnect](reconnect.md).

See [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md).

A lobby disconnect before a live round still uses the lobby rule: remove that player and stay in the lobby. See [Lobby](lobby.md). After match end, players return to the lobby, and a later lobby disconnect uses that lobby rule.

## Protocol for this slice

Keep the live UDP RPC path.

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `move` | Send WASD intent. Requires a prior join. |
| Server → client | `arena` | Reply with server positions after `move` or `aim`, or after an `arena` query. During a match the server also pushes this snapshot on each arena tick. |
| Client → server | `aim` | Send mouse aim. Requires a prior join. |
| Client → server | `arena` | Ask for current server positions. Requires a prior join. |

The server remains the source of positions, spawns, sides, and who may play. A client must not be trusted to set those. The windowed client sends `move` and `aim` without waiting for the previous snapshot, then draws remote bodies from interpolated tick snapshots. See [Snapshot sync](snapshot-sync.md).

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, and `error` keep their current meaning. Existing harnesses still succeed.

A client that has not joined does not take arena actions. The server replies with `error`, using the same "join required" rule as ping.

## Compatibility with the current harness

`dotnet run --project src/Antrax.Cli -- check` still succeeds and prints `HARNESS_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- session-check` still succeeds and prints `HARNESS_SESSION_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- roster-check` still succeeds and prints `HARNESS_ROSTER_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- lobby-check` still succeeds and prints `HARNESS_LOBBY_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- phase-check` still succeeds and prints `HARNESS_PHASE_CHECK_OK`.

`dotnet run --project src/Antrax.Cli -- arena-check` keeps those checks green, then proves the arena slice. A passing run prints `HARNESS_ARENA_CHECK_OK`.

The harness remains a development harness. It is not an in-game bot.

## What the harness proves

The headless harness proves all of the following, with no editor and no human at the machine:

1. The existing one-client check still passes: connect, `join_ack`, ping/pong, `HARNESS_CHECK_OK`.
2. The existing two-player session check still passes: two clients join one dedicated server, receive different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other able to ping/pong. `HARNESS_SESSION_CHECK_OK`.
3. The existing six-client roster check still passes: six clients join one dedicated server, receive six different `playerId` values, stay connected, read the same session view, and one disconnect leaves the other five able to ping/pong. `HARNESS_ROSTER_CHECK_OK`.
4. The existing lobby check still passes: even-side start, smaller-side late join, 2v1 after a 1v1 start plus one late join, and short-handed disconnect after match start. `HARNESS_LOBBY_CHECK_OK`.
5. The existing phase check still passes.
6. A live round uses the isometric camera. A placeholder camera is not the first playable match camera. Each player's camera is semi-fixed: it follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it. A slightly off-center cursor held for many frames settles the camera short of the edge, and the whole body stays visible at the maximum.
7. Players in that live round share one map.
8. Playing players spawn on the spawn side for the current role. After the side swap, they spawn for the new role.
9. Movement intent is screen-relative WASD, and W moves the character upward on screen. Aim intent is the mouse. The server stays authoritative. Clients send intent. Outer walls and Kiln walls stop movement.
10. LMB and RMB are the basic-attack inputs. Q, E, SPACE, and F are skill inputs. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md).
11. A late join fills the smaller side, or either open side on a tie, and cannot play until the next round. A 1v1 start plus one late join is 2v1, and that 2v1 is correct.
12. A disconnect after match start holds that player. The match continues short-handed. Remaining players keep their sides.
13. Conventional Commits stay enforced, and the harness docs describe the new check. The .NET 10 SDK prerequisite stays visible.

The camera proof runs the Godot client headless and checks the classic isometric pose, the semi-fixed follow, and a stable camera for a still cursor. That is the documented camera method for this slice.

## Open details

These stay open. This slice does not treat them as settled rules:

- Skill effects are recorded in [Character skills](character-skills.md)
- Gamepad button names
- Final map art

Crystal claim is no longer the settled objective. Bomb sites are recorded in [Round objective](round-objective.md).

## Related pages

- [Wall face shading](wall-face-shading.md)
- [Match HUD](match-hud.md)
- [Combat, input, and death](combat-input-death.md)
- [Match and round phases](match-and-round-phases.md)
- [Round objective](round-objective.md)
- [Lobby](lobby.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
