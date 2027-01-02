# Combat, input, and death

[Back to index](index.md)

This page records the first combat slice for Antrax. Three characters each have two basic attacks, on LMB and RMB. The C# server owns health, hits, death, and elimination. Clients send intent.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

Combat runs during live rounds on the shared [Isometric arena](isometric-arena.md). The [Lobby](lobby.md) and [Match and round phases](match-and-round-phases.md) decide who plays and when a round is live. The bomb plant is recorded in [Round objective](round-objective.md).

## Controls

| Input | Role |
| --- | --- |
| WASD | Screen-relative movement |
| Mouse | Aim |
| LMB | Basic attack. Hold to repeat when the cooldown is ready. |
| RMB | Basic attack. Each character keeps the RMB attack already defined. See [Character skills](character-skills.md) |
| Q, E, SPACE, F | Skill inputs. See [Character skills](character-skills.md) |
| 1, 2, 3 | Pick Brakk, Vexa, or Oryn during match start |
| C, G | Plant or defuse, and throw the bomb. See [Round objective](round-objective.md) |

The control roles stay portable to a gamepad. Gamepad button names are not chosen yet.

## Characters

All three are mercenaries fighting over the alien planet's crystals. Any character can play either side. The table lives in `src/Antrax.Protocol/Characters.cs`.

| | Brakk | Vexa | Oryn |
| --- | --- | --- | --- |
| Id | `brakk` | `vexa` | `oryn` |
| Role | Breaker (melee) | Skirmisher (mid range) | Marksman (long range) |
| Health | 260 | 210 | 210 |
| Speed | 10.2 m/s | 9.0 m/s | 8.1 m/s |
| Attack | Drill-hammer swing | Fireball | Hunting Arrow |
| Type | Melee arc | Projectile | Projectile |
| Damage | 24 | 15 | 16 |
| Cooldown | 0.6 s | 0.3 s | 0.25 s |
| Range | 3.0 m | 12 m | 13.5 m |
| Shape | 100° arc | 30 m/s, radius 0.3 m | 45 m/s, radius 0.375 m |
| Targets | Every enemy in the arc | First enemy hit | First enemy hit |

A clean 1v1 kill takes about 3 to 6 seconds from the first landed hit to the last. Ignite, weapon charges, and Seeker's Mark are not counted in that time. Cover blocks every LMB basic attack. RMB cover stays as recorded on [Character skills](character-skills.md). Skill cover rules are on that same page.

## Picking a character

- Each player picks once during match start, after sides are assigned.
- The pick is locked for the whole match. Players cannot switch during intermission.
- Two players on the same team cannot pick the same character. Opposing teams may use the same character.
- When a player has not picked by the end of match start, or joins late, the server assigns the first free character on that team in the order Vexa, Brakk, Oryn. Unpicked players are assigned in player-id order.
- Before picking during match start, a player moves at Vexa's 9 m/s.
- Picks are cleared on return to the lobby.

## Basic attack

LMB and RMB are both basic attacks. Each character keeps the RMB attack already defined. Same input, same effect, same numbers, same cooldown, and the same HUD presentation, unless a label must say basic attack for accuracy. The only change is type: RMB damage calculation and stat checks use basic-attack stats, not skill stats.

- Players fight only during a live round. A dead player and a late joiner waiting for the next round cannot fight.
- LMB attacks release immediately, and players move at full speed while attacking. RMB keeps the cast or channel already defined for that attack.
- The casting player sees a blue range mark only during a cast that has both cast time and reach. Immediate LMB attacks show no range mark. The mark disappears when the attack executes. Other players never see that mark.
- There is no ammo, reload, critical hit, or damage falloff.
- The attack goes from the character toward the aim point. If the aim point is on the character, the server uses the last valid direction, which starts facing the enemy spawn.
- The LMB cooldown starts when the server accepts the attack, even if the attack misses. The RMB cooldown stays the settled cooldown for that attack.
- `basicAttackDamage`, `defenseBasic`, `basicCooldownReduction`, and range apply to RMB the same way they apply to LMB.
- `abilityPower`, `defenseSkill`, and `skillCooldownReduction` apply to Q, E, SPACE, and F. They do not apply to RMB.
- Q, E, SPACE, and F stay skills.

## Hit detection

- The server resolves every hit on the arena tick of about 20 ms. There is no lag compensation.
- Every character has a circular hitbox with a 0.6 m radius. Players pass through each other.
- A melee swing hits each enemy whose hitbox touches the arc, unless cover lies between the two centers.
- An accepted projectile attack resolves on the next arena tick, after that tick's movement. The bolt launches from the attacker's center at that moment and travels straight. Range is measured from that launch point and does not follow the moving shooter. Each later tick the server sweeps its path. It stops at the first enemy, cover wall, or outer wall it touches, or at the end of its range.
- On that finishing tick the server writes the impact point or the max-range point and keeps the projectile in that snapshot. The next tick removes it. A hit still applies on the finishing tick.
- Cover blocks every LMB basic attack. RMB and skill cover rules are on [Character skills](character-skills.md).
- Friendly fire is off. Attacks pass through teammates and dead bodies.
- A projectile keeps flying if its owner dies. A match disconnect is a death in the round, so that projectile keeps flying. See [Match reconnect](reconnect.md).
- All hits on one tick apply together, so two players can trade kills.
- When the round ends, every attack in flight is removed.

## Health, death, and elimination

- Health is a whole number and does not regenerate. A player dies at 0 health.
- Each live round starts with full health and a ready cooldown.
- A dead player cannot move, aim, or attack for the rest of that live round. After the round ends, that player may move again.
- A side is fully eliminated when none of its connected playing players is alive. Before a plant, the other side wins with cause `elimination`.
- After a plant, eliminating protect does not end the round. Protect can still defuse. Conquer wins when the bomb stays secure. Before a plant, full elimination still ends the round.
- A side emptied by disconnects loses by elimination. After a plant, emptying protect does not end the round. A side that still has a living player continues short-handed.
- If both sides are eliminated on the same tick, protect wins.
- If round-end events happen together, objective wins, then elimination, then timer.
- An accepted attack or a death interrupts that player's plant or defuse. Taking damage does not. A carrier who dies drops the bomb. See [Round objective](round-objective.md).

## Protocol

Combat uses the live UDP RPC path. A combat query is still answered with a `combat` snapshot or an `error`. The windowed client sends `attack` without waiting for that snapshot. It draws the local player's projectiles on the same latest-snapshot clock as the local body, and interpolates other projectiles between tick snapshots. See [Snapshot sync](snapshot-sync.md).

| Message | Fields | Meaning |
| --- | --- | --- |
| `character` | `character` | Pick `brakk`, `vexa`, or `oryn` |
| `attack` | optional `aimX`, `aimY` | Fire the LMB basic attack, updating aim first if given |
| `skill` | `slot`, optional `aimX`, `aimY`, `held` | RMB basic attack uses slot `rmb`. Skill input: `q`, `e`, `space`, or `f` |
| `combat` | none | Read combat state |

The `combat` reply carries `phase`, `canFight`, `players`, `projectiles`, `roundEndCause`, and `side` as the last round winner. Each player carries `side`, `character`, `health`, `maxHealth`, `alive`, `cooldown`, and `attackCount`. Each projectile carries `projectileId`, `ownerId`, `character`, `x`, and `y`. The `arena` reply also carries these player fields and `projectiles`.

The server refuses these requests with `error`:

| Case | Error |
| --- | --- |
| Not joined | `join required before <type>` |
| Attack outside a live round | `cannot fight in this phase` |
| Attack while dead | `cannot fight while dead` |
| Move or aim while dead | `cannot move while dead`, `cannot aim while dead` |
| Late joiner attacks | `cannot play until the next round` |
| Attack during cooldown | `attack on cooldown` |
| Only one of `aimX` and `aimY` | `attack aim requires aimX and aimY` |
| Unknown character | `unknown character` |
| Teammate has that character | `character already taken` |
| Pick outside match start or a second pick | `cannot change character now` |
| Unknown skill slot | `unknown skill slot` |
| Client sends health, damage, alive, cooldown, projectiles, or round-end cause | `client cannot set combat state` |

## Client feedback

The arena client draws a health bar, the player name, and the character name above each player. That overhead bar shows the same current health and max health as the match HUD health bar. The fill stays in front of the bar track after a partial hit, so the drawn width follows remaining health. The local player is green, teammates are blue, and enemies are red. Bodies are the Quaternius models recorded in [Character models](character-models.md). Projectiles use the owner's team color. Brakk's LMB swing is the attack animation. A local range mark, such as Bulwark's cone, stays on the caster while it is shown, so walking does not leave the mark behind. A flying shot, including Blood Sword, draws at a visible radius even when the caster's LMB is melee. When the latest arena snapshot no longer lists a projectile, the client drops that mesh at once, including on the per-frame draw. A circular ring sits on the floor under each living player. The body hides the far arc of that ring, and the near arc stays visible in front of the body. A dead player plays the death clip, holds the fallen pose, and turns gray. [Match HUD](match-hud.md) records the waiting view and the rest of the in-match display.

## Harness

`dotnet run --project src/Antrax.Cli -- combat-check` runs the earlier checks and then proves picking, fallback assignment, late-join assignment, character speeds, each attack, range, cooldown, cover blocking, friendly fire off, death, elimination, the next-round reset, and disconnect elimination. A passing run prints `HARNESS_COMBAT_CHECK_OK`. See [Harness](harness.md).

## Open details

- Gamepad button names
- Final art
- F energy, after energy exists

## Related pages

- [Match HUD](match-hud.md)
- [Round objective](round-objective.md)
- [Isometric arena](isometric-arena.md)
- [Match and round phases](match-and-round-phases.md)
- [Lobby](lobby.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
