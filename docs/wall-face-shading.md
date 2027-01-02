# Wall face shading

[Back to index](index.md)

This page records how the arena client shades wall faces so edges, starts, ends, joined walls, and corners are easier to distinguish. Sight stays on [Wall line of sight](wall-line-of-sight.md). Collision stays on [Isometric arena](isometric-arena.md).

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The map walls have no texture. Each wall face uses a different flat gray so a player can see where a wall starts, ends, turns, or meets another wall.

The same face shades apply to the camera-wall fade material. When a wall between the camera and the local character fades, its faces keep those shades. The cutaway hole stays removed.

This is a view change. Combat collision and line of sight do not change.

## Faces

Every drawn wall uses the same face shading: the outer rim, the Kiln shell, and the interior walls.

| Face | Shade |
| --- | --- |
| Top | Lightest gray, RGB `(0.40, 0.40, 0.43)` |
| East or west side | Mid gray, RGB `(0.26, 0.26, 0.28)` |
| North or south side | Darkest gray, RGB `(0.12, 0.12, 0.14)` |

The shades stay in the same gray family as the earlier wall gray `(0.22, 0.22, 0.24)`. Opposite faces that share an axis use the same shade. Faces that meet at an edge use different shades, so corners and joined walls read.

The client does not draw edge lines. The client does not add a wall texture.

## Related pages

- [Isometric arena](isometric-arena.md)
- [Wall line of sight](wall-line-of-sight.md)
- [Tests](tests.md)
