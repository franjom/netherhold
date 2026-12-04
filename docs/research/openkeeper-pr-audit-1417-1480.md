---
systems: [tooling-process, creatures, computer-keeper, audio, hud-front-end, doors-traps]
---
# OpenKeeper PR relevance from #1417 to #1480

Reviewed 2026-12-02, continuing the [previous audit](openkeeper-pr-audit-1401-1416.md).
GitHub listed 55 PRs in this range: 30 merged and 25 open. Numbers missing from
the listing (#1426, #1432, #1433, #1440, #1445, #1448, #1450, #1463-#1466, #1471,
#1472, #1479) are not PRs. The review compared each PR's body and diff with this
checkout and the function KB. The binary checks it called for were made on
2026-12-02 and 2026-12-03; each row gives the result.

| PR | Disposition |
|---|---|
| [#1417](https://github.com/tonihele/OpenKeeper/pull/1417) | The idle walk to a spot ±2 tiles off a Heart is drawn in `CreatureJobSystem.Idle` (`HeartWalkDraws`, [00478680](functions/00478680.md), ADR-0656). Our record says state 89's SetState(3) replaces the route, so DK2 creatures do not converge on the Heart. OpenKeeper may be wrong here. |
| [#1418](https://github.com/tonihele/OpenKeeper/pull/1418) | OpenKeeper test fix only. |
| [#1419](https://github.com/tonihele/OpenKeeper/pull/1419) | `ImpTaskSystem.HandsFull` takes the level's margin (ADR-0293, [00464360](functions/00464360.md)). |
| [#1420](https://github.com/tonihele/OpenKeeper/pull/1420) | `KeeperResearcherMove`, `KeeperAI.EndPath` and `KeeperAttackPlanner.Plan` cover all four rules. **Binary check (2026-12-03):** no instruction in the computer-player code clears bit 0x20 of keeper +0x00, and the planner's word masks keep it ([004F93B0](functions/004F93B0.md)). So `KeeperAI.PlanRoom` no longer clears `AllRoomsBuilt` when the chooser finds a room (HashVersion 571). |
| [#1421](https://github.com/tonihele/OpenKeeper/pull/1421) | Message arrival 0x320-0x322 is built in `MessageTabsView`. **Gap (binary check):** the catalogue page arrows in `BottomPanelHud.Page` make no sound. Read the +0x3C sound slot of the first two widgets of menus 1-3 ([00417470](functions/00417470.md)). The slot may be 0. |
| [#1422](https://github.com/tonihele/OpenKeeper/pull/1422) | **Gap (binary check):** the resize button plays only 0x134/0x135. `gui_button_size` 0x104 (table slot 7) is never asked. Read widget `0x00690D98`'s sound slot. |
| [#1423](https://github.com/tonihele/OpenKeeper/pull/1423) | We have no text-field widget yet. Check the editor's sound slot when the save-name or multiplayer name entry is built. |
| [#1424](https://github.com/tonihele/OpenKeeper/pull/1424) | **Gap (binary check):** the in-game Options checkboxes are silent. Find which widgets carry `OPTIONS` slot 21 (0x30A). The output dropdown exists only in OpenKeeper. |
| [#1425](https://github.com/tonihele/OpenKeeper/pull/1425) | **Gap (binary check):** the in-game slider arrows and thumb are silent apart from the test sounds. Find which widgets carry `OPTIONS` slots 16-18 (0x304/0x305, 0x306, 0x307) through the +0x4C byte of the 80-byte widget records. The front-end arrow cue is probably OpenKeeper's adaptation. |
| [#1427](https://github.com/tonihele/OpenKeeper/pull/1427) | Nifty/AWT rendering only. |
| [#1428](https://github.com/tonihele/OpenKeeper/pull/1428) | **Adopted (2026-12-03, the HUD sounds):** the key list (menu 30) takes table slot 22, whose up and down arrows are `0x341` and `0x33C`, as OpenKeeper plays them. They are built in `GameOptionsHud` ([sound-effects-interface.md](sound-effects-interface.md#1-the-gui-sound-table-0x006ac8c4) §1). |
| [#1429](https://github.com/tonihele/OpenKeeper/pull/1429) | `BottomPanelView.Select` asks 0x104 in the spell's category. We stay silent for Summon Horny and Reaper, as the KB says ([00411140](functions/00411140.md)). |
| [#1430](https://github.com/tonihele/OpenKeeper/pull/1430) | `TileWorkSystem.RequestCompletionEffect` (`TileSoundTests`). We also sound the corner fill, and OpenKeeper does not. Our reading of `0x00453359` has no KB record yet. |
| [#1431](https://github.com/tonihele/OpenKeeper/pull/1431) | `HeartSoundRules.RequestOpened` ([004D9A60](functions/004D9A60.md)). `heart-intro.md` cites `0x004D9D2E` and the record cites `0x004D9E00`. Reconcile the two. |
| [#1434](https://github.com/tonihele/OpenKeeper/pull/1434) | `StatusEffectRules.UpdateBurning` ([0048E160](functions/0048E160.md)). |
| [#1435](https://github.com/tonihele/OpenKeeper/pull/1435) | `ImpTaskSystem` asks 0x326 for books and crates (`ImpJobSoundTests`). |
| [#1436](https://github.com/tonihele/OpenKeeper/pull/1436) | `ShotRules.RequestTrail` 0xF2 follows the shot (`ShotSoundTests`, `SoundLoopTests`). |
| [#1437](https://github.com/tonihele/OpenKeeper/pull/1437) | `ObjectSoundRules.Removing` asks 0xF4 for any removal ([0049B5E0](functions/0049B5E0.md)). |
| [#1438](https://github.com/tonihele/OpenKeeper/pull/1438) | `ShotSystem.Die` keeps the binary's split between the 0xF4 teardown and the 0x1BC wall stop. |
| [#1439](https://github.com/tonihele/OpenKeeper/pull/1439) | `GuardStep.Patrol` asks 0xDD only on an unroutable leg ([00462D00](functions/00462D00.md)). OpenKeeper's trigger is broader and unvalidated. We keep ours. |
| [#1441](https://github.com/tonihele/OpenKeeper/pull/1441) | Eating sounds are built in `CreatureEatSystem.Swallow`. **Binary check:** whether the hand-fed path `0x00463A10` asks 0x111/0xCD. `DropDeliveryRules.Deliver` is silent. |
| [#1442](https://github.com/tonihele/OpenKeeper/pull/1442) | View-layer fix. Our shot views only interpolate up to the sim position. |
| [#1443](https://github.com/tonihele/OpenKeeper/pull/1443) | macOS/LWJGL3 only. |
| [#1444](https://github.com/tonihele/OpenKeeper/pull/1444) | `ShotRules.Process` asks 0xE8 at health 20, for the owner only ([004AF0E0](functions/004AF0E0.md), HYPOTHESIS). |
| [#1446](https://github.com/tonihele/OpenKeeper/pull/1446) | `WorldView.TerrainPointLight` admits Sight-visible tiles (`SightRegionTests`). |
| [#1447](https://github.com/tonihele/OpenKeeper/pull/1447) | 0x34B at `0x004DD024` ([004DCF50](functions/004DCF50.md)) is the multiplayer-only special arrival. Blocked until skirmish exists. |
| [#1449](https://github.com/tonihele/OpenKeeper/pull/1449) | `PaydaySystem.Take` and `CasinoJackpotRules.Collect` (`PaydayTests`, `CasinoStateTests`). |
| [#1451](https://github.com/tonihele/OpenKeeper/pull/1451) | `CostNumberRules.Show` from both take sites ([0050FB70](functions/0050FB70.md)). |
| [#1452](https://github.com/tonihele/OpenKeeper/pull/1452) | OpenKeeper's KMF converter NaN. Our `RenderAnimation` has no such weight. |
| [#1453](https://github.com/tonihele/OpenKeeper/pull/1453) | **Gap:** `PrisonerWanderSystem` asks 0xD0 for the Angry flourish (action 41, state 116) through `CreatureActionSounds.Begin` when it starts ([00473350](functions/00473350.md), [00496A30](functions/00496A30.md), `PrisonTests`). Built. |
| [#1454](https://github.com/tonihele/OpenKeeper/pull/1454) | `TrapRules.Remove` asks 0xF4 for built traps and blueprints alike ([004A7B20](functions/004A7B20.md)). |
| [#1455](https://github.com/tonihele/OpenKeeper/pull/1455) | `TrainingStep` asks 0xD3 (`CreatureJobTests`). |
| [#1456](https://github.com/tonihele/OpenKeeper/pull/1456) | 0x133/0x134/0x135 match `cheats.md` §2. Blocked on the cheat-entry UI (ADR-0589). |
| [#1457](https://github.com/tonihele/OpenKeeper/pull/1457) | `KeeperAI.PlaceRoom` ([004FD2B0](functions/004FD2B0.md), ADR-0395). No test asserts the two-tick spacing. |
| [#1458](https://github.com/tonihele/OpenKeeper/pull/1458) | `KeeperTrainingStep` and `KeeperResearchStep` skip `DroppedToDoJob`. |
| [#1459](https://github.com/tonihele/OpenKeeper/pull/1459) | `RoomPlanner.ClaimableNeutralRoom` ([004C61C0](functions/004C61C0.md), ADR-0409). |
| [#1460](https://github.com/tonihele/OpenKeeper/pull/1460) | `PlayerMessageQueue` is DK2's single list already ([004C4600](functions/004C4600.md)). **Binary check (2026-12-03):** `0x00466080` is state 17's handler, and only the imp claim handler enters 17, for an enemy room (`0x0046ACDE`). So that message 34 comes from a worker, not a hero; heroes post theirs through the blow at `0x00497DF0`, which was already built. The worker's post is now built (HashVersion 571). |
| [#1461](https://github.com/tonihele/OpenKeeper/pull/1461) | `KeeperAttackPlanner.FindFront` walks the mesh route ([004FE9C0](functions/004FE9C0.md)). |
| [#1462](https://github.com/tonihele/OpenKeeper/pull/1462) | The shut-door push and heal timer are built (`DoorPushRules`, `DoorPushTests`, `DoorCombatTests`). The lock-mode-3 shove at 0x2000 is built too (`DoorPushRules.ShoveOffLocked`, [004A55F0](functions/004A55F0.md), `door-push.md` §3). |
| [#1467](https://github.com/tonihele/OpenKeeper/pull/1467) | AI keepers already start with 0 mana. **Binary check (2026-12-03):** both personality paths add `StartingMana` through `0x004C19C0` while the ceiling +0x10EA is still 0, so the add clamps to 0; the only raise is later, at `0x0050BA84` ([004F8C60](functions/004F8C60.md)). Not adopted. |
| [#1468](https://github.com/tonihele/OpenKeeper/pull/1468) | `KeeperResearchStep` retries the drop for the whole allowance ([00503690](functions/00503690.md), ADR-0735). |
| [#1469](https://github.com/tonihele/OpenKeeper/pull/1469) | `KeeperView.OwnedCreaturesInOrder` and `KeeperBattleStep.Run` ([00503060](functions/00503060.md)). |
| [#1470](https://github.com/tonihele/OpenKeeper/pull/1470) | `TrapRules.RequestFireSound` asks 0xEB and `ShotRules.RequestTrail` asks 0xEF. The Magic Door shot (0xEB at `0x004A642B`) is unbuilt with the Magic Door shot itself. |
| [#1473](https://github.com/tonihele/OpenKeeper/pull/1473) | `PossessionRules.DigOrClaim` asks 0x335 (`PossessionSoundTests`). |
| [#1474](https://github.com/tonihele/OpenKeeper/pull/1474) | Action 8's 0x10C at begin (`ActionBeginSoundTests`). |
| [#1475](https://github.com/tonihele/OpenKeeper/pull/1475) | **Not adopted (binary check):** the hand-drop stun `0x00491830` (called at `0x0046F199`) sets state 255, starts action 52 and fires event 15, with no sound; action 52's sound word is 0. `0xC7` belongs to states 209 and 210 only. |
| [#1476](https://github.com/tonihele/OpenKeeper/pull/1476) | `KeeperBattleStep.Eligible` checks `Ready` (0x004BE390). No cooldown test. |
| [#1477](https://github.com/tonihele/OpenKeeper/pull/1477) | `FearRules.Withdraw` asks 0xDC ([004611D0](functions/004611D0.md)). |
| [#1478](https://github.com/tonihele/OpenKeeper/pull/1478) | The eight-second 0xD5 is built in `CasinoStep.Wait`. The wheel-spin cue (`0x00456AE9`, [00456980](functions/00456980.md)) needs wheel objects, which we do not build. |
| [#1480](https://github.com/tonihele/OpenKeeper/pull/1480) | The randomization rule (exclusive maxima) matches `sound-effects.md` §3. The code is missing; see the audio gaps below. |

## Audio gaps found while reviewing

- **Built since (2026-12-03, the sound players):** `SoundPlayers` and `ClassicSoundMixer` now run all six players, with the
  per-voice volume and pitch ([sound-playback.md](sound-playback.md#player-classes)). The two notes below are kept as found.
- `SoundResolver.Resolve` returns null for any group with more than one item. The shipped `SFX.map` gives `keeper_spell_tremor` 0xFB three items (flags 0x16) and `trap_boulder` 0x14F three items, so both are probably silent. Building a sequence player needs the player bodies `0x00616630`, `0x00616090` and `0x006162F0` read ([0060DA70](functions/0060DA70.md)).
- `ClassicSoundMixer` applies no random volume, pitch or delay per play. The native draws are recorded in [0060CAA0](functions/0060CAA0.md), [0060CB90](functions/0060CB90.md) and [0060CCF0](functions/0060CCF0.md). How pitch maps to a playback ratio is still undetermined.
- The 0x33D reinforce-completion sound ([00497960](functions/00497960.md), `0x00497A9A`) was waiting for an action-7 clip. `reinforcement-action-clock.md` (ADR-0638) has since built that clip, so the sound may now be buildable.
- The 0xF6 hand-drop landing thud ([0046EAB0](functions/0046EAB0.md)) is unmodelled, because our drop has no moment of floor contact.

## Test-only follow-ups

These cover behaviour that is already built: two-tick room-tile spacing (#1457), a recharging battle spell passed over (#1476), and a worker leaving loose gold once full (#1419).
