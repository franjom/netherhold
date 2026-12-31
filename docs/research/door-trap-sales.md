---
systems: [doors-traps]
---
# Door and trap sales (Q702)

Source: retail `DKII.EXE`, PyGhidra decompilation and instruction reads,
2026-11-14. STRONGLY INFERRED; no new native play experiment.

## Refund

Both sale paths use **variable 104**, `RoomSellValuePercentageOfCost`,
the byte at `0x006F28EA`. Variables 105 and 106 remain unused here.
The calculators multiply an unsigned definition cost by that byte and divide
by 100, truncating the nonnegative result. The sale callers keep the low
16 bits before passing the amount to the gold transaction.

| Sale | Calculator | Definition cost |
|---|---|---|
| Door `0x004C3670` | `0x004A77E0` | unsigned word `+0x8F` |
| Trap `0x004C3A20` | `0x004AABB0` | unsigned word `+0x92` |

With the shipped rate 50, the refund is half the cost, rounded down.
Neither health nor remaining ammunition enters this calculation. The
construction flag controls manufacture-queue and blueprint cleanup, not
the amount; the already-read cleanup is Q668.

The refund goes through `Player_ChangeGold` at the sold thing's tile,
with flag 0. Its storage/overflow behaviour remains defined by that routine
and [the existing gold transaction research](computer-keeper-messages.md#the-gold-carrier-and-gold-paid-in).

## Click versus drag

`Hand_Click` (`0x004075E0`), sell mode 4, tests a door belonging to the
player first, then a trap. A match posts a command for that single tile:
door action `0x33`, trap action `0x35`. The handlers `0x00513240` and
`0x005132A0` unpack the tile and player and call the respective sale.

Only when neither predicate matches does this press initialise a room-sale
drag. Its release posts action `0x31`; the existing room wave sells room
tiles, not doors or traps encountered along the rectangle. Thus a sale
started on a door or trap is a single-thing sale, not a combined drag.

World slots `+0x23C`/`+0x248` forward through `0x005093A0`/`0x00509410`
to `0x00450F30`/`0x00451080`, which test the tile chain for class 4/3 and
the supplied owner. The sale routines repeat the owner/class lookup, so
the command does not bypass ownership merely by supplying coordinates.

## Scope

Built at version 674: `ThingSaleRules`, `ThingSaleSystem`, the press in `PlayerInput`, the cursor in
`PlacementCursor.Sell`. No native play observation.

## The sale's steps

The only refusal is "no door or trap of that owner on the tile": health, lock and construction are not asked.

1. Door: for an unbuilt one, its order and blueprint go (below). Then the refund floats at the thing (`0x0050FB70`)
   and is paid. A Secret Door loses its marker and its tile's navigation byte becomes floor at once
   (`0x004C37E9`, `0x004C37F2`), while the door itself stays shut.
2. Trap: sound `0xF4`, the refund, then the order and blueprint of an unbuilt one.
3. Both: health becomes 0 (slot `+0x20`, `0x004B2AD0`), so the thing dies in its own update and goes that turn. A
   built one asks its death effect, as a destroyed one does.

An unbuilt thing's sale takes the FIRST order of its type off the ring (`0x005069E0`), not one tied to it. The
manufacture points go only when that order was the one being made.

The hover looks for the trap before the door (`0x0040B727`-`0x0040B77B`), the press for the door first. On
a tile with both, the price shown would be the trap's and the thing sold the door; whether a tile can hold both was not checked.

## Suspected DK2 defects, built as they are

- DK2-250: two presses in one turn pay twice: the sale does not ask whether the thing is already at health 0.
- DK2-251: an Imp that arrives with the crate in the turn of the sale finishes the thing and uses the crate up; it then dies.
- DK2-252: a full ring of 128 orders reads as empty to the removal, so the order stays.

## A thing at health 0 is still struck

Until the turn's removal pass, shots (`0x004B585C`), blows (`0x00498ED5`, a slot that always says yes) and boulders
(`0x004A0ACE`) go on striking a built one that was sold or killed; a shot asks also that a door is shut. The blows are
paid and counted nowhere. Two oddities follow, built as they are: a boulder still sets off a trap already
refunded, which takes its mana (DK2-253, `0x004A7D90`), and a thing already below 0 when it is struck gives the boulder strength back
(`0x004A0C1D`, `0x004A0DDB`; the door's arm `0x004A0A30`).
