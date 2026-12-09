---
systems: [tooling-process, rooms, creatures, combat, audio, art-assets, data-formats, campaign-triggers]
---
# OpenKeeper PR relevance from #1545 to #1565

Reviewed 2026-12-09, continuing the [previous audit](openkeeper-pr-audit-1481-1544.md).
Five PRs were merged upstream in this range: #1549, #1553, #1555, #1557 and #1558. The
others are open. #1552, #1554 and #1556 are not PRs. Each PR's body was compared with this
checkout and the function KB, and every claimed rule was then read in DKII.EXE through
pyghidra-mcp on 2026-12-09. Mesh claims were also checked against all 2015 KMFs in
`Meshes.WAD`. Effect and object claims were checked against `Objects`/`Rooms`/`Effects`/`EffectElements.kwd`
and `Text.str`. No PR was checked by playing the game.

| PR | Disposition |
|---|---|
| [#1545](https://github.com/tonihele/OpenKeeper/pull/1545) | **Built and matches.** `FinaleRules.OnVerdict`/`Celebrate` ([004BF9E0](functions/004BF9E0.md)) and `FinaleRules.Fireworks` ([004B9EC0](functions/004B9EC0.md)): effect 320 at the Heart, z `0x1000`, +6 turns, or +14 while possessing (`FinaleTests`, `PartyPopSoundTests`). **Binary check:** `0x004BF9E0` matches and does not exit possession; OpenKeeper's possession exit is its own rule. `0x004BA011`-`0x004BA0A8` asks pop `0x344` without testing the effect's result. Ours plays it only when the effect is created, which differs only for a refused request. |
| [#1546](https://github.com/tonihele/OpenKeeper/pull/1546) | **Built.** The chair arcs are `ChairSparks` with `ObjectState.TortureChairPulse` (`ChairSparksTests`, [00499300](functions/00499300.md), [005A1340](functions/005A1340.md)). The seating is `TortureSystem.SeatOnTheChair` ([00484110](functions/00484110.md), [00484590](functions/00484590.md)). **Binary check:** the arcs and the seating match. `+0x92` bit 0 at `0x004995F5`/`0x00499712` is the chair's bit. The seated victim's own arcs are `ChairVictimArcs`: the chooser `0x0048C209` sets the victim's `+0x92` bit 1 when it installs art 25 under the chair arm ([0048BE50](functions/0048BE50.md)). Only clips with points below 2000 show anything; the troll, knight, thief, goblin, warlock, bile demon, dark angel and maiden clips have none. That the bit lasts exactly while the victim sits is HYPOTHESIS, and so is the crackle starting at sitting. "Keep the shock looping" is OpenKeeper's answer to Q895. The binary reinstalls the electrocute art every pulse turn (`0x0048C1D5`), which points the other way. The MP2 loader is Java tooling. |
| [#1547](https://github.com/tonihele/OpenKeeper/pull/1547) | **Built and matches, more exactly than the PR.** `ObjectMovementRules.StepMove` offers an alternating `ChickenStep` (`0x110`) when the step count is 1 (`ObjectSoundTests`, `WorldSoundTests`, [0049FA50](functions/0049FA50.md)). **Binary check:** `0x0049FA95` asks only for `def+0x113 == 9`, `+0x170 == 1` and bit 0 of global `0x006E4FD4`, which is incremented whether a sound is asked or not. OpenKeeper's route-completion trigger is an approximation. |
| [#1548](https://github.com/tonihele/OpenKeeper/pull/1548) | **Built and matches.** `WorkshopTimerRules.Tick` steam block: effect `+0x425` (50) at a floor slot, then 0x2E9 (`WorkshopTimerTests`, `WorkshopSoundTests`, [004F4B20](functions/004F4B20.md)). **Binary check:** `0x004F4B20`-`0x004F4C2D` reloads with `random(16·tps)+8·tps` and plays at height `0x1000`, heading 0. Smoke (`0x004F4DDD`) and bubbling (`0x004F4F09`) re-read and match. OpenKeeper misorders the timers (DK2: steam, lava spill, smoke, bubbling, as ours) and steams only with floor furniture; DK2 needs only a floor slot. |
| [#1549](https://github.com/tonihele/OpenKeeper/pull/1549) | Merged. Java logging only. |
| [#1550](https://github.com/tonihele/OpenKeeper/pull/1550) | **Built and matches.** `RoomCapacityRules.Claim` ([004E5A70](functions/004E5A70.md)) counts a Workshop worker. The tooltip is `WorldHoverText` template 2584 ([004E9250](functions/004E9250.md)). **Binary check:** the tail of `0x004E5A70` adds units to room `+0x6B`/`+0x6D`. The bug was OpenKeeper's. No test pins "Workers: n / m" for a working Troll. |
| [#1551](https://github.com/tonihele/OpenKeeper/pull/1551) | **Gap.** `WorkshopStep.Work` (state 65, [00470860](functions/00470860.md)) asks 0x112 but no sparks. **Binary check:** `0x00470A15`: when the state age % (4·tps) == 0, the first Anvil *on the worker's own tile* asks its idle effect `+0x117` (42, "Sparks for Forge") at the Anvil's `+0x1A`, heading 0, owner `+0x28`, with no sound. Age restarts at every entry of state 65 (each 6-12 swings), so the first spark is at age 16. State 66 has the same arms but is unreachable ([00470560](functions/00470560.md)). |
| [#1553](https://github.com/tonihele/OpenKeeper/pull/1553) | Merged. **Built and matches.** `RenderMesh.FromModel` resolves an animated control point as primitive (low word) and vertex (high word). `RenderAnimation.SampleVertex` samples it (`RenderAnimationTests`, [005835E0](functions/005835E0.md), [0059D260](functions/0059D260.md), [00580E40](functions/00580E40.md)). **Binary check:** `0x005835E0` → `0x0057E5B0`, and the shipped examples match. |
| [#1555](https://github.com/tonihele/OpenKeeper/pull/1555) | Merged. **Built and matches:** we sample points from the clip vertex, with no marker tracks, as DK2 does (`0x005835E0`). Ours lerps between integer-frame samples (ADR-0390), the same approximation as the mesh draw. |
| [#1557](https://github.com/tonihele/OpenKeeper/pull/1557) | Merged. **Cannot occur in ours.** `KmfReader.PositionAt` returns key g for a span ≤ 0. **Binary check:** the 1/n table at `0x007810A0` has entry 0 never written, so an equal-key pair gives t = 0, as OpenKeeper's fix does ([0057E5B0](functions/0057E5B0.md), [0058F480](functions/0058F480.md)). Over all 1145 animated KMFs and every integer frame, the selected span is always ≥ 1. OpenKeeper's zero spans come from its converter. The comment at `KmfReader.cs` L265-267 claims such keys occur, and is wrong. |
| [#1558](https://github.com/tonihele/OpenKeeper/pull/1558) | Merged. **Id table correct.** The PR omits the graphics-detail gate (`[0x00759AEC]` > 3) on the 0-999, 1000-1999 and 2000-2999 arms. DK2 asks for points by id only for 0, 5000, 8000 and 10002 (callers of [0059D380](functions/0059D380.md)). The other ids are bucketed in [005A3AA0](functions/005A3AA0.md). 3000, 7000, 10000 and 10016 are never read. Built: 5000 (dazed), 8000, 10001, 4000-4009, 2000-2999 (fire 262, `FireyHead`), 6000-6999, <2000 crackle, 11000-11015. Not built: the trail ribbons 0-999/1000-1999 ([005A14E0](functions/005A14E0.md); the tint words are read, the channel order, material and blend are not), the blood pool at 5000, strike point 0, bucket 10002. DK2's point-list order and the owner argument of the 2000 arm's request are unread ([005A3AA0](functions/005A3AA0.md)). There is no shared id table; the constants are duplicated. |
| [#1559](https://github.com/tonihele/OpenKeeper/pull/1559) | **Bug of ours, plus a gap.** `WorkshopTimerRules.Tick`'s lava-spill block plays the picked object's idle effect and 0x2E9 for any furniture. **Binary check:** `0x004F4D3D` skips effect and sound when the mesh-point 10002 lookup fails. Only `WorkShop Steel Bucket.kmf` has 10002 (vertex 18), so an Anvil, Bench or Pillar pick does nothing. DK2's walk can land on a non-bucket; OpenKeeper's "a random Steel Bucket" is wrong there. The work-state spill `0x0047094E`: same period as the Anvil, effect 69 at point 10002, heading `atan2(point−obj) & 0x7FF`, no sound. |
| [#1560](https://github.com/tonihele/OpenKeeper/pull/1560) | **Built, two differences.** `FinaleRules.PickUpGem` (state 233, [004744F0](functions/004744F0.md)) requests 258 at point 8000 after 13 s. **Binary check:** `0x00474652`-`0x00474721` matches. The effect is placed once and not tied ([00509580](functions/00509580.md) gets no creature id). Ours attaches it. DK2 also sets `+0x3EA` bit 0x80000, which drives the art-0x17 override in [0048BE50](functions/0048BE50.md) at `0x0048C55B`. We never set it, but our art is already 23. |
| [#1561](https://github.com/tonihele/OpenKeeper/pull/1561) | **Gap.** The rules match the binary. **Binary check** ([00487C70](functions/00487C70.md)): the pool is effect 140 at point 5000's x/y (or the creature's position), z the cell floor ([004545C0](functions/004545C0.md)), heading the creature's, once (`0x00487F97`-`0x00487FF8`). Beyond the PR: the death effect word at CREATURES `0xF40` (Imp 226, Skeleton 200, Vampire 202, Stone Knight 290) is asked when `+0x3E6` bit 0x40 is clear (`0x00487F05`). A frozen death asks 260 and leaves no body (`0x00487EBF`/`0x00487ECB`). The corpse flies are effect 52 every 16 turns, off water, carried bodies included ([004B12D0](functions/004B12D0.md) `0x004B160D`-`0x004B1643`). |
| [#1562](https://github.com/tonihele/OpenKeeper/pull/1562) | **Sound built, effects a gap.** `WeaponImpactRules` ([004998A0](functions/004998A0.md)) asks the sound at all five sites, but neither effect and no strike point. **Binary check:** the swing asks attacker point 0, falling back to the target's `+0x1A` (`0x00498F08`, [00498E30](functions/00498E30.md)). The possessed arm does the same (`0x00514C31`-`0x00514C8B`, [00514830](functions/00514830.md)). Effect 0xED is asked once a type row exists, *for any surface*. 0x139 is asked only for blade/scythe on surfaces 4-5 (table `0x0069DA38`). The effects are untied and take the attacker's heading. OpenKeeper's tie to the entity is not DK2. |
| [#1563](https://github.com/tonihele/OpenKeeper/pull/1563) | **Built.** Ignition ([0048EBD0](functions/0048EBD0.md), three callers), `StatusEffectRules.UpdateBurning` ([0048E160](functions/0048E160.md)) and the head fire `FireyHead` (`FireyHeadTests`, `MeshPointFlagViewTests`). **Binary check:** the arm `0x005A3C8F`-`0x005A3DBA` asks 262 at each point of the run, last first, when `+0x91` bit 0x20 and detail ≥ 4. The bit is burning, or a Boulder on lava (`0x004A122D`, [004A10E0](functions/004A10E0.md)); ours draws the Boulder's fire while object 74 is in state 17 on a lava tile. Lava never ignites. The bit is written only at an art install, so DK2's fire may lag the timer; ours follows `BurningTicks` live (HYPOTHESIS), takes the detail gate as passed and paces at the 50 ms quantum. |
| [#1564](https://github.com/tonihele/OpenKeeper/pull/1564) | **Built and matches.** `HornyFireFeet` ([005A3AA0](functions/005A3AA0.md), `HornyFireFeetTests`). **Binary check:** 268 at 6000-6999, 282 on water, 292 within 0.01 of the floor. Q907's open setter of `+0x91` bit 0x80: two stores of IsHorny (`def+0x686` bit 14) were found, the install path of `0x0048BE50` (`0x0048C6C9`-`0x0048C6E6`) and `0x00487A16` in [004872A0](functions/004872A0.md). |
| [#1565](https://github.com/tonihele/OpenKeeper/pull/1565) | **Built and matches.** `CreatureLightningVisual` (20 ticks, [004AF1E0](functions/004AF1E0.md)) and `LightningCracklePairs.ChooseInto` ([005A1340](functions/005A1340.md)) (`LightningTests`). **Binary check:** `0x004AF2DA` stores 0x14 into `+0x4E3`. The flag is cleared at `0x0048BEBE` and set at `0x0048C6F1`. **Differs:** `StatusEffectRules.Lightning` returns early for `IsDown`, but DK2 tests only thing liveness, so a collapsed creature is still struck. It is unread whether shot targeting already excludes it. |

## Bugs of ours

- **Workshop lava spill (#1559):** `WorkshopTimerRules.Tick` should keep both draws but
  play the effect and 0x2E9 only when the walk reaches a Steel Bucket (type 16). The
  tests that pin the wrong case are the `(Anvil, AnvilSparks)` case of `WorkshopTimerTests` and `WorkshopSoundTests` L66.
  Q733a and [workshop-timers.md](workshop-timers.md) §3/§6 can now say that point 10002
  exists on the bucket only.
- **Frozen death (#1561):** a frozen creature that dies leaves a body. DK2 leaves none
  and asks effect 260. [creature-status-effects.md](creature-status-effects.md) §2 says
  0x104 "follows" the creature; it is asked once at death.
- **Melee hit effect 0xED (#1562):** [sound-effects-combat.md](sound-effects-combat.md) §5 and
  the `WeaponImpactRules` comment say a surface outside 1-7 asks nothing. That holds for
  the sound only.
- **Lightning on a collapsed creature (#1565):** the `IsDown` guard. Low impact.
- **Finale beam (#1560):** effect 258 is attached instead of placed once. Low impact.
- **`KmfReader.cs` comment (#1557):** wrong claim about backwards keys in shipped data.

## Gaps to build

1. Anvil sparks while working (#1551): simulation only, static effect stream, no hash change.
2. Death effects (#1561): the blood pool 140 at point 5000 with the floor z, the
   `CreatureDef` death effect from `0xF40`, frozen death 260 with no body, and corpse
   flies effect 52. The pool needs a "resolve the mesh point once, then leave it in place" request.
3. Melee hit effects 237/313 at attacker point 0 (#1562). The same one-shot request is
   needed, and `ViewEffectRequest` cannot express point id 0 today
   (`WorldScene.Effects.cs:57` treats 0 as "no point").
4. The bucket's spill at mesh point 10002, both in the work state and in the timer
   (#1559). The point is at bucket vertex 18. The simulation needs an art-derived offset table, or the view resolves it.
5. The attack and speed-blur ribbons (#1558, [005A14E0](functions/005A14E0.md)). The gates
   and the tint words are known; the channel order, material and blend are not.

## Open questions touched

- Q907: the `+0x91` bit 0x80 setter is answered (#1564 row), and the blood pool is now read (#1561).
- Q733a: point 10002 exists on the Steel Bucket only (#1559).
- Q895: still open; see #1546. The seated victim's crackle and the head fire are listed in Q917.
