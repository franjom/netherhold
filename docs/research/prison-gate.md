---
systems: [rooms, creatures]
---
# An imp takes a prisoner in through the Prison's gate

| | |
|---|---|
| Source(s) | `DKII.EXE` v1.70: state 43 `0x00467DD0`, state 44 `0x00468010`, state 46 `0x004683F0`, the casualty chooser `0x0046E610`, the door-opening arm `0x004E2940`, the entry point `0x004E3290`, the step cost `0x004C8BD0` (read 2026-11-05). Owner report, Level 6a, 2026-11-05 |
| Implementation | `ImpTaskSystem.Carrying` (`AtThePrisonGate`, `LeaveByTheDoor`, `UpdateLeavingThePrison`, `RouteTo`), `PrisonRules.GateTileIn`, `MoveOptions.PrisonDelivery`/`PrisonLeaving`. ADR-0681 |
| Tests | `PrisonGateTests`, `PrisonTests` (the 43/44/46 and refusal traces) |
| Confidence | **STRONGLY INFERRED**: every rule below is read in the binary, except that "cell floor = nav bit 2" rests on `0x004EFDE0`'s record (**HYPOTHESIS**). The body lands on the door tile when the Prison fills during the carry: STRONGLY INFERRED from `0x0048B500` (§4); a capture is still wanted (Q754) |

## 1. The rule

A Prison's cell floor is navigation bit 2 (`0x004EFDE0`, structure-blocks.md). The step cost
`0x004C8BD0` returns 0 for a step between a tile with the bit and one without unless the walk's option
word has bit 2. The imp's prisoner walks have it: `0xE4` (state 43's step into the cell) and `0xEC` (state
44's walk out, and 47/48). `0xE0` and `0xE8` stop at the cell's edge. So the cell is entered and left only by
these walks and by the `0x6C` walks of a released prisoner (121) and a raised creature (124), which start and end at the door tile (the cell-floor bit is still this page's HYPOTHESIS). The owner's "doors only let prisoners
through one way" is this.

## 2. The imp's route

1. **Pick-up (state 42, `0x0046E610`).** For an enemy it picks the nearest Prison with space
   (`0x004C6610`) and walks to the room's **entry point** `0x004E3290`: the centre of the door tile
   (`DoorTileX/Y`, `+0x51/+0x55`; the tile north of the first floor tile, jail-break.md §1), option `0xE0`,
   resuming 43. If that point's X is below one tile (`TEST [point.X],0xFFFFF000; JZ` at `0x0046E786`: door
   tile column 0, or the zeroed door tile of a Prison with no door) the pick-up is refused and the handler
   returns 0.
2. **State 43 (`0x00467DD0`).** On a Prison tile whose door is activated (`+0x59`) and which has room: if the
   imp is **on the door tile**, walk to the centre of the tile **south** of it, option `0xE4`, resuming 44,
   and clear the imp's two fight bits. If it is on another Prison tile, open the door
   (`0x004E2940`, an Imp of the owner in 43 on the door tile) and walk to the door tile again (`0xE0`, 43).
   Anywhere else, or a Prison without room: the nearest other Prison with space, to its door tile (`0xE0`,
   43); with none, `Creature_DropDraggedThing` and the handler returns 0.
3. **State 44 (`0x00468010`).** On the cell tile it admits the body (exit 1), then walks to the door tile with
   `0xEC`, resuming 46. Its other exits only happen when the Prison changed in the one step between 43's test
   and 44's.
4. **State 46 (`0x004683F0`).** Sets the imp's two fight bits back and sets 10. It runs on arrival at the door
   tile, so the imp is out of the cell when it does.

## 3. Ours

Before ADR-0681 the carry's destination was a free cell tile, routed with `0xE4` from wherever the imp
stood, so it crossed the cell's edge from any rim tile; and state 46's walk was elided, leaving the imp on a
cell tile that no ordinary walk can leave.

Now `PrisonRules.GateTileIn` names the door tile of the Prison `0x004C6610` picks (room position nearest the
body, reached with option 0 from 43 and 44, `0x80` at the pick-up; Q977), `RouteTo` walks it with `0xE0`, and
`AtThePrisonGate` runs 43's arrival test, with its non-door arm and `0x004E2940`. Admission opens the door
(`0x004E29E0`) and walks back to it with `0xEC` (Q975).

- A Prison that fills before the imp reaches the door sends it on to another, else the body is put down **on
  the door tile** and the imp goes idle (43's branch). Before, it was put down on a random rim tile (state
  47's room point), which is 44's exit 3 and is reached now only if the Prison fills during the one step in.
- Still elided: 44's exits 2 to 4 and 47/48's walks (the imp stays in the cell on those races) and the door
  object's own states (ADR-0834).
- **Declared deviation.** Native refuses the pick-up for a Prison with no door tile (§2, `0x0046E786`). Ours falls
  back to the free cell tile, so the imp carries the body to a Prison DK2 would not use (a cell on the map's top row).

## 4. Open: Q754

The binary says a Prison full at the door leaves the body on the door tile: `0x0048B500` copies the imp's position
into the body through `0x004B5560`, and the imp is on the door tile. The earlier reading (room point on
the rim) came from 44's exit 3 alone. Both are "on the rim". **Record:** Level 6a, a 3x3 or 5x5 Prison with
one place free, an imp carrying a captive; fill the last place by hand drop while the imp is a few tiles
from the door. Look at which tile the body lies on: the door tile (north edge of the cell) or another rim tile.

## 5. The Door Bar as a hand target

Owner, in DK2 on Level 6b (2026-12-16): "pointer changed to index finger pointing and prison door beam was
highlighted ... when I did throw him he always landed inside prison", on two or three drops with the beam
lit. The study `l6b-owner-20261216-1949` (F:/DK2Evidence/studies/l6b-owner-20261216-1949--2026-12-16--001)
holds six drops of thing 431, all in tile (58,80); it does not say which had the bar lit.

Ours, since hash 630 (the Prison Door Bar, object 116, is drawn by the view as a decoration):
- The bar is a hover target: pick, red tint, hover text ([world-hover-text.md](world-hover-text.md)) and the
  finger pointer, with a creature held too.
- A left click on it toggles the Prison (`TogglePrisonCommand`, [00514280](functions/00514280.md)); the click
  never reached it before.
- A captive dropped with the bar lit lands in the cell tile south of the bar tile, at the point of it nearest the
  pointer. Any other drop goes to the tile under the pointer.

The redirect is **our deviation**, the owner's wish. DK2 has none (STRONGLY INFERRED): a creature's drop is posted at
the pointer's ground point whatever is lit ([0040DAB0](functions/0040DAB0.md), Q939), and the owner's six all had
that point in the cell. The click with a creature held is DK2's (owner, Q940). Nothing is pushed across the cell's edge
either: the physical pass's commit gate refuses it (Q938, [004B2030](functions/004B2030.md)).
