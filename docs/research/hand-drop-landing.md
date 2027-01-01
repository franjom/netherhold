---
systems: [keeper-spells, creatures]
---
# Where a dropped creature lands: states 76, 255, 257, 250 and 77

- `DKII.EXE` v1.70 (GOG), read with Ghidra 12.1.4 on 2026-09-25; 257 and 250 re-read by disassembly on 2026-10-03.
- **Built:** ADR-0226, `DropLandingRules`; 257's hold and 250's stamp ADR-0345.
- Corrects:
  - ADR-0193 and `state-category-hooks.md` §3.2: a hand drop enters 76, not 77.
  - Q201's "the only site pushing a stunned state is the flee routine".
  - ADR-0215, where a job room's drop acted at once.

## Result in one sentence

The keeper's drop enters **76**. A non-worker that no room takes over is **stunned** (255), whoever dropped it and a freed prisoner included (ADR-0616), for its definition's `StunDuration`. It gets up in **257**, steps along its facing and attempts combat before asking the room underfoot: the room's drop state, or with none, **250**, where it stands until 50 turns past the state word `+0x7E`. **77** is the slap's reaction.

## 1. The drop enters 76 — STRONGLY INFERRED

- **The keeper's drop.** `0x004BC710` clears the in-hand bit (`+0x3E6` bit 0), stamps `+0x4BF` with now and calls `SetState(76)` (`0x004BC7CD`–`0x004BC7D7`).
- **Level-placed creatures (STRONGLY INFERRED, binary 2026-10-10).** After rebuilding rooms,
  `0x0050B5B0` kicks THINGS flag 0x40 creatures to 76; the loader copies that flag through
  `0x0048E000`. `LevelPlacedCreatureRules` runs their room take-over after furniture exists:
  Prison 114→115 with the room owner as jailer, retaining starting health; the independent
  non-worker/hero/neutral fallback also admits neutral creatures on neutral-owned cells.
  Torture 130→131,
  with own creatures kept distinct from captives. Level 8 has two neutral Dark Elves in cells
  and three neutral Mistresses on devices, including the wall wheel at (12,10).
  Deviation: initialization finishes on the first simulation tick, rather than before it.
- **77 is the slap's.** Its only way in is the slap handler `0x0048B8A0` (`0x0048BA06`), which deals `SlapDamage`, fires creature event 5 and player event `0x3C`.
- **What 77 does** (`0x0046F1F0`). It plays action 19, then sends a creature to the state of the room it is attached to (`+0x3B9`): Workshop 63, Prison 115, Torture Chamber 130. A Horned Reaper goes to 238, a worker to 10, anyone else to 1.

## 2. State 76, `0x0046EAB0` — STRONGLY INFERRED (the arms used here)

**Vertical gate and sound (binary reread 2026-10-29; Q680).** At
`0x0046EE1A..4A`, virtual `+0x88` is the creature flying test
(`0x0048ED40`): a flying creature has its Z lowered by `0x800` on this
state update. A non-flyer instead uses the shared gravity pass
(`0x004B2030`), already described in imp-create-position.md. The gate
`0x004B1FA0` predicts Z plus the signed, toward-zero quotient of
(persistent vertical velocity + temporary vertical velocity) / 16 and
compares it with world floor height (virtual `+0x204`). Above it, 76
returns success without the room/stun transition. On contact it requests
sound event `0xF6` from creature-definition sound category `+0x6E3`, except
on a Temple floor accepted by `0x00454110`. These operations are STRONGLY INFERRED;
there is no fixed descent duration in this handler. The requested position
is supplied unchanged to `0x004BC710`.

**The fall takes one turn (CONFIRMED, Level 5 seed-1 capture, 2026-11-10).**
All twelve hand drops in frames 1400 to 1900 (eleven Warlocks, one type 6)
show the creature at the drop packet's exact x and y in state 76 at height
4352 in the frame of the drop turn, then 255 from the next turn with action
52 stamped that turn. The mechanism is a reading (STRONGLY INFERRED): 4352 is 8192 less 3840,
one turn of gravity (variable 130 = 240, times 256, over 16) from the 0x2000
the stored drop passes (`0x004C0F68`); the handler returns before its arms
while the predicted height is above the floor, so the second update lands. The packet's third word differs between drops
(0x3E80000, 0x860000) with the same result.

**Built (ADR-0730, hash/save 459).** `HandSystem.Drop` releases the creature
at the command's point (its tile's centre without one) at
`DropLandingRules.FallingHeight`, and the landing's arms run in the creature's
own update on the next turn (below). `LandingPending` and the dropper's player are hashed, saved
and copied. While it falls the creature does not act (`HandRules.IsHeld`), is
not in the hand (it can be hurt, healed and hit by a forced shot) and shows
the computer keeper state 76. Ours requests state76 at release and retains the
action until contact ([held-action scope](creature-pickup.md#held-state-and-action-implementation-hashsave-547)); a flyer's descent has no capture and ours falls it like any
other. Deviations: an object dropped on the Temple pool is still offered at once, while a creature is
not (it lands and 101 offers it, ADR-0847); the arms below are not built, among them the Torture Chamber
tile's snap to its centre in the air. The view draws the fall from the release height to the ground
(ADR-0831; [hand-drop-presentation.md](hand-drop-presentation.md) section 7). The computer keeper's tile drops (ten call sites of
[004BC710](functions/004BC710.md) read) pass
height 0, angle 0 and the tile's centre plus `0x100` on each axis
(disassembly). `0x004B5020` raises a below-floor Z to the floor, so state 76
predicts the floor in its first update and the landing arms run in the first
update after the drop; the AI drops in the keeper tick after the sweep, so DK2
lands it in the next turn's sweep, in the creature's own slot (STRONGLY INFERRED). Ours passes the point
and angle (ADR-0736) but gives it the human one-turn fall from `0x2000`;
whether that makes ours a turn late depends on the phase at which our AI
commands execute, which was not read (PLAUSIBLE).
The angle's side is in [drop-heading.md](drop-heading.md).

**Where in the turn the landing runs (ADR-0753, hash/save 478; STRONGLY INFERRED:
one drop plus the twelve one-turn falls).** The state-table init stores `0x0046EAB0`
at `0x006DB01C` (`0x006DA8B0` plus 76 times `0x19`); the dispatcher `0x00476FC0`
calls through it and its only caller is `Creature_Update` (`0x0048A030`), so 76's
body, the stun included (`0x00491830` at `0x0046F199`: SetState 255, action `0x34`,
event `0xF`), runs in the dropped creature's own slot of the creature sweep, not at
the start of the turn. The other callers of the stun (`0x004AF31E`, `0x004A0DAE`,
`0x004AF655`) run in the shot and object lists after the creatures; `0x004BC710`
enters 76 by `KickToState(0x4C)` and never stuns. A creature updated earlier in the
sweep still reads 76: `0x0045A8CC` refuses state `0x4C` in the attackability bit
(`+0x3EA` bit `0x40`), which `0x0045A8B0` caches at the end of the creature's own
update (`0x0048A037`), and the cursor pick-up permission `0x0048E6A0` refuses `0x4C`
(`0x0048E6F6`). Level 5 capture: Warlock slot 438 dropped on 1810 is in 76 at the end
of 1810 and in 255 at the end of 1811; Thief slot 434, updated before 438, entered its
approach on 1811 toward slot 439's position though 438 was nearer; ours with the
turn-start landing targeted 438 and ended 1107 units off native. Ours now:
`HandSystem` moves last turn's pending drops into `SimulationContext.LandingDueThisTick`
and `CreatureUpdateSystem` calls `HandSystem.LandDue` at the start of each creature's
update (`HandSystem.LandsInCreatureUpdate`, set in `SimulationSystems.Commands`); a
host without the sweep keeps the turn-start landing, and `GameSimulation` refuses the
flag without a `CreatureUpdateSystem`. A re-drop in the same turn leaves the due set
and lands next turn. A slap on a creature still landing gets the outcome of state 76,
Nothing (the slap record `0x0048B8A0` lists `0x4C` as a no-count state). Not built:
a possessed creature skips the dispatcher (`0x0048A028`), so DK2 never runs 76 for
it, where ours' `LandDue` ignores possession; a landing into a non-stun state (worker
to 11, Prison 114/115, Portal 197) runs ours' own fight scan in the landed state,
where DK2 skipped it on the landing turn (pre-existing).

With it the four Warlocks dropped at 1688 to 1693 stand on DK2's points and
enter 255 and 257 on DK2's turns. The two that then entered the fight a turn
off were the pick-up's turn and the fight scan's order (ADR-0731,
[hand-pickup-turn.md](hand-pickup-turn.md)).

**Arms before the landing (STRONGLY INFERRED, whole handler read 2026-11-10;
the Heart push built in `HandSystem.Land` through `DropLandingRules.PushOffTheHeart`
on 2026-12-17, the rest unbuilt).** [0046EAB0](functions/0046EAB0.md) runs the Heart push, then the
Torture snap, Temple splash and Combat Pit scatter, then the flyer's descent
and the predicted-at-floor gate, then the landing work. The conditions are
decompile reads.
- **Heart (type 5),** when the state's `+0x1C` is 1, the tile is an inner
  Heart tile (`0x004DA150` returns 0 there; Q988) and the definition's `+0x686` bit 0 or bit 7 is clear
  (`0x0046EAE4..0x0046EB4A`): it finds the room's first object of type 0xD and
  adds a physical velocity of magnitude `0x8000` away from it. `SetState` zeroes
  `+0x1C` (`0x00476F98`) and the dispatcher raises it before each handler call
  (`0x00477025`), so for a hand drop it runs on the drop turn, not the landing
  update (deep check of 2026-12-25, Q988).
- **Torture Chamber (type 0xC),** every update: `Creature_StopMoving` (a new
  unfinished self-route), `+0x104` and `+0x108` cleared, x and y snapped to the
  tile's centre keeping Z (skipped only when they already equal it),
  LastPosition written. The steering turn of [drop-heading.md](drop-heading.md)
  therefore also happens on the landing update, in whatever state it holds then.
- **Temple (type 0xD),** every update while the cell is a floor slot and the
  height above the floor is under `0x1000`: [004F1940](functions/004F1940.md),
  a cosmetic splash (effect 0x62, sound 0xE2) when the room's word `+0x429` is
  nonzero. It is not the sacrifice. The landing branch skips the thud sound
  `0xF6` for a Temple floor slot.
- **Combat Pit (type 0x10, floor slot),** every update: x and y each become
  the tile's base plus `random(0x1000)`, drawn from the world stream (lines
  0x6D and 0x6E), Z unchanged, LastPosition written. A one-turn fall runs the
  handler twice, so four draws.
- **Flyer** (`0x0048ED40`): Z lowered by `0x800` on each handler call, before
  the gate, and the gravity pass bypassed. From `0x2000` over a floor at 0 the
  fourth update lands, not the second.
- **Dying branch** (the gate says at floor): sound `0xF6`, SetState(1), the
  running action ended, then with `+0x3E6` bit 21 set
  [Creature_EnterDeathFall](functions/00459560.md) and return, skipping the
  stun and room-drop code. [0048B770](functions/0048B770.md) sets the bit and
  Hand_PickUp refuses a creature with it.

Unknown: the meaning of the room word `+0x429`; the age convention behind the
Heart push; who sets bit 21 while a creature is in 76, so when the dying branch
is reached in play.

The evil worker's landing art is already correct in our view: its `idle`
key resolves to catalogue index 19 (native slot 20). Other creatures get
slot 24, `-Fallback`, installed at once and played once. What is drawn and
heard through the fall, and where ours differs, is in
[hand-drop-presentation.md](hand-drop-presentation.md).

After its landing work (the pit scatter, the fall, and the sound gate above), it:
1. **Sets 1**, and a dying creature stops there (`0x00459560`).
2. **Writes `WasLastDroppedOnARoom`** (bit 26) from the tile.
3. **An enemy room.** On a tile whose owner is neither the creature's nor the neutral player's, a room that takes the creature over (`0x004E8DA0(1)` = 0) gives its enemy state `+0x1D`, through 1. `+0x3CB` takes the room's owner. This is a captive into a cell (114) or onto a device (130).
4. **A non-worker, or a creature of player 1 or 2.**
   - **Taken over:** on a room that takes it over, `0x004E8DA0(0)`.
   - **Otherwise:** `0x00491830(255)` — `SetState(255)`, action 52, creature event 15. **This is the drop's stun.**
5. **A keeper's worker** has its own arms (the Treasury, Portal, Heart, Workshop and Temple cases), and falls back to 11. (`0x00481400` is not one of them: it is the victim-or-door pick 257 runs for any creature.) Its Torture Chamber case (`0x0046F034`) sets 130 for any type id but 1, so a keeper's own Imp dropped on a wheel is not strapped (`TortureRules.TryStrapOwn`).

**`0x004E8DA0(1)`, "does this tile take the creature over".** It returns 0 (yes) for:
- a Portal (type3 only) tile whose cell byte `+0xC` is4; Hero Portal reaches its table state after getting up,
- a Prison tile the cell test `0x00454110` accepts, i.e. an interior floor cell (the Prison arm `0x004E8E82` returns 0 when the test is true; re-read 2026-11-13), and a Temple tile the same test accepts (its arm `0x004E8ECE`, read twice; the landing then takes it in with no stun, built for every creature: the room drop for its own or a neutral tile, 76's worker switch, the enemy arm; Q951, ADR-0847),
- a free torture device under the creature (`0x004F2180`),
- a Combat Pit tile the cell test refuses (its floor).

Anything else, a Library or a Lair included, returns 1.

## 3. The stun, 255 → 257 — STRONGLY INFERRED

255 (`0x004810E0`) stands while `now − state+0x18 < StunDuration`, a count of turns (the loader `0x00493B57` stores file seconds × ticks a second >> 12; `creature-status-effects.md` §2). Its first call, the turn after the stun is set (Age 1), creates effect 101 (Creature Dazed Effect) only when the duration hold arm is active; zero duration skips it. Its art has "dazed" stars and a sparkle on a circular path, tied to the creature's `0x1388` point, which `0x00434E80` follows (ADR-0480). `CreatureStunnedTimeSeconds` (2) is never read. Then 257 (`0x00481200`):
1. It returns 1 while any action is current (`0x00496D00`); stun expiry starts counted action 53 before requesting 257. Action 53 selects Getup art 27. The reviewed entry and clock contracts are in [004810E0](functions/004810E0.md), [00481200](functions/00481200.md), [004969D0](functions/004969D0.md) and [00496AA0](functions/00496AA0.md). The former fitted duration is not the runtime clock; see [implementation scope](#get-up-action53-implementation). A fight can cut it short (257 -> 8 or 199): 257's flag byte is 2, without bit 6, so `ProcessFight` runs while it holds (`combat-acquisition.md` section 2). Measured in the Level 4 seed 1 capture: DK2's dropped creatures go 257 -> 199 or 8 one to eight ticks after getting up, each on the hero registered on it (ADR-0488).
2. It steps a little along its facing: the definition's vector `0x00494650(def, 2)` (`def+0x6EC+0x18`) turned by the heading `+0xF4`, taken if the terrain there is not solid (terrain table byte `+0x17B` bit 0 clear) and the cell test `0x00454110` gives the same answer for the tile there as for its own.
3. It runs `0x00481400` (`SelectAVictim`, else a neighbouring enemy door as the forced target; `door-blocking.md` §8) and returns 1 if that attempt was handled (including a forced-door selection that fails); otherwise **`0x004E8DA0(0)`**. So a shot's stun ends the same way as a drop's.

`0x004E8DA0` has a fourth caller at `0x00481351`, inside 257. The function-based caller list missed it, because Ghidra had no function there.

**Shipped `StunDuration`, all 46 records.** Most creatures lie 2–3 s, which matches the owner (Q201). Goblin 1, Imp 0, Bile Demon 5, Mistress 3, Knight 4, Stone Knight 5; the Dwarf, Firefly and Fairy 0.

Portal state197 entry and its direct196 call are settled in [creature-leaving.md section2](creature-leaving.md#hand-drop-entry-and-direct-call-2026-10-31).

## 4. `0x004E8DA0(0)`, the room drop, and 250 — STRONGLY INFERRED

It runs only while `CasinoBigWinnerGameTickRemaining` (`+0x3F2`) is 0.

**On a room with a drop state** (`+0x19`, `portals-room-handler-table.md`):
- A keeper's creature is refused if it hates the room's job (`0x00494480(+0x25)`).
- Otherwise it goes to 1 and then the state, and `DroppedToDoJobId` takes the job. Built for every such
  room but the Prison's 114 (a non-captive) and the Crypt's 274; the Treasury's 188, the Hatchery's 92 and
  the Torture Chamber's 130 came at hash 633 ([004E8DA0](functions/004E8DA0.md), Q952).
- Job 0 is never hated: whole `0x00494480` returns 0 before reading its list.
  The Lair record (type 2, `0x006A1EF1`) has drop state 79 (`+0x19`) and job 0
  (`+0x25`, byte `0x006A1F16`, static read, no capture): a Lair drop stores 0 in
  `DroppedToDoJobId`, remembers no job and never refuses a Sleep hater.
  The Portal and Hero Portal rows both use job 0 and state 197. A level-placed
  non-worker or non-keeper worker on a Portal centre dispatches immediately;
  on Hero Portal it is stunned first and reaches that dispatch after getting up.
  A keeper worker of a type other than 1 takes either centre directly to 197.

**With none**, for a keeper's creature (not the hero player or the neutral one):
- `+0x2CC` takes now. **This is the state word `+0x7E`:** the state record lies at `creature+0x24E`, and `0x24E + 0x7E = 0x2CC`.
- Unless the owner's `CallToArmsOn` (player `+0x76` bit 2) is set, `FightProcessCounter` (flag dword bits 22–25) becomes 10 and the creature enters **250**.

**250** (`0x00481CF0`, "guarding") returns 1 while an action is current; else, while `+0x7E + 50 > now` (unsigned), it starts action 43 if the creature has it (`0x004966C0`, `0x00496700`) and returns 1; otherwise 0, which is idle.
- So a dropped creature stands for **50 turns from getting up and to the end of the action then playing**, or until a fight takes it. Level 1's six Goblins at (15,14): 76 × 1, 255 × 4, 257 × 11, then 250 until the Lord comes into sight at 1728–1730.
- (Until 2026-10-03 this section said `SetState` does not write `+0x7E` and the stand could reach 62 turns; the stamp above was missed, and ours inherited the gap: ADR-0345.)

## Room-drop handler timing (hash/save 567)

STRONGLY INFERRED from fresh whole reads of
[the dispatcher](functions/00476FC0.md), [getting up](functions/00481200.md)
and [room drop](functions/004E8DA0.md), with instruction checks at
00477280-0047730D and 00481335-0048135C. State 257's room-drop tail returns
after changing state; no second handler is dispatched that tick. Entry hooks
still run immediately. This applies to every table-driven room drop state.

The remake ran Guard, Lair and some job handlers in later systems during the
recovery tick. A transient per-creature context marker now suppresses later
dispatcher steps after recovery has consumed the handler call. It clears each
tick and is not saved or hashed. Movement and action advancement continue.
`GuardFidelityTests` covers job rooms, Lair, Combat Pit and Portal; Guard and
Lair progress, and Portal disposal occurs, on the following tick. Existing
Portal and Combat Pit guards already deferred those handlers.

## Differences in ours

- **Kept arms.** The Combat Pit floor, the torture devices and the Prison arms stay the direct arms they were. A captive now goes through 1, where it went through 77.
- **Lair drops** run state 79 with no job remembered and no hate refusal
  (ADR-0815); see lair-acquisition.md §9 and ADR-0450. The
  Prison's 114 for a non-captive and the Crypt's 274 still idle (Q952). The Combat Pit's 137 is built
  (ADR-0227); the Heart's 71 is built under ADR-0400.
- **Workers.** A worker getting up on a Heart enters state 71 (ADR-0400) and holds it a turn before its handler runs, then holds the 11 it sets a turn more, as `q747a.dk2cap` shows (ADR-0799, `refused-states.md` §3); the hand's Heart-centre disposal (76's arm) is still immediate. Other rooms' drop states are kicked the same way and not checked against ours; an owned Portal/Hero Portal centre runs 197. Elsewhere it takes the room-drop tail like any creature, which has no worker exclusion (`0x00481351`): a keeper's Imp stunned off any room stands in 250 (Q759, the owner's capture). The shared combat attempt runs before this fallback, and before keeper-worker landing dispatch (ADR-0698).
- **The stun's count and stars** (ADR-0480): 255 and 256 count from the turn after they are set; the first counted turn asks for effect 101 once only while the duration hold remains active (zero duration skips it), at the creature's position on the floor, tied to the creature's mesh point 5000. Point 5000 is a KMF CTRL point, the head: slot `+0x10C` is the engine interface's `0x0059D380` (that the callers' object is that interface is HYPOTHESIS), which searches the drawn mesh's tagged points (`0x0059D260`); an animated entry is (primitive, vertex) evaluated at the drawn frame (`0x005835E0`). The view keeps each drawn creature's head and moves the effect and its stars with it each update, as `0x00434E80` does; a creature drawn with a static mesh is not resolved, so its stars stay where they were asked for.
- **Not modelled:** the landing's sound and pit scatter (the fall is built, ADR-0730). 257's facing step is built (ADR-0698), with a map-boundary check. The Casino countdown gate is built for Portal/Hero Portal room entry (ADR-0603), but remains absent from other room-drop branches. The Call To Arms branch is built (ADR-0279).
- **Action52 lifecycle:** [scope and remaining adapters](creature-action-table.md#stun-action52-implementation).
- **257's hold:** [counted action53 implementation](#get-up-action53-implementation), replacing the fitted timer from ADR-0348.
- **One word for `+0x7E`:** `StateDeadlineTick`, stamped with now by `AfterGettingUp` on the way into 250, as `0x004E8DA0` stamps `+0x2CC`. 250's handler runs in `CreatureStatusSystem` for an Imp as for any other, and plays action 43 (version 688, Q1550, Q1551).

## Get-up action53 implementation

`GetUpActionRules` begins counted art27 through `ActionAnimationClock` from
stun expiry, the slap tail and recovery263. State257 holds on any current
action before its existing facing step, combat attempt and room dispatch;
recovery264 holds on any action before idle, without the 257 step. The reviewed
entry contracts live in [004810E0](functions/004810E0.md),
[004813C0](functions/004813C0.md) and [004815A0](functions/004815A0.md).
`DropLandingRules.GetUpTicks` and `AnimationTimingRules.GetUpHoldTicks` remain
legacy diagnostic/test helpers; neither supplies a production get-up clock.
`GetUpOnRealDataTests` runs the production path on shipped data and holds 257
for the six captured lengths (hash/save 557).

An ended or interrupted get-up leaves art27 to the late chooser, as a lost stun
leaves art24: with no action running, `0x0048BE50` (`0x0048C369`) installs the
standing or movement clip that turn, or keeps the old clip unadvanced when that
art resolves absent. Ours does so through `LateArtChooser` (hash/save 559). The slap tail runs
on the short arm only, before the owner's slap count (`0x0048BD6F`,
`0x0048BD77`). The shared late chooser and orphan-art handling remain partial; compact resource
identity and queued-clip adapters remain incomplete. The [counted knockdown64
recovery](keeper-spell-tremor.md#knockdown-action64-implementation-hashsave-560)
shares action53's mode-3 poll and ordinary-resource gate (hash/save 560).
State257's existing room and kinematic adapters remain.

While action53 is active, `CreatureView.AnimationPose` carries its authoritative
phase to Godot's existing pose drawing; its mesh follows the same animation and
playback is nonlooping. `ScenePresenter` includes that pose in its visible-change
comparison; the [Level 5 audit](l5-owner-fidelity.md#2-repeating-partial-get-up) covers
the formerly stale stationary interval. Interruption clears the override.
The shared sampler also serves the unchanged MPD preview. Previous native
segment flags are not retained: segmented clips use current flags for both
interpolation endpoints. Synthetic cross-segment tests are not native parity evidence.
The Godot startup smoke showed no action53 creature: neither GPU rendering nor
native visual parity for get-up has been established. Hash/save composition and
refreshed artifacts: [hash versions](hash-versions.md).

## Built scope and verification (ADR-0698, hash/save 430)

`DropCombatRules` connects the shared target attempt to hand/level-start keeper-worker
landing and to state 257 after its facing step. `GetUpStepY` round-trips file `0x128B`.
Acquisition, approach, attacks and cleanup use the existing combat path. The helper is
built; 257's worker fallback is gone (Q759).
Get-up timing uses the [counted action53 clock](#get-up-action53-implementation).

The reviewer independently checked the binary and implementation with no remaining
blockers; the corrected focused fixtures pass 30 tests. Release solution build:
0 warnings/errors. Unity compile: 0 errors and 2 existing HUD CS0618 warnings.
Simulation: 4849 passed; Tools 164; Data 515; Presentation 1623; AI 412; Assets 68;
Core 60; Convert 188, all with no failures or skips. Oracle: 3 passed, 25 skipped.
These checks establish the bounded implementation, not native outcome parity.

The full Release solution test run passes with no failures: Behavior 526 passed,
5 skipped; the other suite counts above are unchanged. After the reviewer's final
scheduling correction, both focused Level 17 tests pass (2 passed, 0 failed/skipped).
The reviewer accepted the split between repeatable unaided play and controlled
Prison construction. These are remake regressions, not native outcome parity.

The original Prison-by-tick-1800 expectation exposed the diversion below: clean
pre-change source `9c153d0d` first builds at 1021, while hash 430 builds none by
1800 or in a diagnostic extension to 3600. Logs:
`build/drop-combat-level17-{baseline,current,extended}/keepers-level17-harkan-unassisted-001`.
The first event difference is a Troll 47 training sound at 177, after the get-up
step executes at 168 (the completed-turn trace labels that pose 169).

### Level 17 diversion controls

Measured remake runs, not original-game evidence. An owned source snapshot under
`build/drop-combat-investigation` retains the patch and adds diagnostic switches
only to its copied code; no switch or suppression was added to production.

| Probe change from hash 430 | Prison by 1800 | Other comparison |
|---|---|---|
| None | no | Final hash `22e544a2592a90cf` |
| Disable the new combat helper only | no | Same final hash and byte-identical event log as the complete patch |
| Disable only the get-up step | yes, first tile 1021 | Byte-identical events and keeper commands to pre-change code |
| Ignore only Temple room requests | yes, first tile 864 | Get-up step and combat helper retained |

The step changes Troll 47's training movement. The changed trajectory reaches a
missing-Temple message at tick 490, versus 1358 before the change.
Harkan takes the Temple request at 506 and routes toward the neutral Temple at
(39,39), from (12,20), instead of choosing the Prison. It has 19613 gold then,
above the Prison's 18750 estimate: lack of funds is not the immediate cause.
The expired gold-tag countdown removes the seam tags at 403 in both runs.

The pending-request priority is STRONGLY INFERRED from fresh instruction reads
of `0x004FA400`, `0x004F93B0` and `0x004FC690`; their existing implementations agree.
Thus the old seed-specific Prison expectation is not an invariant of this room
planner once the get-up motion is corrected. The precise intermediate RNG-call
divergence and matching native outcome remain unmeasured.

The unaided scenario retains digging, mining and recruitment expectations; its
repeatability test checks both expectation lists, hashes and keeper commands.
`Level17PrisonConstructionTests` retains the same seed, map, shipped things,
campaign definitions, systems, triggers and next-tick keeper scheduling, disabling
only player 4's Temple availability. It requires mining, an actual Prison build
and a keeper-issued Prison build command. The controlled fixture failed with
stock Temple availability and passed with that exclusion. This separates a
construction regression from a room-choice outcome that depends on the seed;
no production AI rule changed.
