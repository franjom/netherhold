---
systems: [doors-traps]
---
# Doors and traps: authored projection and runtime construction

This note is the canonical evidence for placed doors and traps. Addresses refer
to DKII.EXE v1.70. Binary findings are **STRONGLY INFERRED**; only corpus facts
read from shipped data are **STRONGLY INFERRED**.

## Result

The THINGS loaders use one door flag as an initial lock request, another as an
initial construction marker, and the trap field named `NumberOfShots` only as a
Boolean initial-construction marker. The runtime later maintains construction,
open, lock, disarm, recharge and firing state independently of the authored
records. Construction, door opening and navigation costs are built. Physical
door contact and damage are researched and built in [door-blocking.md](door-blocking.md);
trap activation and its implementation limits are in [traps.md](traps.md).

## Shipped records

`PlacedThingsOnRealDataTests` walks every shipped THINGS file and compares each
projected state with its source.

| record | authored fields retained | corpus finding | confidence |
|---|---|---|---|
| door | `X`, `Y`, `Unknown_0008`, `TriggerId`, `DoorId`, `PlayerId`, `Flags`, three bytes at `Unknown_0011` | 940 records; every `TriggerId` is zero; 3 have flag bit 1 set | **STRONGLY INFERRED from shipped data** |
| trap | `X`, `Y`, `Unknown_0008`, `NumberOfShots`, `TrapId`, `PlayerId`, `Unknown_000F` | 959 records; none has `NumberOfShots == 0` | **STRONGLY INFERRED from shipped data** |

The records occur on 48 of the 66 levels with THINGS files. Their file order and
all authored bytes remain hashed and snapshotted as decided by ADR-0106. The
runtime construction predicate is derived state and is also hashed and saved.

## Class boundaries and persistence

RTTI confines the primary door and trap vtables to `0x0066D6EC` and
`0x0066D754`. This was used to audit each field within its class rather than
assigning meaning from unrelated things that share an offset.

Door save at `0x004A54D0` writes the common thing state and the contiguous door
range `+0x101..+0x11D`; load at `0x004A5560` restores it and refreshes derived
presentation. Trap save at `0x004A7BD0` and load at `0x004A7C60` likewise retain
`+0xFF..+0x11E`. Construction, door open/lock state, trap recharge and the other
runtime counters in those ranges therefore survive a DK2 save.

## Door loader and fields

The authored loader at `0x00520F40` copies X, Y, type and owner. It interprets
exactly two bits of `DoorThing.Flags`:

- bit 1 seeds runtime `+0x109`; nonzero means **UnderConstruction**;
- bit 0 requests lock mode 3 through the door lock transition.

No higher flag bit is read by this loader. The authored `Unknown_0008` and the
three distinct bytes at `Unknown_0011` are included in the raw-record checksum,
but are not copied into the door instance or its saved runtime range. Their
meaning remains **UNKNOWN**; the established narrower result is that DK2's
runtime door does not preserve them.

Door initialization at `0x004A5070` starts `+0x109` nonzero and clears the open,
lock and lock-pick timer fields. The loader then applies the authored flags.
The placement-completion path at `0x00467460` clears `+0x109` through the same
setter used by the loader. The setter refreshes both navigation and visual
state. Together with the debug-state labels in the binary, these accesses make
**UnderConstruction** STRONGLY INFERRED rather than a name inferred merely from
condition 27's zero/nonzero partition.

## Door runtime behavior

The ordinary update at `0x004A55F0` separates construction from completed-door
behavior. While construction is nonzero it refreshes the construction
presentation and bypasses the normal open/close work. Barricades return before
the opening decision, including its picked-lock arm. An ordinary completed door's
**open** state (`+0x10D`) is recomputed every update, in this order
(`0x004A5D52`): a **running lock-pick timer** (`+0x115`) forces it open ahead
of everything; failing that **lock mode 3** (`+0x111`) shuts it and shoves its tile's creatures
along the passage ([door-push.md](door-push.md) section 5); otherwise it
is open while an **eligible** creature stands on one of three tiles: the door's
own, and the two beside it along stored orientation (`+0x119`): zero selects
`(x−1, y)` and `(x+1, y)`, otherwise `(x, y−1)` and `(x, y+1)`. The world
predicate `+0x208` checks supporting walls; it does not reorient these probes
(`0x004A5A4B`–`0x004A5B02`). The three chains are
walked in turn and the first eligible creature ends the search. The held-creature
exclusion is built (Q1814); see [the function record](functions/004A55F0.md). Eligible:
allied with the owner (`0x004BF3D0`), not the neutral player (`[0x006F2548]`),
not `CreatureDying` (creature flag `+0x3E6` bit 21, named by the debug dumper),
and by lock mode — 0 any, 1 no worker (definition flag bit 0), 2 workers only.

A second arm (`0x004A6186`–`0x004A6469`) is the **Magic Door's shot**. It runs only when the
door definition's trap id `+0xB0` is nonzero (file byte `0x227`, loader `0x004A778B`; shipped, only
the Magic Door, door 4, names one: trap 12) and the game turn has reached the door's `+0x105`
stamp (the turn it may fire again). It is a 5x5 enemy scan. Over offsets −2..+2 on both axes
around the door's tile, rows outer, a tile that passes the world predicate `+0x1FC` and has a line
of sight (`0x004512F0`, solid tiles only) from the door's position to the tile centre is
searched by `0x00453A50` ([record](functions/00453A50.md)) for its first creature that is not the
door owner's, not neutral and not `CreatureDying`; it must also be attackable (`+0x3EA` bit
`0x40`) or the tile fails. The first hit ends the scan and sets the found flag. An open door
(`+0x10D`) holds fire. Short of the trap's mana (`0x004C1740`; trap 12: 500), the trap's no-mana
effect (trap `+0xB7`, file `0x1F4`; trap 12: 315) plays at the door on every such turn and the
door does not reload. Otherwise the trap's shot (`+0xBB`; trap 12: shot 57) is fired from the
door's floor plus `0x800` at the creature (at mid-height when the shot definition's flags have
`0x20`), the trap's data words attached, sound `0xEB` asked in the trap's category (none ships);
then the mana is paid (clamped at zero), `+0x10F2` credited and `+0x105` set to the turn plus
the trap's recharge `+0x74` (trap 12: 8 s). Mana is paid and the door reloaded even if the shot
was not created. Built as `MagicDoorRules`, run in `DoorHealthSystem`'s walk of the doors after
the shots and traps (hash/save 590). The door's height `+0x22` is taken as its floor: HYPOTHESIS
(both creators pass z 0; the placement raise `0x004B5020` is not re-read for doors). The shot's
source id `+0x145` (the door) is not modelled. Open: whether a hero's (Good) Magic Door fires,
since the mana test has no Good exemption as a trap's has (Q920), and a keeper's Magic Door
shooting an allied keeper's creatures, since the enemy test is owner-only (Q921).

**The read lock writers use modes 0 and 3.** Direct callers of transition
`0x004A6800` include the loader (`0x00521130`, mode 3 from authored flag bit 0), the
player's lock command handler, and an effect handler `0x00474F80` registered
in a descriptor table at `0x0047F972` that, over the four neighbours of an
entity's tile, destroys traps, unlocks the entity owner's locked doors (mode 0)
and hands foreign doors to `0x004A6DF0`. It is the walk state of the campaign
finale (creature state 234, `0x00474F80`; it visits its own tile and the four
orthogonal neighbours; see [campaign-win-sequence.md](campaign-win-sequence.md) §3).

**The lock command** `0x00513800` reads a thing id from the packet and refuses
unless the thing is live in `[0x006ED540]`, its class dword `+0x12` is 4, and its
owner `+0x28` equals the issuing player. It takes **no mode**: `0x0051382D`
computes `3` from a zero lock mode and `0` from any other, so the command is a
toggle; this path does not request modes 1 or 2. It is game action 93 (`game-actions.md` §2.1;
the owner's Level 5 recording, 2026-11-01).

**The lock-pick timer.** `+0x115` is a plain tick countdown: the update
decrements it by one (`0x004A56A1`) above both the construction bypass and the
open decision, and a nonzero value sets the open accumulator without looking at
anything else. The read writer is `0x004A6DF0`, four instructions that store
`[0x006F28D3] * [0x006F2590]` — a duration times the tick rate, the shape every
timer here has. The duration is `DoorPickedTimeSeconds` (variable 93, see
[balance-variables-in-the-binary.md](balance-variables-in-the-binary.md)); the
effect handler above calls it.

**Definition flags.** Record offset `0x228` is the flags byte, runtime
`def+0x8B` (the offset delta is STRONGLY INFERRED from the bits' owners): the
Secret Door alone carries bit 5, Barricade and Hero Barricade bit 6, Hero
Barricade and Hero Portcullis bit 7. `DoorFlags` names them.

**Alliances.** `player+0x1AE` is **eight bytes**, one per player, indexed by
the player's compact number at `+0x10FC` — `+0x1B6` is the next array, which is
what bounds it. The predicate `0x004BF3D0(otherPlayerId)` returns 1 when the id
is the player's own (`player+4`) and otherwise the byte; `0x004BF390` beside it
is its negation, an is-enemy test. Both handlers write **both** players' arrays
(`0x00513FF0` make, action 123; `0x00513F60` break, action 122), so a one-sided
alliance is unreachable. `0x0051DCEB` writes it from a table too, STRONGLY
INFERRED to be trigger action 18's `Available`. `+0x1B6` is the **offer** array:
action 118 (`0x00513EE0`) sets or clears the issuer's offer to the target, and
make clears both offers. Consent is enforced only by the HUD (`0x00425B50`
sends 123 only while the target's offer to the local player stands); make
itself reads no offer, so a client sending 123 directly forces an alliance.
Breaking needs no consent.

**Navigation.** The writer `0x004A66F0` sets the tile's byte to
`owner << 4 | 4 if lock mode ≠ 0 or definition bit 6 (a barricade) | 2 if the
tile's flag bit 0` and, when told the door is open or under construction,
writes plain floor instead; an open door is floor for everyone. The lock
transition `0x004A6800` stores the mode and toggles bit 2 in place. How the
cost function reads the byte is navigation-mesh-and-search.md §4.

Built (ADR-0158 and ADR-0159; `DoorSystem`, `AllianceSystem`, `WorldSteering`,
`MeshRouter.TransitionCost`): open state and its order, the three tiles, lock
mode from the authored flag and from the owner's toggling command, the
alliance array and its symmetric writes, the lock-pick countdown, the byte with
the barricade arm, and the cost arms. ADR-0250 corrects the opening bypass and
stored-orientation probes. Unbuilt: the effect handler that starts a
picked lock — no ability dispatches one here — and trigger action 18.

## Trap loader and fields

Trap initialization at `0x004A7940` sets runtime `+0x10C` bit 5 (`0x20`) and
clears the firing timers and counters. The authored loader at `0x00520E50`
copies X, Y, type and owner, then tests the byte currently parsed as
`NumberOfShots`:

- zero leaves the construction bit set and creates construction work;
- nonzero clears the bit through `0x004A96D0`, producing a completed trap.

The loader never copies the byte as a count. Firing and updates do not read it,
and no firing path decrements it. `NumberOfShots` is therefore a misleading
parser name: in this record it is a Boolean initial-construction marker,
STRONGLY INFERRED. It remains verbatim in `TrapState` for source compatibility.

`TrapThing.Unknown_0008` and `Unknown_000F` participate in the raw-record
checksum but are not copied into the runtime instance or its save range. Their
meanings remain **UNKNOWN**; DK2's runtime trap does not preserve them.

## Trap runtime behavior

The construction finisher at `0x004A96D0` clears only bit `0x20` and refreshes
the trap. This full loader-to-completion trace supports the existing
**UnderConstruction** interpretation from Q281.

Readiness, target selectors, field mapping, timing, mana, disarm execution,
reveal and shot coverage are now in [traps.md](traps.md). That note owns both
the evidence and the remaining integration reads. ADR-0251 builds the parsed
fields and stateless activation arithmetic; automatic firing stays disabled.

## Trigger conditions 27 and 28

The player-condition arms at `0x004C80CE` and `0x004C8240` have parallel count
modes:

- flag bit 3 counts owned instances under construction;
- otherwise flag bit 4 counts owned completed instances;
- otherwise `TargetId == 0` counts all owned instances and a nonzero id filters
  by definition id.

Type 28 has one additional rule: asking for a trap whose definition emits shot
26 also counts owned live object type 74. These are the Boulder projectile and
Boulder object ids established independently by shipped definitions.

`Comparison == 0` asks the keeper's separate availability table rather than
world state. It remains declined. All ten shipped type-27/28 records use a
nonzero comparison, so no shipped record needs the unread availability mode.

## Confidence and remaining work

| claim | confidence |
|---|---|
| Record counts, all-zero door trigger ids, 3 unfinished doors and 0 unfinished traps | **STRONGLY INFERRED from shipped data** |
| Loader transforms, saved ranges and runtime state transitions above | **STRONGLY INFERRED from DKII.EXE v1.70** |
| Door open eligibility and its order, the three tiles, the toggling lock command, the alliance array and the lock-pick countdown | **STRONGLY INFERRED from DKII.EXE v1.70** |
| The lock-pick duration is `DoorPickedTimeSeconds`; the effect handler `0x00474F80` is the finale walk state 234 | **STRONGLY INFERRED against DKII.EXE v1.70** (reviewer) |
| Trap runtime and door contact | See [traps.md](traps.md) and [door-blocking.md](door-blocking.md) |
| Any semantic meaning for either `Unknown_0008`, door trailing bytes or trap `Unknown_000F` | **UNKNOWN** |

Every shipped trap fires (ADR-0321, ADR-0331, ADR-0333, ADR-0337; `traps.md`), with its upkeep
(ADR-0326), the reveal (ADR-0338) and scan D (ADR-0340); disarming is deferred (ADR-0329, Q455). Q450 lists what is
left, with owner observations Q451, Q452 and Q513.
A field absent from the runtime licenses
only that result; it does not show that a corresponding behavior is absent.

## Owner-change reachability (rows 32–33 audit)

STRONGLY INFERRED from DKII.EXE v1.70. `SlotCallCtx.py 24 10` finds
149 indirect calls through offset `+0x24` across the disassembled image.
The thing-owner calls are listed below; the other receivers are sound, UI,
world/action or rendering interfaces. `CallScanAll.py` finds no direct call or
jump to `0x004A67C0` or `0x004A96A0`, and their only absolute references are
vtable entries `0x0066D710` and `0x0066D778` respectively.

| caller entry | ownership call site(s) | receiver |
|---|---|---|
| `0x00473920` | `0x0047396B` | state controller's creature |
| `0x004750B0` | `0x004750E9` | state controller's creature |
| `0x004790A0` | `0x004791BC` | neutral controller's creature, not the thing sighted |
| `0x0049EF90` | `0x0049F312`, `0x0049F332` | merging gold object or falling gold object |
| `0x0049F810` | `0x0049F868` | object process receiver, crate definition flag `0x10` |
| `0x004ADE10` | `0x004ADFC1` | newly created gold object |
| `0x004AEE50` | `0x004AEE93` | live target, explicitly class 0 |
| `0x004BC710` | `0x004BC7B1`, `0x004BC87A`, `0x004BC9DD` | creature on Lair; Chicken on Hatchery; gold |
| `0x004DD3B0` | `0x004DD3DD` | Graveyard corpse list, room `+0x10` |
| `0x004DD6D0` | `0x004DD740` | same corpse list |
| `0x004DD750` | `0x004DD7D7` | explicitly class 6 |
| `0x004DEB70` | `0x004DEBFD` | explicitly class 2, object type 9 |
| `0x004E12A0` | `0x004E12C7`, `0x004E1544` | Library book/Special object argument |
| `0x004E1590` | `0x004E15C6` | Library stored object argument |
| `0x004E5650` | `0x004E582C` | auto-placed object list, room `+0x0E` |
| `0x004E6490` | `0x004E650A` | corpse argument |
| `0x004E66A0` | `0x004E66EF` | corpse argument on load |
| `0x004F2800` | `0x004F2835` | tortured creature argument |
| `0x004F5240` | `0x004F539C` | freshly created crate object |
| `0x004F5530` | `0x004F5563` | stored object list, room `+0x0C` |
| `0x004F57F0` | `0x004F5834` | crate object argument |
| `0x004F5860` | `0x004F587A` | crate object argument |
| `0x004F58A0` | `0x004F5909` | stored crate list |
| `0x004F5940` | `0x004F59A9` | stored crate list |
| `0x004F59E0` | `0x004F5AB9` | tile-chain member, explicitly class 2 and crate flag `0x10` |
| `0x00514590` | `0x0051460B` | possessed creature's hypnotised creature |
| `0x005163C0` | `0x005165D2`, `0x0051663C` | hypnotised creature |

Room transfer's other `+0x24` call (`0x004E570C`) is sound. Its auto-object
collector `0x004E59B0` explicitly admits class 2 only. Workshop callbacks
handle crate objects, not built class-3 doors or class-4 traps. The apparently
generic `0x00513860` is a world action wrapper (between QuickSave and load
handlers); its receiver is the world, not a thing.

The Heart handover (`0x004DA560`, then `0x004DA4E0`) and later defeat
(`0x004DAA10`) use room transfer and terrain/owner setters. Neither
`0x004559D0` nor `0x0044FC40` invokes a thing's ownership virtual. Thus these
paths, including room conversion and tile claim, change the floor owner but
never re-own a door or trap. Their updates instead kill them on owner mismatch:
`0x004A55F0` for doors, `0x004A84E0` for traps; see
[door blocking](door-blocking.md#6-health-recovery-and-the-two-kills) and
[trap update](traps.md#3-the-update-0x004a84e0-in-its-order).

Row 33 remains READ: no shipped caller reaches either ownership override.
The door override clears nav, unlinks/relinks owner lists, then writes nav
for a built door regardless of its open state. The trap twin releases old
upkeep, unlinks/relinks, then registers new upkeep; it does not write nav.
Ours already keeps structure ownership across a Heart handover, pinned by
`HeartDungeonTransferTests.HandoverChangesTheFloorOwnerWithoutReowningDoorsOrTraps`.
