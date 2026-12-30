# Character models

[Back to index](index.md)

This page records the character-model cuts for Antrax. Players are KayKit Adventurers bodies, not capsules. The C# server still owns position, hits, and speed. The Godot client draws the bodies, turns them toward aim, and plays idle, walk, basic attack, and death.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

Combat and the arena stay on [Combat, input, and death](combat-input-death.md) and [Isometric arena](isometric-arena.md). This cut replaces the old capsule drawing and grows the playable world by 1.5 so a standing body reads at 1.8 m. The camera view stays 18 m tall, so the larger bodies fill more of the screen.

## Bodies

The free KayKit Adventurers 2.0 files are CC0. Credit is optional. The files live under `client/assets/characters/`. Extra-tier bodies are not used.

| Character | Body | Held items |
| --- | --- | --- |
| Brakk | Knight | One-handed sword and round shield |
| Vexa | Mage | Wand |
| Oryn | Ranger | Bow |

A player who has not picked yet draws as the Mage, matching Vexa's fallback movement speed. Local player bodies stay green. Teammates stay blue. Enemies stay red. The costume still shows through that tint.

Brakk holds a sword and a shield. Blood Sword is the RMB throw. Combat numbers for that throw stay the settled damage, cooldown, and cast time.

## Facing, idle, walk, attack, and death

Each body turns toward the aim point. Idle plays `Idle_A`. Walk plays `Walking_A` while the snapshot position changes. Root motion stays off. The server pose stays the body position.

LMB and RMB are both basic attacks. When `attackCount` rises, or when the RMB cooldown rises, the body plays that character's attack clip. Oryn's RMB recast spends bow charges without restarting that cooldown, so a drop in charges also plays the same clip. If the clip is longer than that character's LMB cooldown, playback speeds up so the next attack can start.

| Character | Attack clip |
| --- | --- |
| Brakk | `Melee_1H_Attack_Chop` |
| Vexa | `Ranged_Magic_Shoot` |
| Oryn | `Ranged_Bow_Release` |

A death in a live round plays `Death_A`, then holds `Death_A_Pose`. The body turns gray and is not flattened. Outside a live round the body stands again.

Idle, walk, and death come from the Adventurers Rig_Medium files. Attack clips come from the free KayKit Character Animations 1.1 Rig_Medium libraries, which share that skeleton. Both packs are CC0.

## Fallback

Missing-body and missing-clip stand-ins live in `client/scripts/CharacterClipFallback.cs` and `client/assets/character-fallback/`. That script only names the stand-in body, the held items, and the clip to play when the requested clip is missing. It does not draw the arena or apply combat.

- A missing character body uses the Rogue stand-in, still tinted and still holding that character's items.
- A missing idle clip holds the rest pose. `Idle_B` is used when `Idle_A` is missing.
- A missing walk clip keeps idle and lets the server position slide the body. `Walking_B` or `Walking_C` is used when `Walking_A` is missing.
- A missing Brakk attack uses `Melee_1H_Attack_Slice_Diagonal`, then `Melee_2H_Attack_Chop`. A missing Vexa attack uses `Ranged_Magic_Spellcasting`, then `Ranged_Magic_Raise`. A missing Oryn attack uses `Ranged_Bow_Draw`, then `Ranged_Bow_Aiming_Idle`.
- A missing `Death_A` plays `Death_B` and holds `Death_B_Pose`. If both death clips are missing, the body holds its last pose and turns gray.
- A missing clip or body never brings back a capsule.

## Scale

| Thing | Value |
| --- | --- |
| Body height | 1.8 m |
| Drawn body radius | 0.525 m |
| Hitbox and move circle | 0.6 m |
| Camera height | 27 m |
| Camera view height | 18 m |
| Arena, speeds, ranges, hitboxes, cover, bomb reaches, and overlays | Grown by 1.5 from the previous playtest values |

Names, health bars, the carried bomb, the local ring, and the camera body box follow the new height. A hat or a raised weapon may rise above 1.8 m. The camera box uses 2.2 m so the head stays on screen.

Skill rings, trails, and extra skill drawings are not part of this cut. The existing melee swing, projectiles, and floor rings stay. Q, E, SPACE, and F do not play a body attack clip yet.

## Related pages

- [Isometric arena](isometric-arena.md)
- [Combat, input, and death](combat-input-death.md)
- [Character skills](character-skills.md)
- [Match HUD](match-hud.md)
