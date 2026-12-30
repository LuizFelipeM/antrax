# Economy and item store

[Back to index](index.md)

This page records the Counter-Strike-style economy and the shared item store. Players earn cyber credits, buy items during the buy phase, and carry cash and living items across rounds. The C# server stays authoritative. Economy amounts and item stats live in `playtest.json`. Character stats, passives, and skill numbers live in `playtest-numbers.json`. The server reloads both files between matches.

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

The [match phases](match-and-round-phases.md) already run match start and intermission for 30 seconds. This slice turns those two phases into the buy phase, adds personal cyber credits, and sells the approved shared catalog. Combat, input, and death stay on [Combat, input, and death](combat-input-death.md). Character skills stay a later slice. Match reconnect is recorded in [Match reconnect](reconnect.md). A reconnect restores the held cyber credits. A live-round disconnect is a death, so those items are lost.

## Playtest numbers

`playtest.json` holds earnings, starting cash, the cash maximum, the save bonus, item slots, match best-of length, item prices, and item stats. `playtest-numbers.json` holds character stats, passives, and skill numbers. Edit those files and start the next match. The server reloads both when a match starts from the lobby and when players return to the lobby. A missing file uses the same compiled defaults.

The combat roster stays the skills roster: Brakk 260 health, Vexa 210, and Oryn 210, with the settled LMB and RMB basic attacks. A character block left in `playtest.json` does not override that roster.

## Match length and the buy phase

Match length is best of 3, 5, 7, or 9. The default is best of 5, which is first to 3. A side swap still happens every 2 rounds.

Buying happens only during match start and intermission. Those phases are the buy phase. Each lasts 30 seconds. The 5-second round end is not a buy window. The opening buy after character picks uses match start. B opens the store only during the buy phase. RMB stays a reserved combat input. The skill inputs stay Q, E, SPACE, and F.

Cash and the store stay off the HUD unless the store is open. During a live round, the HUD shows item passive, active, and cooldown effects. Those effects are hoverable and not clickable.

## Cyber credits

Cash is personal. Protocol name: `cyber credits`. Starting cash is 400. Late joiners also start with 400. Cash never resets during a match, including at the side swap. Earnings that would pass 8000 are discarded down to 8000. Leftover cash is discarded after the match. The last buy happens before the last round. There is no earnings change for a short-handed match. Teammates cannot give cash.

| Event | Cyber credits | Who receives it |
| --- | --- | --- |
| Kill | 200 | The killer |
| Assist | 100 | Shared by the other players who damaged that victim in the 4 seconds before the kill. One assister receives 100. Two assisters receive 50 each |
| Round win | 1800 | Each player on the winning side |
| First consecutive loss | 1400 | Each player on the losing side |
| Each further consecutive loss | +200, up to 2000 | Each player on the losing side |
| Plant | 200 | The conquer player who plants |
| Defuse | 200 | The protect player who defuses |
| Save bonus | 100 | A player who spent 0 in the buy phase before that round |

A win resets that team's loss streak. Selling does not create the save bonus. The store shows current cash and the cash the player keeps into the next round if they save, plus the save bonus that save would earn with that round's result.

A match disconnect holds the player's cyber credits. Reconnect restores that held amount. A live-round disconnect clears items. A player who never returns loses the held credits when the match ends.

## Store

Protocol names: `purchases` and `items`. The catalog is shared. Each item can be bought only once. There are no recipes. Item slots start at 3 and are configurable. Undo refunds a purchase from the same buy phase. After that phase, an owned item sells for half price, rounded down. Teammates can give each other items during the buy phase if the receiver has a free slot and does not already own that item.

Items last until the player dies. A death clears that player's items at once. A nearby bomb explosion is a death in the settled notes; explosion damage is not built yet, so that death path waits. Items do not change plant or defuse time. Items stay separate from skill slots.

Teammates see cash and items. Enemies see items only after the round begins, so a buy-phase undo cannot fake a build.

## Catalog and counters

The approved catalog is 20 items. Names, prices, and effects stay as approved. Counters are buy guidance only. They do not add items, change prices, or disable a skill.

Diminishing returns apply only to defense against basic attacks, defense against skills, basic-attack cooldown reduction, and skill cooldown reduction. Health, basic-attack damage, ability power, speed, range, and energy gain add in full.

Defense bands: 0 to 6 apply in full; 6 to 12 apply 6 plus half the amount above 6; above 12 apply 9 plus a quarter of the amount above 12. Damage taken is `20 / (20 + applied defense)` of the incoming hit. A hit still deals damage.

Cooldown bands: 0 to 12% apply in full; above 12% apply 12% plus half the amount above 12%. Applied cooldown reduction stays at or below 40%.

Energy is not built. Energy-gain items exist in the data and do nothing. Skills currently ignore energy.

Health and movement speed stay their own stats and add in full. `basicAttackDamage`, `defenseBasic`, and `basicCooldownReduction` apply to basic attacks, including both LMB and RMB. `abilityPower`, `defenseSkill`, and `skillCooldownReduction` apply to skills. Range applies to both basic attacks and skills.

## Protocol

| Direction | Type | Purpose |
| --- | --- | --- |
| Client → server | `cyber credits` | Ask for visible cash. Requires a prior join |
| Server → client | `cyber credits` | Reply with the viewer's cash, save preview, and teammate cash |
| Client → server | `purchases` | Buy, sell, undo, or give. Requires a prior join |
| Server → client | `purchases` | Reply with the updated store view |
| Client → server | `items` | Ask for visible items and the catalog. Requires a prior join |
| Server → client | `items` | Reply with visible items, catalog prices, and item effects |

The server refuses a purchase outside the buy phase, a second copy of the same item, a full inventory, a short cash balance, a sell or undo of an item the player does not own, a give to an enemy, and a client-set cash or item list.

## What this slice does not do

- Energy
- Bomb explosion damage
- New items or price changes
- A full harness run. Default unit and end-to-end tests cover the store

## Related pages

- [Match and round phases](match-and-round-phases.md)
- [Combat, input, and death](combat-input-death.md)
- [Match HUD](match-hud.md)
- [Tests](tests.md)
