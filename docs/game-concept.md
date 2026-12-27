# Game concept

[Back to index](index.md)

Antrax is a Godot 4 multiplayer game. Players connect to a dedicated server, join a match, and play together in real time.

This page records the current concept only. Lobby start is built. Match phases and the isometric arena are specified and not built yet. Combat and art are not built yet.

## What is decided

- The game is multiplayer, with a client and a dedicated server.
- The dedicated server is written in C#.
- The client is a Godot 4 project.
- The first development goal is a harness that agents can build, run headless, and test without the editor.
- The first playable loop is connectivity: a client connects, the server acknowledges the join, and a ping/pong round-trip completes.
- Lobby start, as recorded in [Lobby](lobby.md): up to three slots per side, the server assigns conquer or protect randomly when a match is about to start, a player cannot change side, a player may clear ready until the match starts, all connected players must ready up, a match may start with at least 2 players, sides must stay even, an odd player count may join and stays in the lobby, a seventh join is refused, no in-game bots, a lobby disconnect before a live round removes that player and stays in the lobby, after a match starts a new join is accepted while fewer than six players are connected and fills the smaller side, and a disconnect after match start removes that player while the match continues short-handed with no side reassignment. That late join cannot play until the start of the next round. That restriction is not enforced in code yet, because rounds are not built. A 1v1 start plus one late join is 2v1, and that 2v1 is correct.
- Match and round phases, as specified in [Match and round phases](match-and-round-phases.md): lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if the timer expires. A round also ends on the crystal objective or on full elimination. A disconnect after match start removes that player, continues the match short-handed, and leaves remaining players on their current sides. Sides swap after 2 rounds. Spawns follow the new role after the swap. Dead players stay dead until the round ends. The match is first to 3. A late joiner is accepted while fewer than six players are connected, assigned a side immediately, fills the smaller side or either open side on a tie, and cannot play until the next round. A 1v1 start plus one late join is 2v1, and that 2v1 is correct. A seventh concurrent join is refused. Those phases are specified. They are not built yet.
- Isometric arena, as specified in [Isometric arena](isometric-arena.md): the isometric camera is required before the first playable match, with no placeholder camera. Each player's camera is semi-fixed. It follows that player's character, and it also moves toward the mouse direction, up to a maximum distance where the player's character is still visible on one edge of the camera. This is exactly how Battlerite does it. Players share one map. Spawns are fixed per role, and after the side swap spawns follow the new role. Movement is WASD. Aim is the mouse. Controls are Battlerite-style and gamepad-portable. LMB is the basic attack. RMB, Q, E, R, and F are reserved skill inputs. The server stays authoritative. Clients send intent. Map size, spawn coordinates, move speed, camera angle or height, collision, and map art stay open. That arena is specified. It is not built yet.

## What is not decided yet

- Combat kit and other in-match rules beyond the specified arena
- How the conquer team claims the crystal site
- Health and damage values
- Art direction, map art, map size, collision, spawn coordinates, move speed, camera angle or height, and UI
- Hosting, accounts, and public matchmaking
- Later match details that the lobby, phase, and arena specs leave open

Those topics stay out of the first harness on purpose. New design notes should land on this page, or on a linked page added to the [index](index.md), as they are decided. Lobby start rules are recorded in [Lobby](lobby.md). Match and round phases are specified in [Match and round phases](match-and-round-phases.md). The isometric arena is specified in [Isometric arena](isometric-arena.md). Claim method, the combat kit, health, and damage stay for later specs.

The current connectivity slice is [Session up to 3v3](session-up-to-3v3.md): one dedicated server session sized for up to six clients. A later match may start short-handed with at least 2 players, sides must stay even, and empty slots are not filled with in-game bots. The earlier [Two-player session](two-player-session.md) remains the two-client join.

The lobby is recorded in [Lobby](lobby.md): up to three slots per side, the server assigns conquer or protect randomly when a match is about to start, all connected players must ready up, a player may clear ready until the match starts, a match may start with at least 2 players, sides must stay even, an odd player count may join and stays in the lobby, a seventh join is refused, empty slots are not filled with in-game bots, a lobby disconnect before a live round removes that player and stays in the lobby, after a match starts a new join is accepted while fewer than six players are connected and fills the smaller side, and a disconnect after match start removes that player while the match continues short-handed with no side reassignment. That late join cannot play until the start of the next round. That restriction is not enforced in code yet, because rounds are not built. A 1v1 start plus one late join is 2v1, and that 2v1 is correct.

The match phases are specified in [Match and round phases](match-and-round-phases.md): lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if the timer expires. Those phases are a spec. They are not implemented yet.

The next slice is specified in [Isometric arena](isometric-arena.md): the required isometric camera, the semi-fixed camera that follows the player's character and moves toward the mouse direction, one shared map, role spawns, WASD movement, mouse aim, and reserved skill inputs. That page is a spec. It is not implemented yet.

## Current playable slice

A headless Godot client can connect to the C# server on localhost, send `join`, receive `join_ack`, send `ping`, and receive `pong`. Two headless clients can join the same dedicated server at once, keep unique player ids, stay connected, and read the same session view. Six headless clients can do the same on that server, and the session view lists only those joined clients. Joined clients wait in the lobby, ready up, and a 1v1 match can start when both players are ready. Rounds, combat, and scoring are not built yet. See [Harness](harness.md).
