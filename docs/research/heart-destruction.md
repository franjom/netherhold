---
systems: [rooms, campaign-triggers]
---
# Dungeon Heart destruction

## Native trigger (STRONGLY INFERRED, 2026-11-01)

The destruction visual is an object death effect, independent of the Heart room's
opening and ruin clocks. `0x0049B1C0` enables object runtime `+0x146` bit 0.
In `0x0049BD20`, `0x0049BDA6..0x0049BDE5` requests definition word `+0x119`
when health is nonpositive, that bit is set and the effect id is nonzero. The
request carries the object's position, heading and owner. `0x0049DD60` copies
expanded-reader `+0x3D6` (file `+0x356`) to definition `+0x119`.

The shipped Heart definition (object 13) has death effect **76**. Its ordinary
floor resource remains `Dungeon centre`; no separate object art slot needs to
be selected. The builder `0x004DB700` creates the Heart at slab-chain index 12,
tile centre, requested Z0 and heading 0. Its centre entry in the position table
(`0x004EFBE0`) writes piece 0x40; `0x004545C0` at `0x00454626..0x0045462C`
returns floor 0 there. Linkage through `0x004B4E70` and `0x004B5020` therefore
preserves physical Z0, which the death request forwards unchanged. The ordinary
front-end prop floor 0x1000 does not establish the central Heart's height.
The effect floor callback must also retain this pit rather than lift the request.

The world thing sweep `0x004B7830` updates creatures and shots before objects,
then removes dead things in a second pass. The object's cleanup slot
`0x0049BEC0` delegates to `0x004B7B10`. Before destruction, `0x0049B5E0`
removes the Heart's three type 94 pillars and runs `0x004DA560`, which performs
keeper bookkeeping. The immediate cleanup
does not delete type 86 Arches, type 88 Steps or type 100 Obstacle.

The later room ruin is separate: `0x004D9A60` waits until after its opening
interval before noticing the missing Heart. `0x004E9130` case 5 sets the ruin
bit and refreshes tiles. Only its case 20 deletes room objects directly.
The ruin belongs to the room and survives a change of owner (win-and-defeat.md section 4, ADR-0662).
The fallen keeper's death turn deletes the Arches, Steps and old Obstacle with every other automatic thing of the
kept rooms, and makes one new Obstacle on the centre (`0x004DAC54`-`0x004DACBE`, `0x004E6BC0`; win-and-defeat.md
section 7). A Heart that dies with no killer recorded skips that turn, so its things stay (Q715).

## Hand cleanup (hash/save 599)

The independently reviewed binary contract is recorded in
[Player_DropAllInHand](functions/004BCA40.md) and
[Hand_Drop](functions/004BC710.md). The call at `0x004DA715` precedes
destruction credit at `0x004DA7B2`; it is separate from the later verdict and ruin.

`HeartDestructionSystem` now runs after creature removal, before rooms and the
keeper verdict. It empties the hand through shared `HandSystem` release cores,
top first, at each thing's current own position with the native height clamp.
It suppresses a creature's corpse, then zeros health for creatures and objects.
The drop turn keeps state 76 with no extra gravity or heading step; the next
creature-removal walk performs counted death bookkeeping without a rescue window
or corpse. Destruction credit follows the hand cleanup. No state field was added.

The cores preserve the modeled Lair/Chicken ownership changes and zero heading.
The keeper's persistent hover target (`+0x196`) and the separate `+0x102` angle
are not represented. Generic object removal and its same-pass/list-position
timing remain unbuilt. Pickup does not relocate own coordinates to the cursor;
this does not establish that a held object's physics is frozen
([Object_Update](functions/0049BD20.md)). Native off-map cell access is unchecked,
so safe or defined off-map parity is not established.

`HeartHandDropTests` covers empty/mixed hands, exact positions and stack order,
height clamps, terrain bypass, ownership, cleanup/credit/verdict order, delayed
creature removal and later pickup/drop commands. All ten `scenarios/keepers/`
runs retained identical event, command and world outputs against hash 598;
this is remake regression evidence, not a native comparison.

## The scene over a fallen Heart (hash/save 655)

After `0x004DA560` the Heart's removal posts three view actions for the local
player, outside multiplayer (`0x0049B7D3`-`0x0049B8A7`): `0x74` with 1 (letterbox),
`0x73` with path 150 at the Heart's tile, and `0x84`, which empties the view once
the path is over. The path is refused while another plays or the keeper possesses
(`0x0044A370`); the letterbox and `0x84` are not. `HeartDestructionSystem.ShowFall`
does the same. The verdict falls in the same turn, and the first frame without a
path then leaves the level without a key (`0x00403A52`-`0x00403AD0`,
`CampaignResultFlow.LossLeaves`); Escape or Space ends the path early. `VerdictOrderTests`
runs the final blow through both. In the Godot game (2026-12-30, Level 10 loaded
from a save whose Heart dies next turn) the path played for 99 turns and the level
then left for the results page. No native frame of a defeat was compared.

## Mana transfer (hash/save 643)
`HeartDestructionSystem` now calls `ManaRules.TransferHeartMana`; the transfer order, eligibility and full one-shot accounting are recorded in [004DA560](functions/004DA560.md). The saved/hashed `PlayerState.OneShotManaGained` feeds [shown income](functions/004C1770.md). Both one-shot words reset when an eligible keeper reaches [mana recomputation](functions/004C10E0.md); hash/save 644 now applies the fallen-keeper caller guard (Q1893). Other gain producers and payment gaps remain open.
`HeartManaTransferTests` covers actual Level 10 campaign/skirmish Heart blows, a hero destroyer's Heart count and loser debit, capped credits with full totals, zero mana, self/missing/absent destroyers, simultaneous Level 17 falls, save/load with equal hashes through payment, and the still-standing winner's resource view before and after reset. Every destruction case requires the owner's HeartDestroyed message. Gate/accounting/reset counterfactuals and skipping the handler fail their matching checks. Fallen post-transfer-turn totals are covered separately by `FallenKeeperServicesTests`; hero end-of-turn mana remains outside these assertions ([caller scope](functions/004DA560.md), Q1882). These are remake regressions, not native runtime confirmation. Artifact and completed playbook proof status are in [hash versions](hash-versions.md).
## Keeper services after Heart loss (hash/save 644)
`KeeperServiceRules` now governs mana, research selection, free Imp supply, queued build/sell drains, the hand timer, wall deterioration and the refresh clock. The ordinary-service predicate and free-Imp exception are recorded in [004BB2A0](functions/004BB2A0.md): bit 19 suppresses free Imps among those services, while its separate standing-count use and the bit-22 award test are built at 645 ([scope](#last-keeper-award-hashsave-645)). [004C0120](functions/004C0120.md) owns continuation; capture/import preserves its existing mirrors ([resync contract](resync-heart-terminal.md#scope-and-representation)). Computer AI keeps its separate caller guard ([004B9EC0](functions/004B9EC0.md)). Recharge and per-keeper ordering remain Q1892/Q1382; the other payment and hero-player gaps are unchanged.
`FallenKeeperServicesTests` exercises Heart loss through the default pipeline in Campaign and Skirmish, retained mana/loss and research/wave/free-Imp state, continuation after conquest, victory and loss to heroes, killer-zero service, a prepared pickup, other keepers and saved continuation. Frozen waves and the pending free-Imp deadline are retained baseline-green guard coverage; continuation drain eligibility is changed behavior. The no-orders-after-verdict AI test is also baseline-green coverage: a same-keeper, same-turn Playing control issues an acknowledgement, and removing the AI status guard makes the negative assertion fail. The 17 focused cases and ten paired service counterfactuals are remake regression evidence, not native runtime confirmation. Current artifact validation is in [hash versions](hash-versions.md); the completed clean-commit Level 1 proof is in [playbook metadata](../../knowledge/playbooks/level1.yaml).
## Last-keeper award (hash/save 645)
`DungeonHeartSystem.AwardLastKeeperStanding` now applies the existing continuation flags to its count and award checks; [004BB2A0](functions/004BB2A0.md) owns the binary evidence. Hash/save 646 also restores [verdict-before-consequences sampling](level-statistics.md#1-life-cycle); Q1895 retains only real combat-attack-to-verdict coverage. No new state fields or AI, alliance or general verdict-rule changes are involved.
`LastKeeperAwardTests` uses default-pipeline Heart destruction and continuation. The three-keeper Level 17 case uniquely checks the `last keeper standing` callback; the continued-winner refusal observes the rival's later fallen tail through its `worker_killed` event. A bit-22-only keeper still counts. Ordinary Skirmish victory and Campaign non-award controls remain; the ordinary victory control can also win through `VerdictRules` and does not isolate this tail. All five cases pass, and removing either new check or substituting bit 22 for the count fails the matching regression. These are remake regressions, not native runtime confirmation.
## Dungeon handover (hash/save 600)
STRONGLY INFERRED from the whole `0x004DA560` read and the caller gates:
mode 2 is skirmish (front-end command 0x5A), mode 3 multiplayer. With session
setting `0x0075AE9F` equal to 2 and a live, distinct killer, the cleanup hands
every non-Heart room to that player through `0x004E5650`, then calls
[Player_ReassignUnroomedTiles](functions/004DA4E0.md). This keeps each eligible
tile's terrain but changes its owner and resets terrain starting health. The
inclusive owned-area rectangle is expanded, never reduced on land loss; its
writers and margin are in [004BA720](functions/004BA720.md) and
[004C5F60](functions/004C5F60.md). Campaign mode 1 and MPD mode 4 skip this arm.
`HeartDestructionSystem` now calls `HeartDungeonTransferRules` after destruction
credit, before room frames and the later `DefeatRules` tail. Persisted
`HeartDefeatDisposition.TransferDungeon` selects it explicitly on the host. The
native setting and its default are in [skirmish-startup.md](skirmish-startup.md); `SkirmishSettings.LoseHeart` carries it, and the lobby screen and
random-Specials setting 1 remain unbuilt. This does not replace the later
neutral/destroyed-terrain consequence; transferred tiles no longer belong to
the defeated player when that later walk checks them.
Door/trap ownership is retained across the handover; see the
[ownership caller census](doors-and-traps.md#owner-change-reachability-rows-3233-audit).
The later general defeat tail deletes auto objects and unlinks represented stored
memberships from every retained room; see [cleanup scope](functions/004E0110.md).

`HeartDungeonTransferTests` covers mode/setting gates, rectangle boundaries,
room and foreign-owner exclusions, unchanged terrain, health reset, local
exploration and non-default save/hash/presentation-copy state.
## Campaign Portal Gem (hash/save 642)
`HeartDestructionSystem` now calls `HeartPortalGemRules`; the existing `FinaleRules` finds the resulting gem and runs its pickup/win sequence. The branch and its eligibility, ownership and placement evidence live in [004DA560](functions/004DA560.md). The saved room-local `TileState.HeartPortalGemCreated` flag selects the ruined floor ([004463B0](functions/004463B0.md)) and survives capture ([004E5650](functions/004E5650.md)).
`HeartPortalGemTests` exercises Level 10 through Reaper pickup, Level 17 first/last Hearts, the winning-keeper count, mode/local-Heart exclusions, and save-to-pickup. The flag exclusion kills the last enemy Heart on unflagged Level 7 and checks that existing gem IDs remain unchanged; Level 4 separately checks only its startup Lord-carried gem. Exclusion cases assert a live target before the fall and zero Heart health with a matching death tick afterward. Counterfactuals for each flag, mode, local-Heart and keeper-count gate fail the corresponding exclusion. `RoomFloorTests` covers the floor choice and capture. These are remake regressions; native runtime confirmation for Q656 remains outstanding. Hash/save and artifact validation are in [hash versions](hash-versions.md).
## Authored effect graph (STRONGLY INFERRED shipped data)

Effect 76, `Heart Explosion Effect`, generates effects 74, 68 and 299. Effect 68
generates 75; effect 299 also starts next-effect 300. Their elements include sparks,
rock chips, fireballs, explosions and smoke. Effect 300 uses group resource
`Group_dharch` and element 512 for Heart mesh debris. The existing group-particle
renderer supplies each group's mesh, offset and motion for this authored chain.

## Level 7 and replenishment

The shipped map gives keeper 4 Gormagon a 1% Heart at (22,13), three nearby Giants
and no initial creatures. Keeper 3 starts with four Imps and a full Heart at
(5,15). Keeper 4 remains an active player. The supply mismatch and exact native
deadline are documented in [imps-and-mana.md](imps-and-mana.md); a weak-Heart or
Level 7-specific exclusion would be unsupported.

## Reference cross-check

OpenKeeper revision `f45c0219be5af51c6694a28a32e52568e17cfa0d` was consulted
for facts only. Its object reader corroborates the adjacent slap/death/idle
effect words. The inspected Heart construction code has commented decay-art
references; the native object-update trigger above establishes the implemented
destruction path independently. See THIRD-PARTY-NOTICES.md.

## Implementation and validation (ADR-0620, integrated hash/save 364)

| Branch | Previous remake | Corrected remake |
|---|---|---|
| Object definition/update, `0x0049DD60` / `0x0049BD20` | Death word omitted; no Heart death request | Reader/writer preserve DeathEffectId; the lethal turn requests the authored effect once, including during the opening and with killer 0 |
| Physical floor, `0x004545C0` / `0x004EFBE0` | Effect floor callback lifted the Heart pit to ordinary height 4096 | Death forwards physical Z0; the callback preserves centre 0 and rim 4096 before and after ruin |
| Immediate cleanup, `0x0049B5E0` | Heart and pillars stayed until room ruin | Keeper Heart 13/pillars 94 leave the view at death; nonkeeper default health is not treated as a death observation |
| Supply initialization/opening, `0x004B8640` / `0x004D9ECD` | Zero deadline; opening write omitted | Disabled deadline and native opening arming; see [Imp supply](imps-and-mana.md) |
| Supply comparison/update, `0x004BB497` / `0x004BB57E` | Modern-tick/non-strict timing | Strict native-turn deadline with 32-bit wrap |
| Player walk, `0x004C2310` | Sorted player-slot order | Active-player order |

The effect consumes the existing presentation RNG stream. Free-cast placement follows
the native ring (ADR-0630), and the imp comes from the cast's shot the next turn, newest shot
first (ADR-0635, Q716); the decorations go on the death turn (Q715). No native pixel or destruction-timing comparison is established.

Regression coverage includes `DungeonHeartTests.ObjectUpdate0049BD20RequestsTheAuthoredHeartDeathEffectBeforeTheOpeningEnds`
and its nonlethal/initial-ruin controls, `WorldViewTests.HeartDeath0049B5E0RemovesTheHeartAndPillarsBeforeTheRoomRuins`,
the nonkeeper model-boundary control, `ClaimAndBedEffectTests.HeartPit004545C0KeepsTheEffectFloorAtZeroBeforeAndAfterRuin`,
and `EffectChainTests.HeartDeath0049BD20RunsTheShippedExplosionGraphAndArchDebrisToCompletion`.
`ImpSupplyTests` covers opening, strict deadline, active order, initial ruin and
`FreeCast004BB57EWrapsTheStoredNativeDeadlineToThirtyTwoBits`; the two actual-map
`HeartStartOnRealDataTests.LevelSevenGiantsDestroyTheRivalsHeartWithoutAnOpeningFreeImp`
and `LevelSevenLiveRivalsFreeSupplyArmsAfterTheHeartOpening` cover the doomed and
live-Heart controls.
The data overlay regression checks the newly decoded/written death word.

### Historical standalone branch verification

The broad functional run preceded final identifier allocation and the Z0 floor
correction. At provisional hash/save 362 it recorded 7,486 passed, 2 failed, 30 skipped
(7,518 total): Simulation 4,250/0, Presentation 1,407/0 and Data 502/0. Its failures
were the pre-existing Level 18 grant-count assertion (expected 39/13, actual 36/12,
identical on master) and a two-job watchdog timing assertion; the watchdog passed
isolated on both branch and master. The former Q520 data/behavior failures did
not reproduce against this install.

After the corrected Z0 change at hash/save 363, the Release build had zero
warnings/errors; all 4,250 Simulation tests and 11 HeartStart/Journal/Snapshot
Behavior tests passed, including the pin and actual Level 7 request height.
Two complete Presentation attempts each had 1,408 passed/1 allocation failure:
`ClassicObjectLightTests.WarmDynamicPublicationAndGatherAllocateNothing` first,
then `BottomPanelViewTests.CaptureIsReadOnlyAndAllocatesNothingAfterConstruction`.
The light control passed isolated on both branch and master; the BottomPanel
control failed with the same 88-byte allocation on both. Excluding only these
two performance controls, all 1,407 functional Presentation cases passed,
including the two new pit-floor cases.

The standalone hash/save-363 corrected Z0 Play Mode probe uses the Level 7 flyby: the rival
Heart dies at modern tick 13 during the path, requests effect 76 once at raw Z0
and receives zero free Imps. It records 20 original debris meshes, peak 336
explosion sprites, 7,265 changed pixels in the frozen geometry/control pair,
60 PNGs and expiry within 20 seconds after death. The control removes particle
geometry collectively; effect lights remain, so it does not isolate each
component's pixel contribution. The images show the explosion and pale
original debris. This checks remake integration, not native pixel/timing parity.

Artifact index: `F:/DK2Evidence/studies/level7-heart-destruction--2026-11-01--002/README.md`.
The earlier 001 artifact is a superseded Z1 diagnostic retained without overwriting.
The repeatable probe is documented in the probe README in `git show 909a6c5e2:tools/classic-unity-probe/README.md` (heart destruction).

### Integrated master verification (hash/save 364)

The merged implementation retains the reporting corrections (ADR-0619) and
startup-tab presentation (ADR-0621). The combined hash/save version rejects
both parent formats; the measured pin is in [version history](hash-versions.md).
Independent integration review found no blockers and confirmed parent-only
implementation/test/tool/scenario files and KB records were preserved.

Release verification: all 4,258 Simulation and 1,413 Presentation tests passed;
the five Data object-overlay and nine Behavior HeartStart/JournalReplay cases
also passed, with no failures or skips. The full solution built with zero
warnings/errors using `DOTNET_PROCESSOR_COUNT=2` and `-m:2`. Logs are under
`build/heart-merge/`. This is targeted integration verification, not a new full
suite run. No GPU probe or native capture was repeated; the historical
standalone branch's artifact and its visual-acceptance limits remain above.
