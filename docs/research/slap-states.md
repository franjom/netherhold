---
systems: [keeper-spells, creatures]
---
# The slap's states: 67, 77, 120

- `DKII.EXE` v1.70 (GOG), read with Ghidra 12.1.4 on 2026-10-07.
- **Built:** ADR-0401, `SlapRules` (Q569, owner 2026-10-07: build the slap's state moves); the angle, knock-back,
  effect and cry of section 4 in ADR-0831 (Q902), not watched against DK2.
- The slap is `Hand_SlapCreature` `0x0048B8A0`; its arms before the move are ADR-0373
  (`HandSystem.OutcomeOf`). The reaction is `0x0046F1F0`, the handler of 77 and, through the thunk
  `0x00470C00`, of 67 and 120 (`creature-state-table.md`).

## 1. The move — STRONGLY INFERRED

After the early returns (a Horny to 242; states 76, 101 and 193 nothing; 209 and 255 the short
path), by the room the creature holds a place in (`+0x3B9`):

| place | move |
|---|---|
| none, in 67, 120, 132 or 197 | nothing: the slap returns |
| none, otherwise | 77 (`0x0048B9FE`) |
| a room its slapper does not own | nothing |
| its slapper's Workshop (type 10) | a running action ended (`0x00496D00`, `0x00496D20`), then 67 (`0x0048B9DB`) |
| its slapper's Prison (type 11) | a running action ended, then 120 |
| its slapper's Torture Chamber (type 12) | the damage only, and return |
| another of its slapper's rooms | 77 |

The move is `SetState` (`0x0048BA00`). **Refused, the slap returns**: no knock-back, slap turn,
anger, heading, damage, speed, sound, count or trigger (`0x0048BA0B`). Taken, the state-83 arm
(`0x0048BA1A`) tests the state just set, which is the move's, so it never matches after one of these
moves. Then the rest of the slap as ADR-0373 has it.
Re-read 2026-11-30: action22's only start site is the unreachable call at `0x0048BA4F`.
The reachability and suspected-defect evidence are in [the slap record](functions/0048B8A0.md);
the coverage row therefore classifies action22 as Unreachable. No action22 runtime is needed.

The transition table refuses 77 from 71, 207, 208, 216–219 and 246 (among them the dying 216 and
217 and the frozen 218), so a creature in one of those takes no slap at all.

## 2. The reaction `0x0046F1F0` — STRONGLY INFERRED

1. At `Age` below 2: a running action ended, action 19 (`0x13`) started (`CreatureAction_Begin`).
   Action 19's record plays art slot 4 (byte `+0x14` of record 19, `0x006E43D3`, written by the
   filler at `0x004956A0`; `creature-action-table.md`).
2. While an action runs: for each door (thing class 4, `traps.md` §11) on its tile that is not its
   own owner's or whose lock mode (`+0x111`, `doors-and-traps.md`) is set, its velocity is zeroed:
   the knock-back stops at such a door. Returns 1.
3. Ended: velocity zeroed. A Horny (`def+0x686` bit 14) to 238. A place in a Workshop to 63, a Prison
   to 115, a Torture Chamber to 130, each returning `SetState`'s answer. Otherwise a worker
   (`def+0x686` bit 0) to 10, 1 if taken; otherwise 0, idle.

The transition table refuses 10 from 77 (category 7 into WorkerJob), so a slapped worker in 77 also
idles, and 1 sends it to 10 on its next turn.

## 3. Ours

- `HandSystem.Slap` makes the move (`SlapRules.Move`) on the main path and treats a refusal as the
  slap ignored.
- `SlapReactionStep` runs the reaction for every creature in 67, 77 or 120 (activity `Slapped`), after the
  action poll and the fight scan, as the dispatcher does; the prisoner systems leave a captive in 120 to it.
- `SlapRules.React` begins action 19, its clip and its cry at ours' `Age` 0, which is DK2's 1: the slap's own
  turn. The clip's first wrap ends it. The §2 step 2 door loop runs on every call until then, and the vector is
  zeroed when it ends. `ActionUntilTick` keeps a finite marker (`AnimationTimingRules.CountedHoldTicks`, art slot
  4, count 0) that the reaction does not read.
- The knock-back, effect, cry and recoil clip of section 4 are built (ADR-0831), on the shared action
  clock. A slapped Horny departs in 242 before the move (ADR-0776), so
  the Horny arm to 238 here is not reached.
- The move stops the creature's walk (`StopMoving`): DK2 moves only a walking state and the
  reaction zeroes the velocity, where ours' mover would follow a loaded route.
- A slapped Imp now pays the reaction and a fresh task choice before its faster swings: in the
  fixture it comes out ahead only on a wall 400 times as hard
  (`HandTests.ASlappedImpFlinchesThenDigsFaster_…`). The owner confirmed from play (2026-10-07) that
  a slapped Imp flinches, then digs on faster.

## 4. What the slap shows and sounds - STRONGLY INFERRED (binary and shipped data, 2026-12-09)

Read for Q902. Nothing here was watched in the running game.

**The hand.** A right press over a slappable creature posts action `0x3E` with the creature's id and
the camera's first angle word (`+0xD84`, `0x004092CF`), then requests cursor state 11
([00408EE0](functions/00408EE0.md)): Slap.png, 15 frames at 30 a second, with the hand's sound
`HAND/0xC5` at frame 3 ([0040E520](functions/0040E520.md), built). The angle reaches
[Hand_SlapCreature](functions/0048B8A0.md) as its first argument through hand state 5
([00513690](functions/00513690.md), [004C0F80](functions/004C0F80.md)).

**The main path**, after the move of section 1 is taken:

1. **Knock-back** (`0x0048BB00`..`0x0048BB55`), skipped while `+0x3E6` bit 15 is set or within variable
   19 (4) turns of the last slap. The persistent velocity `+0x104/+0x108/+0x10C` becomes
   (`sin a` x `F`, `-cos a` x `F`, 0), with `a` the packet's angle, the 16.16 sine table at
   `0x006C1488` (its cosine `0x800` further on) and `F` variable 79, `ForceAppliedToSlappedCreature`
   (1024, `0x006F28C0`), shifted left 4: a vector of length 16384 pointing where the camera looks.
2. **Heading.** After the anger, `+0xF4` becomes the angle less `0x400`, masked to 11 bits
   (`0x0048BBA2`): the creature is turned to face the camera, so it slides backwards.
3. The damage, the speed-up and the work timer (section 1, hand-of-evil.md section 4).
4. **The effect.** When the definition's word `+0x772` is nonzero it is created through world slot
   `+0x38C` ([00509580](functions/00509580.md)) with the creature's owner, its position and its heading
   (`0x0048BC51`..`0x0048BC94`). The loader copies it from file `+0xF3E`
   ([00492320](functions/00492320.md), `0x0049371A`). Shipped: **19 for 42 of the 46 records, 238 for
   the Imp, 0 for the Skeleton, the Unique Skeleton and Jack.** Effect 19 is "Slapping a Creature":
   two turns, 12 elements a turn of element 15, "Blood" (art `nblood`). Effect 238 is "Slapping an
   imp": two turns, 8 a turn of element 412 (art `gsparkle`).
5. The count and the two trigger events. The events play nothing themselves.

**The short path** (states 209 and 255) creates the same effect after its damage and events and before
`0x004813C0`. It writes no velocity and no heading.

**The reaction** (section 2). Action 19 plays art slot 4, the `-Recoil(hff)` clip of every shipped
creature but Horny and Jack (`Imp_Recoil_hff` 11 frames at 20 a second, `Warlock-Recoil(hff)` 52 at
30, `Knight-Recoil(hff)` 26, `Bile_Demon-recoil(hff)` 46). Its table record carries sound `0xC5`
([creature-action-table.md](creature-action-table.md)), which the action starter requests in the
creature's own category at its position ([00496700](functions/00496700.md)): **the cry**. It is the
same group number as the hand's, in a different category. **One cry a slap:** the dispatcher
increments the state's age before the handler runs, so after the slap's `SetState` the first call
sees age 1 and the action begins once. **None for a slap during the recoil:** the state is entered
again and the action begun again, but the starter keeps a matching clip that is still running
(`0x004967BA`) and its sound gate stays shut (`0x004968AC`), so the clip plays on and ends when it
would have. The damage call requests no sound for an ordinary creature
([004B2CE0](functions/004B2CE0.md)).

**The slide.** The physical pass moves a sixteenth of the vector a turn and then scales x and y by
(`0x1000` - 327) / `0x1000` ([004B2030](functions/004B2030.md)). That gives 1024 units, a quarter tile,
on the first turn and about 8 percent less each turn after, until the reaction zeroes the velocity
when the clip ends, or on any call of the reaction that finds a foreign or locked door on its tile. Over a Warlock's 52-frame recoil
that is about a tile and a half. The distances are derived, not captured.

**Ours (ADR-0831).** `HandSystem.Slap` and `SlapRules` make the move, the damage, the anger, the
speed-up, the count and the events, and:

- **Angle.** `SlapCreatureCommand.Angle` is optional: the hand posts the camera's heading
  (`IWorldPointerHost.ViewHeading`), the computer keeper 0, a packet replay the packet's second word.
  With an angle, `SlapRules.KnockBack` writes the persistent vector (`CreaturePhysicsRules` carries it) and
  the heading is the angle less `0x400`. Without one (scenario files, the campaign player, journal
  record 9) the slap neither pushes nor turns the creature.
- **Effect.** `SlapRules.RequestEffect` on the main and short paths, from `CreatureDef.SlapEffectId`
  (file `+0xF3E`).
- **Cry.** `SlapRules.React` begins action 19 through `CreatureActionSounds.Begin` at ours' age 0.
  A slap during a running recoil enters the state afresh and keeps the clip: no second cry, no clip restart.
  On the turn the recoil ends, the kept clip is still marked as wrapped, so it cries and lasts one turn
  (suspected DK2 defect DK2-284, copied, ADR-0783).
- **Clip.** The `slapped` clip key maps to art slot 4 (`ArtSourceMap`) and plays once from the slap's turn.
- **Not built:** the campaign player's angle. Open: a possession during the recoil (Q2702) and a creature
  without standing art (Q2703).
