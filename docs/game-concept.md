# Game concept

[Back to index](index.md)

Antrax is a Godot 4 multiplayer game. Players connect to a dedicated server, join a match, and play together in real time.

This page records the current concept only. Lobby start, match phases, the isometric arena, combat, and the round objective are built. Final art is not built yet.

## What is decided

- The game is multiplayer, with a client and a dedicated server.
- The dedicated server is written in C#.
- The client is a Godot 4 project.
- The default development checks are unit and end-to-end tests. The Godot harness stays available for an explicit full run.
- The first playable loop is connectivity: a client connects, the server acknowledges the join, and a ping/pong round-trip completes.
- Lobby start is recorded in [Lobby](lobby.md).
- Match reconnect is recorded in [Match reconnect](reconnect.md).
- Match and round phases are recorded in [Match and round phases](match-and-round-phases.md).
- The isometric arena is recorded in [Isometric arena](isometric-arena.md).
- The round objective is recorded in [Round objective](round-objective.md). Crystal claim is no longer the settled objective.
- Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md).
- Character skills are recorded in [Character skills](character-skills.md).
- Character models are recorded in [Character models](character-models.md).
- Wall line of sight is recorded in [Wall line of sight](wall-line-of-sight.md).
- Wall face shading is recorded in [Wall face shading](wall-face-shading.md).
- The economy and item store are recorded in [Economy and item store](economy-and-item-store.md).
- Shared names and closed match pipelines are recorded in [Contract and seams](contract-and-seams.md).

## What is not decided yet

- Art direction, final map art, and UI
- Hosting, accounts, and public matchmaking
- Later match details that the lobby, phase, arena, objective, and combat specs leave open

Those topics stay out of the first harness on purpose. New design notes should land on a linked page added to the [index](index.md), as they are decided. Feature rules stay on the feature page.

The current connectivity slice is [Session up to 3v3](session-up-to-3v3.md). The earlier [Two-player session](two-player-session.md) remains the two-client join. Lobby, reconnect, phases, arena, objective, combat, skills, and the store stay on their own pages. Shared names and closed pipelines stay on [Contract and seams](contract-and-seams.md).

## Current playable slice

A headless Godot client can connect to the C# server on localhost, send `join`, receive `join_ack`, send `ping`, and receive `pong`. Two headless clients can join the same dedicated server at once, keep unique player ids, stay connected, and read the same session view. Six headless clients can do the same on that server, and the session view lists only those joined clients. Joined clients wait in the lobby, ready up, and a 1v1 match can start when both players are ready. The server then runs match start, timed rounds, intermission, side swap, first to 3, and return to lobby. Playing clients share the isometric arena, spawn for the current role, move with WASD, and aim with the mouse. Players pick a character and fight with its LMB and RMB basic attacks. The bomb is built. The windowed client has a join screen, a lobby, and a match HUD. Combat, input, and death are recorded in [Combat, input, and death](combat-input-death.md). See [Harness](harness.md).
