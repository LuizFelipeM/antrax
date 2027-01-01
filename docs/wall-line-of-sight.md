# Wall line of sight

[Back to index](index.md)

This page records how the arena client hides what a wall blocks from the viewer's sight. The C# server still reports every pose. Collision and attacks stay on the cover rules in [Isometric arena](isometric-arena.md) and [Combat, input, and death](combat-input-death.md).

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

Players should see only what is in line of sight. A wall still draws, and the floor behind it stays visible. Characters, skills, attacks, and some bomb states clip or hide when a Kiln wall or outer wall sits between the viewer and that thing.

This is a view change. Combat collision does not change.

## Sight origin

Sight comes from the local character whenever that player is on the map and not watching a teammate.

| Situation | Sight comes from |
| --- | --- |
| Living local player | The local character |
| The 1 second death hold | The local corpse |
| Watching a living teammate | That teammate |
| Dead or waiting with no living teammate | The full arena stays visible |
| Match start, round end, intermission, and match end | The same rules, whenever the arena is shown |

Teammates use the same line of sight as enemies.

## Bodies and overlays

A body behind a wall stays hidden until part of it comes into line of sight. As more of the body comes into sight, the client clips the hidden part. The body does not fade.

The player name, character name, health bar, and floor ring hide with the body and show with the visible part. Dead bodies use the same progressive clip as living bodies.

## Skills, attacks, and the bomb

Projectiles, swings, local cast range marks, and over-cover landings hide without line of sight. When only part of the effect is in sight, the hidden part is clipped.

Carried and planted bombs keep the current side rules in [Round objective](round-objective.md). A dropped or thrown bomb also needs line of sight.

## Camera wall fade

A wall between the camera and the local character fades until it is mostly see-through. The wall stays faintly visible, so the local character remains in view. Face shading stays on that faded wall. The fade follows the local character. It does not fade extra walls for other characters. The cutaway hole is removed, and no outline is drawn.

Outer walls use the same sight and fade rules when they block the view or the local view.

## Related pages

- [Isometric arena](isometric-arena.md)
- [Wall face shading](wall-face-shading.md)
- [Match HUD](match-hud.md)
- [Round objective](round-objective.md)
- [Character models](character-models.md)
- [Tests](tests.md)
