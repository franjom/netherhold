---
systems: [keeper-spells]
---
# The Hand of Evil: picking up, dropping, slapping

Milestone M8. The keeper's only direct contact with a creature.

**Source(s).** `DKII.EXE` v1.70, read 2026-09-05 and 2026-09-06, with the owner's
observations through 2026-09-13 as the behavioural anchor. Addresses are **facts
about the binary in our own words**; no decompiler output enters this repository
(ADR-0046).

**Implementation.** `DK2.Simulation.HandRules`, `EfficiencyRules`,
`Systems.HandSystem`, and the four commands in `Commands/HandCommands.cs`
(`PickUpCreatureCommand`, `PickUpObjectCommand`, `DropCommand`,
`SlapCreatureCommand`). Decisions: ADR-0062, ADR-0064, ADR-0069, ADR-0075, ADR-0526 (supersedes ADR-0077).

**Tests.** `HandTests` (`tests/DK2.Simulation.Tests`);
`scenarios/creatures/a_keeper_drops_a_warlock_and_an_imp_on_open_ground.yaml`.

---

## Summary of confidence

| Claim | Status |
|---|---|
| The hand is an array on the keeper, capacity `MaxNumberOfThingsInHand` = 64 | **STRONGLY INFERRED** — read from the pick-up handler and from DK2's own debug dump, which prints `NumberOfThingsInHand` and `MaxNumberOfThingsInHand` side by side; a thing already in a hand is refused by an explicit scan of the array |
| **Dropping is last-in-first-out** | **CONFIRMED** (owner, 2026-09-06), on top of the drop handler reading back the slot it is about to free. It holds **across kinds**: DK2 keeps one array of things, so a creature and a chicken share the slots |
| **The hand holds objects too** — a chicken, a pile of gold, a special | **CONFIRMED, BUILT** (owner, 2026-09-06; ADR-0075): *"I can pick up a chicken and drop it in the prison, or anywhere in the dungeon, on my owned tiles"*, with a screenshot of four held at once. `CanBePickedUp` is 26 of the 145 OBJECTS records and excludes spell books, crates and beds. **Gold lifts only from the keeper's own claimed land** (owner, 2026-09-25): not from unclaimed dirt, not from a rival's floor (Q196). It is the cursor's rule: action 59 (`0x005135B0`, hand state 2 `0x004C0CB0`) tests no ownership, and DK2's replay of `l2live2` lifts two piles off unclaimed dirt (ADR-0310) |
| **An object is dropped on the keeper's own ground** | **CONFIRMED** (owner, same day). The gate is in the input layer, **read 2026-10-23**: `0x0040D8F0` → world slot `+0x234` → `0x00450BE0` (placement-cursor.md, "The drop cage's colour"). It accepts allied ground, refuses walls and doors, and reads `CanBeDroppedOnAnyLand` (set only on Call To Arms) at `0x00450C4B`. Built as `HandRules.CanDrop` (ADR-0526) |
| **A creature is dropped on the keeper's own ground — except a worker, which may also go down on unclaimed floor** | **CONFIRMED, BUILT** (owner, 2026-09-06; DK2's gate `0x0040D8F0` as `HandRules.CanDrop`, ADR-0526). A prisoner lifted from the keeper's prison may likewise be placed on owned tiles, a torture rack or in a Combat Pit (owner, 2026-09-13); the room landing paths are built; see [Combat Pit implementation](combat-pit.md#9-what-is-built-adr-0213-hashsave-523) and the torture-room landing rules. The binary's edges: allied ground counts, and water, lava and neutral room floor do not (ADR-0526) |
| A slap raises Efficiency by ten points, and does not stack | **CONFIRMED** (owner, 2026-09-05) — *"it raises from 273 to 310 after the first slap and stays there no matter how many times i slap that imp"* |
| **Being dropped next to work the keeper marked** raises it by ten points too, and dropping on empty ground is worth nothing | **CONFIRMED** (owner, 2026-09-05) — both halves watched |
| **There is no cooldown on a slap** | **STRONGLY INFERRED** — the `LastSlapTick` window guards the knock-back impulse and nothing else. See §4 |
| A slap costs `SlapDamage` health — 100 of an Imp's 500 | **STRONGLY INFERRED** by the shipped data; **UNVERIFIED** that the original applies it on the same path |
| `AngerInHand` applies **once a game second, from 20 game seconds after the pick-up** | **STRONGLY INFERRED** — read from the creature update |
| The slap's work bonus lasts **25 game seconds** | **CONFIRMED** (owner, 2026-09-06) — *"timeout for efficiency to return back to 80% after slap is 25s, not 60s"*. Q159 closed |
| **The aimed bonus is a task kind, not a flag** — and it lasts as long as that kind of work does | **STRONGLY INFERRED** (2026-09-06; two writers in the whole binary) — §6, ADR-0069 |
| **The drop looks three tiles** | **CONFIRMED** (owner, 2026-09-06) — and DK2 reaches three from a nominal two by an off-by-one in its own loop. Q162 closed |
| **There are no tools: the cursor is the hand, and every action is a mouse click** | **CONFIRMED** (owner, 2026-10-09): *"in DK2 there is no "tool", it is my "hand of evil", or to be precise, my mouse cursor, and [only] thing I do is click with mouse"*. **Untagging** (owner, same day): *"if I want to untag a single tile I click on it, if I want to untag a "rectangle" of tiles I click and drag over the area I want untaged"*, and clicking a tagged tile always untags it (owner, same day: "yes"). That tagging is a click or drag the same way is STRONGLY INFERRED from the no-tools answer. What decides a drag that starts on an untagged tile, and where DK2 makes the choice, is UNREAD (Q577). `PlayerToolMode` in `DK2.Presentation` is the Unity runner's stand-in, not DK2's |
| Creature definition flag `0x4000` is **`IsHorny`**, and slapping him sends him away (state 242) with no damage, anger, bonus or count | **STRONGLY INFERRED** — Q158, ADR-0776 |

---

## 1. DK2 names its own fields

The executable carries its debug dumps, and they are `printf` calls with the
field name in the format string and the field itself as the argument. Reading the
creature dump gives a **name for 162 creature fields**, keyed by offset, straight
from the developers. The ones this mechanic needed:

| Offset | DK2's name | What it is |
|---|---|---|
| `0x3af` | **`WorkModifier`** | the base work rate, `0xccc` = 0.8 at spawn |
| `0x3b3` | **`WorkEnhancement`** | the bonus, rebuilt from flags every update |
| `0x3e6` bit 0 | **`InHand`** | first bit of the first state-flag word |
| `0x3e6` bit 26 | `WasLastDroppedOnARoom` | unused here |
| `0x459` | `SpeedChangeTimer` | the slap's *speed* boost, see §5 |
| `0x46d` | `LastDroppedCounter` | turns since spawn or the last drop, 0 in the hand; the keeper's hand routines read it (ADR-0278) |
| `0x4bb` | **`LastSlapTick`** | when the last slap landed |
| `0x4bf` | **`PickupTick`** | written on pick-up **and on drop** |
| `0x4d7` | **`WorkFasterTimer`** | the slap's work bonus, counts down |
| `0x2e7` | `ImpJobData.JustDropped` | a one-shot ticket for the drop scan |
| `0x2eb` | **`ImpJobData.DroppedTask`** | **the aiming bonus** — the task kind, or 0 |
| `0x2bc` | `DroppedToDoJobId` | the same idea for a **non-worker** |

`Efficiency`, the word on the status bar, does not appear in the binary's
strings — it is the UI's name for `WorkModifier + WorkEnhancement`.

---

## 2. The hand itself

Pick-up (`FUN_004bc500`) and drop (`FUN_004bc710`), both on the keeper.

**The array is on the player**: `u16` thing ids at `+0xb2`, the count at `+0x1bf`,
the capacity at `+0x1c0` — which `MaxNumberOfThingsInHand` (64) seeds.

**Before the handler, the preparation.** Both the human's pick-up action
(`0x004C0BE0`) and every keeper routine that lifts a creature call `0x004BFBD0`
first: it enters **state 75** (category 7) through `SetState`, retrying through
idle when the current category is outside 75's entry mask, so a fighter leaves
its fight here, before the hand's capacity is tested (STRONGLY INFERRED,
2026-09-29). 75's update `0x0046EA60` returns 1, sets Z to 0x2000 and zeroes creature `+0x3CD`,
so a creature the handler then refuses stays in 75; what else leaves 75 is UNKNOWN.
The human's insertion is state 1's exit callback `0x004C0EA0` (ADR-0616), a turn
after the action ([hand-pickup-turn.md](hand-pickup-turn.md), ADR-0731). Built:
`HandRules.PreparationState`, `CreatureActivity.BeingLifted` (ADR-0284); held-state/action [scope](creature-pickup.md#held-state-and-action-implementation-hashsave-547).

**Pick-up**, in the original's order:

1. Scan the held ids; if this thing is already in the hand, refuse.
2. Refuse if the thing does not exist, or the hand is full.
3. Ask the thing whether it can be picked up (a virtual call).
4. For a **creature**: refuse an enemy creature under one condition, refuse one
   state flag, refuse two specific creature states, and refuse if it cannot enter
   the held state.
5. Set `InHand`, stamp `PickupTick`, clear three fields; append the id and
   increment the count.

**Drop** takes a **position and no id** — because the hand chooses:

```
count = NumberOfThingsInHand
if count == 0: refuse
thing = hand[count - 1]          # the last one picked up
NumberOfThingsInHand = count - 1
```

For a creature it clears `InHand`, **stamps `PickupTick` again** (so the field's
name is narrower than the field), enters a landing state, writes the position, and
resets the velocity.

**A just-dropped creature cannot be slapped:** the landing state is one of the
three the slap handler returns on immediately. **A held worker lets go of what it
was carrying** — `HandSystem.DropLoad` puts down the object and the body a lifted
worker had in its arms, where it stood.

---

## 3. What refuses a pick-up

The keeper handler `0x004BC500` and creature predicate `0x0048E6A0` are
separate gates. Their ordering, field writers and implementation limits are
recorded in [creature-pickup.md](creature-pickup.md). `HandRules` implements
the gates supported by current simulation state; the keeper observation carries
creature permission separately from command permission including hand capacity.

Hand capacity and repeated ids are checked by the keeper's handler; see section 2.
The predicate does not itself test capacity. Its Pit branch does not override the
common dying/InHand checks. **CONFIRMED** by the owner (Q161): corpses and creatures
lying on the floor bleeding out cannot be lifted by the Hand of Evil. Carrying
bodies is an imp's job. A captive can be moved to owned tiles, Torture or a Combat
Pit; our non-prison drop frees it (ADR-0064).

---

## 4. The slap, and a cooldown that is not one

`FUN_0048b8a0`. In order:

1. **If the record carries flag `0x4000`, run something else entirely and
   return.** That bit is `IsHorny` (Q158) — one of two unnamed bits in this
   project's `CreatureFlags` until this handler named it.
2. Return on three specific states, including the one a just-dropped creature is
   in.
3. Two other states take a short path of their own.
4. `if (StateFlags1 & 0x8000) || now < LastSlapTick + var19` → **skip the
   knock-back impulse.** Then, unconditionally:
5. `LastSlapTick = now`
6. anger: `AngerSlap` normally; an unpaid jackpot winner uses the
   [winner routine](casino-winner-slap.md) instead (ADR-0608).
7. a force applied in the slap's direction
8. **if `SpeedChangeTimer` is zero**, raise the creature's speed to 150% and set
   `SpeedChangeTimer` (see §5)
9. **`WorkFasterTimer = 100`**, unconditionally — so a second slap *rewrites* the
   timer rather than extending it, which is exactly the not-stacking the owner
   measured.

**Step 4 is the trap.** That test guards **only the impulse**, not the slap: a
first reading took it for a one-second cooldown on the whole handler and built it
that way. So **a keeper who can click fast angers a creature as fast as they can
click** — the six countable slaps that pinned the anger ceiling (Q114) were six
because a human hand is slow, not because the game rationed them.

The knock-back is `SlapRules.KnockBack` (ADR-0831): when the command carries an angle it reads
`HandRules.KnockBackWindowSeconds` and the Combat Pit gate, then writes the persistent velocity
([slap-states.md](slap-states.md) section 4). **Nothing in
`DK2.Simulation` paces a slap**; the only slap interval in the repository is AI
pacing in `src/DK2.AI/KeeperAI.cs`, which is not a game rule.
`HandRules.CanSlap` also asks `CreatureFlags.CanBeSlapped` and refuses a held
creature and one already down. A prisoner is different from a free creature:
it answers to its jailer alone, not its own keeper (ADR-0140), rather than being
unslappable outright.

---

## 5. How long the bonus lasts

`WorkFasterTimer` is set to a **hardcoded 100** and decremented by one in the
creature update, every tick. Variable 19 is ticks per game second and is **4** in
every shipped level, so **100 ticks = 25 game seconds**, and
`SlapWorkFasterDurationSeconds` is **25**. The hardcoded constant and the named
variable agree exactly, a second independent confirmation that variable 19 is what
this project has taken it for. Implemented as `EfficiencyRules.SlapBonusSeconds` /
`SlapBonusTicks`, counted down by `HandSystem.Tend`.

**The table's `IncreasedWorkRateDurationFromSlappingSeconds` of 60 is a different
effect, and both numbers are right** (Q159 closed; ADR-0090,
`library-and-research.md` §4). The 60 is read by the keeper's **research** adder
and nowhere else, as the window on a research bonus worth +200 %. So one slap
starts two clocks off the same `LastSlapTick` stamp: the work-rate bonus for **25**
game seconds and the research bonus for **60**. The status bar reads Efficiency, so
the 25 is what a slapped **imp** shows; the owner's *"after a minute"* was the other
clock, which the status bar does not print. **Trap: write "no reader has been
found", not "nothing reads it"** — the hedged form is why this became an addition
rather than a retraction, and `tile-work.md` used the unhedged form and needed one.

`SpeedChangeTimer` is set in the same handler, when it is zero, to `var19 * 100` = 400
ticks = **100 game seconds**, where `SlapSpeedUpDurationSeconds` is 25; the creature update
counts it down by one a tick (`0x0048E160`), and the Level 17 capture shows a slap's 400
counting down. The handler's main path, after the anger and the damage (`0x0048BBC1`-`0x0048BC3F`),
runs `0x0048CAD0`'s body inlined: speed = current x 150 / 100, clamped as there, `+0x459` = 400,
`+0x3BF` = 1. The `0xD1`/`0xFF` short arm, the Torture Chamber damage-only arm and the Horny arm
skip it; it has no death test. Because it is the same word, a slap and a Haste or Slow effect
exclude each other, and a second slap does not restart it. Built as `SlapRules.SpeedPercent` /
`SpeedSeconds` and `StatusEffectRules.ModifySpeed` in `HandSystem.Slap` (ADR-0612); the keeper's
slap step (`0x00502F00`) now tests the timer itself. The owner (2026-10-06): a slapped imp visibly
runs faster for a while, OBSERVED; whether that is 100 s or 25 s is Q556.

---

## 6. Efficiency, and the two things that raise it

The creature update rebuilds `WorkEnhancement` from scratch each tick:

```
bonus = 0
if IsWorker:                        # definition flag bit 0
    if WorkFasterTimer  != 0: bonus += 0x199      # 409 = 0.0999
    if DroppedTask      != 0: bonus += 0x199      # a task KIND, not a flag
else:
    if WorkFasterTimer  != 0: bonus += 0x199
    if DroppedToDoJobId != 0: bonus += 0x199
if counter > 0:               bonus += counter * 0xcd     # 205 = 0.05 each
WorkEnhancement = bonus
```

- **The two bonuses are independent and equal**, ten points each, which is why
  100% is reachable and 110% is not.
- **The non-worker branch reads `DroppedToDoJobId`**, the generic creature state's
  *"the job I was dropped to do"* — the same sentence as `ImpJobData.DroppedTask`
  one struct up, kept separately because imps keep their job bookkeeping
  separately. Both branches are built (ADR-0069, and ADR-0215 for the non-worker).
- **A third term exists** — 0.05 per unit of a byte counter held on an object the
  creature points at. `IncreasedWorkRatePersentageOfPlayersTorturedCreatureTypes`
  is the obvious candidate and is **UNVERIFIED**; it needs a Torture Chamber to be
  non-zero and this project has none.

**The offsets are pinned rather than fitted.** The creature's whole state object
sits at **creature + 0x24E**, which the creature debug dump hands to the state
dump, and two independent reads in the update — `CurrentStateId` at `+0x25E` and
`UtilityNewState` at `+0x32D` — land exactly where that base puts them. From there
`+0x2EB` is `DroppedTask` and `+0x2E7` is `JustDropped`, **four bytes apart**, which
is how the two came to be read as one thing for a day. **Trap: a plausible field
name four bytes from the right one, and nothing checking.**

### Why this project counts in percents and not in 4096ths

`EfficiencyRules` works in whole percents (`BasePercent` 80, `BonusPercent` 10)
with halves rounded away from zero, because the **displayed percentages are the
exact quantity** and DK2's `0xccc`/`0x199` are its approximation of them
(ADR-0002: behaviour, not implementation). The measurements that separate the two
readings are in `tile-work-efficiency.md`.

### The aimed bonus: two fields, one look, and one clear

Read out on 2026-09-06 from `ImpState.cpp` and `ImpUtils.cpp` — DK2's own source
file names, carried in its debug strings — after the owner watched a dropped imp
keep 90% all the way to the wall.

**The drop** sets `JustDropped = 1`, zeroes `LastTaskType`, and moves the worker to
the job-evaluation state. That is all it does; it decides nothing about the bonus.

**The look.** The job chooser (state 10's handler) runs on the next update. Two
things happen because `JustDropped` is set: the *"don't re-evaluate for 0x28
ticks"* throttle is skipped, so a dropped worker thinks on the spot; and after the
ordinary priority chain is skipped — it is skipped, because `LastTaskType` is
zero — it **clears `JustDropped` unconditionally** and runs a spiral scan around
where the worker landed. The predicate is a composite of nine task kinds and its
order is *not* the priority chain's:

> excavation (1/2) → claim (3) → crate for a trap or door (9/10) → carry an
> unconscious creature (13) → reinforce or fix (6/16) → floor gold (7) → loose
> object (8) → corpse (12) → one unidentified

So **a worker dropped beside a marked wall digs it** rather than putting a book
away, even though the book is second in the ordinary chain (ADR-0065). And **kind
14, claim-the-just-dug-tile, is not in the list at all**: a dropped worker takes
the ordinary claim.

**The bonus.** If and only if the scan takes something, `DroppedTask` is set to
that task's kind. If the scan finds nothing, the worker falls through to the
whole-map chain and finds work anyway, and `DroppedTask` keeps what it held: zero
for a worker never aimed, so no bonus. That is the owner's *"drop it on a random
tile and it remains at 80%."* A worker aimed earlier keeps its old kind, since the
drop does not write it (state 11 zeroes `LastTaskType` only, `0x00463DD2`).

**The three tiles, and why they are an off-by-one.** The scan is `ImpUtils.cpp`'s
ring walk. It tests the tile underfoot, refuses to look further if the radius is
under `0x1000`, converts the radius to whole tiles, and then walks rings — but it
tests its bound **after** scanning a ring, with a strict greater-than, and its ring
counter starts at 1. So with the `0x2000` it is handed — nominally **two** tiles at
`0x1000` a tile — it scans ring 1, ring 2 and **ring 3** before stopping. The owner
counted exactly that on screen: three tiles pay, the fourth does not (Q162).
Reproduced rather than fixed, per ADR-0002. The bound is measured to **the tile the
work is on**, not to the tile the worker would stand on: a marked wall four tiles
away is reachable from a floor tile three away and still does not pay. DK2 agrees
in shape — its scan's own pre-filter asks whether there is a dig task *on the
scanned tile* before it calls any predicate.

**The clear — and there is only one.** `DroppedTask` has exactly **two writers in
the entire binary**, both inside the job chooser: the set above, and

```
if DroppedTask == LastTaskType:
    if TakeJob(LastTaskType, radius = 0x7fffffff): return   # bonus survives
    DroppedTask = 0                                         # the only clear
```

which runs at the *top* of a later evaluation. So the bonus survives the walk, the
digging, and finishing the tile: a worker that finishes one marked wall and finds
another anywhere on the map **keeps its 90%**. It is lost only when a worker that
still calls itself an excavator can find nothing left to excavate. The guard is
`DroppedTask == LastTaskType`, so a worker that has drifted onto some other kind
of work does not lose the bonus either — the comparison fails and DK2 falls
straight through.

The owner's 2026-09-06 report is this mechanism end to end:

> *"it stays at 90% until it gets to that marked tile and starts excavating, it
> doesn't revert to 80%, however … I unmark it before an imp gets to it, it gets
> to that tile, "sees" it is unmarked and it drops back to 80%."*

The unmark case is the clear from the other side: the job is invalidated, the
worker re-evaluates, it is still an excavator, and nothing is left marked.

**Still to watch (Q177):** whether the bonus really carries from one marked tile
to the next. The binary says yes and nobody has looked; one glance settles it —
mark two seams far apart, drop an imp on one, and watch the percentage after the
first block falls. The rival reading, *"the flag is cleared by `ClearJob`, so the
bonus is worth one job"*, fits an older owner report only if that seam was the last
marked work on the map.

---

## 7. The hand and the mood

The creature update, once per creature per tick:

```
if InHand
   && now > PickupTick + var19 * 20        # 20 game seconds
   && now % var19 == 0:                    # once a game second
       apply AngerInHand / var19             # the loader stored the quotient
```

So **`AngerInHand` is a rate, not a one-shot**, and it does not start for twenty seconds. Which is
why moving a creature across the dungeon costs a keeper nothing at all, and why parking one in the
hand is a way to *calm* it: a Goblin's `AngerInHand` is **−250** in the file and a Warlock's −500,
with the [loader-converted amount](functions/00492320.md) now applied each second in both held overloads for shipped divisor4 (Q2075; custom-rate amounts remain Q1243). Jack is the exception in this as in everything —
**+500**, and slapping it calms it (−5000).

`HandRules.AngerGraceSeconds` / `AngerGraceTicks` and `AngerDueThisTick` hold it,
riding the same once-a-game-second clock as every tabled rate (ADR-0017).

`TimeInHandBeforeCreaturesBecomeAngrySeconds` is **1000** and is **not** this
number, which is hardcoded at 20. A raw address scan of its cached global
(`0x006F2977`) in `DKII.EXE` v1.70 finds exactly one occurrence in all of `.text`,
the loader store at `0x0051D49F`, and no reader — so variable 193 is **CUT**, not a
duration in ticks and not a live mechanism disabled by its value (Q160, binary,
2026-09-07).

---

## 8. What is built beyond a creature, and what is not
Body lifting remains unbuilt; see the [state-3 callbacks and input boundary](functions/00513600.md).
**Built.** Objects and creatures share one LIFO array. A prisoner returned to the
dropper's prison is re-imprisoned; elsewhere it is freed. **Both** disposal tiles
exist: ordinary and converted goodly creatures go through a
portal's hole with their gold, an Imp is refused there and goes through the
Heart's centre instead (the eight platform tiles round it take it as a normal
drop), and a captive is refused both (`DisposalRules`,
ADR-0148; `structure-blocks.md` §4.2). What is assumed inside that is Q312. A drop
onto a room enters the room's drop state (`DropLandingRules.RoomDropState`; ADR-0215,
ADR-0226, ADR-0227); which rooms' states idle here is in `hand-drop-landing.md`.

**Not built:**

- **Dropping onto enemy ground.** The original's drop handler changes the
  creature's owner under a condition, and that branch proves only that the
  *handler* does not refuse — the gate is the input layer's (Q196), so whatever
  reaches that branch is not the ordinary drop. That gate is `0x0040D8F0`, read
  2026-10-23 and built as `HandRules.CanDrop` (placement-cursor.md, "The drop cage's
  colour"; ADR-0526): allied ground for everyone, plus neutral roomless floor that is
  neither water nor lava for a worker, with Heart, Portal, Prison, Temple, Torture and
  Combat Pit exceptions.
  Recorded native playback can nevertheless land troops on enemy room floor;
  the [decision audit](decision-parity-audit.md#recorded-drop-boundary-a-replay-adaptation-changes-the-encounter)
  separates stored-command execution from our replay's deliberate relocation.
- **A chicken dropped into somebody else's Hatchery becomes theirs** — the handler
  tests object id 9 against another keeper's tile in a room of type 4. Live,
  interface-validated drops refuse enemy land (owner, 2026-09-25; ADR-0526).
  This Chicken transfer has not been tested through stored-command playback.
- **A chicken or a pile of gold dropped ONTO a creature is earmarked for it**, by
  the creature's id written into a field on the object, when that creature's
  level-scaled `HungerFill` or `Pay` is non-zero. **CONFIRMED by the owner,
  2026-09-25**, and BUILT (ADR-0217): the object feeds or pays it on landing.
  The field, all accesses and search negatives are in `hand-drop-earmark.md`.
- **The cursor's target search** first tries a rendered hit, then the
  `FUN_0044dec0` fallback. Sprite/channel and selection details are maintained
  in [hand-cursor-rendering.md](hand-cursor-rendering.md).
- **Possession**, the other thing a keeper does to one creature at a time.
