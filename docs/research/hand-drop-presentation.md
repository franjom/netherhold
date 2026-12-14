---
systems: [keeper-spells, creatures, presentation-godot]
---
# What a hand drop shows: the hand, the fall, the landing

- `DKII.EXE` v1.70 (GOG), read with Ghidra 12.1.4 on 2026-12-09 (decompile and disassembly of
  the functions named below) and the shipped `Creatures.kwd`.
- Read for the owner's report (2026-12-09, Q916) that ours' drop looks wrong: an Imp appears on
  the ground with no descent, and other creatures show an odd arc.
- The states a drop passes through, the stun and the get-up are in
  [hand-drop-landing.md](hand-drop-landing.md); the heading is in
  [drop-heading.md](drop-heading.md); the cursor sprites and the held mesh are in
  [hand-cursor-rendering.md](hand-cursor-rendering.md). This note is what is drawn and heard,
  and when.
- Nothing here was watched in the running game. The two heights of the fall are CONFIRMED by
  the Level 5 capture (hand-drop-landing.md section 2); the rest is STRONGLY INFERRED.

## 1. Timeline of one drop

Four turns a second, so one turn is 250 ms. Heights are absolute; the ordinary floor is `0x1000`.

| when | what happens |
|---|---|
| click | The drop gate passes, action `0x3D` is posted and cursor state 8 (DropThing, 14 frames at 30 a second, 467 ms) starts. The held mesh still hangs from the pointer. |
| turn N, before the creature sweep | [Hand_Drop](functions/004BC710.md) puts the creature at the pointer's world point at height `0x2000`, one tile above the ordinary floor, with its previous position set to the same point. State 76. Sound `0xC4`. |
| turn N, its own update | The landing clip is installed. Gravity moves it to `0x1100`. A creature that is not an Imp turns once toward heading 0. |
| drawn during turn N | It falls from `0x2000` to `0x1100`: 3840 units, 0.94 of a tile, in 250 ms, straight down. |
| turn N+1, its own update | State 76 finds the floor: thud `0xF6`, then the stun (255) or the room or worker arm. The height becomes the floor. The clip runs on. |
| drawn during turn N+1 | It settles the last 256 units, a sixteenth of a tile. |

## 2. The release - STRONGLY INFERRED

[Hand_SubmitDropAndAnimate](functions/0040DAB0.md) posts action `0x3D` with the pick record's
world x and y and, for a creature, the camera's first angle word (`+0xD84` of the object the
interface returns through slot `+0xD0`) in the upper half of the third word. It then requests
cursor state 8. The stored drop [004C0EE0](functions/004C0EE0.md) passes that x and y, height
`0x2000` and the angle to [Hand_Drop](functions/004BC710.md).

Hand_Drop, creature arm, in order:

1. The position setter takes the point. The height stays `0x2000` whatever the floor below
   ([creature-height.md](creature-height.md) section 1).
2. The in-hand bit is cleared, the drop turn stamped, state 76 entered.
3. **The previous position `+0xF6/+0xFA/+0xFE` is written with the same point, height
   included.** The draw therefore has no older point to come from: the creature does not
   travel from where it was picked up.
4. The body is stopped at its own point.
5. Sound `0xC4` is requested in the creature's own sound category (`def+0x6E3`) at the point,
   with handle 0.
6. The heading `+0xF4` and the previous heading `+0x102` both take the packet's angle.

It runs in the packet dispatch, before the creature sweep of the same turn (drop-heading.md),
so no frame shows the creature before its first fall step.

## 3. The fall - heights CONFIRMED, drawing STRONGLY INFERRED

The draw builds one point from the previous position and one from the current position and
blends them by the turn's render factor ([object-drawing.md](object-drawing.md) section 4,
[Draw_ThingPoints](functions/0059C2A0.md), [animation-transitions.md](animation-transitions.md)
section 3). Height is whatever the thing's z holds; the draw adds nothing.

- **Turn N.** The creature's update copies the position into the previous position (still
  `0x2000`), state 76's gate sees it above the floor and returns, and the physical pass adds
  one turn of gravity: variable 130 (240) times 256, a sixteenth of it applied, 3840 units
  ([creature-height.md](creature-height.md) section 3). z is `0x1100` (4352).
- **Turn N+1.** Previous is `0x1100`. The gate predicts below the floor, so the landing runs.
  The physical pass then steps past the floor and the setter raises z to the floor word.
- x and y do not change during the fall. They are the pointer's world point, not the tile
  centre.
- **Only a Temple floor slot makes a longer fall.** The start is absolute `0x2000` and the
  gate on turn N+1 predicts 512 (4352 less 3840), which is at or below every floor but the
  Temple slot's 0: a Combat Pit (`0x400`) and water (`0xA66`) land on turn N+1 like ordinary
  floor, from further up. Over the Temple slot the fall takes a turn more. Derived from the
  gate `0x004B1FA0` and the floor table; no capture.
- **A flyer** does not take gravity: state 76 lowers it `0x800` on each call before the gate,
  so over ordinary floor the second call is at the floor and it lands on turn N+1 like a
  walker, in two even steps. Over a floor at 0 the fourth call lands (hand-drop-landing.md
  section 2).
- **The turn.** State 76 steers, so on turn N a creature that is not an Imp turns toward
  bearing 0 by its turn rate (a Warlock 341 of 2048, 60 degrees). The draw blends the heading
  between `+0x102` and `+0xF4` as it does the point, so the creature is seen rotating while it
  falls. An Imp keeps the angle (drop-heading.md).

## 4. The clip in state 76 - STRONGLY INFERRED

The art chooser [0048BE50](functions/0048BE50.md) has an arm for state 76 at `0x0048C256`,
reached when none of the earlier arms applies and the dragged-thing id `+0x3C5` is zero.

- A worker whose definition has `+0x686` bit 7 (evil) gets **art slot 20**. Anyone else gets
  **art slot 24**.
- **Both are installed at once.** The arm stores 1 in the local the installer receives as its
  fourth argument (`0x0048C2A2`, pushed at `0x0048C62F`..`0x0048C641`), and
  [Animation_InstallResource](functions/004B37D0.md) queues only when that argument is 0.
- For slot 24 the arm sets a second local (`0x0048C280`), and after the install the tail
  clears the animation's flags bit 0 (`0x0048C64C`..`0x0048C65C`), the loop bit: the clip
  plays once and holds. Slot 20 loops.
- The arm also clears animation `+0x4C` bit 0 for both; what that bit does was not read.
- The install happens only when the slot or resource differs from the installed one, so it
  happens on the first update in 76 and the clip then runs on.

Shipped art, all 46 records: slot 20 is the `Idle1` clip (`Imp_Idle1`, 171 frames at 30 a
second). Slot 24 is the **`-Fallback`** clip: the creature going over onto its back
(`WAR_Fallback` 26 frames, `Bile_Demon-Fallback` 33, `Giant-Fallback` 15, `Kni-Fallback` 25,
all at 30 a second; `Imp_Fallback` 22 at 20).

So an Imp falls in its idle clip. Any other creature starts going over backwards on the drop
turn, in the air.

## 5. The landing - STRONGLY INFERRED

- The thud `0xF6` in the creature's category, at its position, on the update that finds the
  floor; not on a Temple floor slot (hand-drop-landing.md section 2).
- State 76 requests no effect of its own. The Temple splash (effect `0x62`) is the one effect
  in the handler.
- **The stun does not restart the clip.** A creature that is stunned begins action 52, whose
  art is slot 24 again ([creature-action-table.md](creature-action-table.md)). The action
  starter [00496700](functions/00496700.md) keeps a matching resource and slot that is still
  running (`0x004967B7`..`0x004967DA`: it reinstalls only a completed or wrapped clip whose
  loop bit is clear), and `-Fallback` is a quarter second into 15 to 33 frames. So the clip
  that began in the air plays through the landing, and action 52 holds its end while the
  state is 255.
- The dazed stars (effect 101) come on the first counted turn of the stun, and the get-up is
  action 53, art slot 27, the `-Getup` clip (hand-drop-landing.md section 3).
- An Imp of a keeper is not stunned: it takes the worker arms and goes to work, so its idle
  clip is replaced by the ordinary chooser on the next update.

## 6. The hand

Cursor state 8 is requested at the click on the base channel, for a creature and for an object
alike, and its 14 frames run from that moment whatever the simulation does. The completion
callback [0040E3F0](functions/0040E3F0.md) then picks the holding sprite from what the hand
still holds. The held mesh is drawn from the hand's last slot
([0040D670](functions/0040D670.md)), so it leaves the pointer when the drop executes, at most
a turn after the click. Both are already recorded in hand-cursor-rendering.md; nothing new was
found on the hand's side.

## 7. Ours against this (ADR-0831, built 2026-12-09, not watched)

| | DK2 | ours |
|---|---|---|
| start height | one tile above the ordinary floor, previous and current | `HandSystem.Drop` keeps `PosZ` at `DropLandingRules.FallingHeight`, 256 (the end of the first fall turn), and writes `LastPosZ` as `DropHeight` less the ordinary floor; the landing writes `PosZ` 0 and `LastPosZ` the fall's height and adds the creature to `SimulationContext.LandedThisTick`. `PreviousPositionStep` leaves `LastPosZ` alone on those two turns |
| drawn height | blended from previous to current, so 0.94 of a tile in the first turn | `WorldView` draws a `LandingPending` creature at the ordinary floor plus `LastPosZ` to `PosZ`, and the landing turn (`IsLandingTurn`) from the fall's height to the ground |
| clip, non-Imp | `-Fallback` at once, once, running on through the landing into the stun | `IsFallbackLanding`: immediate, once, from `DroppedTick`; a stun entered the turn after the drop (`IsDropStun`) keeps that clip and start |
| clip, Imp | `Idle1`, looping | the same (`idle` resolves to catalogue index 19) |
| turn toward 0 | in the creature's update, blended over the fall | applied inside the drop command; [hand-fall yaw interpolation](drop-heading.md#hand-fall-interpolation-hashsave609) is built at hash609, update-phase placement remains |
| sounds | `0xC4` at release, `0xF6` at contact | both requested by `HandSystem` |
| Temple floor slot | a turn longer | one turn everywhere. Not built |
| flyer | two even steps | the same fall as a walker. Not built |

## Unknown

- What animation `+0x4C` bit 0 does.
- What ours' "odd arc" on a non-Imp was (Q916). DK2's own motion is the fall, the turn toward 0 and
  `-Fallback`; nobody identified the arc the owner saw, and the later hand-fall interpolation fix does not identify that earlier report.
- The fall over a Temple slot and a flyer's descent have no capture.
