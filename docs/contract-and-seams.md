# Contract and seams

[Back to index](index.md)

This page records the shared contract and the closed match pipelines. Match behavior stays the same. Later features add their own modules and call the named hooks. They do not rewrite movement, damage apply, death, disconnect hold, round reset, the arena snapshot fill, the message table, or the HUD shell.

Before running analysis or the tests, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to build the client. The default tests do not start Godot.

## Purpose

The last parallel wave conflicted on shared seams: movement speed, damage apply, disconnect hold, snapshot fields, playtest files, and the match HUD. This contract reserves the current names and closes those pipelines. It does not add game rules, energy, or unsettled numbers.

Feature pages keep the settled rules:

- [Lobby](lobby.md)
- [Match reconnect](reconnect.md)
- [Match and round phases](match-and-round-phases.md)
- [Isometric arena](isometric-arena.md)
- [Round objective](round-objective.md)
- [Combat, input, and death](combat-input-death.md)
- [Character skills](character-skills.md)
- [Economy and item store](economy-and-item-store.md)
- [Match HUD](match-hud.md)

## Reserved protocol names

Current client and server message names stay reserved in `MessageTypes` and `ReservedMatchContract`. A later feature reuses these names. It does not invent a second name for the same command.

`join`, `join_ack`, `ping`, `pong`, `session`, `session_state`, `ready`, `unready`, `lobby`, `lobby_state`, `phase`, `timer`, `sides`, `score`, `move`, `aim`, `arena`, `character`, `attack`, `skill`, `combat`, `bomb`, `bomb_throw`, `bomb_plant`, `bomb_defuse`, `cyber credits`, `purchases`, `items`, `error`.

RPC method ids stay on `RpcMethodId`. The wire codec stays the one place that encodes those methods.

## Snapshot fields

Arena player snapshots keep these fields: `playerId`, `name`, `side`, `onMap`, `x`, `y`, `aimX`, `aimY`, `character`, `health`, `maxHealth`, `alive`, `cooldown`, `attackCount`, `skillRmb`, `skillQ`, `skillE`, `skillSpace`, `skillF`, `charges`, `shield`, and `items`. The reserved `skillRmb` field still carries the RMB cooldown. RMB itself is a basic attack.

Store snapshots keep `cyberCredits`, `saveCredits`, `saveBonus`, `purchase`, `item`, `targetId`, `canBuy`, `itemSlots`, `catalog`, and `storePlayers`. Item ids currently travel on the store snapshot. The arena item fill hook stays empty so current arena snapshots stay the same.

`SessionPlayer` remains the shared player record. A later feature fills a reserved field through the snapshot hook. It does not append a second player bag.

## Playtest files

Both files stay, and both are loaded.

| File | Owns |
| --- | --- |
| `playtest.json` | Economy amounts, item prices, and item stats |
| `playtest-numbers.json` | Character stats, passives, and skill numbers |

A character block left in `playtest.json` does not replace the skills roster. Number tweaks stay in JSON. A new number group extends the catalog in a contract change, then features edit JSON.

Copied playtest files:

- Protocol project copies both files
- Server project copies both files
- Client project copies `playtest-numbers.json`
- Docker copies both files into the server image build
- Client packages copy `playtest-numbers.json`

## HUD slots

`MatchHudView` stays the shell. Reserved slots:

| Slot | Owner |
| --- | --- |
| Score, round, timer, role, bomb, health, feedback | Match HUD shell |
| Skill bar | `SkillBarView` child |
| Item row | `ItemRowView` child |
| Store panel | `StoreView` canvas |

A later HUD piece adds a child view in its own slot. It does not rebuild the shell `_Ready`.

## Closed pipelines

These methods stay closed and call named hooks. Feature modules implement the hooks.

| Pipeline | Closed owner | Current hooks |
| --- | --- | --- |
| Movement | `ArenaSimulation.Tick` | Character speed, item speed, skill move scale, skill move block |
| Damage apply | `ApplyDamageNow` | Skill ability power, item defense, skill shield, assist credit |
| Death | `ApplyDeath` | Clear skill effects, bomb interrupt and drop, kill and assist credit |
| Disconnect and hold | `HoldDisconnectedLocked` | Held cash, live-round death and item loss, off-map hold |
| Round reset | `StartRound` | Combat reset, skill reset, skill world clear |
| Arena snapshot fill | `Snapshot` | Core pose, combat fill, skill fill, item fill |

Current match behavior stays: item speed adds to character speed, skill snare scales that speed, item defense reduces incoming damage, assists include recent skill damage, a match disconnect holds the reserved id, and reconnect restores held cash only.

`ArenaBody` keeps movement and combat. Skill timers live on `ArenaSkillState`. Item modifiers live on `ItemLoadout`.

## Message handlers

`Program` reads each client message and hands it to `ClientMessages`. The handler table owns one entry per client message. Each handler owns the fields that message may carry. `move` may carry WASD. `aim`, `attack`, and `skill` may carry aim. `skill` may carry `slot` and `held`. `character` may carry `character`. Plant and defuse may carry `held`. `purchases` may carry the purchase fields. Other messages reject those fields.

A new command registers a handler. It does not add a `switch` case in `Program`.

## Docs ownership

Overview pages link to the feature page. They do not paste the feature rule list. One owner updates [the index](index.md) when a page is added.

## Related pages

- [Architecture](architecture.md)
- [Tests](tests.md)
- [Code review](code-review.md)
