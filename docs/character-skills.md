# Character skills

[Back to index](index.md)

This page records the settled Brakk, Vexa, and Oryn kits. The C# server owns casts, hits, crowd control, and cooldowns. Clients send attack and skill intent. Numbers live in `playtest-numbers.json` and can be changed without a full rebuild.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

Skills run during live rounds on the shared [Isometric arena](isometric-arena.md), with [Combat, input, and death](combat-input-death.md) and the [Round objective](round-objective.md). LMB and RMB are both basic attacks. Each character keeps the RMB attack already defined: same input, same effect, same numbers, same cooldown, and the same HUD slot. Only the type changes, so RMB damage and stat checks use basic-attack stats. The skill inputs are Q, E, SPACE, and F. R is not a skill key. Every character uses all four.

## Shared rules

- Casting any skill interrupts that player's plant or defuse. An accepted RMB basic attack also interrupts that player's plant or defuse.
- An enemy skill interrupts a plant or defuse only if it applies crowd control.
- A refused skill, including a press on cooldown, interrupts that player's plant or defuse. A refused RMB press keeps that same interrupt.
- Only living players in a live round can cast. Dead players and waiting late joiners cannot.
- Skill cooldowns start ready at the beginning of each live round and reset only when the next live round starts. The RMB cooldown uses the same start and reset.
- Friendly fire stays off. A skill may help a teammate.
- Skills keep Battlerite cast times. LMB still has no windup. RMB keeps the cast time already defined for that attack.
- Skills currently ignore energy. F skills are ultimates and will require energy later. Until then the 1 s cooldown is the gate.
- No Petrify.
- Cover and outer walls count as a wall. Everything that has collision, except players, counts as a wall.
- A grab, push, or knockback that meets cover or an outer wall leaves the body outside that wall. The pushed player and the charging player stay able to move.
- Searing Flight is a jump and can go over cover. While jumping, the player cannot be damaged by shots.
- The only other throw skill is E Bear Trap. It is a short throw and does not go over cover.
- Blood Axe, Fire Storm, Steady Shot, Dragon Slayer, and dashes do not go over cover. Dashes are Shield Dash, Molten Fist, Heroic Charge, Infernal Scorch, and Black Arrow.
- Rain of Arrows and Flamestrike can be cast over cover, on the other side of the cover.
- Dragon Slayer stops at cover.
- Black Arrow and Molten Fist are immaterial during those dashes.
- Incapacitate, pull, knockback, knock into a wall, and stun interrupt plant and defuse. Root, snare, and slow do not.
- Root, snare, weaken, and knockback are allowed.

## Roster

| | Brakk | Vexa | Oryn |
| --- | --- | --- | --- |
| Health | 260 | 210 | 210 |
| Speed | 6.8 m/s | 6.0 m/s | 5.4 m/s |
| LMB | Drill-hammer swing, 24 damage, 0.6 s, 2.0 m, 100° | Fireball, 15 damage, 0.3 s, 8 m, 20 m/s, radius 0.2 m | Hunting Arrow, 16 damage, 0.25 s, 9 m, 30 m/s, radius 0.25 m |
| RMB | Blood Axe, basic attack | Fire Storm, basic attack | Steady Shot, basic attack |
| Q | Bulwark | Flamestrike | Rain of Arrows |
| E | War Shout | Molten Fist | Bear Trap |
| SPACE | Shield Dash | Searing Flight | Black Arrow |
| F | Heroic Charge | Infernal Scorch | Dragon Slayer |
| Passive | Weapon charges | Ignite | Seeker's Mark |

Battlerite movement speed is not copied.

## Passives

- Brakk: each LMB drill-hammer hit charges the next Blood Axe, up to 3 charges, and cuts Blood Axe cooldown by 0.6 s. Blood Axe deals 4 bonus damage per charge.
- Vexa: Ignite deals 8 damage over 4.5 s. Ticks on hit and after 2 s, 4 s, and 6 s. Ignite cannot kill. Apply hits: Fireball, Fire Storm, Infernal Scorch. Flamestrike, Molten Fist, and Searing Flight do not apply Ignite. Ignite ticks stay skill damage.
- Oryn: Seeker's Mark lasts 3 s. Hunting Arrow, Steady Shot, and Black Arrow consume the mark and heal Oryn for 12. Rain of Arrows and Bear Trap apply the mark. Hunting Arrow does not apply it. Hunting Arrow charges the bow on hit. Max charges 3. A full bow recasts Steady Shot, Black Arrow, or Rain of Arrows.

## RMB basic attacks

These attacks keep the input, effect, numbers, and cooldown already defined. Damage calculation and stat checks use basic-attack stats: `basicAttackDamage`, `defenseBasic`, `basicCooldownReduction`, and range. `abilityPower`, `defenseSkill`, and `skillCooldownReduction` do not apply.

- Brakk RMB Blood Axe: 16 damage, plus 4 per weapon charge. Cooldown 3.5 s. Cast 0.5 s. Range 12 m, radius 0.35. Does not go over cover. After the cast, the client draws the axe as a flying projectile at that 0.35 m radius, so enemies can see the throw.
- Vexa RMB Fire Storm: 3 bolts, 16 damage each, Ignite, knockback. Channel 1 s. Cooldown 7 s. Cast 1 s. Range 10 m, radius 0.25. Does not go over cover.
- Oryn RMB Steady Shot: 28 damage. Consumes Seeker's Mark. Recast if the bow is fully charged. Cooldown 6 s. Cast 1 s. Range 14 m, radius 0.3. Does not go over cover.

## Brakk skills

- Q Bulwark: block projectile and melee in front for 1.5 s. Reflect projectiles. Stun melee attackers for 1.5 s. Cooldown 8 s. Cast 0.1 s. Range 2.5 m, 120° cone.
- E War Shout: Shield nearby allies, absorbing up to 40 damage for 2.5 s. Cooldown 15 s. Cast 0.15 s. Radius 4 m.
- SPACE Shield Dash: dash 6 m and grab an enemy. Knock into a wall deals 12 damage and Stun 0.45 s. Cooldown 8 s. Cast 0.2 s. Does not go over cover.
- F Heroic Charge: rush 9 m, grab an enemy, 35 damage, push. 28 area damage and Stun 0.25 s at max range or on a wall or another enemy. Cooldown 1 s. Cast 0.8 s. Does not go over cover. Friendly fire stays off, so the 28 area damage does not hit allies. If the first 35 damage kills, Brakk can grab a second time.

## Vexa skills

- Q Flamestrike: 20 damage and Stun 0.6 s after 1 s delay. Cooldown 8 s. Cast 0.4 s. Cast 8 m, radius 2.2 m. Can be cast over cover. Does not apply Ignite.
- E Molten Fist: dash 6.5 m. Snare 25% for 1.5 s and knockback 1. Cooldown 9 s. Cast 0.2 s. Does not go over cover. Immaterial during that dash. Does not apply Ignite.
- SPACE Searing Flight: jump to target, air time 0.75 s, 10 damage on landing. Cooldown 9 s. Cast 0.1 s. Travel 8 m, landing radius 2.2 m. Can go over cover. While jumping, cannot be damaged by shots. Does not apply Ignite.
- F Infernal Scorch: dash 8 m, 36 damage and Stun 0.65 s. Trail 24 damage and Ignite over 4 s. Hit radius 1.1. Cooldown 1 s. Cast 0.7 s. Does not go over cover.

## Oryn skills

- Q Rain of Arrows: 20 damage over 1.8 s and Snare 20% for 1 s. First salvo applies Seeker's Mark. Recast if the bow is fully charged. Cooldown 9 s. Cast 0.3 s. Impact delay 0.7 s. Cast 12 m, radius 3 m. Can be cast over cover.
- E Bear Trap: place at 7.5 m. Trigger radius 1.5 m. Root 1.8 s. Applies Seeker's Mark. Duration 5 s. Cooldown 8 s. Cast 0.25 s. Short throw. Does not go over cover.
- SPACE Black Arrow: dash 4 m toward the move direction, then an arrow for 8 damage, range 10 m, radius 0.25. Consumes Seeker's Mark. Recast if the bow is fully charged. Cooldown 8 s. Cast 0.2 s. Does not go over cover. Immaterial during that dash.
- F Dragon Slayer: hold to charge 0.8 s to 2 s. 45-60 damage and pull. Pull into another enemy or wall deals 30 damage and Stun 1.2 s. Cooldown 1 s. Range 8 m to 16 m, radius 0.6. Stops at cover.

## HUD

One icon per basic attack and skill, greyed on cooldown with the timer in front, hoverable, at the bottom of the screen, not clickable during play. LMB and RMB are the two basic-attack icons. The RMB icon keeps the settled attack name and hover text, and the hover also says basic attack. Hover otherwise shows the Battlerite text. A passive icon sits smaller on the left.

## Adjustable numbers

`playtest-numbers.json` holds character stats, skill numbers, passives, and the needed travel speeds that the settled kit pages left unlisted. Heroic Charge area radius is also unlisted on those pages, so it uses the same 2.2 m landing radius as Searing Flight. Edit that file and restart the server or client. A full rebuild is not required. A cast currently holds movement only for Fire Storm's channel and Dragon Slayer's charge. Death does not clear leftover skill cooldowns.

## Protocol

`skill` carries `slot` (`rmb`, `q`, `e`, `space`, or `f`), optional `aimX` and `aimY`, and `held` for Dragon Slayer charge and release. Slot `rmb` stays the same input for the RMB basic attack. An unknown slot returns `unknown skill slot`. Outside a live round the server returns `cannot fight in this phase`. Combat snapshots include RMB and skill cooldowns and passive charges. The reserved snapshot field stays `skillRmb`.

## Related pages

- [Combat, input, and death](combat-input-death.md)
- [Match HUD](match-hud.md)
- [Round objective](round-objective.md)
- [Isometric arena](isometric-arena.md)
