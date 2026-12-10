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
were updated with `kb_upsert`. `GameSimulation.HashVersion` is 587 at the time of
writing; every "yes" below means one bump per landed change.

## Todo

One row per gameplay function not fully mirrored that has work. Ordered: shared RNG
stream first, then state written every turn in shipped levels, then player actions,
then paths that depend on unbuilt systems, then modded-data, cheat and presentation
items.

| # | Function | What DK2 does | What to build and where | Hash bump | Open question |
|---|---|---|---|---|---|
| 1 | [0x004F9B90 ComputerPlayer_ReadPositionAttack](../research/functions/004F9B90.md) | Position reader for threat messages 1, 6, 12 and 47. If `Player_RandomRoomOfType` (`0x004C6460`) finds an unruined Prison, it rerolls imprisonment marks. That call takes one `Random_Next(count)` draw and skips ruined rooms. The reader then sums enemy strength within 10 tiles and allied strength within 4, picks the nearest owned drop tile within +/-5, and fills or cancels a response slot. | `KeeperThreatResponder.EvaluatePosition` (`src/DK2.AI/KeeperThreatResponder.cs:169`) tests with `KeeperView.OwnRoomOfType` (first match, no draw, no ruined test). Replace with `_view.RandomRoomOfType(PlayerId, RoomTypeId.Prison, _rng) is not null` (`KeeperView.cs:847` mirrors `0x004C6460`). `EvaluateRoom` (`0x004FA000`) has no Prison test and does not change. Then set BUILT naming KeeperThreatResponder.cs, ThreatEvaluator.cs, KeeperView.cs. | yes (adds a draw) | What world vtable `+0x1FC(x,y)` tests; `IsThreatDropCandidate` has no matching term, `InBounds` may stand in for it, unchecked. |
| 2 | [0x004FE0B0 ComputerPlayer_RespondToAttack](../research/functions/004FE0B0.md) | Computer-keeper event 1: works the current threat slot one creature per allowance step; negative residual lifts a creature to the heart, otherwise drops one on an owned tile near the threat, each creature moving the residual by its level-scaled threat until the sign changes. | (a) `KeeperView.IsThreatDropCandidate` (`src/DK2.AI/KeeperView.cs:706`): add the `Room_IsFloorSlot` (`0x00454110`) rejection (`0x004FE662`, `0x004FE701`, `0x004FE799`). (b) `KeeperResponseQueue.Retire` (`src/DK2.AI/KeeperResponseQueue.cs:80`): zero the residual only on the residual-sign retirements (`0x004FE2FB`, `0x004FE928`); the no-creature and no-candidate retirements (`0x004FE337`, `0x004FE92D`, `0x004FE964`) keep residual and X/Y and only advance the index, decrement the count and zero the allowance. (c) `KeeperThreatResponder.ReplacementSite` (`:447`): never return a column-0 tile; X is the found flag (`0x004FE7FB`); X = 0 or an exhausted spiral (`0x004FE7E4`) moves nothing and keeps the slot but still debits the threat. Then set BUILT. | yes (a, c change drops; b slot state) | Is the stale residual of a retired slot ever hashed or read before a new event overwrites it? If not, (b) alone needs no bump. |
| 3 | [0x004F48E0 Treasury_GoldEffectResponse](../research/functions/004F48E0.md) | Treasury arm of `Room_TypeEffectResponse`: one world `random(100)` per qualifying gold object (kind 2, type 3, def flag 0x40) in the 7x7 box; below 10 creates room-def `+0x423` effect above it. | Add a `Room_TypeEffectResponse` rule beside `FinaleRules.HornyAmbience` (`src/DK2.Simulation/FinaleRules.cs`) with this Treasury arm, drawing from the world stream. | yes (RNG stream) | - |
| 4 | [0x004790A0 Creature_NeutralAdoptSeenOwner](../research/functions/004790A0.md) | NEUTRAL creature after turn 4, not a prisoner: first thing in the world `+8` list owned by neither NEUTRAL nor hero within `|dx|,|dy| <` def `+0x77B` tiles with sight becomes its permanent owner; type marked introduced; state 1. | In the needs step for NEUTRAL creatures (`NeedRules` / creature needs system) add this adoption; owner change through the existing permanent-owner path. | yes | Which things the world `+8` list holds (no class test). |
| 5 | [0x00453A50 Tile_FirstForeignCreature](../research/functions/00453A50.md) | Door_Update arm: for a door with definition `+0xB0` set and turn >= door `+0x105`, scans the 5x5 tiles around it for an attackable (`+0x3EA` bit 0x40), non-dying creature owned by neither the door owner nor NEUTRAL with a sight line from the door. | `DoorSystem` (`src/DK2.Simulation/Systems/DoorSystem.cs`): add the scan once its consumer is read. | yes | What the found flag drives; what definition `+0xB0` is. |
| 6 | [0x004C53F0 PlayerMessageQueue_RemoveMatching](../research/functions/004C53F0.md) | Before a Prison lock/unlock message (62/63) is posted, removes the recipient's active 62 and 63 messages; for the local player also cancels a queued speech line. | `PlayerMessages.Post` (`src/DK2.Simulation/PlayerMessages.cs`): for PrisonLocked/PrisonUnlocked first remove that recipient's active PrisonLocked and PrisonUnlocked messages. | yes (messages hashed) | - |
| 7 | [0x004918A0 Creature_IsNotImprisoned](../research/functions/004918A0.md) | True when keeper-binding word `+0x3CB` (PrisonOwner, shared by Prison, Torture and Combat Pit) is 0; gates eating and payday collect. | Gate the `CreatureEatSystem` eat attempt and the `PaydaySystem` collect on `!PrisonRules.HasKeeperBinding(creature)`. | yes, if torture or pit creatures reach either path | - |
| 8 | [0x00491880 Creature_IsFreeAndActive](../research/functions/00491880.md) | 1 when PrisonOwner is 0 and the creature is not CreatureDying. | `LairSeeker` (`src/DK2.Simulation/Systems/LairSeeker.cs`): narrow the guard (Held, Imprisoned, Down, Preoccupied) to PrisonOwner == 0 and not dying; check what else stops a held or preoccupied creature first. | yes (lair timing) | - |
| 9 | [0x004536C0 Tile_CountCreatures](../research/functions/004536C0.md) | Adds the count of every class-0 thing on a tile chain, dying ones included. | `RoomNeedRules.DropTest` (`src/DK2.Simulation/RoomNeedRules.cs`): count dying creatures still linked to the tile. | yes | - |
| 10 | [0x0046E8E0 Job_JailBreak](../research/functions/0046E8E0.md) | Job 27: first thing in the player's list held in a Prison (PrisonOwner set, on a Prison tile) whose entry point is reachable (`0x00471630` flags 0x40); route there with state 1 flags 0x41. | `HeroJobRules.Dispatch`: add a JailBreak arm, or record job 27 Unreachable after a shipped-level scan. | yes | - |
| 11 | [0x004AC3C0 Shot_ApplyAreaDamage](../research/functions/004AC3C0.md) | Per-tick area damage by DamageType 1/2/3/4/8. | `ShotRules` (`src/DK2.Simulation/Combat/ShotRules.cs`) has types 1/2 only. First scan shipped `Shots.kwd` for types 3, 4, 8; build rows 12-14 for those in use, else record them inert. | yes, if used | - |
| 12 | [0x004AC940 Shot_AreaDamageDecaying](../research/functions/004AC940.md) | Type 3: `data1 * remainingLife / def+0x47` over a `def+0x3B >> 12` square; non-owner creatures without `+0x445`, doors (4), objects (2); not traps. | `ShotRules`: DamageType 3 arm. | yes, if used | - |
| 13 | [0x004ACAF0 Shot_AreaDamageExpanding](../research/functions/004ACAF0.md) | Type 4: full data1 per tick over a filled square of radius `(def+0x47 - +0x40) * (data2 >> 12) / def+0x47`; victims as type 3. | `ShotRules`: DamageType 4 arm. | yes, if used | `+0x40` lifetime versus hit count. |
| 14 | [0x004ACCA0 Shot_AreaDamageWalls](../research/functions/004ACCA0.md) | Type 8: data1 of dig work to diggable wall tiles in a `data2 >> 12` square via `Tile_ApplyWork`. | `ShotRules`: DamageType 8 arm through the tile-work rules. | yes, if used | Owner reading of the 3rd argument is shape-based. |
| 15 | [0x004BBBC0 Player_CanCastSpellOnThing](../research/functions/004BBBC0.md) | Object-target (class 2) keeper-spell gate: spell defined (`World_HasKeeperSpell`), scaled cost affordable, cooldown over, target live, location and target checks. | `KeeperSpellRules.CanCastOnObject` (`src/DK2.Simulation/KeeperSpellRules.cs`); route object-target casts through it. | yes | - |
| 16 | [0x004BE390 Player_SpellCooldownRemaining](../research/functions/004BE390.md) | Turns left on a keeper spell's cooldown, measured from the stored game turn. | `KeeperSpellRules` cast paths: store tick + 1 as `LastCastTick` and compare against it, so a tick-0 cast starts a cooldown. | yes (tick-0 cast only) | - |
| 17 | [0x004BA980 Player_InitSpellTable](../research/functions/004BA980.md) | Dense 17-byte row per spell: availability 1, last cast 0, Upgraded 0. | `KeeperSpellRules.CanCast` / `CanCastAtPlace`: treat a missing spell row as that default row instead of `NoSpellEntry`, or seed a row per defined spell. | yes, if a level leaves a spell out | - |
| 18 | [0x00513DC0 GameAction_SetRescuePriority](../research/functions/00513DC0.md) | Action 0x6A: only if the issuer owns a Prison and the slot is a live creature, set or clear the issuer bit in creature `+0x3F7`. | `RescuePrioritySystem.Execute` (`src/DK2.Simulation/Systems/RescuePrioritySystem.cs`): skip when the issuer owns no Prison room. | yes | - |
| 19 | [0x004D69D0 Room_ToggleCasinoLevers](../research/functions/004D69D0.md) | Toggles each idle type-0x5F object in the room's `+0xE` list per room state. | `CasinoSystem.PullLevers` (`src/DK2.Simulation/Systems/CasinoSystem.cs`): toggle only a lever with ProcessState 0 (a second command in one tick is ignored); per room rather than per tile if multi-lever Casinos exist. | yes | - |
| 20 | [0x004BCA40 Player_DropAllInHand](../research/functions/004BCA40.md) | On Heart loss drops every held thing, top first, at its own position through `Hand_Drop`. | `DungeonHeartSystem` heart-destroyed handling: drop through the `HandSystem` drop path (state 0x4C, held bit cleared, drop turn stamped, `+0xF4`/`+0x102` equivalents zeroed), clear creature flag bit 5. | yes | - |
| 21 | [0x004E0110 Room_UnlinkAllStoredObjects](../research/functions/004E0110.md) | Empties the stored-object list of the defeated player's first listed room via `Room_UnlinkObject`. | `DefeatRules.OnDeathTurn` / heart-destroyed path: after deleting auto-placed objects, unlink that room's stored objects (membership and capacity). | yes | Is the first listed room always the Dungeon Heart; what does its list hold then? |
| 22 | [0x004DA4E0 Player_ReassignUnroomedTiles](../research/functions/004DA4E0.md) | Re-owns the defeated player's unroomed tiles in its dungeon rectangle to Heart_OnDestroyed's player argument, keeping terrain. | When Heart_OnDestroyed is modelled (`DungeonHeartSystem`): hand those tiles over via the terrain setter. | yes | Which player the argument is in play; in which modes the branch runs. |
| 23 | [0x005133A0 GameAction_TempleOfferSpell](../research/functions/005133A0.md) | Action 0x87: records a kind-3 offering in the room under the point, matches Temple recipes, gives the first reward or posts message 0x47 v1 to the room owner. | `OfferSpellToTempleCommand` + `PacketLog` case 135; system finds the room and calls `TempleSacrificeRules.OfferKeeperSpell` (exists, unreached); no Temple, owner or cost test. | yes | Candidate original defect (unfiled): no Temple, owner or payment test. |
| 24 | [0x005136E0 GameAction_SlapObject](../research/functions/005136E0.md) | Action 0x3F: any live class-2 object enters hand state 6 (slap); no object-type test. | Generalise `RemoveCallToArmsCommand` (`src/DK2.Simulation/Commands/KeeperSpellCommands.cs`) into a slap-object command dispatching by type as `Object_ReactToSlap` (`0x0049C2A0`): knockback, Hero Lair walk, Call To Arms removal. | yes | - |
| 25 | [0x004A7E70 Trap_OnSlapped](../research/functions/004A7E70.md) | Trap reaction to action 0x40: readiness test; no mana gives effect + warning, else fires a shot one tile along the heading with no target; always +1 player slap count. | `SlapTrap` command in `HandSystem` using `TrapRules` readiness. | yes | - |
| 26 | [0x005134E0 GameAction_PickUpCreatures](../research/functions/005134E0.md) | Action 0x3A: up to six creature ids; each live class-0 non-dying one is prepared and picked up. | Multi-pick-up command in `HandSystem` running the single `PickUpCreatureCommand` path per id. | yes | Issuer of 0x3A unread. |
| 27 | [0x00513600 GameAction_HandEnterState3](../research/functions/00513600.md) | Action 0x3C: live class-6 dead body enters hand state 3. | Lift-dead-body command in `HandSystem`. | yes | State-3 enter callback in `0x006E50B8` unread. |
| 28 | [0x00512EE0 GameAction_TagGoldVein](../research/functions/00512EE0.md) | Action 0x2A: scanline flood fill over connected taggable gold (terrain `+0x17B` bit 3); dword `+4` nonzero raises the kind-2 task per tile, zero removes it. | `PacketLog` case 42 + `TagGoldVeinCommand` next to `TagTilesCommand` (`src/DK2.Simulation/Commands/TileCommands.cs`). | yes | - |
| 29 | [0x005141B0 GameAction_GiveMana](../research/functions/005141B0.md) | Action 0x78: moves min(request, issuer mana) from issuer to target with clamped adds; message 0x52 v6/v7. | `GiveManaCommand` (multiplayer gift). | yes | Candidate original defect (unfiled): no sign, target-validity or target != issuer test. |
| 30 | [0x00512770 GameAction_SetTileTerrain](../research/functions/00512770.md) | Action 0x2B: `Tile_SetTerrain(x, y, terrain, owner, 1, 1)`, no ownership or cost test. | Only if 0x2B is issued in play: `SetTileTerrainCommand` + `PacketLog` case 43. | yes | Issuer of 0x2B unread. |
| 31 | [0x004A3E90 TriggerObject_WalkChildren](../research/functions/004A3E90.md) | Object trigger child walker with world evaluator and dispatcher; type 0x12 false. | Object `TriggerContext` + `FireObjectEvent` in `TriggerExecutor`. | yes | - |
| 32 | [0x004B5980 Shot_CollideFilterObject1D](../research/functions/004B5980.md) | `Shot_Collide` filter: object TypeId 0x1D (Training Target), MapWhoType != 2. | Read `0x00451570`, then add the Training Target case to `ShotRules` collision. | yes, if shots hit it | What `0x00451570` does with the filter. |
| 33 | [0x004A67C0 Door_ChangeOwner](../research/functions/004A67C0.md) | Door slot `+0x24`: clear nav byte, unlink, relink to new owner, rewrite nav byte. | If reachable: `DoorSystem.ChangeOwner`. | yes | Is slot `+0x24` called in shipped play? |
| 34 | [0x00477B10 CreatureStateObj_AddHungerNeed](../research/functions/00477B10.md) | Adds its argument to state object `+0x4C` HungerNeed. | When trigger action arm `0x0049AE90` and the code near `0x004AE7F0` are built: add level-scaled HungerFill to `CreatureState.HungerNeed`. | yes | - |
| 35 | [0x0048F1D0 Creature_SixthOfMaxHealth](../research/functions/0048F1D0.md) | Level-scaled max health / 6. | When the collapsed-arrival path (`0x00518C72`, `Level_LoadGoodCreature`) is built: cap health at max / 6. | yes | - |
| 36 | [0x00506460 CreaturePool_Add](../research/functions/00506460.md) | Adds to a type's pool count (descending search, no clamp). | When skirmish startup (`0x0050CA48`) is built: add each profile entry's count in `PortalRules`. | yes (skirmish) | - |
| 37 | [0x00506520 CreaturePool_ClearType](../research/functions/00506520.md) | Sets a type's pool count to 0. | Skirmish startup: clear each profile type before the add. | yes (skirmish) | - |
| 38 | [0x004E59B0 Room_RelinkTileObjects](../research/functions/004E59B0.md) | Re-adds tile objects with `+0x133` set and no room link to the auto-placed list. | Tracked on [004E5650](../research/functions/004E5650.md): re-own non-coop auto-placed objects in `RoomHealthRules.TransferOwnership` / `HatcheryRules`. | yes | - |
| 39 | [0x004C7360 Player_HasQueuedSale](../research/functions/004C7360.md) | True when any of three queued sales at `+0xE97` is set; with `0x004C7340` withholds messages 41/42/43. | `RoomNeedRules.NoLairFor` / `NoHatcheryFor`: withhold while a `RoomSellWaveState` or build wave is queued; fix the stale "never queued" remarks (ADR-0653). | no, unless message state is hashed | - |
| 40 | [0x0049AAA0 TriggerCreature_EvaluateCondition](../research/functions/0049AAA0.md) | Creature conditions: health %, purse % of MaxGoldHeld (type 0x25), level; else player evaluator; unsigned DIV. | `TriggerExecutor.EvaluateCreatureCondition`: unsigned division for types 36/37. | yes, only if negative health is evaluated | - |
| 41 | [0x004F1660 Temple_MatchRecipe](../research/functions/004F1660.md) | Matches the last n offerings; a zero-ingredient recipe always matches. | `TempleSacrificeRules`: drop the count == 0 skip if a shipped recipe has none. | yes, if such data exists | - |
| 42 | [0x004BE560 Player_SpellManaCost](../research/functions/004BE560.md) | Create Imp cost scales with owned creatures of the Create Imp shot's type; gated on shot byte `+0x6C == 1`. | `ImpSupplyRules.ImpCount`: count by that creature type, not `IsWorker`; apply the gate. | yes (modded data only) | - |
| 43 | [0x004C1AE0 Player_AddImpUpkeep](../research/functions/004C1AE0.md) | Adds Imp upkeep; both callers gate on creature type 1. | `ManaRules.ImpAndTrapUpkeepPerSecondByPlayerIndex`: gate on type id 1, not `IsWorker`. | yes (modded data only) | - |
| 44 | [0x004C1B20 Player_RemoveImpUpkeep](../research/functions/004C1B20.md) | Inverse of `0x004C1AE0`, type 1 only. | As row 43. | yes (modded data only) | - |
| 45 | [0x0044F5D0 Map_TileIsRoomTypeOfOwner](../research/functions/0044F5D0.md) | 1 when the tile has a room of the given type and owner. | Optional: `SlabChain.Same` (`src/DK2.Simulation/SlabChain.cs`) tests room type + nonzero room id + owner instead of terrain id. | only if terrain and room type stop being 1:1 | - |
| 46 | [0x004F5B00 Room_FindStoredTrapCrate](../research/functions/004F5B00.md) | First stored crate with kind 1 (trap) and the given type, in list order. | `CrateRules.CrateIn`: walk stored-list order instead of newest-by-Id, only if they diverge. | only if selection changes | - |
| 47 | [0x004F5B70 Room_FindStoredDoorCrate](../research/functions/004F5B70.md) | Same with kind 0 (door). | As row 46. | only if selection changes | - |
| 48 | [0x004BA7D0 Player_GetCreatureCountOfType](../research/functions/004BA7D0.md) | Descending linear scan of the 13-byte creature table; returns stored count `+9`. | Optional: per-player type count kept at link/unlink instead of recounting (Q268). | yes, if adopted | - |
| 49 | [0x004EBF20 RoomDef_SellValue](../research/functions/004EBF20.md) | Price `+0x43F` x var 104 / 100 (signed). | Optional: drop the extra ReturnPercentage gate in `RoomRules.RefundPerTile` (same result on shipped data); record and mirror the value-total caller `0x004BA2D0`. | no | - |
| 50 | [0x004DCE30 Player_CountRoomsOfType](../research/functions/004DCE30.md) | Counts the player's rooms of a type. | Verify `Player_UpdateEntranceAttractionNotice` uses the same portal count as `PortalSystem.OwnedRooms`. | no | - |
| 51 | [0x00452710 Map_FindFarthestVisibleTile](../research/functions/00452710.md) | Farthest in-map, visible, unflagged tile centre in a (2r+1) square, else the point. | Build only once the vtable caller of world wrapper `0x00509750` is identified. | yes, when built | Caller unknown. |
| 52 | [0x004A55B0 Door_RefreshNavAndVisibility](../research/functions/004A55B0.md) | Door slot `+0x10`: after base hook, rewrite nav byte (built) and update visibility. | If it is load rebuild: make load rewrite a built door's nav byte and visibility. | no | Who calls door slot `+0x10`? |
| 53 | [0x00505830 GameAction_IssueBundle43To4B](../research/functions/00505830.md) | Action 0x42 (cheat): dispatches 0x43-0x4B: money/mana 10000, availabilities 0x45-0x48, all blueprints, map reveal. | Only if cheats are wanted: cheat command in `src/DK2.Simulation/Commands` (`CommandCodec`). | yes | Who queues 0x42. |
| 54 | [0x00505C90 GameAction_CompleteAllTrapBlueprints](../research/functions/00505C90.md) | Action 0x49: finishes every blueprint trap of the requester. | Cheat command running `TrapRules` completion per blueprint trap. | yes | - |
| 55 | [0x00505D00 GameAction_CompleteAllDoorBlueprints](../research/functions/00505D00.md) | Action 0x4A: `Door_SetConstruction(0)` on each blueprint door. | Cheat command via `DoorRules`. | yes | - |
| 56 | [0x00505DA0 GameAction_SetHeartInvulnerable](../research/functions/00505DA0.md) | Action 0x4C: sets player `+0x76` bit 0x10 (DungeonHeartIsInvulnerable). | Cheat: per-player flag checked at the top of `WorldState.DamageHeart`. | yes | - |
| 57 | [0x00505E80 GameAction_ZeroHeroCreatureHealth](../research/functions/00505E80.md) | Action 0x4F: `Thing_ZeroHealth` on every hero creature. | Cheat command through the normal death path. | yes | - |
| 58 | [0x00505F80 GameAction_IssueBundle4FTo51](../research/functions/00505F80.md) | Action 0x52: dispatches 0x4F, 0x50, 0x51. | Cheat command zeroing hero and other players' creatures. | yes | - |
| 59 | [0x00506050 GameAction_ZeroEnemyHeartHealth](../research/functions/00506050.md) | Action 0x53: `Thing_ZeroHealth` on each other non-global player's first heart. | Cheat command through the `WorldState` heart path. | yes | - |
| 60 | [0x004EDF20 Tile_SnapThingsToFloor](../research/functions/004EDF20.md) | Re-snaps things on a tile to the recomputed floor height. | Only if the simulation gains per-thing height. | no | - |
| 61 | [0x00462660 HeroJob_TargetPlayer](../research/functions/00462660.md) | Job 13 target: `+0x40D` thing or strongest player; stale state pointer when no score > 0. | Leave unless a level reaches the all-zero case (ours returns null). | no | - |
| 62 | [0x0048FCF0 Creature_FightCentre](../research/functions/0048FCF0.md) | Midpoint of creature and live `+0x502` opponent, else own position. | `MusicWorldObserver` (`src/DK2.Presentation/MusicWorldObserver.cs`) join and Recenter: use the midpoint (per-axis sum / 2 truncating). | no (presentation) | - |
| 63 | [0x005129A0 GameAction_TagTiles](../research/functions/005129A0.md) | Action 0x28: rectangle tag with sign-extended corner words, clamped by `0x00512A20`. | `PacketLog.PackedTile` (`src/DK2.Tools/PacketLog.cs`) cases 40/41: sign-extend and let `TagTilesCommand.Rect` clamp. | no (decode only) | - |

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
| [0x005133A0](../research/functions/005133A0.md) | `TempleSacrificeRules.OfferKeeperSpell` | Not reached by any command | row 23 |
| [0x005136E0](../research/functions/005136E0.md) | `RemoveCallToArmsCommand` | Call To Arms flag only; DK2 slaps any object | row 24 |
| [0x00513DC0](../research/functions/00513DC0.md) | `RescuePrioritySystem` | No Prison-owned guard | row 18 |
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
