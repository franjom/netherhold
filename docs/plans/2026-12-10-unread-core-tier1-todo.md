# Unread core functions: reviewed gameplay todo

Date: 2026-12-10

Scope: the binary census rerun ([binary-census.md](../research/binary-census.md)
section 1) found 632 simulation-core functions (`0x00401000`-`0x0051FFFF`) reachable
from the turn, the action table or the level loader with no record. Triage classed
them 316 plumbing, 133 gameplay, 94 loader, 49 debug, 35 presentation, 3 network and
2 unclear, and wrote records for 610. Tier 1 read 3 in full (two computer-keeper
functions, one loader). The 133 gameplay and unclear records were then each re-read
against the binary and our C# by a reviewer: 115 confirmed, 6 downgraded, 9 disputed
(the reviewer was right in each case; records corrected), 3 missing records written
(`0x004CCB30`, `0x005133A0`, `0x005134E0`). Every function had a result. Records
were updated with `kb_upsert`. `GameSimulation.HashVersion` was 587 at the time of
writing; every "yes" below means one bump per landed change. Rows 1-28 were worked
2026-12-10 to 2026-12-13 and ended at hash 602; see [round 1](#round-1-rows-1-28).

## Todo

One row per gameplay function not fully mirrored that has work. Ordered: shared RNG
stream first, then state written every turn in shipped levels, then player actions,
then paths that depend on unbuilt systems, then modded-data, cheat and presentation
items.

| # | Function | What DK2 does | What to build and where | Hash bump | Open question |
|---|---|---|---|---|---|
| 1 | [0x004F9B90 ComputerPlayer_ReadPositionAttack](../research/functions/004F9B90.md) | **Built 2026-12-10.** | `EvaluatePosition` draws its Prison through `RandomRoomOfType`. | no: the keeper draws from its own stream (ADR-0244) | - |
| 2 | [0x004FE0B0 ComputerPlayer_RespondToAttack](../research/functions/004FE0B0.md) | **Built 2026-12-10.** | Floor-slot refusal in the response spiral only (`IsResponseDropCandidate`; the position reader keeps its own gate), a column-0 hit ends the spiral as none found, residual-only clearing on sign retirements. | no: keeper code (ADR-0244); a retired slot is never read | - |
| 3 | [0x004F48E0 Treasury_GoldEffectResponse](../research/functions/004F48E0.md) | **Built 2026-12-10.** | `FinaleRules.TreasuryGoldResponse`, from `HornyAmbience` through the room response, before the state-233 test. | yes: hash/save 588 | - |
| 4 | [0x004790A0 Creature_NeutralAdoptSeenOwner](../research/functions/004790A0.md) | **Built 2026-12-10.** | `NeutralAdoptionSystem`, before the needs steps; the list is list 0, creatures. | yes: hash/save 589 | - |
| 5 | [0x00453A50 Tile_FirstForeignCreature](../research/functions/00453A50.md) | **Built 2026-12-10.** | The Magic Door's shot arm: `MagicDoorRules` from `DoorHealthSystem`'s door walk; the found flag fires the trap's shot, `+0xB0` is the door's trap id. | yes: hash/save 590 | The door's height `+0x22`. |
| 6 | [0x004C53F0 PlayerMessageQueue_RemoveMatching](../research/functions/004C53F0.md) | **Built 2026-12-10.** | `PlayerMessages.Post` frees the recipient's 62s and 63s before an admitted 62 or 63 (record PARTIAL: the speech cancel is presentation, the 0x8000 branch has no caller). | yes: hash/save 591 | - |
| 7 | [0x004918A0 Creature_IsNotImprisoned](../research/functions/004918A0.md) | **Already mirrored (corrected 2026-12-10).** | `CreatureGuards.Imprisoned` tests `PrisonRules.IsImprisoned`, an alias of `HasKeeperBinding`, in the eat attempt and the payday collect; the triage missed the alias. No change. | no | - |
| 8 | [0x00491880 Creature_IsFreeAndActive](../research/functions/00491880.md) | 1 when PrisonOwner is 0 and the creature is not CreatureDying. | `LairSeeker` (`src/DK2.Simulation/Systems/LairSeeker.cs`): narrow the guard (Held, Imprisoned, Down, Preoccupied) to PrisonOwner == 0 and not dying; check what else stops a held or preoccupied creature first. | yes (lair timing) | Built, hash 592: the guard is now 0x00491880 (prisoner, dying or collapse due) plus the attempt's busy gate 0x00477B40 found on review; no hand or possession test. State 280 (group 1) now always fails (`LairAttemptGuardTests`, `HeroPortalArrivalTests`). |
| 9 | [0x004536C0 Tile_CountCreatures](../research/functions/004536C0.md) | **Built 2026-12-10.** | `RoomNeedRules.DropTest` counts linked class-0 occupants: dying, falling and rescue-dragged casualties count; class-6 corpses do not. The triage's dying case was already mirrored. | yes: hash/save 593; follow-up 594 preserves the casualty body at take-hold | Q923-Q925 |
| 10 | [0x0046E8E0 Job_JailBreak](../research/functions/0046E8E0.md) | **Unreachable on shipped levels (2026-12-11).** | No gameplay change; assignment-source scan in [jail-break.md §8](../research/jail-break.md#8-standing-job-27-and-the-shipped-level-scan). Handler remains READ. | no | - |
| 11 | [0x004AC3C0 Shot_ApplyAreaDamage](../research/functions/004AC3C0.md) | **Closed 2026-12-11: inert on shipped data.** | See [shots.md §7](../research/shots.md#7-damage): scan pinned by the real-data test; intentionally unbuilt. | no | - |
| 12 | [0x004AC940 Shot_AreaDamageDecaying](../research/functions/004AC940.md) | **Closed 2026-12-11: inert on shipped data.** | See [shots.md §7](../research/shots.md#7-damage): scan pinned by the real-data test; intentionally unbuilt. | no | - |
| 13 | [0x004ACAF0 Shot_AreaDamageExpanding](../research/functions/004ACAF0.md) | **Closed 2026-12-11: inert on shipped data.** | See [shots.md §7](../research/shots.md#7-damage): scan pinned by the real-data test; intentionally unbuilt. | no | - |
| 14 | [0x004ACCA0 Shot_AreaDamageWalls](../research/functions/004ACCA0.md) | **Closed 2026-12-11: inert on shipped data.** | See [shots.md §7](../research/shots.md#7-damage): scan pinned by the real-data test; intentionally unbuilt. | no | - |
| 15 | [0x004BBBC0 Player_CanCastSpellOnThing](../research/functions/004BBBC0.md) | Done: shipped Possession accepts owned Chicken objects (location5/target6); action56 permission, shot and clocks built. Downstream chicken control remains unbuilt; see [casting §6](../research/keeper-spell-casting.md#6-object-targets-and-the-shipped-selector-census). | `KeeperSpellRules.CanCastOnObject` / `CastOnObject`, object click and journal command. | 595 | - |
| 16 | [0x004BE390 Player_SpellCooldownRemaining](../research/functions/004BE390.md) | **Built 2026-12-11.** | All three cast paths stamp the native turn; permissions, AI and HUD share the clock arithmetic. [Scope and compatibility](../research/keeper-spell-casting.md#1-availability-and-clocks). | yes: hash/save 596 | - |
| 17 | [0x004BA980 Player_InitSpellTable](../research/functions/004BA980.md) | **Built 2026-12-11.** | Player creation seeds every defined spell at state 1, preserving level overrides; the shipped-data omission is reachable through the dedicated Reaper button. [Census and decision](../research/keeper-spell-casting.md#7-dense-spell-rows-shipped-level-census-2026-12-11). | yes: hash/save 596, with row 16 | - |
| 18 | [0x00513DC0 GameAction_SetRescuePriority](../research/functions/00513DC0.md) | Action 0x6A: only if the issuer owns a Prison and the slot is a live creature, set or clear the issuer bit in creature `+0x3F7`. | `RescuePrioritySystem.Execute` (`src/DK2.Simulation/Systems/RescuePrioritySystem.cs`): skip when the issuer owns no Prison room. | yes | Built at hash/save 597; owner/type Prison gate and class-0 target test; separate AI direct-write transport and action106 decoding. |
| 19 | [0x004D69D0 Room_ToggleCasinoLevers](../research/functions/004D69D0.md) | Toggles each idle type-0x5F object in the room's `+0xE` list per room state. | `CasinoSystem.PullLevers` (`src/DK2.Simulation/Systems/CasinoSystem.cs`): toggle only a lever with ProcessState 0 (a second command in one tick is ignored); per room rather than per tile if multi-lever Casinos exist. | yes | Built at hash/save 598: persisted room setting, owned room-object admission and idle guard. Synthetic multiple levers toggle once; the first setter makes all busy. Lever playback uses the existing clone proxy ([setter](../research/functions/004D6890.md)). |
| 20 | [0x004BCA40 Player_DropAllInHand](../research/functions/004BCA40.md) | On Heart loss drops every held thing, top first, at its own position through `Hand_Drop`. | `HeartDestructionSystem` calls shared `HandSystem` release cores during object cleanup, before destruction credit. | yes | Built at hash/save 599: retained-position LIFO release, native height clamps, creature corpse suppression and health zeroing for every held thing. Creature removal waits for the next removal walk; see [scope](../research/heart-destruction.md#hand-cleanup-hashsave-599). |
| 21 | [0x004E0110 Room_UnlinkAllStoredObjects](../research/functions/004E0110.md) | Loops over every room retained after transfers, deleting auto objects then unlinking stored objects. | Built at hash 600 in `DefeatRules.OnDeathTurn`; stored membership and chicken callback. | yes | First-only premise corrected by both loop back-edges; native independent counters remain partial (see record). |
| 22 | [0x004DA4E0 Player_ReassignUnroomedTiles](../research/functions/004DA4E0.md) | Re-owns unroomed tiles within retained expanding dungeon bounds, keeping terrain. | Built at hash 600 in Heart object cleanup, after room transfers, for skirmish/multiplayer setting 2. | yes | See record for bounds writer and mode gates; independent local-collapse path remains unbuilt. |
| 23 | [0x005133A0 GameAction_TempleOfferSpell](../research/functions/005133A0.md) | Action 135 spell offering. | Built at hash/save 601: command, packet/journal, click/cursor and existing recipe/reward boundary; see [sacrifice](../research/sacrifice.md#keeper-spell-offering-hashsave-601). | yes | Unfiled candidate narrowed to payment/owner omissions; raw non-Temple packets remain admitted. |
| 24 | [0x005136E0 GameAction_SlapObject](../research/functions/005136E0.md) | Action 0x3F: any live class-2 object enters hand state 6 (slap); no object-type test. | Generalise `RemoveCallToArmsCommand` (`src/DK2.Simulation/Commands/KeeperSpellCommands.cs`) into a slap-object command dispatching by type as `Object_ReactToSlap` (`0x0049C2A0`): knockback, Hero Lair walk, Call To Arms removal. | yes | PARTIAL, hash 602: general command, immediate reaction, default/Boulder/Call To Arms built; selector state 55 only, creature walk unbuilt. |
| 25 | [0x004A7E70 Trap_OnSlapped](../research/functions/004A7E70.md) | Trap reaction to action 0x40: readiness test; no mana gives effect + warning, else aims a shot one tile along the heading with no target; always +1 player slap count. | `SlapTrap` command in `HandSystem` using `TrapRules` readiness. | yes | BUILT for represented readiness and shots, hash 602; direct packet, warning/effect and owner count. |
| 26 | [0x005134E0 GameAction_PickUpCreatures](../research/functions/005134E0.md) | Action 0x3A handles six creature slots; see the record for guards and order. | Leave unbuilt: no shipped sender found in the instruction audit. | no | Researched; bounded absence does not exclude computed/data-loaded action ids. |
| 27 | [0x00513600 GameAction_HandEnterState3](../research/functions/00513600.md) | State 3 prepares a body, then inserts it through the shared exit. | Leave unbuilt: the class-6 sender branch has no path from shipped click/panel controls. | no | Researched; callback and caller evidence in the record. |
| 28 | [0x00512EE0 GameAction_TagGoldVein](../research/functions/00512EE0.md) | Action 0x2A and the fill read whole; exact traversal in the fill record. | Leave unbuilt: two dormant UI sender branches, no shipped enabling write found for the interface gate. | no | Researched; bounded sender audit and decision in the handler record. |
| 29 | [0x005141B0 GameAction_GiveMana](../research/functions/005141B0.md) | BUILT, hash/save603: menu42 mana gift; signed min, sequential clamps and both messages. | `GiveManaCommand`, codec49, PacketLog120, multiplayer input. | done | Mode3 only; DK2-082 filed; peer admission waits for validation. |
| 30 | [0x00512770 GameAction_SetTileTerrain](../research/functions/00512770.md) | DORMANT: mode2 click sender found; no enabling tool-mode2 assignment found. | Not built. | done | Bounded instruction census and register-write trace; see record. |
| 31 | [0x004A3E90 TriggerObject_WalkChildren](../research/functions/004A3E90.md) | Object trigger child walker with world evaluator and dispatcher; type 0x12 false. | Leave unbuilt on shipped data. | done | Dormant: all 66 shipped levels have zero object trigger roots (788 placed objects); [census and loader boundary](../research/trigger-walkers.md#objects-carry-a-root-too-reached-only-by-an-event-q285-read-2026-10-04). |
| 32 | [0x004B5980 Shot_CollideFilterObject1D](../research/functions/004B5980.md) | DONE: possessed free-aim Training Target effect; probe search result discarded. | Built finder, cast flag and effect-only arm; training action31 does not set the flag. | hash604 | [shots.md §4a](../research/shots.md#4a-collision-0x004abd60); no state109 dependency. |
| 33 | [0x004A67C0 Door_ChangeOwner](../research/functions/004A67C0.md) | Door slot `+0x24`; trap twin `0x004A96A0`. | **Recorded unreachable:** shipped thing callers accept creatures, objects or corpses; room/tile handover does not re-own structures. See [caller census](../research/doors-and-traps.md#owner-change-reachability-rows-3233-audit). | no | Both overrides stay READ; handover regression pinned. |
| 34 | [0x00477B10 CreatureStateObj_AddHungerNeed](../research/functions/00477B10.md) | Adds its argument to state object `+0x4C` HungerNeed. | When trigger action arm `0x0049AE90` and the code near `0x004AE7F0` are built: add level-scaled HungerFill to `CreatureState.HungerNeed`. | yes | Built at hash/save 614: `EatingRules.AddHelpings`, from creature action 29 (one) and shot process 8 (five). No shipped trigger or shot uses either. |
| 35 | [0x0048F1D0 Creature_SixthOfMaxHealth](../research/functions/0048F1D0.md) | Level-scaled max health / 6. | When the collapsed-arrival path (`0x00518C72`, `Level_LoadGoodCreature`) is built: cap health at max / 6. | yes | Built at hash/save 615 with the whole `Flag` byte of action 1 and the placed loaders' tail: `CreatureHealthSystem.ArriveCollapsed`. The health kept is the rescue window. |
| 36 | [0x00506460 CreaturePool_Add](../research/functions/00506460.md) | Adds to a type's pool count (descending search, no clamp). | When skirmish startup (`0x0050CA48`) is built: add each profile entry's count in `PortalRules`. | yes (skirmish) | Built at hash/save 616 with the whole skirmish start (`SkirmishStartupRules`, ADR-0832): `PortalRules.ResetPool`. |
| 37 | [0x00506520 CreaturePool_ClearType](../research/functions/00506520.md) | Sets a type's pool count to 0. | Skirmish startup: clear each profile type before the add. | yes (skirmish) | Built at hash/save 616: the first half of `PortalRules.ResetPool`. |
| 38 | [0x004E59B0 Room_RelinkTileObjects](../research/functions/004E59B0.md) | Re-adds tile objects with `+0x133` set and no room link to the auto-placed list. | Tracked on [004E5650](../research/functions/004E5650.md): re-own non-coop auto-placed objects in `RoomHealthRules.TransferOwnership` / `HatcheryRules`. | yes | Built at hash/save 610: `RoomHealthRules.ReownAutoPlacedObjects` re-owns every auto-placed object of a transferred room (`RoomTransferObjectTests`). |
| 39 | [0x004C7360 Player_HasQueuedSale](../research/functions/004C7360.md) | True when any of three queued sales at `+0xE97` is set; with `0x004C7340` withholds messages 41/42/43. | `RoomNeedRules.NoLairFor` / `NoHatcheryFor`: withhold while a `RoomSellWaveState` or build wave is queued; fix the stale "never queued" remarks (ADR-0653). | no, unless message state is hashed | Built at hash/save 612: every room finder's messages wait, not only the Lair's and Hatchery's; the Lair's 42 and 43 do not (`RoomNeedRules.HasQueuedWave`). |
| 40 | [0x0049AAA0 TriggerCreature_EvaluateCondition](../research/functions/0049AAA0.md) | Creature conditions: health %, purse % of MaxGoldHeld (type 0x25), level; else player evaluator; unsigned DIV. | `TriggerExecutor.EvaluateCreatureCondition`: unsigned division for types 36/37. | yes, only if negative health is evaluated | Built at hash/save 612. Negative health was the small part: a dying creature's health field is its 240-turn countdown, which the 40 shipped health conditions can read (`CreatureDeathRules.HealthField`). Left: health after a Lair rescue (Q728) and the countdown's speed (Q937). |
| 41 | [0x004F1660 Temple_MatchRecipe](../research/functions/004F1660.md) | Matches the last n offerings; a zero-ingredient recipe always matches. | `TempleSacrificeRules`: drop the count == 0 skip if a shipped recipe has none. | yes, if such data exists | Built at hash/save 612, with the loader's packing of empty slots (`0x0051DB30`). No shipped recipe has none. |
| 42 | [0x004BE560 Player_SpellManaCost](../research/functions/004BE560.md) | Create Imp cost scales with owned creatures of the Create Imp shot's type; gated on shot byte `+0x6C == 1`. | `ImpSupplyRules.ImpCount`: count by that creature type, not `IsWorker`; apply the gate. | yes (modded data only) | Built, hash 617. Not modded-only: the shipped Dwarf is a worker too. |
| 43 | [0x004C1AE0 Player_AddImpUpkeep](../research/functions/004C1AE0.md) | Adds Imp upkeep; both callers gate on creature type 1. | `ManaRules.ImpAndTrapUpkeepPerSecondByPlayerIndex`: gate on type id 1, not `IsWorker`. | yes (modded data only) | Built, hash 617; as row 42. |
| 44 | [0x004C1B20 Player_RemoveImpUpkeep](../research/functions/004C1B20.md) | Inverse of `0x004C1AE0`, type 1 only. | As row 43. | yes (modded data only) | Built, hash 617; as row 42. |
| 45 | [0x0044F5D0 Map_TileIsRoomTypeOfOwner](../research/functions/0044F5D0.md) | 1 when the tile has a room of the given type and owner. | Optional: `SlabChain.Same` (`src/DK2.Simulation/SlabChain.cs`) tests room type + nonzero room id + owner instead of terrain id. | only if terrain and room type stop being 1:1 | Checked: each shipped room has its own terrain id. No change needed. |
| 46 | [0x004F5B00 Room_FindStoredTrapCrate](../research/functions/004F5B00.md) | First stored crate with kind 1 (trap) and the given type, in list order. | `CrateRules.CrateIn`: walk stored-list order instead of newest-by-Id, only if they diverge. | only if selection changes | Built, hash 617: the order diverges on every change of the Workshop. |
| 47 | [0x004F5B70 Room_FindStoredDoorCrate](../research/functions/004F5B70.md) | Same with kind 0 (door). | As row 46. | only if selection changes | Built, hash 617; as row 46. |
| 48 | [0x004BA7D0 Player_GetCreatureCountOfType](../research/functions/004BA7D0.md) | Descending linear scan of the 13-byte creature table; returns stored count `+9`. | Optional: per-player type count kept at link/unlink instead of recounting (Q268). | yes, if adopted | Hash 617: no stored count needed, link and unlink agree. Corpses no longer count; a Unique counts as its base type. |
| 49 | [0x004EBF20 RoomDef_SellValue](../research/functions/004EBF20.md) | Price `+0x43F` x var 104 / 100 (signed). | Optional: drop the extra ReturnPercentage gate in `RoomRules.RefundPerTile` (same result on shipped data); record and mirror the value-total caller `0x004BA2D0`. | no | Built; `0x004BA2D0` recorded and mirrored in `PlacementCursor.Sell`. |
| 50 | [0x004DCE30 Player_CountRoomsOfType](../research/functions/004DCE30.md) | Counts the player's rooms of a type. | Verify `Player_UpdateEntranceAttractionNotice` uses the same portal count as `PortalSystem.OwnedRooms`. | no | Checked: the same count. No change needed. |
| 51 | [0x00452710 Map_FindFarthestVisibleTile](../research/functions/00452710.md) | Farthest in-map, visible, unflagged tile centre in a (2r+1) square, else the point. | Build only once the vtable caller of world wrapper `0x00509750` is identified. | yes, when built | Caller found: the camera that follows a creature (`Camera_Update`), not fleeing. Built as `CreatureFollowCamera`; presentation only, no hash. |
| 52 | [0x004A55B0 Door_RefreshNavAndVisibility](../research/functions/004A55B0.md) | Door slot `+0x10`: after base hook, rewrite nav byte (built) and update visibility. | If it is load rebuild: make load rewrite a built door's nav byte and visibility. | no | Caller found: the saved-game load. Built in `WorldSnapshot.LoadGame` (`DoorRules.AsLoaded`); no hash. |
| 53 | [0x00505830 GameAction_IssueBundle43To4B](../research/functions/00505830.md) | Action 0x42 (cheat): dispatches 0x43-0x4B: money/mana 10000, availabilities 0x45-0x48, all blueprints, map reveal. | Only if cheats are wanted: cheat command in `src/DK2.Simulation/Commands` (`CommandCodec`). | yes | No sender in DK2. Built as a developer console command (hash 613, `DeveloperCheatRules`). |
| 54 | [0x00505C90 GameAction_CompleteAllTrapBlueprints](../research/functions/00505C90.md) | Action 0x49: finishes every blueprint trap of the requester. | Cheat command running `TrapRules` completion per blueprint trap. | yes | No sender in DK2. Built as a developer console command (hash 613, `DeveloperCheatRules`). |
| 55 | [0x00505D00 GameAction_CompleteAllDoorBlueprints](../research/functions/00505D00.md) | Action 0x4A: `Door_SetConstruction(0)` on each blueprint door. | Cheat command via `DoorRules`. | yes | No sender in DK2. Built as a developer console command (hash 613, `DeveloperCheatRules`). |
| 56 | [0x00505DA0 GameAction_SetHeartInvulnerable](../research/functions/00505DA0.md) | Action 0x4C: sets player `+0x76` bit 0x10 (DungeonHeartIsInvulnerable). | Cheat: per-player flag checked at the top of `WorldState.DamageHeart`. | yes | No sender in DK2. Built as a developer console command (hash 613, `DeveloperCheatRules`). |
| 57 | [0x00505E80 GameAction_ZeroHeroCreatureHealth](../research/functions/00505E80.md) | Action 0x4F: `Thing_ZeroHealth` on every hero creature. | Cheat command through the normal death path. | yes | No sender in DK2. Built as a developer console command (hash 613, `DeveloperCheatRules`). |
| 58 | [0x00505F80 GameAction_IssueBundle4FTo51](../research/functions/00505F80.md) | Action 0x52: dispatches 0x4F, 0x50, 0x51. | Cheat command zeroing hero and other players' creatures. | yes | No sender in DK2. Built as a developer console command (hash 613, `DeveloperCheatRules`). |
| 59 | [0x00506050 GameAction_ZeroEnemyHeartHealth](../research/functions/00506050.md) | Action 0x53: `Thing_ZeroHealth` on each other non-global player's first heart. | Cheat command through the `WorldState` heart path. | yes | No sender in DK2. Built as a developer console command (hash 613, `DeveloperCheatRules`). |
| 60 | [0x004EDF20 Tile_SnapThingsToFloor](../research/functions/004EDF20.md) | Re-snaps things on a tile to the recomputed floor height. | Only if the simulation gains per-thing height. | no | Built for Specials, books, crates and bodies, hash 618 (`FloorSettleRules`); living creatures already follow the floor. |
| 61 | [0x00462660 HeroJob_TargetPlayer](../research/functions/00462660.md) | Job 13 target: `+0x40D` thing or strongest player; stale state pointer when no score > 0. | Leave unless a level reaches the all-zero case (ours returns null). | no | Checked: cannot happen on shipped data, every creature scores above 0. No change needed. |
| 62 | [0x0048FCF0 Creature_FightCentre](../research/functions/0048FCF0.md) | Midpoint of creature and live `+0x502` opponent, else own position. | `MusicWorldObserver` (`src/DK2.Presentation/MusicWorldObserver.cs`) join and Recenter: use the midpoint (per-axis sum / 2 truncating). | no (presentation) | Built (`MusicWorldObserver`). |
| 63 | [0x005129A0 GameAction_TagTiles](../research/functions/005129A0.md) | Action 0x28: rectangle tag with sign-extended corner words, clamped by `0x00512A20`. | `PacketLog.PackedTile` (`src/DK2.Tools/PacketLog.cs`) cases 40/41: sign-extend and let `TagTilesCommand.Rect` clamp. | no (decode only) | Built (`PacketLog`). |

## Round 1: rows 1-28

Worked 2026-12-10 to 2026-12-13, hash 587 to 602, one branch per row or pair, each
independently reviewed against DKII.EXE before merging. Nothing was checked against the
running game: every result rests on the binary read and the tests.

| Outcome | Rows |
|---|---|
| Built (hash bump) | 3, 4, 5, 6, 8, 9, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25 |
| Built in the computer keeper (no bump, ADR-0244) | 1, 2 |
| Already mirrored, record corrected | 7 |
| Unreachable on shipped data, recorded and not built | 10, 11, 12, 13, 14, 26, 27, 28 |

**Why the unbuilt rows stay unbuilt.** Row 10: no shipped level gives job 27
(`JailBreakJobOnRealDataTests`). Rows 11-14: no shipped shot uses damage type 3, 4, 5 or
8 (`GameDatabaseTests`). Row 26: nothing in shipped play sends action 0x3A. Row 27: no
shipped control can aim action 0x3C at a body, so a keeper cannot lift a corpse. Row 28:
the senders of action 0x2A need interface flag `+0x13CF`, which nothing found sets.
Rows 26 and 28 rest on a search for direct writes; a computed sender is not excluded.

**Parts of built rows still missing.**
- Row 15: the forced hit on an object and Chicken possession, so every object cast is
  refused before payment (`ObjectCastRefusal`, a recorded deviation); the shot height for
  an object target.
- Row 9: about 25 consumers still treat a dragged casualty as off the map (Q924); object
  dragging still uses the pickup model (Q925); the body path is observation Q923.
- Rows 20-22: the rest of `Heart_OnDestroyed`'s bookkeeping and the local campaign
  collapse `0x004DAE40`; native room capacity counters; front-end option wiring.
- Row 24: the Hero Lair control's creature walk (state 55 only); the hand's three-turn
  slap state is not persisted.
- Row 23: reward placement and some reward branches; the reward type 4 contradiction.
- Row 8: the alert timer `+0x45B` of the busy gate.
- Row 19: the lever command is addressed by tile, not by object.
- Row 6: the speech cancel is presentation, and the 0x8000 branch has no caller.
- Open readings: a dying neutral (row 4); the Magic Door's shot height and Q920-Q921
  (row 5).

**Suspected original defects** found in the round were filed in issue #2 as DK2-062 to
DK2-081, after an independent review or with their review status stated.

## Divergences in built code

BUILT or PARTIAL functions whose C# differs from the binary.

| Function | Our code | Difference | Fix |
|---|---|---|---|
| [0x0044F5D0](../research/functions/0044F5D0.md) | `SlabChain.Added`/`Same` | Terrain id + owner instead of room type + room id + owner | row 45 |
| [0x004536C0](../research/functions/004536C0.md) | `RoomNeedRules.DropTest` | Skips dying creatures still on the chain | row 9 |
| [0x00455CE0](../research/functions/00455CE0.md) | `DeathFallRules.Blocked` | Off-map returns blocked; DK2's depends on the unread vtable `+0x1D8` accessor | none yet |
| [0x00462660](../research/functions/00462660.md) | `StealGoldRules.Arm`, `HeroJobRules.StrongestPlayer` | null where DK2 returns the state pointer | row 61 |
| [0x004755C0](../research/functions/004755C0.md) | `FearRules.AlreadyResponding` | 252 and 254 arms not mirrored; unreachable from `0x004754D0` and the category table | none |
| [0x00491880](../research/functions/00491880.md) | `LairSeeker` guard | Wider guard (Held, Preoccupied, Down) | row 8 |
| [0x004918A0](../research/functions/004918A0.md) | `PrisonRules.HasKeeperBinding` | Eating and payday not gated on it | row 7 |
| [0x0049AAA0](../research/functions/0049AAA0.md) | `TriggerExecutor.EvaluateCreatureCondition` | Signed instead of unsigned percent division | row 40 |
| [0x004BA7D0](../research/functions/004BA7D0.md) | `PortalRules.CreatureCountOfType`, `TriggerExecutor.CreatureCount` | Recount instead of stored count | row 48 |
| [0x004BA900](../research/functions/004BA900.md) | `WorldState` Availabilities | Sparse rows; missing row reads 1 as DK2 | none |
| [0x004BA980](../research/functions/004BA980.md) | `KeeperSpellRules` | Missing spell row refuses the cast | row 17 |
| [0x004BE390](../research/functions/004BE390.md) | `KeeperSpellRules` | Tick-0 cast starts no cooldown | row 16 |
| [0x004BE560](../research/functions/004BE560.md) | `ImpSupplyRules.CreateImpCost` | `IsWorker` count, no `+0x6C` gate | row 42 |
| [0x004C1AE0](../research/functions/004C1AE0.md), [0x004C1B20](../research/functions/004C1B20.md) | `ManaRules` | `IsWorker` instead of type 1 | rows 43-44 |
| [0x004CCD50](../research/functions/004CCD50.md) | `Funnel.Gate` | Throws for a non-neighbour; DK2 returns silently (unreachable on a consistent mesh) | none |
| [0x004D69D0](../research/functions/004D69D0.md) | `CasinoSystem.PullLevers` | Re-toggles a busy lever; per tile lever | row 19 |
| [0x004D7CF0](../research/functions/004D7CF0.md) | `CombatPitSpectatorRules.FightOn` | Position output unused; bool and stamp match | none |
| [0x004E2D40](../research/functions/004E2D40.md) | `JailBreakRules` | Effect and tile refresh not done (presentation) | none |
| [0x004E8BF0](../research/functions/004E8BF0.md) | `DiscoveryRules.SetExplored` | Redraw post not done (presentation) | none |
| [0x004EBF20](../research/functions/004EBF20.md) | `RoomRules.RefundPerTile` | Extra ReturnPercentage gate, two divisions; same on shipped data | row 49 |
| [0x004F1660](../research/functions/004F1660.md) | `TempleSacrificeRules` | Skips zero-ingredient recipes; divide-by-zero clamped | row 41 |
| [0x004F5B00](../research/functions/004F5B00.md), [0x004F5B70](../research/functions/004F5B70.md) | `CrateRules.CrateIn` | Newest-by-Id instead of stored-list order | rows 46-47 |
| [0x00506150](../research/functions/00506150.md) | `PortalRules.PoolLimit`/`PoolRemaining` | Drawn-delta model, no table; equal for the campaign | none |
| [0x005129A0](../research/functions/005129A0.md) | `PacketLog` cases 40/41 | Zero-extends corner words | row 63 |
| [0x005133A0](../research/functions/005133A0.md) | `TempleSacrificeRules.OfferKeeperSpell` | Reached by action 135 at hash/save 601 | row 23 |
| [0x005136E0](../research/functions/005136E0.md) | `SlapObjectCommand` | General object reaction; selector creature walk remains unbuilt | row 24 |
| [0x005180F0](../research/functions/005180F0.md) | `TriggerTree.Resolve` | Throws on duplicate or empty arrays; DK2 falls back to record 0 (unreachable in shipped data) | none |
| [0x00519980](../research/functions/00519980.md) | `TriggerState.Compare` | Throws on op outside 1..6; DK2 returns false (not in shipped data) | none |

## Doc conflicts

Fixed 2026-12-10: all 15 rows were rewritten to the records' readings in the research notes, the older function records and the `WorldState.DamageHeart` comment; the 0050DE50 and 0050E1E0 records carried no conflicting claim.

## Already mirrored

BUILT records (no work):

- `0x00455CA0` -> `DeathFallRules.Mode`; `0x00455CE0` -> `DeathFallRules.Blocked`
- `0x00457780` -> `CombatPitSpectatorRules`, `CreatureJobSystem`
- `0x00471E80` -> `HeroJobRules.Dispatch`
- `0x00488840` -> `CreatureHealthRules.ShouldSleepFromWounds`
- `0x0049A7A0`, `0x0049A7B0` -> `SpellRules.BuffApplies`
- `0x0049A950` -> `TriggerExecutor.AttachCreatureRoot(s)`; `0x0049A980` -> `TriggerExecutor.Walk` (creature)
- `0x004B0620` -> `TriggerAreaConditions` (type 39); `0x004B0CC0` -> `TriggerExecutor.Walk` (area)
- `0x004B7E30` -> `ShotRules.Lobbed`, `VerticalVelocity`
- `0x004BA850`, `0x004BA890` -> `TriggerExecutor.DoorCount`, `TrapCount`
- `0x004BAA10` -> `WorldState.SetAvailability`; `0x004BAE30` -> `WorldState.Availability`, `ResearchTreeRules`
- `0x004BDFC0` -> `CallToArmsRules.Deactivate`; `0x004C0090` -> `CallToArmsRules.IsLive`
- `0x004C1BC0` -> `ManaPressureRules.SelectForRemoval`, `ManaRemovalLifecycle`
- `0x004C30F0` -> `ResearchTreeRules.IsResearchable`
- `0x004D1A20` -> `NavBytes.IsDoor`
- `0x004F1600` -> `TempleSacrificeRules.Offer`, `TempleStep`
- `0x004F85F0` -> `KeeperDirections.AtCreation`; `0x004FC3B0` -> `RoomPlanner.OwnLandOnBoundary`
- `0x005064B0` -> `PortalRules.DrawFromPool`
- `0x00508660`, `0x00508840` -> `TriggerExecutor.SetSubtreeActive`, `TriggerState.SetRecordActive`
- `0x0050FAD0` -> `HeroPartyRules`, `HeroPartyState.SpawnCount`
- `0x00513210`, `0x00513270` -> `PacketLog` cases 50/52, `BlueprintCommands`
- `0x005180F0` -> `TriggerTree.Resolve`; `0x00518150` -> `TriggerExecutor.Walk`; `0x00519980` -> `TriggerState.Compare`

PARTIAL records with nothing to build: `0x004755C0`, `0x004BA900`, `0x004CCD50`,
`0x004D7CF0`, `0x004E2D40`, `0x004E8BF0`, `0x00506150` (see divergences).

Nothing to build (pure helpers, forwarders, host plumbing, or mirrored by omission):
`0x0044F590`, `0x00488710`, `0x00488750`, `0x0049C290`, `0x004B7FC0` (ADR-0206),
`0x004BAA70`, `0x004BAB80`, `0x004BB010`, `0x004BB800`, `0x004BB850` (KeeperAI is a
separate design), `0x004C6930`, `0x004C6A00`, `0x004C7340` (gate handled in row 39),
`0x004C9080`, `0x004CCB30` (edge classes deliberately absent), `0x004D1840`,
`0x004DE610`, `0x004E3E30`, `0x004E5DA0`, `0x004E60A0`, `0x004E66A0`, `0x005080E0`,
`0x00508640` (dead decrement), `0x00509160`, `0x00509230`, `0x00509260`, `0x005092F0`,
`0x00509310`, `0x00509340`.

Not built by decision (ADR-0223, steal states Unreachable): `0x00481EF0`,
`0x00482690`, `0x00482A60`.

## Not gameplay

- [0x0050FD70 World_LoadSavedGame](../research/functions/0050FD70.md) (loader,
  confirmed): wraps `World_RestoreFromFile` (`0x0050E920`) with a loading screen and
  multiplayer turn-driver bookkeeping. `WorldSnapshot.LoadGame` and `SessionLoader`
  restore our own format, not a DK2 `.sav`; nothing to build. Open: turn-driver entry
  (1, 800) and component vtable slots `+0x3C`/`+0x40`.

## Not reviewed

The 451 non-gameplay triage records (plumbing, loader, debug, presentation, network
classes) are status READ from the triage pass only and have not been re-read by a
reviewer.
