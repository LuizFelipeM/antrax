# Game concept

[Back to index](index.md)

Antrax is a Godot 4 multiplayer game. Players connect to a dedicated server, join a match, and play together in real time.

This page records the current concept only. Combat, art, and full match rules are not designed or built yet.

## What is decided

- The game is multiplayer, with a client and a dedicated server.
- The dedicated server is written in C#.
- The client is a Godot 4 project.
- The first development goal is a harness that agents can build, run headless, and test without the editor.
- The first playable loop is connectivity: a client connects, the server acknowledges the join, and a ping/pong round-trip completes.

## What is not decided yet

- Match format, win conditions, and scoring
- Combat, movement, and other in-match rules
- Art direction, maps, and UI
- Hosting, accounts, and public matchmaking

Those topics stay out of the first harness on purpose. New design notes should land on this page, or on a linked page added to the [index](index.md), as they are decided.

The current connectivity slice is [Two-player session](two-player-session.md): two clients on one dedicated server, unique player ids, both kept connected, and a shared session view.

The next connectivity slice is specified in [Session up to 3v3](session-up-to-3v3.md): one dedicated server session sized for up to six clients. A later match may start short-handed with at least 2 players, sides must stay even, and empty slots are not filled with in-game bots. That page is a spec. It is not implemented yet.

## Current playable slice

A headless Godot client can connect to the C# server on localhost, send `join`, receive `join_ack`, send `ping`, and receive `pong`. Two headless clients can join the same dedicated server at once, keep unique player ids, stay connected, and read the same session view. That is the whole match loop for now. See [Harness](harness.md).
