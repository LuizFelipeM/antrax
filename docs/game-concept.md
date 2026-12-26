# Game concept

[Back to index](index.md)

Antrax is a Godot 4 multiplayer game. Players connect to a dedicated server, join a match, and play together in real time.

This page records the current concept only. Lobby start, the match phases, and the isometric arena are specified. Combat, art, and those specified slices are not built yet.

## What is decided

- The game is multiplayer, with a client and a dedicated server.
- The dedicated server is written in C#.
- The client is a Godot 4 project.
- The first development goal is a harness that agents can build, run headless, and test without the editor.
- The first playable loop is connectivity: a client connects, the server acknowledges the join, and a ping/pong round-trip completes.
- Lobby start, as specified in [Lobby](lobby.md): up to three slots per side, the server assigns conquer or protect, all connected players must ready up, a match may start with at least 2 players, sides must stay even, no in-game bots, and a lobby disconnect before a live round removes that player and stays in the lobby. That lobby is specified. It is not built yet.
- Match and round phases, as specified in [Match and round phases](match-and-round-phases.md): lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if the timer expires. A round also ends on the crystal objective or on full elimination. A disconnect after match start removes that player, continues the match short-handed, and leaves remaining players on their current sides. Sides swap after 2 rounds. Spawns follow the new role after the swap. Dead players stay dead until the round ends. The match is first to 3. A late joiner is accepted while fewer than six players are connected, assigned to the side with fewer players, or randomly on a tie, and cannot play until the next round. A seventh concurrent join is refused. Those phases are specified. They are not built yet.
- Isometric arena, as specified in [Isometric arena](isometric-arena.md): the isometric camera is required before the first playable match, with no placeholder camera. Players share one map. Spawns are fixed per role, and after the side swap spawns follow the new role. Movement is WASD. Aim is the mouse. Controls are Battlerite-style and gamepad-portable. LMB is the basic attack. RMB, Q, E, R, and F are reserved skill inputs. The server stays authoritative. Clients send intent. Map size, spawn coordinates, move speed, camera angle or height, collision, and map art stay open. That arena is specified. It is not built yet.

## What is not decided yet

- Combat kit and other in-match rules beyond the specified arena
- How the conquer team claims the crystal site
- Health and damage values
- Art direction, map art, map size, collision, spawn coordinates, move speed, camera angle or height, and UI
- Hosting, accounts, and public matchmaking
- Later match details that the lobby, phase, and arena specs leave open

Those topics stay out of the first harness on purpose. New design notes should land on this page, or on a linked page added to the [index](index.md), as they are decided. Lobby start rules are specified in [Lobby](lobby.md). Match and round phases are specified in [Match and round phases](match-and-round-phases.md). The isometric arena is specified in [Isometric arena](isometric-arena.md). Claim method, the combat kit, health, and damage stay for later specs.

The current connectivity slice is [Session up to 3v3](session-up-to-3v3.md): one dedicated server session sized for up to six clients. A later match may start short-handed with at least 2 players, sides must stay even, and empty slots are not filled with in-game bots. The earlier [Two-player session](two-player-session.md) remains the two-client join.

The lobby is specified in [Lobby](lobby.md): up to three slots per side, the server assigns conquer or protect, all connected players must ready up, a match may start with at least 2 players, sides must stay even, empty slots are not filled with in-game bots, and a lobby disconnect before a live round removes that player and stays in the lobby. That page is a spec. It is not implemented yet.

The match phases are specified in [Match and round phases](match-and-round-phases.md): lobby, match start, round live, round end, intermission, match end, and return to lobby. A live round lasts 180 seconds. Protect wins if the timer expires. Those phases are a spec. They are not implemented yet.

The next slice is specified in [Isometric arena](isometric-arena.md): the required isometric camera, one shared map, role spawns, WASD movement, mouse aim, and reserved skill inputs. That page is a spec. It is not implemented yet.

## Current playable slice

A headless Godot client can connect to the C# server on localhost, send `join`, receive `join_ack`, send `ping`, and receive `pong`. Two headless clients can join the same dedicated server at once, keep unique player ids, stay connected, and read the same session view. Six headless clients can do the same on that server, and the session view lists only those joined clients. That is the whole match loop for now. See [Harness](harness.md).
