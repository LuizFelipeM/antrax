# Character models

[Back to index](index.md)

This page records the character-model cuts for Antrax. Players are Quaternius RPG Character Pack bodies, not capsules. The C# server still owns position, hits, and speed. The Godot client draws the bodies, turns them toward aim, and plays idle, walk, basic attack, and death. A moving body keeps the walk cycle on the legs while a basic attack plays.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

Combat and the arena stay on [Combat, input, and death](combat-input-death.md) and [Isometric arena](isometric-arena.md). This cut keeps the 1.5 world scale so a standing body reads at 1.8 m. The camera view is 13.25 m tall, halfway between the earlier 18 m view and the closer 8.5 m view.

## Bodies

The free Quaternius RPG Character Pack files are CC0. Credit is optional. The pack `License.txt` stays with the imported files under `client/assets/characters/` and `client/assets/character-fallback/`. The official free download lists glTF, and Google Drive refused that glTF with a quota error, so this cut imports the free FBX files. Pack textures live in `client/assets/characters/Textures/`, because the FBX materials arrive with no albedo texture until that path is bound. Imported clip names keep the `CharacterArmature|` prefix. The client plays the short names `Idle_Weapon`, `Walk`, `Sword_Attack`, `Spell1`, `Bow_Attack_Shoot`, and `Death`.

| Character | Body | Held items |
| --- | --- | --- |
| Brakk | Warrior | One-handed sword. The left arm stays in a shield guard. No shield mesh is drawn yet |
| Vexa | Wizard | Staff, already on the body. The pack has no wand |
| Oryn | Ranger | Bow, already on the body |

A player who has not picked yet draws as the Wizard, matching Vexa's fallback movement speed. Local player bodies stay green. Teammates stay blue. Enemies stay red. The pack materials ignore imported vertex color and draw unshaded and opaque, so Brakk, Vexa, and Oryn hide the floor behind the body. A team recolor lifts the dark Quaternius texels, then multiplies them by the team color mixed toward white, so skin, cloth, armor, and Brakk's shield-guard arm stay visible at the match camera. Held weapons keep more of the pack colors, with a lighter team mix and a stronger lift, so the staff and bow stay visible.

Brakk holds a sword. Blood Sword is the RMB throw. Combat numbers for that throw stay the settled damage, cooldown, and cast time.

## Facing, idle, walk, attack, and death

Each body turns toward the aim point. Idle plays `Idle_Weapon` while the body stands still. Walk plays `Walk` while the body is moving. The local body stays on the latest snapshot between arena ticks, so walk holds for a short window after the last drawn move. Root motion stays off. The server pose stays the body position.

Standing aim turns the whole body node. The waist stays aligned with the legs, so the mesh does not twist apart while Brakk stands and the aim point moves. Brakk's shield-guard offset is applied once from the current clip pose when that clip writes the bone rotation, and from the rest pose when the clip does not. The Warrior `Idle_Weapon`, `Walk`, and `Sword_Attack` clips leave `Shoulder.L` without a rotation track. Starting that offset from the previous frame would spin the shoulder and tear the chest from the legs.

LMB and RMB are both basic attacks. When `attackCount` rises, or when the RMB cooldown rises, the body plays that character's attack clip. Oryn's RMB recast spends bow charges without restarting that cooldown, so a drop in charges also plays the same clip. If the clip is longer than that character's LMB cooldown, playback speeds up so the next attack can start. A moving body keeps `Walk` on the hips, legs, feet, and leg pole targets while that attack clip plays on the upper body. A standing body may play the attack over idle.

| Character | Attack clip |
| --- | --- |
| Brakk | `Sword_Attack` |
| Vexa | `Spell1` |
| Oryn | `Bow_Attack_Shoot` |

A death in a live round plays `Death`, then holds the last frame of that clip. The body turns gray and is not flattened. Outside a live round the body stands again.

Each body file already contains its own clips. Imported names may include the armature prefix `CharacterArmature|`. The client plays the short clip name.

## Fallback

Missing-body and missing-clip stand-ins live in `client/scripts/CharacterClipFallback.cs` and `client/assets/character-fallback/`. That script only names the stand-in body, the texture file, and the clip to play when the requested clip is missing. It does not draw the arena or apply combat.

- A missing character body uses the Rogue stand-in, still tinted. The pack weapons stay on that stand-in body.
- A missing idle clip holds the rest pose. `Idle` is used when `Idle_Weapon` is missing.
- A missing walk clip keeps idle and lets the server position slide the body.
- A missing Brakk attack uses `Sword_AttackFast`, then `Punch`. A missing Vexa attack uses `Spell2`, then `Staff_Attack`. A missing Oryn attack uses `Bow_Attack_Draw`, then `Punch`.
- A missing `Death` holds the last pose and turns gray.
- A missing clip or body never brings back a capsule.

## Scale

| Thing | Value |
| --- | --- |
| Body height | 1.8 m |
| Drawn body radius | 0.525 m |
| Hitbox and move circle | 0.6 m |
| Camera height | 21.5 m |
| Camera pitch down | 36 degrees |
| Camera view height | 13.25 m |
| Arena, speeds, ranges, hitboxes, bomb reaches, and overlays | Grown by 1.5 from the previous playtest values |
| Cover walls | 6.0 m long, 0.6 m thick, and 3.6 m tall, at the same centers as the earlier cover |

Names, health bars, the carried bomb, the local ring, and the camera body box follow the new height. A hat or a raised weapon may rise above 1.8 m. The camera box uses 2.2 m so the head stays on screen.

Skill rings, trails, and extra skill drawings after a cast are not part of this cut. Immediate LMB attacks show no range cone. The casting player sees a range mark only during a cast that has cast time and reach. Projectiles and floor rings stay. Floor rings stay depth-tested so the body hides the far arc. Q, E, SPACE, and F do not play a body attack clip yet.

## Related pages

- [Isometric arena](isometric-arena.md)
- [Combat, input, and death](combat-input-death.md)
- [Character skills](character-skills.md)
- [Match HUD](match-hud.md)
