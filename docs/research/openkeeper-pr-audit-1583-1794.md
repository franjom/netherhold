---
systems: [tooling-process, rooms, creatures, combat, audio, campaign-triggers]
---
# OpenKeeper PR relevance from [#1583](https://github.com/tonihele/OpenKeeper/pull/1583) to [#1794](https://github.com/tonihele/OpenKeeper/pull/1794)

Reviewed 2026-12-16 at hash 618, continuing the [previous audit](openkeeper-pr-audit-1567-1582.md).
209 PRs (80 merged, 126 open, 3 closed); #1678, #1679 and #1763 are not PRs. Many open ones are
stacked, so only each PR's own commits were considered.

Eight topic passes compared every PR's claims with this checkout and the function KB. DKII.EXE was read again
where our code differed, the record was missing or disagreed, or the claim's key number was not recorded. The
bugs and gaps below were then read a second time in the binary and in our code. A match marked `record` rests
on our existing record and was not read again. No PR was checked by playing the game. Every bug and new gap
below is built since (hashes 619-631, [hash-versions.md](hash-versions.md)), and nothing built was run in the game
either. OpenKeeper is facts only (ADR-0003).

| Verdict | PRs |
|---|---|
| Matches | 125 |
| Bug of ours | 3 |
| New gap | 10 |
| Gap already recorded | 40 |
| Upstream differs from DKII.EXE | 10 |
| Not applicable (Java, engine, tools, OpenKeeper's own choice) | 21 |

## Bugs of ours

All STRONGLY INFERRED from the binary. Each row describes our code at hash 618; each is fixed since.

| PR | What we do | What DK2 does | Reach |
|---|---|---|---|
| [#1691](https://github.com/tonihele/OpenKeeper/pull/1691) | `ShotSystem.Move` flips both axes at a corner or when neither single step is blocked, asks the hit-solid effect, child and sound on every bounce, and ends the move there. | [004B2030](functions/004B2030.md): y-only step refused, only y becomes minus half; else only x. The shot goes on from its last free sub-step, and a bounce raises no hit-solid event. A ground speed left in 1..0x7F does stop it and raise the event. | Any Grenade. The extra sound plays on every wall bounce. Gravity, floor bounce and sound 0x154 stay unbuilt (Q398). **Fixed:** hash 628, `ShotSystem.MoveBouncing`. |
| [#1630](https://github.com/tonihele/OpenKeeper/pull/1630) | `ShotRules.ContactDamageDoor` has no owner test. | [004AC420](functions/004AC420.md): a door, or an object other than 74, of the shooter's owner takes nothing. | Low: we aim at enemy doors only. **Fixed:** hash 629, `ShotRules.ContactDamageDoor`. |
| [#1748](https://github.com/tonihele/OpenKeeper/pull/1748) | `CombatMessageRules.HeartDamaged` posts message 1 for an invulnerable Heart. | [004DA200](functions/004DA200.md): the test at 0x004DA2E5 skips the damage and the message. | Developer cheat only. **Fixed:** hash 631, `CombatMessageRules.HeartDamaged`. |

## New gaps

Each row describes our code at hash 618; each is built since, and the hash is on its row.

1. **A possessed creature's death costs its keeper mana** ([#1718](https://github.com/tonihele/OpenKeeper/pull/1718)). 0x00488112-0x00488136
   ([00487C70](functions/00487C70.md)) debits variable 111 (shipped 100) and adds it to `+0x10F2`.
   `CreatureHealthSystem.Die` only leaves possession; nothing in `src/` reads
   `DeathWhenPossessingManaReduction`. Changes mana, so it needs a hash bump.
   **Built:** hash 619, `ManaRules.ChargePossessedDeath`.
2. **Make Unhappy wears off** ([#1589](https://github.com/tonihele/OpenKeeper/pull/1589)). It sets creature word `+0x457` to 100 for every creature of the other
   players, `NeverAngered` ones included ([004A4C90](functions/004A4C90.md)). Creature_Update counts it down and
   at 0 clears all six anger counters (0x0048AAAF, [00488930](functions/00488930.md)), older anger too.
   `SpecialSystem.InfuriateOthers` leaves the creatures angry.
   **Built:** hash 620, `MakeUnhappySystem`.
3. **Job rooms prefer company the creature accepts** ([#1687](https://github.com/tonihele/OpenKeeper/pull/1687)). The Training and Casino finders
   ([004F3560](functions/004F3560.md), [004D75F0](functions/004D75F0.md)) return the nearest room none of whose
   occupants the creature objects to, else the nearest, measured to the first slab. `CreatureJobSystem.TrySetOut`
   ranks by distance to the centre only. Per their records the Temple and Guard Room finders do the same.
   Library and Combat Pit already have it.
   **Built:** hash 621, `CreatureJobSystem.Rank`, for the Workshop too.
4. **Food dropped in a Prison calls every prisoner** ([#1671](https://github.com/tonihele/OpenKeeper/pull/1671)). Prison process 3
   ([0049F550](functions/0049F550.md)) sends every occupant to state 117 through
   [004E3230](functions/004E3230.md), hungry or not, before a Chicken walks off. Ours sends hungry ones only.
   Process 3 was known unbuilt (Q584); this effect was not.
   **Built:** hash 622, `ChickenMovementRules.EnterCage` and `PrisonRules.CallToFood`.
5. **The Heart's half and tenth messages** ([#1749](https://github.com/tonihele/OpenKeeper/pull/1749)). [004D9A60](functions/004D9A60.md) posts 0x27 at exactly 50%
   and 0x28 at exactly 10%, every turn, so healing through either value also posts. Messages 2 and 3 for a
   destroyed Heart were known unbuilt ([004DA560](functions/004DA560.md)); message 3 carries the Heart's tile,
   which the PR denies.
   **Built:** hash 623, `CombatMessageRules`, messages 2 and 3 too.
6. **A bed that cannot be reached** ([#1779](https://github.com/tonihele/OpenKeeper/pull/1779)). [0046F440](functions/0046F440.md) posts 0x2B, Lair, when the route to
   the bed's room fails. `CreatureSleepSystem.GoToBed` fails silently.
   **Built:** hash 624, `CreatureSleepSystem.GoToBed`.
7. **A captured Hatchery keeps its chickens** ([#1696](https://github.com/tonihele/OpenKeeper/pull/1696)). [004DE5D0](functions/004DE5D0.md) empties the room's object
   list and adopts the birds on its tiles for the new owner. `RoomHealthRules.TransferOwnership` does not, even
   when the Hatchery joins another.
   **Built:** hash 625, `ChickenMovementRules.ChangeHands`.
8. **Mana just spent shows in the HUD** ([#1751](https://github.com/tonihele/OpenKeeper/pull/1751)). [004C17A0](functions/004C17A0.md) ends by adding `+0x10F2`, which
   the mana update clears first, so a paid spell shows in the red and green figures until the next update.
   `OneShotManaSpent` is written and hashed, never cleared and never read.
   **Built:** hash 626, `ManaRules.ShownRates`; the green figure's upkeep terms were missing too.
9. **Possessed Imp teleport effects** ([#1709](https://github.com/tonihele/OpenKeeper/pull/1709)). [00514830](functions/00514830.md) asks 0x141 and 0x142, both
   at the landing tile: action 25 has already moved the creature when 0x141 is asked, a suspected DK2 defect (DK2-100).
   **Built:** `PossessionRules.TeleportHome`, presentation only, no hash change.
10. **Giving gold** ([#1744](https://github.com/tonihele/OpenKeeper/pull/1744)). Action 0x77 ([00514100](functions/00514100.md)), sent by a button beside Give Mana
    ([00426730](functions/00426730.md)); mode 3 only. Our mana gift is built, the gold one is not.
   **Built:** hash 627, `GoldStore.Give` and `MultiplayerGiftHud`.


## Gaps already recorded

| PR | What is missing | Home |
|---|---|---|
| [#1591](https://github.com/tonihele/OpenKeeper/pull/1591) | Message 0x37 variant 6 when a trap or door cannot be afforded; type 55's terminator row (20 s) is not modelled, so posting it today would throw. | [blueprint-placement.md](blueprint-placement.md), [004C3860](functions/004C3860.md) |
| [#1615](https://github.com/tonihele/OpenKeeper/pull/1615) | Workshop crate sound 0x10F, message 0x1A, and max(1, tiles / 9) effects. The effect points draw from the world stream. | [workshop-crates.md](workshop-crates.md) |
| [#1658](https://github.com/tonihele/OpenKeeper/pull/1658) | Nothing left: the Vampire's rising, state 198 ([0045A200](functions/0045A200.md), read here), and effect 0x138 are built (version 700), as are message 0x48 and reincarnation. | [graveyard.md](graveyard.md) |
| [#1703](https://github.com/tonihele/OpenKeeper/pull/1703) | Graveyard bats. Below the cap DK2 draws random(100) every turn, which ours skips. | [prison-rats.md](prison-rats.md) |
| [#1673](https://github.com/tonihele/OpenKeeper/pull/1673) | A prisoner kicking a Skull, Bone or Lavatory; one random(2) a kick. | [prison.md](prison.md) |
| [#1769](https://github.com/tonihele/OpenKeeper/pull/1769), [#1770](https://github.com/tonihele/OpenKeeper/pull/1770) | Messages 0x5F (Reaper advice) and 0x58, 0x59 (timed hints). The 0x58 gate is an unhappy, angry or dying creature, not a fighting one. The hints draw random numbers. | [004B9740](functions/004B9740.md) |
| [#1778](https://github.com/tonihele/OpenKeeper/pull/1778) | Message 0x37 variant 5 when gold runs out during training. | [0047B2D0](functions/0047B2D0.md) |
| [#1781](https://github.com/tonihele/OpenKeeper/pull/1781) | Message 0x31, a special used. | [specials.md](specials.md) |
| [#1642](https://github.com/tonihele/OpenKeeper/pull/1642) | Creature arrival sound at creation; ours has the Portal one only. DK2 plays both for a Portal arrival. | [sound-effects.md](sound-effects.md) |
| [#1661](https://github.com/tonihele/OpenKeeper/pull/1661) | Skeleton Army sound 0x12A, once per skeleton, not once per cast. | [004AD7A0](functions/004AD7A0.md) |
| [#1712](https://github.com/tonihele/OpenKeeper/pull/1712), [#1722](https://github.com/tonihele/OpenKeeper/pull/1722), [#1726](https://github.com/tonihele/OpenKeeper/pull/1726), [#1727](https://github.com/tonihele/OpenKeeper/pull/1727), [#1728](https://github.com/tonihele/OpenKeeper/pull/1728) | Possession's carry and throw. State 248 adds the worker's health to the 50 landing damage at each wall bounce. | [004833C0](functions/004833C0.md) |
| [#1714](https://github.com/tonihele/OpenKeeper/pull/1714) | A disguised creature's status flower in the disguise's colour. | [status-flowers.md](status-flowers.md) |
| [#1741](https://github.com/tonihele/OpenKeeper/pull/1741) | Shots hitting a Boulder, any owner. | [boulder.md](boulder.md), Q761 |
| [#1652](https://github.com/tonihele/OpenKeeper/pull/1652), [#1653](https://github.com/tonihele/OpenKeeper/pull/1653) | Damage types 3 and 4; no shipped shot has them. | [shots.md](shots.md) |
| [#1641](https://github.com/tonihele/OpenKeeper/pull/1641) | The 500-entry task pool; tagging refused at 20 free. | [player-task-pool.md](player-task-pool.md) |
| [#1655](https://github.com/tonihele/OpenKeeper/pull/1655), [#1746](https://github.com/tonihele/OpenKeeper/pull/1746) | Script-made doors and traps; heroes stealing books and crates. No shipped level uses either. | [trigger-action-arms.md](trigger-action-arms.md), ADR-0223 |
| [#1616](https://github.com/tonihele/OpenKeeper/pull/1616) | The Player Information window. Another keeper's figures show only after torture reveals them, not for allies as the PR has it. | [torture-information.md](torture-information.md) |
| [#1626](https://github.com/tonihele/OpenKeeper/pull/1626), [#1631](https://github.com/tonihele/OpenKeeper/pull/1631) | Scrolling long path subtitles; skipping a glide or orbit. | [camera-paths.md](camera-paths.md) |
| [#1638](https://github.com/tonihele/OpenKeeper/pull/1638), [#1656](https://github.com/tonihele/OpenKeeper/pull/1656) | Input lock during a view change; tilt, which only F4-F6 have. | [camera-possession-guards.md](camera-possession-guards.md), [classic-camera.md](classic-camera.md) |
| [#1657](https://github.com/tonihele/OpenKeeper/pull/1657) | The credits page. Its producer is now known: [0053AF80](functions/0053AF80.md). | [front-end-menus.md](front-end-menus.md) |
| [#1602](https://github.com/tonihele/OpenKeeper/pull/1602), [#1633](https://github.com/tonihele/OpenKeeper/pull/1633) | Skirmish lobby screens. | [skirmish-startup.md](skirmish-startup.md) |
| [#1743](https://github.com/tonihele/OpenKeeper/pull/1743) | The mana regeneration option, mode 3. | [skirmish-startup.md](skirmish-startup.md) |
| [#1745](https://github.com/tonihele/OpenKeeper/pull/1745), [#1747](https://github.com/tonihele/OpenKeeper/pull/1747), [#1756](https://github.com/tonihele/OpenKeeper/pull/1756) | Alliance, chat and defeat messages between keepers. | [00513FF0](functions/00513FF0.md), [00409E30](functions/00409E30.md), [004DA560](functions/004DA560.md) |
| [#1634](https://github.com/tonihele/OpenKeeper/pull/1634), [#1645](https://github.com/tonihele/OpenKeeper/pull/1645), [#1666](https://github.com/tonihele/OpenKeeper/pull/1666) | Multiplayer start deadline (15001 ms), joins, and silence limit (over 35000 ms): M14. | [00522FA0](functions/00522FA0.md) |
| [#1676](https://github.com/tonihele/OpenKeeper/pull/1676) | The Saturday disco: built at hash 705 (ADR-0860). | Q571 |
| [#1759](https://github.com/tonihele/OpenKeeper/pull/1759) | The no-mana sound, silent in DK2 because no sound map has its group. | [sound-effects-interface.md](sound-effects-interface.md) |

## Upstream differs from DKII.EXE

Do not copy these.

| PR | DKII.EXE |
|---|---|
| [#1583](https://github.com/tonihele/OpenKeeper/pull/1583) | Workers never cough in gas: the sound needs damage type 0 and every shipped gas shot has 2 ([004AF8E0](functions/004AF8E0.md)). |
| [#1598](https://github.com/tonihele/OpenKeeper/pull/1598) | The Guided Bolt does not home in flight: its handler runs on event 0x4 only, the hit ([004AF3A0](functions/004AF3A0.md)). |
| [#1623](https://github.com/tonihele/OpenKeeper/pull/1623) | The remainder of a slapped winner's gold is lost, not added to the first pile. |
| [#1628](https://github.com/tonihele/OpenKeeper/pull/1628) | 0x2000 is an absolute height over a floor at 0x1000, so a drop falls one tile, not two (CONFIRMED on twelve captured drops). |
| [#1665](https://github.com/tonihele/OpenKeeper/pull/1665) | Jack walks to the victim's keeper's Heart, not his own ([004B02E0](functions/004B02E0.md)). |
| [#1686](https://github.com/tonihele/OpenKeeper/pull/1686) | An open door does not block a neutral creature's sight. The rest of the PR matches. |
| [#1692](https://github.com/tonihele/OpenKeeper/pull/1692) | Guard posts are traps reporting to the room, not its furniture ([00463190](functions/00463190.md)). |
| [#1707](https://github.com/tonihele/OpenKeeper/pull/1707) | No path from the pit fight enters victory state 140 ([00457B40](functions/00457B40.md)); Q431 still asks for a capture. |
| [#1720](https://github.com/tonihele/OpenKeeper/pull/1720) | A creature flees the last positive source of fear, not the greatest. |
| [#1787](https://github.com/tonihele/OpenKeeper/pull/1787) | No bed is reserved for a creature on its way: both searches look at placed beds only ([0046F4F0](functions/0046F4F0.md), [004E0470](functions/004E0470.md)). |

## Not applicable

[#1618](https://github.com/tonihele/OpenKeeper/pull/1618), [#1620](https://github.com/tonihele/OpenKeeper/pull/1620), [#1621](https://github.com/tonihele/OpenKeeper/pull/1621), [#1622](https://github.com/tonihele/OpenKeeper/pull/1622), [#1624](https://github.com/tonihele/OpenKeeper/pull/1624), [#1625](https://github.com/tonihele/OpenKeeper/pull/1625), [#1646](https://github.com/tonihele/OpenKeeper/pull/1646), [#1677](https://github.com/tonihele/OpenKeeper/pull/1677), [#1723](https://github.com/tonihele/OpenKeeper/pull/1723), [#1733](https://github.com/tonihele/OpenKeeper/pull/1733), [#1736](https://github.com/tonihele/OpenKeeper/pull/1736), [#1737](https://github.com/tonihele/OpenKeeper/pull/1737), [#1738](https://github.com/tonihele/OpenKeeper/pull/1738), [#1762](https://github.com/tonihele/OpenKeeper/pull/1762), [#1788](https://github.com/tonihele/OpenKeeper/pull/1788), [#1789](https://github.com/tonihele/OpenKeeper/pull/1789),
[#1790](https://github.com/tonihele/OpenKeeper/pull/1790), [#1791](https://github.com/tonihele/OpenKeeper/pull/1791), [#1792](https://github.com/tonihele/OpenKeeper/pull/1792), [#1793](https://github.com/tonihele/OpenKeeper/pull/1793), [#1794](https://github.com/tonihele/OpenKeeper/pull/1794): Java defects, engine, tools and tests, or OpenKeeper's own additions.

## Matches

| PR | Upstream title | Ours | Evidence |
|---|---|---|---|
| [#1584](https://github.com/tonihele/OpenKeeper/pull/1584) | Forget the attack target when a creature stops fighting | `CombatRules.cs` | record: [0045ADC0](functions/0045ADC0.md), [0047A980](functions/0047A980.md) |
| [#1585](https://github.com/tonihele/OpenKeeper/pull/1585) | Let the Increase Level special also heal every creature to full health, as DK II does | `SpecialSystem.cs:476` | read: [0048B120](functions/0048B120.md) |
| [#1586](https://github.com/tonihele/OpenKeeper/pull/1586) | Make the Kill Creatures special take all the health of an enemy creature it is used on | `SpecialSystem.cs:379` | record: [004A4D80](functions/004A4D80.md) |
| [#1587](https://github.com/tonihele/OpenKeeper/pull/1587) | Keep keeper spells out of the middle of Portals, Hearts, Prisons, Temples and Combat Pits, and let them land on an ally's land | `KeeperSpellRules.cs:552` | record: [005174A0](functions/005174A0.md), [00517580](functions/00517580.md) |
| [#1588](https://github.com/tonihele/OpenKeeper/pull/1588) | Don't let Heal and the other own-creature spells target the Horned Reaper | `KeeperSpellRules.cs:385` | record |
| [#1590](https://github.com/tonihele/OpenKeeper/pull/1590) | Darken the door and trap icons the keeper can't afford | `BottomPanelView.cs:275` | record: [00412FC0](functions/00412FC0.md) |
| [#1592](https://github.com/tonihele/OpenKeeper/pull/1592) | Glide the camera to a place in DK II's time | `ScriptedViewDirector.cs:243` | record: [0044A270](functions/0044A270.md) |
| [#1593](https://github.com/tonihele/OpenKeeper/pull/1593) | Leave the heroes' doors and traps out of the unlock cheat | `DeveloperCheatRules.cs:28` | record: [00505B30](functions/00505B30.md) |
| [#1594](https://github.com/tonihele/OpenKeeper/pull/1594) | Let the upgraded Create Imp create its level 4 Imp | `ShotRules.cs:819` | record: [004AFE50](functions/004AFE50.md) |
| [#1595](https://github.com/tonihele/OpenKeeper/pull/1595) | Open a door for allies and from the passage beside it, never a Barricade | `DoorSystem.cs:37` | record: [004A55F0](functions/004A55F0.md) |
| [#1596](https://github.com/tonihele/OpenKeeper/pull/1596) | Keep the gold spent on building | `RoomBuildSystem.cs:192` | record: [004BA7D0](functions/004BA7D0.md), [004C33B0](functions/004C33B0.md), [004C3860](functions/004C3860.md) |
| [#1597](https://github.com/tonihele/OpenKeeper/pull/1597) | Outline the keeper's own Guard Rooms on the minimap | `WorldView.Minimap.cs:71` | record: [0041CC50](functions/0041CC50.md) |
| [#1599](https://github.com/tonihele/OpenKeeper/pull/1599) | Don't cast Heal on a creature at full health | `KeeperSpellRules.cs:540` | record: [004BBF90](functions/004BBF90.md) |
| [#1600](https://github.com/tonihele/OpenKeeper/pull/1600) | Drop the Increase Gold special's overflow as loose gold | `SpecialSystem.cs:332` | record: [004510C0](functions/004510C0.md) |
| [#1601](https://github.com/tonihele/OpenKeeper/pull/1601) | Set the creatures the Inferno burns alight | `InfernoRules.cs:75` | record: [004AF660](functions/004AF660.md) |
| [#1603](https://github.com/tonihele/OpenKeeper/pull/1603) | Let the Reaper Fireball knock its target down | `ShotRules.cs:870` | record |
| [#1604](https://github.com/tonihele/OpenKeeper/pull/1604) | Let healing do nothing to a Horned Reaper | `ShotRules.cs:925` | read |
| [#1605](https://github.com/tonihele/OpenKeeper/pull/1605) | Put the Receive Imps special's imps in a ring round the Dungeon Heart | `SpecialSystem.cs:502` | record |
| [#1606](https://github.com/tonihele/OpenKeeper/pull/1606) | Let a sight trap keep aiming at its victim | `TrapRules.cs:804` | read: [004A9400](functions/004A9400.md) |
| [#1607](https://github.com/tonihele/OpenKeeper/pull/1607) | Cut the playing sound effects when they are turned off | `ClassicSoundMixer.cs:299` | record: [00567DE0](functions/00567DE0.md) |
| [#1608](https://github.com/tonihele/OpenKeeper/pull/1608) | Queue at most 16 lines of speech and none twice | `SpeechQueue.cs:31` | record: [00568390](functions/00568390.md) |
| [#1609](https://github.com/tonihele/OpenKeeper/pull/1609) | Scroll 8 times as fast with the speed scroll key | `GameBindingInput.cs:175` | record: [00406DF0](functions/00406DF0.md), [00442140](functions/00442140.md) |
| [#1610](https://github.com/tonihele/OpenKeeper/pull/1610) | Stun every worker with the Stun Imps special and let it get up again | `SpecialSystem.cs:300` | record: [00477310](functions/00477310.md), [00481020](functions/00481020.md), [004810E0](functions/004810E0.md) |
| [#1611](https://github.com/tonihele/OpenKeeper/pull/1611) | Destroy the traps on an enemy floor when it is taken | `TileWorkSystem.cs:236` | record: [004977F0](functions/004977F0.md) |
| [#1612](https://github.com/tonihele/OpenKeeper/pull/1612) | Play a trap's trigger sound when it fires, the Magic Door's too | `MagicDoorRules.cs:165` | record: [004A80E0](functions/004A80E0.md) |
| [#1613](https://github.com/tonihele/OpenKeeper/pull/1613) | Clink the coins when a creature puts gold in a Treasury | `ImpTaskSystem.Gold.cs:449` | record: [00466AC0](functions/00466AC0.md) |
| [#1614](https://github.com/tonihele/OpenKeeper/pull/1614) | Play the worker's sound when it arms a trap or builds a door | `ImpTaskSystem.Crates.cs:399` | read |
| [#1617](https://github.com/tonihele/OpenKeeper/pull/1617) | Count the kills, the losses and the research for the Player Information window | `CreatureHealthSystem.cs:517` | record: [00487C70](functions/00487C70.md), [004C2DC0](functions/004C2DC0.md) |
| [#1619](https://github.com/tonihele/OpenKeeper/pull/1619) | Let an instant shot act on its target, once | `ShotRules.cs:837` | record: [004ADB30](functions/004ADB30.md), [004AFCB0](functions/004AFCB0.md) |
| [#1627](https://github.com/tonihele/OpenKeeper/pull/1627) | Casters fight in melee when an enemy is within a tile | `CombatTargetRules.cs:533` | record: [0045CB00](functions/0045CB00.md) |
| [#1629](https://github.com/tonihele/OpenKeeper/pull/1629) | Gamblers become fearless after a long enough stay in the Casino | `CasinoRules.cs:107` | record: [0045EDA0](functions/0045EDA0.md), [0047AD70](functions/0047AD70.md), [0047AF20](functions/0047AF20.md) |
| [#1632](https://github.com/tonihele/OpenKeeper/pull/1632) | Camera zoom changes by a fixed ratio per step | `ClassicCamera.cs:122` | record: [004422B0](functions/004422B0.md), [00449CA0](functions/00449CA0.md) |
| [#1635](https://github.com/tonihele/OpenKeeper/pull/1635) | Imps take a body to another Graveyard when the first one is full | `ImpTaskSystem.Carrying.cs` | record: [00467AA0](functions/00467AA0.md) |
| [#1636](https://github.com/tonihele/OpenKeeper/pull/1636) | Make Safe also reinforces corner walls and repairs the keeper's damaged walls | `SpecialSystem.cs:178` | record: [004A43E0](functions/004A43E0.md) |
| [#1637](https://github.com/tonihele/OpenKeeper/pull/1637) | Keep possessed creatures out of Hero Gates | `PossessionWorld.cs:130` | record: [0040F6B0](functions/0040F6B0.md) |
| [#1639](https://github.com/tonihele/OpenKeeper/pull/1639) | Imps carrying a spell book or special look for another Library when the spot is taken | `ImpTaskSystem.Carrying.cs:296` | record: [00466CB0](functions/00466CB0.md), [00466DF0](functions/00466DF0.md), [00466F30](functions/00466F30.md) |
| [#1640](https://github.com/tonihele/OpenKeeper/pull/1640) | Creatures already in their work room start work at once | `RoomWalkRules.cs` | record: [00471A70](functions/00471A70.md) |
| [#1643](https://github.com/tonihele/OpenKeeper/pull/1643) | Keep the camera zoom when coming back from possession | `ClassicCamera.cs:179` | read: [0044ACE0](functions/0044ACE0.md) |
| [#1644](https://github.com/tonihele/OpenKeeper/pull/1644) | Close the other branch of Level 6, 11 and 15 once one is won | `CampaignProgression.cs:176` | record: [004BE630](functions/004BE630.md) |
| [#1647](https://github.com/tonihele/OpenKeeper/pull/1647) | Let a shot run its work when it hits a wall or dies | `ShotSystem.cs:304` | read: [004AB180](functions/004AB180.md), [004AD730](functions/004AD730.md) |
| [#1648](https://github.com/tonihele/OpenKeeper/pull/1648) | Hold a picked door open, even a locked one, for the door picked time | `DoorSystem.cs:41` | record: [004A55F0](functions/004A55F0.md), [004A6DF0](functions/004A6DF0.md) |
| [#1649](https://github.com/tonihele/OpenKeeper/pull/1649) | Let a keeper give mana to another keeper | `ManaRules.cs:39` | record: [005141B0](functions/005141B0.md) |
| [#1650](https://github.com/tonihele/OpenKeeper/pull/1650) | Stop creating creatures once 448 exist on the map | `CreatureSlotPool.cs:29` | record: [004B7900](functions/004B7900.md) |
| [#1651](https://github.com/tonihele/OpenKeeper/pull/1651) | Research moves on when the current item has become ours | `ResearchTreeRules.cs:55` | record: [004C2DC0](functions/004C2DC0.md) |
| [#1654](https://github.com/tonihele/OpenKeeper/pull/1654) | Show a badly damaged wall as a reinforce job, not a repair job | `ImpTaskSystem.Selection.cs:1461` | record: [00453E90](functions/00453E90.md), [0046AEA0](functions/0046AEA0.md) |
| [#1659](https://github.com/tonihele/OpenKeeper/pull/1659) | Destroy a spell book that arrives in a Library when the keeper already has the spell | `ResearchTreeRules.cs:314` | record: [004E12A0](functions/004E12A0.md) |
| [#1660](https://github.com/tonihele/OpenKeeper/pull/1660) | Turn a fired Boulder Trap into a rolling boulder | `BoulderRules.cs` | record: [004A0930](functions/004A0930.md), [004A0E30](functions/004A0E30.md), [004A10E0](functions/004A10E0.md) |
| [#1662](https://github.com/tonihele/OpenKeeper/pull/1662) | Put the newest Library shelf item at the positive offset | `LibraryStorageRules.cs:142` | record: [004E12A0](functions/004E12A0.md) |
| [#1663](https://github.com/tonihele/OpenKeeper/pull/1663) | A creature goes back to the Guard Room it guarded last | `CreatureJobSystem.cs` | record: [00462850](functions/00462850.md), [004778E0](functions/004778E0.md) |
| [#1664](https://github.com/tonihele/OpenKeeper/pull/1664) | Ally keepers both ways and with the neutral player in skirmish and multiplayer | `SkirmishStartupRules.cs:188` | record: [0050C800](functions/0050C800.md) |
| [#1667](https://github.com/tonihele/OpenKeeper/pull/1667) | Workshop creatures take the nearest free piece, then stand beside a busy one | `WorkshopStep.cs` | record: [004F5BE0](functions/004F5BE0.md) |
| [#1668](https://github.com/tonihele/OpenKeeper/pull/1668) | Anger evil and good creatures that share a room they work in | `HatedCompanySystem.cs:51` | record: [004E8C60](functions/004E8C60.md) |
| [#1669](https://github.com/tonihele/OpenKeeper/pull/1669) | Let the Transfer Creature special take a creature to the next level | `SpecialSystem.cs:153` | record |
| [#1670](https://github.com/tonihele/OpenKeeper/pull/1670) | Let an idle prisoner wander about the Prison's cage | `PrisonerSystem.cs` | record: [004731F0](functions/004731F0.md), [00473350](functions/00473350.md), [004E50F0](functions/004E50F0.md) |
| [#1672](https://github.com/tonihele/OpenKeeper/pull/1672) | Make a prisoner angry now and then and let it finish its meal | `PrisonerSystem.cs` | record: [00473350](functions/00473350.md), [00473750](functions/00473750.md) |
| [#1674](https://github.com/tonihele/OpenKeeper/pull/1674) | Don't possess Jack, nor a second creature while possessing one | `PossessionRules.cs:32` | record: [004AEEA0](functions/004AEEA0.md) |
| [#1675](https://github.com/tonihele/OpenKeeper/pull/1675) | Play the Raise Dead impact sound when the shot hits a corpse | `ShotSystem.cs:127` | record: [004ABD60](functions/004ABD60.md) |
| [#1680](https://github.com/tonihele/OpenKeeper/pull/1680) | Reach a creature in melee from half its width further away, as DK II does | `CombatRules.cs:376` | record: [0045A550](functions/0045A550.md) |
| [#1681](https://github.com/tonihele/OpenKeeper/pull/1681) | Let the neutral creature change sides, not the creature that found it | `NeutralAdoptionSystem.cs:44` | record: [004790A0](functions/004790A0.md) |
| [#1682](https://github.com/tonihele/OpenKeeper/pull/1682) | Show the complaint of a creature's biggest anger on its flower | `StatusFlowers.cs:253` | record: [00478D00](functions/00478D00.md), [004871B0](functions/004871B0.md), [00596590](functions/00596590.md) |
| [#1683](https://github.com/tonihele/OpenKeeper/pull/1683) | Let a rolling boulder scare the enemies that see it | `BoulderRules.cs:347` | record: [004B32A0](functions/004B32A0.md) |
| [#1684](https://github.com/tonihele/OpenKeeper/pull/1684) | Roll a creature's job over all of its jobs | `CreatureJobSystem.cs:396` | read |
| [#1685](https://github.com/tonihele/OpenKeeper/pull/1685) | Send a hunting hero on to a random creature of the keeper | `HeroJobRules.cs:281` | record: [00462310](functions/00462310.md) |
| [#1688](https://github.com/tonihele/OpenKeeper/pull/1688) | Move a researcher out of a Library it shares with the other side | `ResearchStep.cs:447` | record: [00475E70](functions/00475E70.md), [004C6AE0](functions/004C6AE0.md), [004E85F0](functions/004E85F0.md) |
| [#1689](https://github.com/tonihele/OpenKeeper/pull/1689) | Let the gas cloud and the Trigger Trap scare the enemies | `ShotRules.cs:85` | record: [004AF8E0](functions/004AF8E0.md), [004B32A0](functions/004B32A0.md) |
| [#1690](https://github.com/tonihele/OpenKeeper/pull/1690) | Let the lightning, freeze, chicken, tremor and guided shots scare too | `ShotRules.cs` | read |
| [#1693](https://github.com/tonihele/OpenKeeper/pull/1693) | Let reinforced walls deteriorate at random when the level asks for it | `WallDeteriorationRules.cs:28` | record: [004BB6D0](functions/004BB6D0.md) |
| [#1694](https://github.com/tonihele/OpenKeeper/pull/1694) | Show the Casino's pay out in its tooltip | `WorldHoverText.cs:519` | record: [004D6890](functions/004D6890.md), [004E9250](functions/004E9250.md) |
| [#1695](https://github.com/tonihele/OpenKeeper/pull/1695) | Keep a room of another keeper beside a room out of it | `RoomIndex.cs:115` | record: [004EC900](functions/004EC900.md) |
| [#1697](https://github.com/tonihele/OpenKeeper/pull/1697) | Make a free-range chicken run from the creatures next to it | `ChickenMovementRules.cs:663` | record: [0049CEC0](functions/0049CEC0.md) |
| [#1698](https://github.com/tonihele/OpenKeeper/pull/1698) | Move the chickens one tile at a time | `ChickenMovementRules.cs` | record: [004A1F30](functions/004A1F30.md), [004A26D0](functions/004A26D0.md) |
| [#1699](https://github.com/tonihele/OpenKeeper/pull/1699) | Send a creature under the Chicken spell to its keeper's Hatchery | `ChickenRules.cs:79` | record: [00463BE0](functions/00463BE0.md) |
| [#1700](https://github.com/tonihele/OpenKeeper/pull/1700) | Let the Casino's big winner collect from a room that holds its winnings | `CasinoJackpotRules.cs:405` | record: [00457010](functions/00457010.md) |
| [#1701](https://github.com/tonihele/OpenKeeper/pull/1701) | Put a Graveyard's crypts only where a 5x5 block of it allows | `GraveyardRules.cs:252` | record: [004DD9B0](functions/004DD9B0.md) |
| [#1702](https://github.com/tonihele/OpenKeeper/pull/1702) | Put the Library item stored last at the plus side of the pair | `LibraryStorageRules.cs:142` | record: [004E12A0](functions/004E12A0.md) |
| [#1704](https://github.com/tonihele/OpenKeeper/pull/1704) | Let creatures drink at the Casino's Alcove Barrels and get drunk | `CasinoStep.cs:357` | record: [00456160](functions/00456160.md), [00456690](functions/00456690.md), [00456B70](functions/00456B70.md) |
| [#1705](https://github.com/tonihele/OpenKeeper/pull/1705) | Let a creature with nothing else to do gamble in the Casino | `CreatureJobSystem.Idle.cs:69` | record: [00478680](functions/00478680.md) |
| [#1706](https://github.com/tonihele/OpenKeeper/pull/1706) | Let creatures with nothing to do watch a fight in the Combat Pit | `CombatPitSpectatorRules.cs:136` | record: [00457780](functions/00457780.md), [00457F40](functions/00457F40.md), [004580D0](functions/004580D0.md) |
| [#1708](https://github.com/tonihele/OpenKeeper/pull/1708) | Cast the possessed creature's spells (keys 2 to 4) | `PossessionControls.cs:50` | read: [004984D0](functions/004984D0.md), [004F7AB0](functions/004F7AB0.md), [00514830](functions/00514830.md) |
| [#1710](https://github.com/tonihele/OpenKeeper/pull/1710) | Turn a possessed Vampire into a bat | `PossessionAbilityRules.cs:64` | record: [004100F0](functions/004100F0.md), [0048ED40](functions/0048ED40.md), [0048EE70](functions/0048EE70.md) |
| [#1711](https://github.com/tonihele/OpenKeeper/pull/1711) | Let a possessed Monk or Fairy pray | `PossessionAbilityRules.cs:71` | record: [00499840](functions/00499840.md) |
| [#1713](https://github.com/tonihele/OpenKeeper/pull/1713) | Let a possessed Vampire hypnotise a creature | `PossessionRules.Inputs.cs:101` | record: [004C10E0](functions/004C10E0.md), [004C17A0](functions/004C17A0.md), [005163C0](functions/005163C0.md) |
| [#1715](https://github.com/tonihele/OpenKeeper/pull/1715) | Let a possessed Maiden of the Nest frighten a creature | `PossessionControls.cs:106` | record: [0045C5D0](functions/0045C5D0.md), [0048E160](functions/0048E160.md), [00514470](functions/00514470.md) |
| [#1716](https://github.com/tonihele/OpenKeeper/pull/1716) | Frame the ability icons that are on | `PossessionHudView.cs:55` | record: [00420D10](functions/00420D10.md) |
| [#1717](https://github.com/tonihele/OpenKeeper/pull/1717) | Let a possessed creature hit enemy doors | `PossessionRules.Act.cs:434` | record: [00514830](functions/00514830.md), [00516050](functions/00516050.md) |
| [#1719](https://github.com/tonihele/OpenKeeper/pull/1719) | Keep the hypnotised creature out of the possession group | `Inputs.cs:101` | record: [00461980](functions/00461980.md), [00487C70](functions/00487C70.md), [005163C0](functions/005163C0.md) |
| [#1721](https://github.com/tonihele/OpenKeeper/pull/1721) | Let a possessed sniper turn on sniper mode | `PossessionControls.cs:111` | record: [0040FDF0](functions/0040FDF0.md), [004424A0](functions/004424A0.md), [004984D0](functions/004984D0.md) |
| [#1724](https://github.com/tonihele/OpenKeeper/pull/1724) | Slow a badly hurt possessed creature, and hold a frozen one still | `PossessionWorld.cs:89` | read: [0040E910](functions/0040E910.md) |
| [#1725](https://github.com/tonihele/OpenKeeper/pull/1725) | Let creeping win over running | `PossessionView.cs:103` | record: [0040E910](functions/0040E910.md), [0048ABB0](functions/0048ABB0.md) |
| [#1729](https://github.com/tonihele/OpenKeeper/pull/1729) | Play the possessed creature's footsteps | `PossessionView.cs:228` | record: [0040E910](functions/0040E910.md) |
| [#1730](https://github.com/tonihele/OpenKeeper/pull/1730) | Let the group attack what the possessed creature hits | `PossessionRules.Followers.cs:264` | record: [0045CB00](functions/0045CB00.md) |
| [#1731](https://github.com/tonihele/OpenKeeper/pull/1731) | Take a scared follower out of the group | `FearRules.cs:322` | record: [0045F030](functions/0045F030.md) |
| [#1732](https://github.com/tonihele/OpenKeeper/pull/1732) | Play the angry animation when the Casino takes the gamblers' money | `CasinoStep.cs:419` | record: [004567D0](functions/004567D0.md), [004D6880](functions/004D6880.md), [004D6890](functions/004D6890.md) |
| [#1734](https://github.com/tonihele/OpenKeeper/pull/1734) | Expire frozen status independently of creature AI during possession (#1463) | `CreatureStatusSystem.cs:194` | record: [00487C70](functions/00487C70.md), [0048E160](functions/0048E160.md), [004BE090](functions/004BE090.md) |
| [#1735](https://github.com/tonihele/OpenKeeper/pull/1735) | Respect frozen status in possessed attacks and digging (#1465) | `PossessionSession.cs:315` | record: [0040E910](functions/0040E910.md), [004100F0](functions/004100F0.md) |
| [#1739](https://github.com/tonihele/OpenKeeper/pull/1739) | Let an Imp leave the gold a Dungeon Heart can't hold as loose gold | `ImpTaskSystem.Gold.cs:396` | record: [00466AC0](functions/00466AC0.md), [004F3C60](functions/004F3C60.md) |
| [#1740](https://github.com/tonihele/OpenKeeper/pull/1740) | Hold a Dungeon Heart's healing until its opening sequence is over | `DungeonHeartSystem.cs:198` | record: [004D9A60](functions/004D9A60.md) |
| [#1742](https://github.com/tonihele/OpenKeeper/pull/1742) | Add the gold density option of skirmish and multiplayer games | `GameDatabase.cs:290` | record: [0050C800](functions/0050C800.md) |
| [#1750](https://github.com/tonihele/OpenKeeper/pull/1750) | Warn the keeper of low mana and pop imps when it stays low | `ManaPressureRules.cs:33` | record: [004C10E0](functions/004C10E0.md) |
| [#1752](https://github.com/tonihele/OpenKeeper/pull/1752) | Compare a spell's cost with the mana alone | `KeeperSpellRules.cs:195` | record: [004C1740](functions/004C1740.md) |
| [#1753](https://github.com/tonihele/OpenKeeper/pull/1753) | Limit the mana gain per second | `ManaRules.cs:241` | record: [004C10E0](functions/004C10E0.md) |
| [#1754](https://github.com/tonihele/OpenKeeper/pull/1754) | Charge for possession like DK II | `ManaRules.cs:368` | record: [004C10E0](functions/004C10E0.md), [004C17A0](functions/004C17A0.md) |
| [#1755](https://github.com/tonihele/OpenKeeper/pull/1755) | Add the fog of war option of skirmish and multiplayer games | `SkirmishStartupRules.cs:51` | record: [0050C800](functions/0050C800.md) |
| [#1757](https://github.com/tonihele/OpenKeeper/pull/1757) | Send creatures on the Destroy Enemy Rooms job to wreck their target's rooms | `RoomAttackRules.cs` | record: [004582C0](functions/004582C0.md), [00497DF0](functions/00497DF0.md) |
| [#1758](https://github.com/tonihele/OpenKeeper/pull/1758) | Charge the Call to Arms the same way, and end possession on the mana less the upkeep | `ManaSystem.cs:48` | record: [004C0090](functions/004C0090.md), [004C10E0](functions/004C10E0.md), [004C17A0](functions/004C17A0.md) |
| [#1760](https://github.com/tonihele/OpenKeeper/pull/1760) | Hold the mentor messages in DK II's message queue | `PlayerMessages.cs:203` | read |
| [#1761](https://github.com/tonihele/OpenKeeper/pull/1761) | Show each message's tab with DK II's icon, at most eight of them | `MessageTypeTable.cs:41` | record |
| [#1764](https://github.com/tonihele/OpenKeeper/pull/1764) | Tell the owner when an enemy Imp starts taking a room over | `ImpTaskSystem.Work.cs:115` | record: [00466080](functions/00466080.md) |
| [#1765](https://github.com/tonihele/OpenKeeper/pull/1765) | Tell the keeper when the battle in the Combat Pit is over | `CombatPitRoomStep.cs:61` | record: [004D7A60](functions/004D7A60.md) |
| [#1766](https://github.com/tonihele/OpenKeeper/pull/1766) | Tell the keeper when the Lair has no free spot | `CreatureSleepSystem.cs:235` | record: [0046F4F0](functions/0046F4F0.md), [004E0470](functions/004E0470.md) |
| [#1767](https://github.com/tonihele/OpenKeeper/pull/1767) | Tell the keeper when bodies can't be cleared for want of a Graveyard | `GraveyardRules.cs:103` | record |
| [#1768](https://github.com/tonihele/OpenKeeper/pull/1768) | Tell the keeper when a creature turns unhappy or angry | `CreatureAngerRules.cs:70` | read: [004C4600](functions/004C4600.md) |
| [#1771](https://github.com/tonihele/OpenKeeper/pull/1771) | Turn a worker dropped onto the middle of the Dungeon Heart back into mana | `DropLandingRules.cs:206` | record: [00459180](functions/00459180.md), [0046EAB0](functions/0046EAB0.md) |
| [#1772](https://github.com/tonihele/OpenKeeper/pull/1772) | Tell the keeper a Combat Pit is needed when a creature has outgrown the Training Room | `CreatureJobSystem.cs:604` | read |
| [#1773](https://github.com/tonihele/OpenKeeper/pull/1773) | Tell the keeper when a creature finds no room for its job | `CreatureJobSystem.cs:594` | record: [004D8870](functions/004D8870.md), [004E0470](functions/004E0470.md) |
| [#1774](https://github.com/tonihele/OpenKeeper/pull/1774) | Tell the keeper when a creature that wants to gamble finds no Casino | `JobRules.cs:196` | record: [004560F0](functions/004560F0.md) |
| [#1775](https://github.com/tonihele/OpenKeeper/pull/1775) | Send no more messages to a keeper whose game has ended | `PlayerMessages.cs:362` | read: [004C4600](functions/004C4600.md) |
| [#1776](https://github.com/tonihele/OpenKeeper/pull/1776) | Make the other keepers lose when a keeper wins a skirmish | `VerdictRules.cs:33` | record: [004BE630](functions/004BE630.md) |
| [#1777](https://github.com/tonihele/OpenKeeper/pull/1777) | Let the last side standing win when a keeper loses by the level script | `VerdictRules.cs:47` | record: [004BE630](functions/004BE630.md) |
| [#1780](https://github.com/tonihele/OpenKeeper/pull/1780) | Tell the keeper when the Casino's big winner can't be paid | `CasinoJackpotRules.cs:525` | record: [00457560](functions/00457560.md) |
| [#1782](https://github.com/tonihele/OpenKeeper/pull/1782) | Tell the keeper of its own win or loss before the messages stop | `PlayerMessages.cs:362` | read |
| [#1783](https://github.com/tonihele/OpenKeeper/pull/1783) | Tell the keeper when a possession ends for want of mana | `PossessionRules.Upkeep.cs:17` | record: [004C10E0](functions/004C10E0.md) |
| [#1784](https://github.com/tonihele/OpenKeeper/pull/1784) | Tell the keepers whether a room was claimed, taken over or lost | `RoomHealthRules.cs:187` | record: [004E5650](functions/004E5650.md) |
| [#1785](https://github.com/tonihele/OpenKeeper/pull/1785) | Tell the keeper about a missing job room when a liked job is checked | `CreatureJobSystem.cs:594` | record: [004D8870](functions/004D8870.md), [004E0470](functions/004E0470.md) |
| [#1786](https://github.com/tonihele/OpenKeeper/pull/1786) | Don't ask for a Casino for a creature without the stake | `JobRules.cs:196` | record: [004560F0](functions/004560F0.md) |

[#1689](https://github.com/tonihele/OpenKeeper/pull/1689) and [#1690](https://github.com/tonihele/OpenKeeper/pull/1690) match because ours keeps DK2's inert threat call; OpenKeeper deliberately makes it work.

## Limits

The marker tracks PR numbers: the 126 open PRs can still change after this review. A match marked `read` had at
least one of its functions read again; the rest lean on our records.
