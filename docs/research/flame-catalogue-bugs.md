---
systems: [combat, creatures, rooms, heroes, computer-keeper, campaign-triggers, hud-front-end]
---
# Flame catalogue: DK2 bugs and gameplay changes

One entry for each DK2 bug Flame says it fixed and each rule or balance change it made. How to read an entry, the
counts and the gaps are in [flame-catalogue.md](flame-catalogue.md). Flame sources are at its commit `033726e`.

| Entry | Change | Type | State in Flame | Our defect | Our remake | Evidence |
|---|---|---|---|---|---|---|
| FL-001 | Backstab bonus follows the victim's facing | DK2 bug | on | DK2-003, exact | same as DK2 | read in DKII.EXE |
| FL-002 | Each Workshop order has its own work cost | DK2 bug | on | DK2-006, exact | same as DK2 | read in DKII.EXE |
| FL-003 | Computer keeper defends its own land | DK2 bug | on | DK2-189, exact; DK2-188, related | same as DK2 | read in DKII.EXE |
| FL-004 | Building no longer stops lair-making | DK2 bug | on | DK2-007, related | same as DK2 | read in DKII.EXE in part |
| FL-005 | Wooden bridge keeps burning when a tile goes | DK2 bug | on | DK2-009, exact; DK2-016, related | without the bug | read in DKII.EXE |
| FL-006 | Hero party completes at the creature limit | DK2 bug | on | DK2-163, related | same as DK2 | read in DKII.EXE in part |
| FL-007 | Possessed sleeper can be attacked | DK2 bug | on | DK2-010, exact | same as DK2 | read in DKII.EXE in part |
| FL-008 | Room limit 255 instead of 96 | gameplay change | on | DK2-015, related | not built | read in DKII.EXE in part |
| FL-011 | A queued drop is checked again when it happens | DK2 bug | on | none | without the bug | read in DKII.EXE in part |
| FL-012 | The two bump mapping options do different things | DK2 bug | on | none | not built | read in DKII.EXE |
| FL-013 | Speed slider starts at 2, like the level start | DK2 bug | release only, no source | DK2-180, related | differs in another way | read in DKII.EXE |
| FL-014 | A creature with no maximum health no longer crashes the game | DK2 bug | release only, no source | none | without the bug | read in DKII.EXE |
| FL-015 | Ordinary chickens cast a shadow | DK2 bug | release only, no source | none | same as DK2 | read in shipped data |
| FL-016 | No freeze when closing the game during a level | DK2 bug | on | none | does not apply | Flame says |
| FL-017 | Maiden sounds at the right volume | DK2 bug | on with the resource pack | none | not checked | Flame says |
| FL-018 | Elite Vampire has its bat texture | DK2 bug | on with the resource pack | none | not checked | Flame says |
| FL-019 | More creature types on 15 campaign maps | gameplay change | on with the resource pack | none | same as DK2 | read in shipped data |
| FL-020 | Larger campaign creature pools | gameplay change | release only, off until chosen | none | same as DK2 | read in shipped data |
| FL-021 | One of each elite creature in every campaign level | gameplay change | release only, off until chosen | none | same as DK2 | read in shipped data |
| FL-022 | Direction bonus to melee damage can be switched off | gameplay change | off | DK2-003, related | same as DK2 | read in DKII.EXE |

## FL-001 Backstab bonus follows the victim's facing

- **DK2 before:** a melee blow does 16% to 51% extra damage depending on which side of the victim the attacker
  stands on the map. North gives nothing and south gives the most. Where the victim looks does not matter.
- **Flame after:** the bonus depends on the victim's facing: none from the front, most from behind.
- **Flame source:** `backstab_fix`, `src/dk2/entities/CCreature.cpp:82-104`; commit `deaa02e`; release v240928.
  Switched off in Flame's mode for playing with unpatched DK2.
- **DKII.EXE:** `0x00498E30`, recorded. The bearing comes from the two positions only (`0x004990C4`-`0x004990D6`),
  and the victim's heading is not read before the bonus is applied (`0x00499122`-`0x0049913D`).
- **Our remake:** same as DK2. `FightRules.Blow` (`src/DK2.Simulation/Combat/FightRules.cs:741`) and
  `MeleeDamageRules.BearingPercent` (`src/DK2.Simulation/MeleeDamageRules.cs:99`).
- **Flame looks wrong in one detail:** bearing 2047, one step short of 0, folds to 1023 and earns the full 51%
  (`0x004990F7`-`0x0049910C`). Flame keeps that fold, so a blow from almost straight ahead can count as a backstab.
  DK2 and our remake have the same slip for an attacker almost exactly north.

## FL-002 Each Workshop order has its own work cost

- **DK2 before:** every door or trap takes the work of the order in the list's first slot, usually the first one
  ever placed. A cheap trap can take as long as a costly door.
- **Flame after:** the order being made sets the work, and the progress figure follows it.
- **Flame source:** `workshop_manufacture_build_time_fix`, `src/dk2/entities/CPlayer.cpp:16-30`; commit `8b9309a`;
  release v240928. Off in the unpatched-DK2 mode.
- **DKII.EXE:** `0x00506B50` (compare at `0x00506B5F`) and `0x00506B70` (`0x00506B86`), both recorded. The first
  record already rests on a native capture.
- **Our remake:** same as DK2. `src/DK2.Simulation/ManufactureRules.cs:256`.

## FL-003 Computer keeper defends its own land

- **DK2 before:** when a computer keeper's own tile is attacked, it picks defenders and counts them as sent, but
  moves nobody. It does move creatures when the tile is not its own.
- **Flame after:** the test is turned round: creatures go to the keeper's own land, and no longer to land that is
  not its own. A second switch makes the keeper pass over a creature it could not pick up and try others.
- **Flame source:** `response_to_threat_fix` and `blocking_response_to_threat_fix`,
  `src/dk2/MyComputerPlayer.cpp:93-98, 108-155`; commits `7512809`, `f15fb40`; releases v240928, v250901;
  issue 104. Flame says v1.5.1 had the test the other way round; that version was not checked.
- **DKII.EXE:** `0x004FE0B0`, recorded. Owner test and jump at `0x004FE5A6`-`0x004FE5AA`. The debit at `0x004FE90B`
  and the repeated choice after a refusal are from the record, not read again here.
- **Our remake:** same as DK2 for the owner test (`src/DK2.AI/KeeperThreatResponder.cs:280-292`). The repeated
  choice after a refusal: not checked.
- **Side effect reported to Flame:** issue 104 says its computer keeper then throws weak creatures into lost fights.

## FL-004 Building no longer stops lair-making

- **DK2 before:** finishing a room drag, or placing a door or trap, stops every one of that player's creatures that
  is walking to a room, including one on its way to make its lair. It must then choose again.
- **Flame after:** creatures on their way to make a lair are left alone; other walkers are still stopped.
- **Flame source:** `creatures_setup_lair_fix`, `src/dk2/entities/CPlayer.cpp:67-86`; commit `46e5b0c`;
  release v240928.
- **DKII.EXE:** `0x004E8D30`, recorded. State 7 is reset with no look at what the walk is for
  (`0x004E8D5A`-`0x004E8D5F`); three callers, `0x004F0817`, `0x004C361D`, `0x004C39D5`. That creatures end up
  without a lair for long is Flame's report and was not confirmed. The reset may be intended, so that walkers
  react to the new layout.
- **Our remake:** same as DK2. `src/DK2.Simulation/WalkerResetRules.cs:22-26`.

## FL-005 Wooden bridge keeps burning when a tile goes

- **DK2 before:** when one tile of a wooden bridge over lava burns away or is sold, the remaining tiles start their
  burn from zero. A long bridge therefore goes a tile at a time, each after a new wait of roughly 35 to 40 seconds.
- **Flame after:** the other tiles keep their burn stage; only a newly built tile starts at zero.
- **Flame source:** `wooden_bridge_burn_fix`, `src/dk2/CRoom.cpp:111-117, 155-160`; commit `6082568`;
  release v241015. Off in the unpatched-DK2 mode.
- **DKII.EXE:** the tick `0x004D5FA0` steps a stage every five seconds and sells a tile at the end (`0x004D6196`).
  The sale reaches `0x004ED440`, whose rebuild adds the remaining tiles again (`0x004EDA91`, `0x004ED320`), and
  `0x00450770` clears the stage of each tile it is given (`0x004507B5`-`0x004507B9`). The rebuild is `0x004ED7B0`.
  All five are recorded; the sale routine between the tick and the rebuild is taken from its record. Adding a tile does not restart the others.
- **Our remake:** already without the bug. Each tile has its own countdown
  (`src/DK2.Simulation/Systems/BridgeBurnSystem.cs:42-47`), set only when built
  (`src/DK2.Simulation/RoomRules.cs:310`). So it differs from DK2.

## FL-006 Hero party completes at the creature limit

- **DK2 before:** if a hero cannot be created while a party arrives, the routine stops at once. Heroes already
  placed are not linked to their leader or given the party's common speed. Flame reports a crash.
- **Flame after:** the heroes that did arrive are made into a party, and a party with no leader is tolerated.
- **Flame source:** `hero_party_spawn_limit_fix`, `src/dk2/CWorld.cpp:61, 155-158`; commit `42e4137`;
  release v241029.
- **DKII.EXE:** `0x00519F90`, recorded. A failed creation leaves at `0x0051A276` for `0x0051A756`, past the linking
  (`0x0051A5E2`-`0x0051A741`). The early exit itself does not crash; where the reported crash happens was not
  found. Flame's leader test also covers our DK2-163 (the unguarded write at `0x0051A741`).
- **Our remake:** same as DK2 for the early exit (`src/DK2.Simulation/HeroPartyRules.cs:251-256`); a party without
  a leader is already safe (`:448`).

## FL-007 Possessed sleeper can be attacked

- **DK2 before:** a creature possessed while asleep cannot be chosen as a target for as long as it stays in its
  sleeping state. Flame says the player can then walk among enemies unharmed; how long the state
  lasts once the player moves or acts was not read.
- **Flame after:** possession overrides the protection that sleep gives.
- **Flame source:** `sleeping_possession_fix`, `src/dk2/entities/CCreature.cpp:162-167`; commit `c1e2599`;
  quick fix 241109 to release v241029. Off in the unpatched-DK2 mode.
- **DKII.EXE:** `0x0045A8B0`, recorded: a state marked "not attackable" clears the target bit with no test for
  possession (`0x0045A93F`-`0x0045A950`). `0x0048DEA0`, recorded: starting possession leaves the state as it was
  (`0x0048DEC0`).
- **Our remake:** same as DK2 in the target test (`src/DK2.Simulation/Combat/CombatRules.cs:247-262`).

## FL-008 Room limit 255 instead of 96

- **DK2 before:** a player can build up to 96 separate rooms. Flame also reports a crash at about 100, and that selling
  a tile near the limit goes wrong.
- **Flame after:** the limit is 255, or lower by setting. Close to the limit, selling a tile that would split a
  room into too many pieces removes the whole room.
- **Flame source:** setting `flame:experimental:rooms-limit`, `src/patches/micro_patches.cpp:80-87`,
  `src/dk2/CRoom.cpp:179, 283, 340-364`; commits `3b69017`, `617d92a`; release v241015; issue 48. Set to 96 in the
  unpatched-DK2 mode. Flame's readme says its saves do not work in unpatched DK2, or the other way round (issue 57).
- **DKII.EXE:** `0x004C5C30`, recorded. The allowance is 96 less the player's room count, in one byte
  (`0x004C5CA6`-`0x004C5CAE`). Neither the crash nor the sale fault was found, so
  they are kept here as one claim with one cause.
- **Our remake:** not built; there is no limit (Q1347).

## FL-011 A queued drop is checked again when it happens

- **DK2 before:** a drop clicked while the creature is still on its way to the hand is stored and carried out later.
  Permission is tested at the click only. Flame says that lifting a creature together with a Call to Arms flag lets
  the player drop the creature anywhere, enemy ground included.
- **Flame after:** permission is tested again when the drop is carried out, and a drop that is no longer allowed is
  refused. It also ignores a queued drop on a place that cannot be reached.
- **Flame source:** `drop_thing_from_hand_fix`, `src/dk2/entities/CPlayer.cpp:105-115`,
  `src/dk2/CDefaultPlayerInterface.cpp:232-234`; commits `42e38cf`, `2a88f01`; release v241029. Flame's code marks it
  as unable to play with v1.70. Issue 25 says part of its exploit ended with this; issue 42 depends on it too.
- **DKII.EXE:** the click tests the first held item with no drop queued (`0x00409104`, `0x00409142`, in `0x00408EE0`).
  The stored drop goes out at `0x0040E1A7` (in `0x0040E0D0`) through `0x0040DAB0`, with no second test, and
  `0x004C0EE0` carries it out with none either. All four are recorded. The record of `0x0040DAB0` says the order does
  not name the item, so one item's permission could serve another. The flag recipe itself was not confirmed.
- **Our remake:** already without the bug: the test runs when the drop is carried out, on the item really dropped
  (`src/DK2.Simulation/Systems/HandSystem.cs:655-660`).

## FL-012 The two bump mapping options do different things

- **DK2 before:** the start options for bump mapping and for bump mapping with luminance both turn on plain bump
  mapping. The luminance kind cannot be chosen.
- **Flame after:** the luminance option selects its own mode. Issue 68 reports blurry orange squares over lava with
  bump mapping on.
- **Flame source:** `bumpmapping_luminance_fix`, `src/dk2/dk2_command_line.cpp:429`; commit `033726e`;
  no release note names it.
- **DKII.EXE:** in `0x005A63B0`, both options call the setter `0x00566860` with the same value (`0x005A6A66`-`0x005A6A6C`,
  `0x005A6A8A`-`0x005A6A90`). The value is 1 (`0x005A6423`). Both are recorded.
- **Our remake:** not built; there is no bump mapping option in `src/` or `godot/`.

## FL-013 Speed slider starts at 2, like the level start

- **DK2 before:** the speed slider runs from 1 to 16, but a level start raises 1 to 2. The setting shows a speed the
  level does not use. Issue 86 adds that the extremes set with the numpad keys show only after loading a save.
- **Flame after:** the slider runs from 2 to 16.
- **Flame source:** notes of release v261102-test2 and issue 86; not in the source at `033726e`.
- **DKII.EXE:** `0x0050C800`, recorded, limits the value to 2..16 (`0x0050C873`-`0x0050C89A`). The slider's 1..16 is from
  our menu notes (`front-end-menus.md`). What a change during play does with 1 was not read, nor was issue 86's claim.
- **Our remake:** differs: the setting allows 1 (`src/DK2.Data/Settings/GameSettings.cs:69`) and the game then runs at a
  quarter of normal speed (`src/DK2.Presentation/TickPacer.cs:29`), with no lower limit at level start.

## FL-014 A creature with no maximum health no longer crashes the game

- **DK2 before:** a creature whose maximum health works out as zero crashes the game when its health is compared with
  the level at which it goes to rest. Flame met it on a custom map, and suspects an invalid creature level.
- **Flame after:** invalid creature definitions and a maximum of zero or less are caught.
- **Flame source:** notes of release v261102-test2; issue 3, with a crash report at `0x004888A8`. Not in the source.
- **DKII.EXE:** `0x00488840`, recorded: it divides by the maximum with no test (`0x004888A8`), and the maximum is a
  product with a per-level percentage (`0x00488875`-`0x0048889A`), so a zero there is enough.
- **Our remake:** already without the bug: the comparison multiplies and does not divide
  (`src/DK2.Simulation/CreatureHealthRules.cs:99-105`).

## FL-015 Ordinary chickens cast a shadow

- **DK2 before:** chickens have no shadow, though a creature turned into a chicken has one.
- **Flame after:** chickens cast a shadow. The flag is set while the game runs, so maps need no change.
- **Flame source:** notes of release v261102-test2; issue 83. Not in the source.
- **DK2 data:** the chicken's record has the shadow flag off (flags at record offset `0x344`, bit 26). It may be a choice
  by the makers and not a mistake.
- **Our remake:** same as DK2: the flag decides (`src/DK2.Presentation/WorldView.Objects.cs:242`).

## FL-016 No freeze when closing the game during a level

- **DK2 before:** Flame says closing the window while a level runs can freeze the game, and that a map with "tool" heroes
  (ones the player may lift though they belong to another keeper) shows it.
- **Flame after:** closing the window ends the game the ordinary way.
- **Flame source:** `fix_close_window`, `src/patches/micro_patches.cpp:125`; commit `e6e266c`; release v250901; issue 105.
- **DKII.EXE:** not read. Flame had other exit freezes of its own making, so part of this may be Flame's too.
- **Our remake:** does not apply; it has its own window and exit.

## FL-017 Maiden sounds at the right volume

- **DK2 before:** issue 30 says some sounds of the Maiden of the Nest have the wrong volume.
- **Flame after:** a replacement sound bank is used.
- **Flame source:** resource pack `Quuz_AudioFix`, named in `src/patches/alternative_resources.cpp:17`; first added in
  `cae70bc` (v250201), a separate download since v251130. Issues 31 and 62 (endless Library and fairy sounds) were
  answered by muting, so they stay on the list of unfixed bugs.
- **DKII.EXE and data:** not read; the two sound banks were not compared.
- **Our remake:** not checked.

## FL-018 Elite Vampire has its bat texture

- **DK2 before:** issue 67 says the elite Vampire has no texture while it is a bat.
- **Flame after:** the missing texture is supplied.
- **Flame source:** resource pack `Quuz_UniqueBatTex`, named in `src/patches/alternative_resources.cpp:17`; release v251130.
- **DKII.EXE and data:** not read.
- **Our remake:** not checked.

## FL-019 More creature types on 15 campaign maps

- **DK2 before:** on 15 campaign maps the player cannot attract some creature types.
- **Flame after:** Goblins and Fireflies come on all 15 maps, and Rogues, Black Knights and Dark Angels on some.
- **Flame source:** resource pack `LevelFixes`, the default since v260206; earlier in the source as
  `resources/PatchLevels170` (`617d92a`, v241015, removed in `89fcb13`). Flame did not make it; it comes from a fan site.
- **DK2 data:** the last copy in the source (before `89fcb13`) was compared with the shipped files. It only adds: each new
  pool entry has a matching "available" entry, and nothing shipped is taken away. Maps: 5, 7, 9, 10, 11A, 11B, 11C, 12,
  13, 14, 15a, 15b, 18, 19, 20. On 7, 10, 11A-C, 12 and 18 other keepers get some too. Today's pack was not compared.
- **Correction or balance:** Flame calls them fixes. The data shows only that the types are absent, not that the makers
  forgot them, so this is listed as a gameplay change.
- **Our remake:** same as DK2; it reads the shipped pools (`src/DK2.Data/Kwd/KwdVariables.cs:38`).

## FL-020 Larger campaign creature pools

- **DK2 before:** the shipped pools; for example, level 7 has no Goblins for the player.
- **Flame after:** the notes give 151 pool entries added and 19 values changed across the campaign.
- **Flame source:** resource pack `Quuz_LevelFixes`, campaign file of 2026-12-09; notes of v261102-test2 and v260206.
- **DK2 data:** the notes' example "level 7 Goblins from 4 to 15" starts from the `LevelFixes` number (FL-019), not from
  DK2, which has no entry there. The pack itself was not opened, so the other numbers are Flame's.
- **Correction or balance:** balance.
- **Our remake:** same as DK2.

## FL-021 One of each elite creature in every campaign level

- **DK2 before:** no campaign level has an elite creature in its pool.
- **Flame after:** the player can attract one of each of the 13 elite types on all 24 main campaign maps.
- **Flame source:** resource pack `Quuz_LevelFixes`, campaign file of 2026-12-09; notes of v261102-test2 and v260206.
- **DK2 data:** the 24 shipped maps have no pool entry for types 32 to 44.
- **Correction or balance:** balance.
- **Our remake:** same as DK2.

## FL-022 Direction bonus to melee damage can be switched off

- **DK2 before:** the bonus of FL-001.
- **Flame after:** with the switch on, no blow gets a direction bonus. The switch is in the code only, not a setting.
- **Flame source:** `disable_bonus_damage`, `src/dk2/entities/CCreature.cpp:82`, `src/patches/micro_patches.cpp:27`;
  commit `6758486`.
- **DKII.EXE:** the bonus is the one read for FL-001 (`0x00498E30`).
- **Our remake:** same as DK2; the bonus is always given.
