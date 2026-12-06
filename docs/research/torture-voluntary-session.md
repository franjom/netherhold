---
systems: [creatures, rooms]
---
# A Mistress on a torture device by her own choice

- `DKII.EXE` v1.70 (GOG), read with Ghidra on 2026-11-18. Confidence **STRONGLY INFERRED** (binary only)
  unless a line says otherwise.
- Related: `state-category-hooks.md` section 3.3, `creature-needs-routine.md`, `refused-states.md` section 7.
- Records: functions/00483B90.md, 00484110.md, 00484590.md, 0047B590.md, 0047B4A0.md, 00478D00.md,
  00477C20.md, 00476FC0.md.

## Question

The owner says a Mistress dropped on a device by the hand cannot get up, while one who walked onto it herself
gets up once she has had enough and goes to eat. Is there a duration, a need or mood test, or a re-choice of
job that ends a voluntary session?

## What the binary has

1. **No timer.** The category 15 update hook (`0x0047B590`) adds a duration per act. For a creature in its own
   keeper's chamber, once the duration passes the level-scaled threshold it is zeroed and the hook returns 1;
   the state is untouched. The word (`+0x4F6`) is read only by that hook and by the debug dump (`0x0049150F`),
   and written by the hook, the constructor (`0x00487913`), the hand-drop landing (`0x0046F04D`) and the room
   drop (`0x004E8FBD`). The threshold matters only for an enemy (death roll or conversion).
2. **131 and 130 test no need, mood, duration or voluntary flag.** 131 (`0x00484590`) goes to 136 when its cell
   stops being a Torture Chamber cell or the device finder (`0x004F2180`) does not answer 1; it returns 0 (idle)
   for a device that is neither wheel nor chair; and it has a death arm: on a floor-slot chair, for a creature
   without CanBeElectrocuted (definition `+0x686` bit `0x80000`), it calls the creature's vtable slot `+0x20`
   (`0x004B2AD0`, zeroes health) and returns 0 (`0x00484840` to `0x0048487C`). 130 (`0x00484110`) has the same
   arm (`0x004844CD`, `0x00484519`). The finder reads no creature flag, so a torturer's 127 can walk to a chair
   its creature cannot take (PLAUSIBLE, a suspected original defect; not searched further).
3. **Needs are refused.** Hunger, sleep and pay (`0x00477C20`) need the current category's bit in the target
   category's mask (`0x800A3C3B`); category 15 has none. The busy test (`0x00477B40`) also refuses group 1,
   and 130 to 133 are group 1.
4. **Need anger and the mood choosers are skipped.** 130 to 133 carry state flag bit 1 (table-fill stores
   `0x0047DE49`, `0x0047DF6E`, `0x0047DF94`, `0x0047DFB1`). The need-anger routine (`0x00478D00`, at
   `0x00478D0C`) and the dispatcher's mood prelude (`0x00477169`) both return early on it, so a strapped
   creature gains no hunger, lair or pay anger and is offered no unhappy or angry job. 127 to 129 carry no
   such bit and can be taken by the common routines.
5. **The voluntary flag (`+0x3EA` bit 14)** is set only at `0x00483E65`, after the device walk is accepted, and
   cleared only by the leave hook (`0x0047B4A0`, test `0x0047B52D`). Tests: attackability (`0x0045A91C`) and
   the fight-look-up gate (`0x0045A747`): on a device state a voluntary torturee may be attacked and may look
   for a fight, a hand-dropped one may not. The Call to Arms recruit (`0x004BDDA0`) at `0x004BDED7` refuses a
   creature with the flag clear when its state is 193, its resolved category 22 or 26, or `+0x3CB` is non-zero;
   at `0x004BDEFC` and in the Heart responder (`0x004D99D2`) the flag only decides whether the kick to 135 is
   tried first, the flag-clear path reaching the same continuation. Whether SetState 0xBE (190), 0x87 (135)
   or the Heart's 254 succeed from 130 to 133 was not checked. The debug dump prints the flag (`0x00490A4F`).
6. **A hand drop** enters 130 through state 76 (`0x0046F044`) or 77 (`0x0046F2A3`) and reaches the same 131; the
   only difference is the clear flag.

So: no "had enough" exit was found. A strapped Mistress is moved only from outside (combat, a Call to Arms,
the Heart, the hand, the room being freed or rebuilt, the chair arm). The owner's observation has no source in
the binary paths read here.

## Ours

`TortureSystem.Act` and `TorturerStep.Choose` agree with items 1 and 5. **Gap:** `CreatureAngerRules.PerSecond`
and `CreatureAngerSystem.Update` skip need anger and the angry chooser only for `PrisonRules.IsImprisoned`, never
for the state flag, so a self-strapped Mistress is charged hunger anger and rebels (Level 6a run, creature 17:
strapped at tick 1483, rebels at 3043). The 1232 in the log is the threshold; reaching it did nothing, as in
DK2. Ours has no chair death arm (item 2).

## Open

What the owner saw. The binary paths read give no exit for hunger; ask whether a Call to Arms, an enemy or a
lost device was involved.
