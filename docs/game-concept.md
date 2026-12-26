# Game concept

[Back to index](index.md)

Antrax is a Godot 4 multiplayer game. Players connect to a dedicated server, join a match, and play together in real time.

This page records the current concept only. Combat, art, and the later match rules after lobby start are not built yet.

## What is decided

- The game is multiplayer, with a client and a dedicated server.
- The dedicated server is written in C#.
- The client is a Godot 4 project.
- The first development goal is a harness that agents can build, run headless, and test without the editor.
- The first playable loop is connectivity: a client connects, the server acknowledges the join, and a ping/pong round-trip completes.
- Lobby start, as specified in [Lobby](lobby.md): up to three slots per side, the server assigns conquer or protect, all connected players must ready up, a match may start with at least 2 players, sides must stay even, no in-game bots, and a lobby disconnect before a live round removes that player and stays in the lobby. That lobby is specified. It is not built yet.

## What is not decided yet

- Combat, movement, and other in-match rules beyond the lobby start
- Art direction, maps, and UI
- Hosting, accounts, and public matchmaking
- Later match details that the lobby spec leaves open, including how a seventh concurrent client is treated

Those topics stay out of the first harness on purpose. New design notes should land on this page, or on a linked page added to the [index](index.md), as they are decided. Lobby start rules are specified in [Lobby](lobby.md). Round timer, scoring, combat, and the crystal objective stay for later specs.

The current connectivity slice is [Session up to 3v3](session-up-to-3v3.md): one dedicated server session sized for up to six clients. A later match may start short-handed with at least 2 players, sides must stay even, and empty slots are not filled with in-game bots. The earlier [Two-player session](two-player-session.md) remains the two-client join.

The next slice is specified in [Lobby](lobby.md): up to three slots per side, the server assigns conquer or protect, all connected players must ready up, a match may start with at least 2 players, sides must stay even, empty slots are not filled with in-game bots, and a lobby disconnect before a live round removes that player and stays in the lobby. That page is a spec. It is not implemented yet.

## Current playable slice

A headless Godot client can connect to the C# server on localhost, send `join`, receive `join_ack`, send `ping`, and receive `pong`. Two headless clients can join the same dedicated server at once, keep unique player ids, stay connected, and read the same session view. Six headless clients can do the same on that server, and the session view lists only those joined clients. That is the whole match loop for now. See [Harness](harness.md).
