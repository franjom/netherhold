---
systems: [simulation-core, computer-keeper, hud-front-end]
---
# Skirmish and multiplayer start: the lobby settings and `0x0050C800`

Source: `DKII.EXE` v1.70 (GOG), read with Ghidra on 2026-12-15, and the 66 shipped levels. Facts in our own
words (ADR-0046). Confidence: **STRONGLY INFERRED** unless a line says otherwise. What ours builds is in §9.

`0x0050C800` ([record](functions/0050C800.md)) runs once per level start, from `Level_InitTriggersAndStart`
at `0x0050B5D5`: after the level's records are loaded and before the first creature event. The mode is
`[0x0075AD4B]`: 1 campaign, 2 skirmish, 3 multiplayer, 4 My Pet Dungeon.

## 1. The settings object and its defaults

The globals are fields of one object at `0x0075AD47`, written through its `this` pointer, so a search for
writers of the addresses finds none. The constructor ([0055CCA0](functions/0055CCA0.md)) sets the defaults; the
registry values ([0055D340](functions/0055D340.md)) give the names and replace them where present. The settings
page writes the object, and the registry too when `0x0075AE97` is set ([00549F60](functions/00549F60.md)).

| Global | Registry name | Default | What reads it in play |
|---|---|---:|---|
| `0x0075AE7F` | `GameSpeed` | 4 | block 2: turns per second, limited to 2..16; the options menu changes it in play |
| `0x0075AE8B` | `FogOfWar` | 1 | block 3: 0 explores the whole map, else the local seed |
| `0x0075AE93` | `ImpenetrableWalls` | 0 | block 5; and the dig action, where a non-Imp then digs nothing (`0x00496E68`) |
| `0x0075AE9F` | `LoseHeartType` | 0 | the Heart's death ([heart-destruction.md](heart-destruction.md)): 2 hands the dungeon over, 1 leaves four Specials |
| `0x0075AEA3` | `MaxCreatures` | 32 | no reader found outside the settings page |
| `0x0075AEA5` | `GoldDensity` | 1 | block 6 |
| `0x0075AEA7` | `ManaRegeneration` | 1 | the mana update, in mode 3 **only** (`0x004C1184`): 0 halves and 2 doubles the turn's net mana |
| `0x0075AEA9` | `GameDuration` | 0 | block 7, minutes; 0 is no limit |

`MaxCreatures` and `ManaRegeneration` are marked as suspected defects in [00549D10](functions/00549D10.md): the first
has no reader but the settings page, the second does nothing in a skirmish.

## 2. The blocks, in order

| Block | Modes | Effect |
|---|---|---|
| 1 | 1, 4 | puts seven settings back to the defaults above (all but the speed) |
| 2 | all | the speed, limited to 2..16, to `world[+4]+8` |
| 3 | 2, 3, not a restored save | fog off: every tile explored (`0x00451EF0`); on: the local player's seed (`0x00451FD0`, [fog-reveal-sources.md](fog-reveal-sources.md) §3.3) |
| 4 | all | `MaxNumberOfThingsInHand` (variable 128) to every player's `+0x1C0` |
| 5 | 2, 3 | impenetrable walls: `DigEnemyWallHealth` = 0 |
| 6 | 2, 3 | gold density: terrain 6 (Gold), `GoldValue` `+0x185`: 0 halves it, 2 doubles it. Not mana |
| 7 | 2, 3 | duration not 0: level time limit `+0x72AA` = minutes × 60 × ticks a second |
| 8 | 2, 3, not a restored save | the five lists, §3 |
| 9 | 2, 3 | the slots, §5 |
| 10 | 2, 3 | teams, §4 |

The limit in block 2 is an ordinary minimum and maximum, evaluated twice.

## 3. The five lists (block 8)

Rows are five bytes: a type and a 32-bit value. Every keeper (`Number` 3 and up) gets every row: the pool count of
the type is cleared, then the row's low byte added; then rooms, doors, traps and spells have their availability
set. A type no row names keeps what the level gave that keeper.

**Which types** come from the global files, each with a filter: creatures with definition flag `0x400` and without
`0x1`, `0x100`, `0x4000` and `0x8000000`; `Buildable` rooms without flag `0x2000`; doors without `Hero`;
traps without `0x2000` and `0x8000`; spells but 14. On the shipped files the traps are 1 to 11, then 16.

**Which values** come from the chosen map ([0053F150](functions/0053F150.md), [0053F600](functions/0053F600.md)):
every list is reset (count 0, unavailable), then `GlobalVariables.kwd` and the map's own variables are read, taking
the entries of **player 0 and player 3**. *Researchable* becomes *available* for rooms, doors and traps; a spell
keeps it. The settings page then edits the rows.

So an untouched lobby is not neutral: **every keeper gets player 3's pool and availability.** Computed over
the shipped skirmish maps (2026-12-15), that changes something besides trap 12 for Circlet 5 and Frosty's Realm 4
(eleven rooms gained), Frosty's Lair 5 and Swiss Cheese 5 (one pool), TrapTime 5 (doors and traps no longer
researched), No Mans Land 3 and 4 (doors) and Siege 4, which loses eleven traps and gains ten creature pools.

The trap loop takes its type from the row's index, so the twelfth row, Jack In The Box (16), sets trap 12 (Magic Door)
and 16 keeps the level's value, in every skirmish and multiplayer game: a suspected defect, marked in the
[record](functions/0050C800.md).

## 4. Teams (block 10)

Two players *a* and *b* that are not computer-run, numbered 3 and up, are allied both ways (`+0x1AE`) when team byte
`[(a − 3) × 8 + (b − 3)]` is 1, tested in both orders, so either is enough.
The bytes are written only by the multiplayer start ([0055DD20](functions/0055DD20.md)), so a skirmish has no keeper
alliances. A computer keeper is never teamed. Every player is also allied both ways with the neutral player, which
the levels' own alliance records already do on 63 maps.

## 5. The slots (block 9)

For player *n* ≥ 4 the dword at `0x0075AF4B + (n − 3) × 4`; player 3 is the local human in a skirmish
(`0x0075AD53` = 3) and is skipped.

| Value | Meaning |
|---|---|
| 0..8 | a computer keeper of that personality ([KEEPER_AI.md](../KEEPER_AI.md) §3.2); its starting mana clamps to 0 (DK2-060, [004F8C60](functions/004F8C60.md)) |
| `0xFF` | human: left as the level made it, so a level's own computer flag stays |
| 9 | nobody: the Heart loses its full health, the keeper itself as the source |

The skirmish start copies lobby seats 0 to 6 to slots 0 to 6, seat *k* to slot *k* (`0x00531AB5`); the human sits in
seat 0. Entering the
lobby adds one computer, personality 0, and the last computer cannot be removed
([00545FC0](functions/00545FC0.md), [00545610](functions/00545610.md)). So the untouched lobby is the human against
one Master Keeper, every other slot empty.

**What an empty slot does.** The Heart object dies on the first object sweep. The killer stamped is the keeper
itself, so nobody is credited and neither `LoseHeartType` arm runs. The next keeper frame ends it as *conquered*
(win-and-defeat.md §6), and its rooms and land go neutral. The last keeper left playing wins at once, so a start with every slot
but the human's empty is won on that frame. The Heart's `Damageable` flag is
assumed, as in win-and-defeat.md §3; player bit 4 (`HeartInvulnerable`) is clear at a start, as only a cheat sets it.

## 6. Restoring a save

`0x0050E920` sets world `+0x7239` bits `0x40` and `0x80` while it restores, and clears them after. They skip blocks 3
and 8. Blocks 5, 6, 7, 9 and 10 run again, on the settings the save's profile block brought back. The slots and team
bytes are not in that block ([0055B480](functions/0055B480.md)).

So block 7 gives a restored game its whole time limit again, and block 9 acts on whatever slots the process last held:
in a freshly started game they are 0, and every player from 4 up becomes a Master Keeper. Both are suspected defects,
marked in the [record](functions/0050C800.md).

## 7. What else differs from a campaign start

- The level is the chosen map; the mode and local player are set at `0x00531B34`. No briefing.
- Gold, creatures, rooms and triggers come from the level's records, as in the campaign. Nothing gives extra.
- The random seed is not chosen: the world seed starts at 1 in every mode (`0x005099A0`).
- Verdicts, the time limit's lapse and the Heart's arms differ by mode, and are built.

## 8. What the lobby must hand over

The map; the eight settings of §1; the five lists after editing; for players 4 to 9 the slot value; and, in
multiplayer, the team bytes.

## 9. What is built (hash/save 616, ADR-0832)

`SkirmishSettings` is what the lobby hands over, with the defaults of §1 and, from `ForMap`, the lists of §3.
`SkirmishStartupRules.Apply` runs blocks 3 and 5 to 10 in order between placing the level and starting the
simulation; `CampaignSimulationFactory.Create` calls it when given settings. The simulation plays on
`GameDatabase.ForSession`, so a host must read definitions from `GameSimulation.Database`, not its own copy. The host
runs a `KeeperAI` for each player `ComputersOf` names. A scenario's `skirmish:` key does all of it on a shipped map.

In the campaign nothing changes: ours already had block 1's values and reads block 4's variable directly, and it runs
at block 2's default speed.

Not built: the lobby screens, networking and the Godot side (`GameSessionRequest` knows only the campaign and My Pet
Dungeon); the game speed; `ManaRegeneration` (mode 3); and the four Specials of `LoseHeartType` 1.

Open (HYPOTHESIS): a fallen keeper's Imps on land it still owns linger in ours, killed every turn from the fifth and
healed before they are removed; Circlet's empty seat shows it. DK2's order is the same: the kill (`0x004DAE35`) is in
the player tick `0x004C2310`, after the thing pass `0x004B7830`, whose next run heals before it removes. Not watched.
