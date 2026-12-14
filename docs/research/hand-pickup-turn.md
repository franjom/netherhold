---
systems: [keeper-spells, creatures, combat]
---
# A pick-up takes a turn, and the stun's handlers follow the fight scan

## Observation (CONFIRMED, Level 5 seed-1 capture)

All twelve hand pick-ups in frames 1400 to 1900. The counter is the fight-scan
counter (`+0x3E6` bits 22 to 25).

| Case | Frames | Counter |
|---|---|---|
| No other hand command the next turn (4) | 75 on the command's turn, 78 the next | counted on both turns |
| Another pick-up the next turn (5) | 75, then 78 | counted on the 75 turn only |
| Another pick-up the same turn (3) | 78 at once, no 75 frame | not counted |

The counter stands still in 78, 76 and 255 and on the turn 257 is entered,
then counts each turn in 257; at ten the scan runs and the creature goes to
199 before 257's facing step. Four dropped Warlocks (tags 437 to 441, turns
1682 to 1705) fit turn for turn.

Owner recollection (2026-11-14): native pickup feels instantaneous compared with the clone.
This is not a timed experiment; the capture above retains the one-turn state transition.

## Reading (STRONGLY INFERRED, binary 2026-11-10)

- The hand's action record is `+0x186` (state), `+0x18A` (turn entered) and
  three arguments. The table at `0x006E50B8` holds 0x36 bytes a state: enter
  `+0x00`, update `+0x10`, exit `+0x20`, a duration byte `+0x34` and an
  interruptible byte `+0x35` (filled by [004C06F0](functions/004C06F0.md)).
- State 1: enter [004C0BE0](functions/004C0BE0.md) (prepare, state 75), exit
  [004C0EA0](functions/004C0EA0.md) (the insert), duration 1, interruptible.
  States 4 (drop), 5 and 6 (slap) last 3 turns and are interruptible too.
- [004C09F0](functions/004C09F0.md) leaves the current state before entering
  the next ([004C0B50](functions/004C0B50.md) runs the exit callback), so the
  next hand command inserts the prepared creature first.
- Otherwise [004C0AA0](functions/004C0AA0.md), in the keeper's frame, runs the
  exit once `now - entered >= duration`; otherwise its update callback. The
  turn's order is the packet actions (`0x0050A527`), the creature sweep
  (`0x0050A7D7`), the rooms and the player update (`0x0050A7F5`), which reaches
  004C0AA0 at `0x004BB60D` through `0x004BB2A0`: the keeper tick and the timed
  completion come after the same turn's sweep, as the capture shows. The
  pick-up and drop stubs (`0x00513480`, `0x00513650`) call Hand_EnterState
  directly, so the enter callbacks run at packet time, before the sweep. So a
  pick-up at turn T leaves the creature in 75 through T's and T+1's sweeps,
  the insert runs in T+1's keeper frame after the sweep, and the creature first
  updates in 78 at T+2. A hand command at T+1 leaves state 1 first and inserts
  it before T+1's sweep (ADR-0731).
- [004BC500](functions/004BC500.md) is the insert, not the prepare. It does
  nothing when the creature is already held, the id is not live, the hand is
  full (count `+0x1BF` at its maximum `+0x1C0`), vtable `+0x28` is nonzero, a
  disguised creature (`+0x4A3`) is not the dropper's own, `+0x3E6` bit 21 is
  set, the state is 51 or 52, or SetState(78) fails. On success it kicks to 78,
  sets the in-hand bit, stamps `+0x4BF`, clears the Combat Pit fighter bit and
  the forced target and adds the id to the hand list. The prepare is
  [004C0BE0](functions/004C0BE0.md) with [004BFBD0](functions/004BFBD0.md):
  state 75, effect 0x75, the body stopped. Neither it nor the stub tests the
  hand's capacity; only the insert does. The exit callback
  [004C0EA0](functions/004C0EA0.md) checks that the id is live and vtable
  `+0x28` is 0, calls the insert and ignores its result.
- A creature that left 75 before the exit (the fight scan can engage it; its
  gate `0x0045A6D0` does not refuse 75) is still inserted if SetState(78) is
  accepted, and DK2 forces it into 78. A prepared creature a full hand refuses
  stays where it is; in 75 its handler [0046EA60](functions/0046EA60.md) sets Z
  to `0x2000` on each update and never leaves, and nothing in the exit or the
  insert resets it. That outcome is a reading, not seen in play.
- The scan `0x0045E9F0` runs before the state handler (`0x00488930`) and
  counts only past its gate `0x0045A6D0`, which refuses state 76 and the
  states flagged 0x40 (255, 256), not 75 or 257. Which of its tests stops a
  held creature is not settled (`+0x16 == 2`, Q364).

## Local feedback precedes the simulation action

STRONGLY INFERRED (binary re-read 2026-11-15): the click clears the world draw
flag before command submission, then requests HoldThing. Pending held icons can
be drawn without waiting for authoritative insertion. See [0040DD20](functions/0040DD20.md),
[004075E0](functions/004075E0.md) and [0040CFE0](functions/0040CFE0.md).
Pending feedback has a millisecond rollback window, not a one-turn lifetime
([0040E0D0](functions/0040E0D0.md)). Exact physical click-to-display latency is unmeasured.

The owner reports small dust clouds after disappearance (2026-11-15).
The successful packet-time preparation requests the shipped dust effect;
arguments and timing are in [004C0BE0](functions/004C0BE0.md), appearance in
[creature movement dust](creature-movement-dust.md#2-shipped-dust---strongly-inferred-data).
These native steps remain separate; the local dust timing choice is ADR-0808.

## Built (ADR-0731)

- `HandSystem.PickUp` prepares: state 75, the sound, the job, load and marks
  let go, the body stopped, a pending landing cancelled. The keeper's
  `PendingLiftCreatureId` and `PendingLiftTick` are hashed and saved.
- `HandSystem.CompleteLift` inserts before that keeper's next valid hand command,
  or through `HandActionSystem` in the following late keeper phase after the
  creature/room sweeps and before construction. The elapsed threshold is one
  turn, and the insertion stamp is that phase's current turn. Command-time
  interruption still requires the action's own admission test; a drop with only
  the lift pending does nothing.
- The full pipeline sets `CompletesInPlayerFrame`. Timed insertion visits only
  keepers, using the existing defeat-frame guard; hero and neutral players do
  not run it. An isolated command-only host without the late phase retains an
  explicit start-of-T+2 fallback stamped T+1.
- `TakeCreatureCommand` is the computer keeper's lift: its routines call
  `0x004BFBD0` and then `0x004BC500` with no hand state, so ours prepares and
  inserts in the command's tick. The five keeper steps issue it; a network
  peer may not. Its refusals (dead, held, states 51 and 52, a full hand, a disguise)
  are tested there.
- `CreatureStatusSystem.Recovery` holds the handlers of 255, 256 and 257 and
  runs after `combat.States` in the creature's update.
- A prisoner in 75 does not roll its wander; `PrisonSystem` preserves its custody while
  pickup preparation leaves the torture device, before insertion into the hand.
- `WorldView` draws state 75 at absolute height `0x2000` from preparation, with the same
  previous height. Native interpolation during the lift remains unverified.
- `LocalPickupFeedback` hides an accepted local creature before command submission,
  supplies pending held icons and holding-kind selection, and rolls back an unacknowledged
  pickup after 2001 ms. Feedback survives worker snapshot replacement; viewer/level resets
  clear it. Permissions and hand capacity gate admission.
  Queued drops wait for authoritative membership and dispatch in pending-entry order;
  queued/dispatched entries are excluded from held icons. `WorldView`, `PlayerInput` and
  `HeldItemStack` and `CreatureOverview` consume this engine-neutral state through a small adapter bridge;
  the panel correction is covered by the [Level 5 audit](l5-owner-fidelity.md#1-pickup-count).
- Successful human `HandSystem.PickUp` preparation requests dust effect117 with the
  reviewed owner, position and heading; direct computer-keeper pickup excludes it.
  Its `SourceCreatureId` correlates feedback without attaching dust to the creature.
- ADR-0808 shows local dust with accepted world-click and overview pickups.
  `RequestPickupDust` generates the first eight particles immediately, without a second
  wave at 50 ms. `LocalPickupEffectSink` consumes one matching Hand echo by keeper and
  source creature; other effects pass through. Tokens survive hand acknowledgement,
  expire after 2001 ms and clear on reset. Without a dust renderer, no echo is consumed.
  Local dust feedback adds no simulation state or RNG; current composition is
  listed in [hash versions](hash-versions.md).

Remaining limits: a creature that left 75 before insertion is still taken if
entry to 78 succeeds ([held-state scope](creature-pickup.md#held-state-and-action-implementation-hashsave-547)).
A mint-wage command does not leave the hand's state (unread). Accepted-drop
cursor animation retains ADR-0582's execution-time policy; packet-submit timing
and general pickup/drop feel remain partial under Q930. The full pipeline no
longer defers authoritative hand membership to T+2.

## Level 5 owner-session delay correction (hash/save 606)

Fresh frame-order and membership reads are **STRONGLY INFERRED** within the
recorded function contracts. Input/preparation follows `004075E0` → `0040DD20`
→ `00513480` → `004C09F0` → `004C0BE0` → `004BFBD0`. The timed route is
`0050A450` → `004C2310` → `004B9EC0` → `004BB2A0` → `004C0AA0` →
`004C0EA0` → `004BC500`. The dangle path `0040CAE0` → `0040D670` reads
actual-hand getters `005094B0`/`005094D0`/`005094F0`, with
`00508C40`/`004BCAB0`; the pending UI queue does not supply that membership.
Function records own the detailed contracts. The earlier [panel-count audit](l5-owner-fidelity.md#1-pickup-count)
owns the local-feedback count correction, which this change does not alter.

Measured remake evidence is the second recording at
`F:/DK2Evidence/studies/l5-owner-godot-20261213-1550`. At hash 604, Imp 14 is
prepared at tick 1324 and inserted at 1326. The first settled frames after
processing ticks 1324, 1325 and 1326 occur at play times 331.602 s, 331.856 s
and 332.106 s; their CSV `render_tick` values are 1325.0095, 1326.0222 and
1327.0253. `CurrentTick` advances after processing; the rendered clock includes
interpolation debt. Moving insertion
from T+2 start to the T+1 keeper phase removes the modeled extra 250 ms of
membership delay in that interval. These are frame-log/state measurements,
not an aligned desktop-video or native click-to-pixel measurement.

The changed managed boundary is `HandSystem.AdvanceTimedPickup`
(`src/DK2.Simulation/Systems/HandSystem.cs:385`), called by the new
`HandActionSystem` (`src/DK2.Simulation/Systems/HandActionSystem.cs:22`) and
wired by `SimulationSystems.Default` (`src/DK2.Simulation/Systems/SimulationSystems.cs:219`).
The existing reader `HeldCreatureDangle.Held`
(`src/DK2.Presentation/HeldCreatureDangle.cs:59`) sees the authoritative list;
Godot consumes it through `godot/DK2.Godot/InGameHud.HeldDangle.cs:40`. This corrects the
simulation phase rather than drawing a speculative held creature.

Regression controls cover state 75 through the following creature sweep,
actual membership and its current-turn stamp afterward, and held-action
selection on the next sweep. They also cover the keeper defeat-frame guard,
hero/neutral exclusion and existing valid-command interruption. Direct
computer-keeper takes and isolated-host fallback retain their declared paths.
Broader drop/cursor and native rendered acceptance remain Q930.

Hash/save 606 adds no state fields; its deterministic pin is recorded in
[hash versions](hash-versions.md). Room knowledge is regenerated. The Level 1
winning journal retains its 64 command frames and header and verifies all
2794 recorded hashes across 2793 ticks. The playbook wins seeds 1, 2 and 3
at ticks 1830, 1706 and 1860, each reaching the finale pickup; its proof
metadata now names 606 while retaining the historical tuning revision.
All six Release suites pass: 12739 tests passed, 5 skipped, including the
Tools style and Core license-header gates. The final Godot Debug build has
zero warnings and errors. The independent reviewer accepted the bounded fix
with no remaining objections.

## Local dust verification (2026-11-15)

`LocalPickupFeedbackTests` passed 15 cases. Disabling the local dust callback
made `PickupDustIsVisibleBeforeAnySimulationTickAndTheAuthoritativeEchoIsConsumedOnce`
fail on the missing immediate dust request; restoring it passed. The counterfactual
logs and manifest are in `build/pickup-feedback-verification/` (`pickup-red.txt`,
`pickup-green.txt`). Owner acceptance in the live scene remains open.

## Unknown

General drop-input, cursor-lifetime and rendered hand-feel parity remain Q930.
The keeper-only timed-completion route is now covered by the fresh frame-chain
read and its keeper/defeat-guard controls. The interface capacity gate is
recorded in [0040DD20](functions/0040DD20.md).

## Control

`F:/DK2Evidence/studies/q712-pickup-scan-phase--2026-11-10--001`,
`controlled460-v3`: the four Warlocks' counters and their turns into 199 match
DK2's; the ordered draw prefix stays 5360 through turn 1719. The boundary at
1720 draw 3 is the death fall's direction pick
([0048F410](functions/0048F410.md)), not this.
