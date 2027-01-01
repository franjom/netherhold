---
systems: [combat]
---
# Mechanic: fear and flight — the accumulator, the counter, the back-off and the withdrawal

Source(s):
- `DKII.EXE` v1.70 (GOG), read with Ghidra 11.0.1 on 2026-09-22. Addresses are
  **facts about the binary in our own words**; no decompiler output enters this
  repository (ADR-0046). Field names are DK2's own, from its creature dumper
  (creature-object.md).
- `Creatures.kwd` from the reference install for the `Fear` and `Threat` stats.

Original version: DK2 v1.70 (GOG)

Questions: answers Q367; opens Q372–Q375; corrects combat-fight-state.md §1 and
§2 step 6. `combat-fight-state.md` owns the fight state this hangs off;
`combat-acquisition.md` the acquirer whose own withdraw check §3.4 describes.

**What this settles:** fear is not a reaction to being hit. Every tick a fighter
**radiates** its level-scaled `Threat`, divided among everyone it fights, into
the intake of each opponent it can see; a creature's own fear is last tick's
intake scaled by how far it stands from its heart, nothing at all beside it. Three
ticks over its level-scaled `Fear` and it **backs off** — holds its attacker at
five quarters of reach for a timer between two balance variables — then **runs**
for its lair, its heart, a room or a nearby tile. A creature under a sixth of its
health and more than five tiles from its heart runs without the preamble.

---

## 1. The fields

The engagement record at `creature+0x4FE` (combat-entry.md §6) carries them; the
dumper prints each by name.

| offset | name | what |
|---|---|---|
| `+0x524` | `TempFear` | word; this tick's intake from everyone fighting me |
| `+0x526` | `CurrentFear` | word; last tick's intake, scaled by the heart distance |
| `+0x528` | `OverThreatCounter` | byte; ticks over the threshold, clamped |
| `+0x532` | `BackOffTimer` | byte; ticks of backing off left |
| `+0x533`, `+0x535` | `ThreatThing`, `ThreatThingThreshold` | positive threat records the source tag against a threshold that stays 0; the creature update clears both after considering a live source outside combat (§7) |
| `+0x52A`, `+0x52E` | `OldFightPos`, `OldFightTick` | stamped by the withdraw state; **read by state 1** (§8; "no reader" was wrong, corrected 2026-09-25) |
| `+0x3D7` | `FearlessUntil` | set only by the Casino leave hook, after 120 of the Casino update's acts (150 game seconds) have made a creature `CasinoGamblingFearless`: `now + var19 × GamblingDelayBeforeBecomingFearlessSeconds` (`leave-hook-bodies.md` §1, built ADR-0322) |

## 2. The accumulator (`0x0045E4F0`)

Called once a tick per creature from the creature update (`0x00488930`), after
`ProcessFight`. Returns at once for a creature in a stunned state (209, 255, 256,
257 — `0x0048F350`) or with a nonzero `ChickenTimer`. Then, in order:

1. **Handover.** `CurrentFear = TempFear; TempFear = 0`.
2. **The heart factor.** `d` = Chebyshev tiles from my tile to my owner's
   `DungeonHeartPosition` (`player+0xB43`, via `0x004C5F50`), capped at 10.
   `CurrentFear = CurrentFear × d / 10`, stored as a word. **At the heart a
   creature fears nothing; ten tiles out it fears in full.** A player with no
   heart keeps the field's initial value, **(1, 1)**: the player initialiser
   `0x004B8640` stores 1 in both words (`0x004B883E`, `0x004B8845`), and the
   setter `0x004C5F60` is the only other writer. (Corrected 2026-09-26: this
   said the origin, inferred from the setter being the only writer.)
3. **My threat.** The level-scaled `Threat` stat (`def+0x698`, file `0xF12`,
   table row 3 — level 1 unscaled). Divided by my **engagements**: the nonzero
   slots of both arrays plus one if `Attacking` (`+0x502`) is set. None → return.
4. **Two owner modifiers**, counts of the owner's **Crypts** (room type 26) by
   occupant: `0x004D8E60(room, occupant)` moves a Crypt's occupant (`room+0x53`)
   between 18 group bytes at `player+0x108A + group`, the group chosen by creature
   type (callers: the shared leave `0x0047B920`, `0x0047AF20`, `0x0047B120`,
   `0x0047B4A0`, Crypt states 274 and 276). `a` = `+0x108E`, Crypts holding a
   **Vampire** (8); the second, `+0x108F`, an **Unique Vampire** (42). The share
   is scaled by `(100 + 30·a)/100` and then, when the second is positive, by
   `(100 + 40·a)/100` — **with the first count in both**, a DK2 slip (read at
   `0x0045E638`, `0x0045E667`). No shipped level can hold a Crypt (Q375,
   `guard-room.md` §7), so on a shipped level both counts stay 0 and the factor is 1,
   in DK2 as in ours; a custom map with a filled Crypt would differ.
5. **Give.** For my target (if a live thing) and every nonzero slot: live, with
   `+0x12` clear, and a **line of sight** from my position to its
   (`0x004512F0(world+0x9DA, mine, theirs, 0, 1)`): the receiver's
   `TempFear += share × (10 − r)/10` where `r` is *its* owner's `+0x108D` count,
   Crypts holding the **Maiden of the Nest** (45), when positive (read at
   `0x0045E6F2`, `0x0045E7BF`, `0x0045E876`, and `0x0045C5D3` below); a share above its `ThreatThingThreshold` records my tag as its
   `ThreatThing`. Only a creature target receives the fear and source-tag writes: its thing class at +0x12 must be zero.

**A second entry, `0x0045C5D0(creature, amount, source)`**, adds `amount` to
`TempFear` with the same `+0x108D` discount and the same `ThreatThing` rule. Two
callers: the timed-effects update `0x0048E160`, which each tick a countdown at
`+0x463` runs adds `+0x465` from `+0x467` — a fear-over-time effect a spell sets —
and `0x004B32A0`, which gives every creature of a player within a radius and in
sight of a point an amount at once. The timed source is built; see
[special abilities](possession-special-abilities.md#simulation-arms). The area source remains unbuilt.

## 3. The checks in the fight state

`spFighting` step 6 (combat-fight-state.md §2) and, separately, the acquirer.

### 3.1 The escape test (`0x00460C50`) — corrected

Walks the eight neighbouring tiles. One on the map that I can route to
(`0x004D0E60`, word `0x80`) and that holds **no** hostile creature whose
`Attacking` is my tag is an **escape**, and the routine returns 0 at once. Only
when every reachable neighbour is held by an attacker of mine does it return 1.
**The fear checks run when an escape exists** and are skipped when cornered —
the opposite of what combat-fight-state.md §2 said before this reading.

### 3.2 Withdraw (`0x0045EDA0`)

Not a `CombatPitFighter`; the owner's `Number` (`player+0x10FC`) equal to 1 —
the **Good** player — counts as 6 tiles when `Flags +0x46F` bit 4 is set and 0
otherwise, anyone else measures Chebyshev tiles to `DungeonHeartPosition`; not
`IsFearless` (`def+0x686` bit 18); the turn past `FearlessUntil`; **more than 5
tiles**; and health under a sixth of the level-scaled `Hp` (`0x0048F250`, `max * 100 / 600`). In
`spFighting` the state must also be a turn old; then the withdraw state (§5)
takes over and, succeeding, the handler returns 1. **Bit 4 is rare in the shipped
game** (corrected 2026-12-15): its one setter `0x0048E060` is called only by trigger action 1
(`0x00518C3F`) and the neutral, Good and keeper placed-creature loaders (`0x005203C2`,
`0x005207D7`, `0x00520B1E`), each copying bit 4 of the authored `Flags` byte; the
constructor writes `0x09` and hero-party creation does not copy the bit. No type-1
action sets it, and party members' `Flags` do, uncopied; but 30 placed Good creatures do (Patrol 12, Level16 9,
TrapTime 6, Level15a 2, Level6b 1). Those may withdraw to an action point their level marks
(§5), built at version 702. Only Level16's nine and Level6b's one have a way to one from their start; Patrol and
TrapTime mark none (`RecuperateOnRealDataTests`).

### 3.3 The counter (`0x0045EC80`)

`CombatPitFighter` returns 0 before any counter write (STRONGLY INFERRED,
reviewed instruction check; [record](functions/0045EC80.md)). Ours still clamps
and clears it: an existing mismatch under Q713, with no demonstrated responder
case. Otherwise `OverThreatCounter` over 5 → 0; over 3 → 3. `IsFearless` or
inside `FearlessUntil` → 0, return 0. Else the level-scaled `Fear`
(`def+0x696`, file `0xF10`, table row 2): `CurrentFear > Fear` → `++`, else → 0.
A `NonFighter` (`def+0x67E` == 0) with any live creature that is **not** an Imp in
its melee or ranged slots (`0x0045EC10`: `+0x36F != 1`) → 3. **Return 1 at 3 or
more.** So an Imp attacked by a hero or a fighter flees at once, and an Imp
attacked only by Imps does not. (Corrected 2026-10-03: this said "with an Imp among
its attackers", and ours built it that way until ADR-0347.) In the flee state the counter then sits at 4 while afraid: clamped to 3,
then incremented.

### 3.4 The flee entry (`spFighting` after the counter)

`PossessedCreatureFollowing` is dropped if set. Then **`BackOffTimer`**:

```
threshold = level-scaled Fear
if threshold == 0:            timer = 0        (the "fear threshold of %d" assertion prints)
else: q = min(4, CurrentFear / threshold)
      timer = BackOffMinimumDurationSeconds
            + (BackOffMaximumDurationSeconds − BackOffMinimumDurationSeconds) × (4 − q)
```

Byte arithmetic throughout; variables 211 and 212 ship as 0 and 30, so the timer
is 120, 90, 60, 30 or 0 **ticks** (120 only when the counter was forced with no fear, q = 0) — named in seconds, counted once per call of a
handler that runs every tick. Then the timer is **zeroed** when there is no target, when I
am a `NonFighter`, or when my target is a live creature whose per-tick run speed
(`def+0x5B8`, the loader's `RunSpeed / var19` floored at 1) **exceeds mine** —
no point backing away from something faster. `SetState(203)`.

**The approach state's flee** (`0x00470E30`, state 8) runs the same counter and the
same timer formula but its own zeroing: only an `AlwaysFlee` definition (`def+0x686`
bit 3, the Imp's) gets 0. No target, a `NonFighter` and a faster target keep the
timer there. It also flees only while `PossessedCreatureFollowing` (`+0x482`) is 0
(read 2026-10-03, ADR-0347). The swing action,
if one is current, is not ended by this transition as read (Q373).

**The acquirer's own withdraw** (`SelectAVictim` at `0x0045DEE0`): after the
attack type is chosen and before the fight-starter, `0x0045EDA0` passing clears
the target and, unless `CreatureDying`, runs the withdraw state; success returns
1 with no fight, failure restores the target and fights. The `NonFighter` arm
(`0x0045BDF0`) does the same after its head-count.

## 4. State 203, fleeing (`0x004602E0`), in order

1. A dead target is dropped; two steering body bits cleared (`0x0046037B..0x004603A3`;
   built, ADR-0756).
2. **`BackOffTimer == 0` → the run** (step 9). Else decrement it.
3. Room notice; modes 0/1 require a live target tag here, without the fight state's off-map/attackable tests — invalid → unlink, clear.
4. Withdraw (§3.2) with the turn-old test; success → return 1, and the body's
   `+0x10F` bit 0 is set for a keeper's creature and cleared for a hero's (built at both
   withdraw sites, `FearRules.WithdrawnBody`, ADR-0756).
5. The counter (§3.3). **Not afraid, or no target → `SetState(199)`**, back to
   the fight, unless `PossessedCreatureFollowing` is set.
6. The gate `0x0045A6D0(0)` refusing → return 0: **the state ends** and the
   dispatcher (`0x00476FC0`) sets state 1, idle, whose Combat leave hook clears
   the target (`combat-category-hooks.md` §2). A target no longer live → return 1.
   The handler calls no action routine, and `SetState(203)` from the fight runs no
   hook (same category), so a swing in progress still lands: the action runs in
   `CreatureAction_Run` `0x00496AA0`, called from `Creature_Update` (`0x00489A68`)
   whatever the state (STRONGLY INFERRED: earlier exits of the update unread).
7. **The nearest attacker** (`0x0045C690`): over my attacker slots, the
   lowest distance — an eighth off across the alignments, the `Creeping`
   percentage applied — that is `IsAttackable`, not disguised as my effective combat side, seen within
   sight or reached within hearing, and routable. An Imp may bypass failed sight/hearing but must still pass the final route query.
   A different one from my target: unlink, take it, register with my attack
   nibble; registration refused → clear the target, return 0.
8. **Turn, then stand off.** One turn step toward the target's position (`0x004B2AE0` at
   `0x0046071C`, on every path here; ADR-0766), so the step back runs away from it.
   `range = max(0x4000, target.AttackRangeSquared if the target is
   in the combat group) × 5/4`. Farther than that: run speed, return 1. Nearer:
   the **step back** below. Impossible (it returns 0): cornered (§3.1) →
   `SetState(199)`, else `BackOffTimer = 0` (`+0x532`).

   The step back (`0x00460DA0`) takes a vector along my heading (`+0xF4`, as turned in step 8) through
   the sine and cosine tables `0x006C1488` and `0x006C1C88`: `x = (L·sin) >> 16`,
   `y = −((L·cos) >> 16)`. Here `L = (def+0x5BC·3 & 0x1FFFFFFE)·−8`
   (`0x00460790`-`0x004607E5`): 24 ticks of the shuffle rate with its low four bits
   dropped, behind me. `def+0x5BC` is the record's `ShuffleSpeed / var19` floored at 1
   (`0x00492517`-`0x00492536`). The cannot-cast path's length is in combat-spells.md §10.
   - `CanRouteTo(me, (x+vx, y+vy), 0x80)` (`0x004D0E60`; `0x80` for every creature,
     `0x00460DEA`, `0x00460ED1`, `0x00460F1F`). Routes: allowed when the tile at
     `(x, y+vy)` or `(x+vx, y)` is not solid (terrain `+0x17B` bit 0); otherwise return 0
     (`0x00460E99` to `0x00460F4F`, read from the instructions).
   - Does not route: if `(x, y+vy)` routes, the vector becomes `(0, vy < 1 ? −0x3000 : +0x3000)`
     and it returns 1; else if `(x+vx, y)` routes, `(vx < 1 ? −0x3000 : +0x3000, 0)` and 1
     (`0x00460EA9`-`0x00460F47`); else return 0. There is no zero-component guard, and
     `0x3000` is three tiles (`Fp32.One` is 4096).
   - On success the caller sets the shuffle speed mode (`0x004887D0(2, 0)`) and
     `0x004B1F60` adds the vector to the creature's `+0x110/+0x114/+0x118`. The physical pass
     `0x004B2030` (called at `0x0048A204`, after the state handler `0x0048A030` the same turn) sums
     the persistent `+0x104` and that temporary vector (`0x00437FE0`), clears the temporary
     (`0x004B20DC`-`0x004B20E2`) and moves by sum/16 per component in
     `(0x00555990 >> 14) + 1` sub-steps, at most 16 (`0x004B211F`-`0x004B2133`), each point
     start + `(i·v/n` truncated toward zero `>> 4)` (`0x004B21F4`-`0x004B2207`). The heading
     `+0xF4` is untouched, and the route and the body's velocity are not cleared: steering still
     runs in 203 that turn (state 203 has table flag bit 0, gate `0x0048A23B`-`0x0048A248`). The
     position commits through `0x004B5560` (a pure impulse, persistent 0, passes
     `0x004B260E`-`0x004B261D`); body position `+0x1A8/+0x1AC` is the position << 4
     (`0x004B2702`-`0x004B2717`). Walking a route to the point instead turns the heading toward
     it and flips the next turn's "behind" (ADR-0594).
9. **The run.** `0x00460B50`: a keeper's creature (not neutral, not Good) whose
   live creature target stands strictly inside one of its owner's **Guard Rooms**
   (room type byte `+0x18` == 9, `0x00460BC8`; other rooms are skipped) grown by
   `GuardRoomReportingDistanceTiles` (variable 190, ships 7) on every side counts
   heads with `0x004FAC40` over five tiles of its position — the summed
   level-scaled `Threat` of each side's creatures, a collapsed one included (only `+0x16 == 2`
   is skipped, `0x004FAC7E`; DK2 frees a dead creature, ours skips its corpse; ADR-0758) — and **ends the state
   when its own side at three quarters outweighs the enemy's**; otherwise a
   `Scout` (`JobClass` 3) with Call to Arms off and nobody already responding
   within five tiles goes to the nearest room to raise the alarm
   (`0x004752B0`, combat-alarm.md §2–§3; this flee entry built with ADR-0425), unlinking and
   setting body bit `+0x10F`.0; anyone else ends the state.
   **Target away from its Guard Rooms** (or the owner has none), or no live creature target: unlink, clear, and the
   withdraw state — its result is the handler's.

## 5. The withdraw state (`0x004611D0`, `FightWithDrawState.cpp`)

A destination, then a run:

1. **Owner Good:** with `Flags` bit 4, the first action point (world `+0x12` list, newest
   first) with `+0x32` bit 0 whose first tile's centre routes (`0x004D0E60`, word 0); without it, or
   none routing, **nothing** — the other steps are the else-branch.
2. **`LairId` (`+0x3B7`) set:** the lair object's position, **no route check**.
3. Else a random unruined room of type 5 (`0x004C6460`) — the heart — at its
   `+0x27/+0x29` tile **±2 on each axis**, each sign a `random(2)`; routable with
   word `0x80` for an Imp and 0 for anyone else (`(-(type != 1) & 0xFFFFFF80) + 0x80`;
   the earlier "0x80 (Imp: 0)" had it inverted, corrected 2026-10-02). **A 5×5
   heart's word is one tile past its centre** (STRONGLY INFERRED: Levels 1, 2 and 3
   read (15,29), (20,39), (27,37) for hearts at (12,26), (17,36), (24,34); dragged
   rooms read their floor centre — `RoomInstance.CentreFieldX`, Q515), so three of
   the four points are wall and the step fails: Level 3's imps landed at the heart
   6 times in 21 and at a room 15.
4. Else **three tries** of `0x004C63D0`: `random(NumberOfRooms)` walked over the
   whole room list by index (see the [picker record](functions/004C63D0.md));
   a drawn bridge finds no room. The room's `+0x27/+0x29`
   tile centre, routable as above. A failed picker exits with no destination;
   the next fallback is reached only after three selected rooms fail their
   route tests, not because the room list is empty.
5. Else, when `+0x502` holds a live creature or trap (class 0 or 3), a point
   away from it — `random(2)` for each zero tile offset, then `random(4|dx|)`
   and `random(4|dy|)` tiles opposite its side, up to five tries, on the map and
   in sight — that the next step then **overwrites**: two tries (five when the target is dead or
   gone) of `myPos + (random(3) − 1, random(3) − 1)` tiles, accepted when on the
   map (`world` vslot `0x200`) and in my line of sight. So without a lair, heart
   or room a creature withdraws at most one tile, if at all.

Then: in the combat group, or `SetState(199)` succeeding; `0x00471890(&dest,
202, 0xE8)`, falling back to word `0x68` — **state 6, en route, arriving in
state 202** — sets the **run** speed (`0x004887D0(1)`), plays the definition's
`+0x6E3` sound, and stamps `OldFightPos`/`OldFightTick` unless an Imp. Return 1.

**State 202** (`0x00461850`, "fleeing") sets the **walk** speed and returns 0:
the dispatcher makes the creature idle where it arrived, on the turn after the arrival (the
arrival turn ends in 202; ADR-0580). The gate
`0x0045A6D0` refuses a creature en route to 202 or 251, so it will not look for
a fight on the way.

## 6. Speed modes — a correction

`0x004887D0(mode, speed)` is the speed-mode setter (steering-behaviours.md §7.5):
0 walk, 1 run, 2 shuffle. combat-fight-state.md §1 called its call at the fight
state's entry a "cue": state 199's handler sets the run speed on the turn the
state is entered, a withdrawing creature runs, a backing-off one shuffles as it
steps and runs as it stands, and the arrival state walks again. The mode holds
until the next call, so a step back's shuffle outlasts the step
([step-back-speed-mode.md](step-back-speed-mode.md), ADR-0729).

## 7. Built and not built (ADR-0165)

**Built** (`FearRules`, `CombatSystem`): §2 steps 1–3 and 5 for creature
receivers, run after each creature's fight processing newest first; §3.1–3.4
including the acquirer's withdraw; §4 in order with the nearest-attacker rule,
the stand-off, head-count and Scout alarm entry (ADR-0425); §5's lair/Heart/room
destinations and the run, with failure/fallback differences below; a marked hero's action point
and state 266 (`RecuperateRules`, version 702);
`Running` as the body's speed cap (the definition's `RunSpeed`, `def+0x5B8` through
`0x004887D0` mode 1, with no level term; STRONGLY INFERRED, ADR-0518). `CreatureActivity.Fleeing` is state 203, `Withdrawing` state 6 toward
202 (a hero's toward 266), entered from 199 when not already in the combat group; both hold those ids since
ADR-0208. The arrival's turn ends in 202, which idles on the next turn, and a creature a
combat handler leaves in state 1 runs 1's handler the turn after (ADR-0580).

The initial Level7 reaction in Q582 takes the NonFighter hero-avoidance path
(combat-alarm.md §1), which calls withdrawal without waiting for CurrentFear
or the over-threat counter. Its healthy retreat decision is already observed;
the current baseline and unmatched original comparison are in combat-acquisition.md §1.

**Approximated, named:** the step back's vector and tests are DK2's (§4 step 8,
`FearRules.StepBack`, ADR-0593, ADR-0594), and since hash 635 its impulse is the temporary
vector the physical pass sums with the persistent one and spends with all its sub-step tests,
reflect and commit (`CreaturePhysicsRules`, Q947); its sub-step count takes the vector's length from
`0x00555990`, which is lossy above components of `0x800` (a step back's reach `0x6000`), and ours
computes that same length (`CreaturePhysicsRules.SubStepCount`). The room
word `+0x27/+0x29` is `RoomInstance.CentreFieldX/Y` since ADR-0323 (§5 step 3).

The stunned gate is built (ADR-0559), beside the chicken's (ADR-0302): a stunned creature's
`TempFear` piles up and its first standing tick hands the whole intake over.

**Not built:** the owner modifiers (Q375); the area spell source of §2; the alarm
path's write of body bit `+0x10F`.0 (`0x00460A3F`). `ThreatThing` is built for traps and the Boulder (ADR-0678); its timed-effect source
(`+0x463`/`+0x465`/`+0x467`, `0x0048E38C`) is built (ADR-0819), with the inherited Crypt discount unsupported.

Withdrawal is built through step 5 (ADR-0544 failed pick, ADR-0545 the away
stage's draws; each caller supplies what it leaves in `+0x502`, the NonFighter
arm its candidate hero). The NonFighter alarm's staging has no observable gap
(STRONGLY INFERRED, [record](functions/0045BDF0.md)). Not mirrored: the flee back-off keeps an unattackable live creature
staged where ours drops it, and `spFighting`'s drops of a target at zero health
and of one with `+0x16 == 2`. The [hash-303 parity audit](decision-parity-audit.md#known-deterministic-gaps-still-prevent-a-full-parity-claim)
reproduces the failed-pick difference in a bounded control. None is established
as the cause of the measured Level 4 losses.

**Threat outside combat (binary re-read 2026-10-10).** After the accumulator and
before state dispatch, `0x00488930` checks unpossessed, not dying, not fearless or
within `FearlessUntil`, `CurrentFear > Fear(level)`, attackable, state not 255 and
not already state 6 heading to 221. It emits creature event 12. Outside resolved
combat category 22, a live `ThreatThing` of a **non-creature** class within five
tiles causes up to five away-point draws, accepted by map bounds and sight;
an accepted idle transition routes in 6 toward 221 (Imp options `0x80`, others 0).
The source and threshold are then cleared even for a creature source, which does
not take this route. This branch concerns traps and objects, not a general nearby-enemy reaction.
The tile offsets to the thing take `random(2)` when zero (Creature.cpp 2098, 2100), then each try draws
`random(|4dx|)`, `random(|4dy|)` (2105, 2106), as the withdraw's away stage does. Its threshold check
uses the raw `Fear` at level 1. Built as `ThreatFleeRules` (ADR-0678); state 221's handler `0x00484940`
returns 0. Provenance: `0x00489AD3`–`0x00489E27` assembly.

## Confidence

**STRONGLY INFERRED (binary):** every step of §2, §3, §4 and §5, the field names, the
two balance variables, the escape test's direction, the run-speed comparison's
direction, the dead overwrite in §5 step 5, the dispatcher's idle on a zero
return, §6.

**STRONGLY INFERRED (binary, 2026-09-26):** (1, 1) as a heartless player's heart position.

**STRONGLY INFERRED:** `+0x12` clear meaning a live thing. The run speed is the
definition's, unscaled by level (ADR-0518).

**STRONGLY INFERRED (binary, 2026-10-04):** bit 4's writers (§3.2); the Crypt counts (§2 step 4).

**STRONGLY INFERRED (data, 2026-10-06):** no shipped level (all 66 in `Data/editor/maps`) holds a Crypt, so the Crypt counts are 0 there (Q375).

**UNKNOWN:** the reflect arm's creature vslots `+0x60` and `+0x84` (§4 step 8), unread.

## 8. The walk back (read 2026-09-25, ADR-0225)

**The stamp.** The withdraw state's success tail (`0x004617B2`–`0x00461826`) sets the run speed,
makes effect `0xDC`, and then, unless the creature's `TypeId` (`+0x36F`, the dumper's name) is
1 (the Imp), stamps `OldFightPos` and `OldFightTick`. It reads `+0x1A`, the x coordinate, for
**both** words. **STRONGLY INFERRED.**

**The reader.** State 1 (`0x004773D0`) tests the stamp before its hero, neutral, worker and
default arms.
- **Stale:** with `now >= OldFightTick + 500` it clears all three.
- **Healthy:** with `(level-scaled Hp × 3) >> 2 < Health` it walks to the tile's centre,
  `0x00471890(point, 1, TypeId == 1 ? 0x80 : 0)`, and clears the stamp on success.
- **Otherwise** the stamp is kept, and the other arms run. **STRONGLY INFERRED.**
