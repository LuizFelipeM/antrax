# Match HUD

[Back to index](index.md)

This page records what a player sees during a match, from match start through match end. The match HUD is built. Round end lasts 5 seconds and match end lasts 10 seconds. The windowed client keeps the join screen and lobby from [Client lobby](client-lobby.md).

Before any harness run, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to run the client.

## Purpose

A player should be able to follow a whole match from the screen: who is winning, how much time is left, who is on their team, why a round ended, and why an action did nothing.

The HUD only displays state that the C# server reports. The server stays authoritative, and clients send intent. The one server change in this slice is timing round end and match end. The match rules in [Match and round phases](match-and-round-phases.md) otherwise stay the same. `MatchHudView` is the shell. The skill bar and the item row are child views. The store stays on its own canvas. Reserved slots are listed in [Contract and seams](contract-and-seams.md).

Joining, the lobby view, and the ready control are recorded in [Client lobby](client-lobby.md). The HUD appears after that lobby, when the client enters the arena.

## Round end and match end

| Phase | Duration |
| --- | --- |
| Round end | 5 seconds |
| Match end | 10 seconds |
| Return to lobby | Untimed, as today |

- The server times both phases on its phase clock, and `timer` reports their remaining seconds.
- The deciding round goes through round end and then match end.
- Players may still move and change ready during both phases, and may not fight.
- The harness clock speedup applies to these phases.

### Round result

During round end, a banner in the upper middle of the screen shows **Round won** or **Round lost**, the cause, and the updated score. The banner leaves the rest of the screen visible.

| Winner | `roundEndCause` | Text |
| --- | --- | --- |
| Conquer | `objective` | Bomb secured |
| Protect | `objective` | Bomb defused |
| Conquer | `elimination` | Protect eliminated |
| Protect | `elimination` | Conquer eliminated |
| Protect | `timer` | Time ran out |

### Buy phase

Match start and intermission are the buy phase. During intermission, the same area shows a smaller panel with the last round's result, the countdown to the next round, and the role the player will play next. After every 2 rounds it adds **Sides swap next round. You will play Protect.**, or Conquer for a player who is on protect. The server swaps sides when that intermission ends, so the client shows the upcoming role early. B opens the store only during the buy phase. Cash and the store stay off the HUD unless the store is open. During a live round, owned item names are hoverable and not clickable. See [Economy and item store](economy-and-item-store.md).

### Match result

During match end, a center panel shows **Victory** or **Defeat**, the final score, both teams' players and characters, and **Returning to lobby in N**.

Back in the lobby, the client shows one line such as **Last match: Victory 3–1** above the lobby panel. The line stays until the next match starts or the player leaves. The server clears the score on return to lobby, so this line comes from the result the client already showed.

## What is on screen

| Area | Content |
| --- | --- |
| Top center | Score, round number, and phase timer |
| Under the score | The player's role and its goal: **Conquer: plant the bomb on A or B** or **Protect: stop the plant or defuse** |
| Beside each score | One marker per player on that team, dimmed when that player is dead during a live round or is waiting to join |
| Under the role | Bomb status and the plant or defuse progress bar |
| Bottom center | The player's character and a health bar with numbers |
| Bottom of the screen | One icon per basic attack and skill, greyed on cooldown with the timer in front, plus a smaller passive icon on the left. Each slot keeps its key label. Icons replace the skill, basic-attack, and passive names. The icon row is centered under the health bar. Icons are hoverable and not clickable during play |

The top-left corner stays free in case a ready control is shown during a match.

### Score

**Your team (Conquer) 2 – 1 Enemy (Protect)**

The player's team is always on the left, and each side shows its current role. The server reports `conquerScore` and `protectScore` for the current sides, so the client maps them through the player's own side from the same `sides` read that guards the score.

### Round number and timer

| Phase | Round label | Timer |
| --- | --- | --- |
| Match start | Round 1 starts in | Countdown |
| Round live | Round N | m:ss |
| Round live, bomb planted | Round N | The secure countdown from `secureMs`, in red, labeled Bomb |
| Round end | Round N over | Countdown |
| Intermission | Round N+1 starts in | Countdown |
| Match end | Match over | Countdown |

N is the `round` value from `phase`. That value is 0 during match start and counts finished rounds between rounds. After a plant, `timer` reports 0, so the HUD uses `secureMs` from `bomb`. The live timer turns red in the last 10 seconds.

### Bomb status

The bomb text from [Round objective](round-objective.md) stays, with the carrier's or actor's name added, for example **Bomb carried by Ana** and **Ana is defusing**. The blank bomb arrow is removed. Protect does not draw a carried bomb on the arena, and draws the bomb when it is dropped or planted. Conquer still sees the carried, dropped, and planted bomb.

### Character pick

During match start, a center panel lists the three characters with keys 1, 2, and 3, their role, health, damage, and range. A character a teammate took is marked taken. The panel also lists the teammates' picks. After the player picks, it shrinks to the team list.

### Round start

For the first 2 seconds of each live round, the screen shows **Round N** and the player's role.

## Teammates and enemies

| Who | Look |
| --- | --- |
| The local player | Green body, a white circular ring on the floor, and a blue health bar |
| Teammates | Blue body, a blue circular ring on the floor, and a blue health bar |
| Enemies | Red body, a red circular ring on the floor, and a red health bar |
| Dead players during a live round | The same body, death pose, tinted gray |

- Colors are relative to the viewer and do not change at the side swap. The role is shown as text in the HUD.
- Projectiles use the owner's team color, blue for the player's team and red for enemies.
- A local cast range mark stays on the caster while it is shown. Immediate melee shows no range mark.
- Blood Sword and the other flying RMB and skill shots draw as visible projectiles.
- Above each body: the player name, then the character name in smaller text, then the health bar. The overhead bar uses the same current health and max health as the HUD health bar, including each character's max health. After a partial hit the fill stays in front of the track, so the drawn width matches remaining health. Names longer than 16 characters are cut off with an ellipsis.
- Before a player picks, the body shows only the player name.
- A circular ring on the floor sits under each living player. The local ring is white. Teammate and enemy rings use the team color. The ring stays under the body as that player moves. The body hides the far arc of the ring. The near arc stays visible in front of the body. Facing still comes from the aim point.
- Outside a live round, every player on the map is drawn standing in team colors and health bars are hidden, because the server keeps the previous round's health until the next round starts.
- Wall line of sight still applies whenever the arena is shown. See [Wall line of sight](wall-line-of-sight.md).

## Dead players and late joiners

| Situation | View |
| --- | --- |
| The player dies | The camera stays on the body for 1 second, then follows the nearest living teammate |
| The player joins late | The camera follows the living teammate with the lowest player id |
| The watched teammate dies or leaves | The camera moves to the next living teammate |
| No teammate is on the map | The camera looks at the bomb if there is one, otherwise at the map center |
| The round ends after the player died | The camera returns to the player's own body, since that player can move again |
| The next live round starts | The camera returns to the player's own body |

- Outside a live round, every teammate on the map counts as living for this view.
- The next teammate is the next one in player id order, wrapping around.
- The camera keeps the isometric pose and the semi-fixed mouse offset from [Isometric arena](isometric-arena.md), centered on the watched teammate.
- Clicking LMB switches to the next living teammate. This uses a new `spectate_next` input action, which acts only while the player is watching.
- A label reads **Dead until next round. Watching Ana (click to switch)** or **Waiting for the next round. Watching Ana**.
- A late joiner also sees their assigned side and character.
- A late joiner who arrives during match end sees the match result and then goes to the lobby with everyone else.
- The player's health bar is hidden while watching.

## Window size

| Detail | Value |
| --- | --- |
| Opening size | 1280 by 720 |
| Resizing | Allowed, with the HUD scaled from a 1280 by 720 layout |
| Also supported | 960 by 540 |
| Smallest size | 640 by 360 |
| Camera view | 13.25 m tall |

960 by 540 lets four windows fit on a 1920 by 1080 screen when several clients run on one machine. The HUD and the lobby panel scale with the window. HUD elements are anchored to the screen edges and ignore mouse input, so clicking over them still attacks.

## Refused actions

The HUD shows one reason at a time above the health bar for 2 seconds. A new reason replaces the old one.

| Server error | Shown |
| --- | --- |
| `character already taken` | A teammate already picked that character |
| `cannot change character now` | Your character is locked for this match |
| `not on a bomb site` | Stand on site A or B to plant |
| `cannot plant or defuse while moving` | Stop moving to plant or defuse |
| `too far from the bomb` | Get closer to the bomb to defuse |
| `someone is already defusing` | A teammate is already defusing |
| `release before restarting` | Release C and press it again |
| `only the carrier can plant`, `only the carrier can throw the bomb` | You are not carrying the bomb |
| `bomb is not planted` | There is no planted bomb |
| `cannot play until the next round` | You can play from the next round |
| `cannot use the bomb while dead` | You are dead until the next round |
| Any other refused pick or bomb action | That action is not available now |

During a match, the client also explains these presses itself:

| Press | Shown |
| --- | --- |
| 1, 2, or 3 after picking | Your character is locked for this match |
| C or G as a living conquer player without the bomb during a live round | You are not carrying the bomb |
| C as a living protect player before a plant during a live round | There is no planted bomb |
| RMB | Fire the matching RMB basic attack |
| Q, E, SPACE, or F | Cast the matching skill |

These stay silent:

- `move` and `aim` errors, because the client sends those on every loop
- `attack on cooldown`, which the skill slot timer already shows
- Attacks refused because the round just ended or the player just died
- Errors from releasing C

## Protocol

This slice adds no message and no field.

| HUD item | Source |
| --- | --- |
| Phase, players, names, sides, positions, aim, health, alive, cooldown | `arena` |
| Bomb state, carrier, progress, secure time, last round winner (`side`) and cause (`roundEndCause`) | `bomb` |
| Round number | `phase` |
| Remaining seconds | `timer` |
| Whether sides have swapped | `sides` |
| Score | `score` |

- The client reads `phase`, `timer`, `sides`, and `score` twice a second and again as soon as `arena` reports a new phase. Between reads it counts the timer down locally.
- To avoid pairing a score with the wrong sides at the swap, the client reads `sides`, `score`, and `sides` again, and discards that read if `swapped` changed. The score uses the player's side from that `sides` read.
- The HUD appears when the client enters the arena and is hidden before joining, in the lobby, and on return to lobby. Only the last-match line remains in the lobby.

## Harness

`dotnet run --project src/Antrax.Cli -- match-hud-check` is chained into `dotnet run --project src/Antrax.Cli -- all-checks`. Run that suite only when someone explicitly asks for the full harness. Ordinary checks use [Tests](tests.md). A passing HUD harness run prints `HARNESS_MATCH_HUD_CHECK_OK`. That check proves:

1. Round end lasts 5 seconds and match end lasts 10 seconds on the server clock.
2. The player's team score stays on the left across the side swap.
3. The round label and timer are correct in each phase, including the secure countdown after a plant.
4. Each round-end cause shows the right result, and match end shows the winner.
5. Teammates and enemies get the right colors, names, and facing.
6. A dead player and a late joiner watch a living teammate and return to their own body at the next round.
7. A refused pick and a refused plant show their reason, and `move` errors show nothing.

The existing combat and bomb checks keep their current text and view checks. See [Harness](harness.md).

## Open details

- A kill feed, damage numbers, and a minimap
- Skill effects on the arena
- Audio and final art
- Gamepad button names
- How often the client reads state during play, which a later client sync spec may change

## Related pages

- [Match and round phases](match-and-round-phases.md)
- [Isometric arena](isometric-arena.md)
- [Combat, input, and death](combat-input-death.md)
- [Round objective](round-objective.md)
- [Lobby](lobby.md)
- [Game concept](game-concept.md)
- [Architecture](architecture.md)
- [Harness](harness.md)
