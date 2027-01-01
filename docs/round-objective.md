# Round objective

[Back to index](index.md)

This page records the bomb-plant round objective for Antrax. Conquer plants a bomb to gather the crystals, and protect stops that. The C# server owns the bomb, its timers, and the round result. Clients send intent. Crystal claim is not the objective.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The bomb is played during live rounds on the shared [Isometric arena](isometric-arena.md), alongside [Combat, input, and death](combat-input-death.md). [Match and round phases](match-and-round-phases.md) decides when a round is live and keeps the score. The values below live in `src/Antrax.Protocol/BombRules.cs`.

## Controls

| Input | Action | Role |
| --- | --- | --- |
| Hold C | `bomb_use` | Plant while carrying the bomb on a site, or defuse as protect |
| Tap G | `bomb_throw` | Throw the carried bomb toward the mouse |

LMB, RMB, Q, E, SPACE, and F stay with combat. Gamepad button names are not chosen yet.

## Sites and spawn

| Detail | Value |
| --- | --- |
| Site A | Circle centered at (9, 11), radius 3.75 m |
| Site B | Circle centered at (10, -16), radius 3.75 m |
| On a site | The player's position is within 3.75 m of the site center |
| Bomb spawn | (-24, 0), in front of conquer spawn, at the start of every live round |

- The bomb exists only during a live round. It is removed when the round ends.
- Conquer always sees the bomb, whether it is carried, dropped, or planted.
- Protect does not see the bomb while a conquer player carries it, and sees it when it is dropped or planted so protect can defuse. The blank bomb arrow is removed.
- A dropped or thrown bomb also needs line of sight. Carried and planted bombs keep these side rules. See [Wall line of sight](wall-line-of-sight.md).
- The carrier moves and fights normally. The bomb does not block movement.
- Distances are measured between the player's position and the bomb's position.

## Pickup and throw

- A living conquer player who is playing the round picks up a bomb on the floor automatically within 2.25 m. There is no pickup key or message.
- Protect cannot pick up or move the bomb.
- When two conquer players are in range, the closest one takes it. On an exact tie, the lowest `playerId` does.
- Pickup and defuse cannot reach through cover.
- Only the carrier can throw. The bomb flies toward the carrier's aim point and lands there, up to 9 m away, at 18 m/s. If the aim point is on the carrier, the bomb drops at the carrier's feet.
- A throw stops at the last free point before cover or an outer wall.
- Nobody catches the bomb in flight. After it lands, the normal pickup rule applies.
- The thrower cannot pick the bomb up again for 1 s after it lands. There is no throw cooldown.

## Plant and defuse

- Only the carrier may plant, and only on a site. Planting takes 3.2 s. The planted bomb stays at the carrier's position.
- After a plant, the bomb stays secure for 40 s. When that finishes, conquer wins.
- Any living protect player within 3 m of the planted bomb may defuse. Defusing takes 10 s. A finished defuse wins the round for protect.
- One protect player defuses at a time.
- A player who is holding a movement key cannot start a plant or defuse.
- Aiming is allowed while planting or defusing.

## Interrupts

Any of these resets a plant or defuse to zero:

- Releasing C
- Any movement input
- The player's position changing, or the player leaving the site or defuse range
- An accepted LMB or RMB basic attack by that player
- Casting a skill, or a refused skill press
- A refused RMB press
- Crowd control from a skill, except snare and root
- Throwing the bomb, for a plant
- Death or disconnect of that player
- A crowd-control effect on that player, such as stun or knock up

Taking damage does not interrupt. After an interrupt, the player must release C and press it again.

Crowd-control effects call `GameSession.ApplyCrowdControl` on the affected player. Casting a skill, including a refused skill, interrupts that player's plant or defuse through `InterruptBombAction`. Snare and root do not interrupt. See [Character skills](character-skills.md).

## Death and disconnect

- If the carrier dies or disconnects before planting, the bomb drops at the carrier's last position. Another living conquer player can pick it up.
- A dead player and a late joiner waiting for the next round cannot use the bomb.

## Round end

| Event | Winner | Cause |
| --- | --- | --- |
| The 40 s secure finishes | Conquer | `objective` |
| Protect defuses | Protect | `objective` |
| Protect is fully eliminated before a plant | Conquer | `elimination` |
| Conquer is fully eliminated, before or after a plant | Protect | `elimination` |
| Protect is fully eliminated after a plant | The round stays live | none |
| Both sides are eliminated on the same tick | Protect | `elimination` |
| The 180 s timer expires before a plant | Protect | `timer` |

- Before a plant, a side emptied by disconnects loses by elimination. After a plant, emptying protect by disconnects does not end the round.
- After a plant, eliminating protect does not end the round. Protect can still defuse. Conquer wins when the bomb stays secure.
- Once the bomb is planted, the 180 s timer no longer ends the round, and `timer` reports 0. The secure countdown is on `bomb`.
- A plant that finishes at or before the timer expires succeeds.
- If a plant or defuse finishes on the same tick its player dies, the death interrupts it.
- If a defuse and the secure finish together, the earlier one wins. On an exact tie, the secure wins for conquer.
- If round-end events happen together, objective wins, then elimination, then timer.

## Protocol

The bomb uses the live UDP RPC path. A bomb query is still answered with a `bomb` snapshot or an `error`. During a match the server also pushes `bomb` on each arena tick. The windowed client interpolates the bomb between those snapshots. See [Snapshot sync](snapshot-sync.md).

| Message | Fields | Meaning |
| --- | --- | --- |
| `bomb` | none | Read bomb state |
| `bomb_throw` | none | Throw the carried bomb toward the stored aim point |
| `bomb_plant` | `held` | `true` starts a plant, `false` releases it |
| `bomb_defuse` | `held` | `true` starts a defuse, `false` releases it |

The `bomb` reply carries:

| Field | Meaning |
| --- | --- |
| `phase` | Current match phase |
| `bombState` | `none`, `floor`, `carried`, `thrown`, or `planted` |
| `x`, `y` | Bomb position |
| `carrierId` | The carrier, while carried |
| `siteId` | `A` or `B`, while planting or planted |
| `bombAction` | `none`, `plant`, or `defuse` |
| `actorId`, `progressMs` | Who is planting or defusing and for how long |
| `secureMs` | Remaining secure time |
| `side`, `roundEndCause` | The last round's winner and cause |

The server refuses these requests with `error`:

| Case | Error |
| --- | --- |
| Not joined | `join required before <type>` |
| Bomb action outside a live round | `cannot use the bomb in this phase` |
| Bomb action while dead | `cannot use the bomb while dead` |
| Late joiner | `cannot play until the next round` |
| Missing `held` | `bomb hold requires held` |
| Throw by a non-carrier | `only the carrier can throw the bomb` |
| Plant by a non-carrier | `only the carrier can plant` |
| Plant off a site | `not on a bomb site` |
| Defuse by conquer | `only protect can defuse` |
| Defuse before a plant | `bomb is not planted` |
| Defuse out of range or through cover | `too far from the bomb` |
| Second defuser | `someone is already defusing` |
| Start while moving | `cannot plant or defuse while moving` |
| Restart without releasing | `release before restarting` |
| Release of the other action while holding | `not holding plant`, `not holding defuse` |
| Client sends bomb state fields | `client cannot set bomb state` |
| `held` on another message | `client cannot send a bomb hold on this message` |

## Client feedback

The arena client draws flat site discs labeled A and B and a bomb marker when that client can see the bomb. Conquer sees the carried, dropped, and planted bomb. Protect does not draw a carried bomb, and draws the dropped or planted bomb. The match HUD shows bomb status with the carrier's or actor's name, the plant or defuse progress bar, and refused-action feedback. The blank bomb arrow is gone. The windowed client reads pushed `bomb` snapshots and interpolates the marker. The server still sends the full bomb snapshot to every player. Pickup, throw, plant, and defuse stay on the server. See [Match HUD](match-hud.md) and [Snapshot sync](snapshot-sync.md).

## Harness

`dotnet run --project src/Antrax.Cli -- bomb-check` runs the earlier checks and then proves spawn, pickup, throw, plant on both sites, defuse, interrupts, death and disconnect drops, that eliminating protect after a plant does not end the round, secure, and the round timer around a plant. A passing run prints `HARNESS_BOMB_CHECK_OK`. See [Harness](harness.md).

## Open details

- Crowd-control effects from skills are recorded in [Character skills](character-skills.md)
- Gamepad button names
- Final art

## Related pages

- [Match HUD](match-hud.md)
- [Match and round phases](match-and-round-phases.md)
- [Isometric arena](isometric-arena.md)
- [Combat, input, and death](combat-input-death.md)
- [Lobby](lobby.md)
- [Session up to 3v3](session-up-to-3v3.md)
- [Two-player session](two-player-session.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
