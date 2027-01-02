---
systems: [creatures]
---
# The last category 0 states: room returns, the research cheer, and the unreached

- `DKII.EXE` v1.70 (GOG), read with Ghidra 12.1.4 on 2026-10-07 by three read-only passes, each
  with a call scan (`SetState` `0x00476D30`, `Creature_KickToState` `0x0048AD30`, `0x00491830`, the
  walks `0x00471890`/`0x00471A70`), the shared push-and-jump tails, the register arguments traced by
  hand, a raw scan of `.text` for every immediate equal to the id, the `+0xDF` stores
  (`travel-states.md` §2.4) and the room table's `+0x19`/`+0x1D` (`portals-room-handler-table.md`).
- **Built:** ADR-0402 (60, 62, 70, 154). **Unreachable:** 0, 2, 61, 72, 73, 74, 207, 208, 212, 213,
  215, 245, 258, 262, and the thirteen of §8. **Built last:** 158 (section 3).
- The dispatcher skips the handler of state 0 (`0x00477282`) and sets 1 when a handler returns 0
  (`0x004772B4`–`0x004772B7`).

## 1. 62, 70 and 154: back into a Library, Workshop or Casino that changed — STRONGLY INFERRED

Siblings of the Temple's 107 (`temple-states.md` §7), the Training Room's 113 and the Prison's 126
(`refused-states.md` §4, §5). Each kicks every place-holder of the room (head `+0x0A`, next `+0x238`)
from the room type's slots:

| state | handler | slots `+0x05` freed / `+0x09` tiles changed / `+0x0D` owner changed | back to |
|---|---|---|---|
| 62 | `0x00476320` | `0x004E17E0` (`0x004E17FA`) / `0x004E10D0` (`0x004E111B`, also slot `+0x11` after a load) / `0x004E1830` (`0x004E184A`) | 53 on its own keeper's Library |
| 70 | `0x00470C10` | `0x004F58A0` (`0x004F58D2`) / `0x004F5530` (`0x004F55CA`) / `0x004F5940` (`0x004F5972`) | 63 on its own keeper's Workshop |
| 154 | `0x00456FB0` | `0x004D7100` (`0x004D7120`) / `0x004D70D0` (`0x004D70ED`, slots `+0x09` and `+0x0D`) | 145 on its own keeper's Casino |

Each handler: at `Age` 1 or less, 1; then on a tile of its own keeper's room of the type
(`0x004539B0`), `SetState(back)` and 1; anywhere else 0, idle. 62 and 70 also end a running action
every turn first (`0x00496D00`, `0x00496D20`); 154 does not. The Workshop's kick loops end the
holder's action before the kick, the Library's do not; the Library's re-home books (`0x004E1590`, built for the tile that left:
`ResearchTreeRules.ReleaseShelvedOn`) and the Workshop's crates (`0x004F5630`); the Casino's freed slot releases its effect. All three are
also kicked by `Room_NeighbourTerrainChanged` `0x004E44E0` (jump table `0x004E4560`: Library pushes
`0x3E` at `0x004E4523`, Workshop `0x46` at `0x004E452B`, Casino `0x9A` at `0x004E453D`, to the shared
kick at `0x004E4544`).

**Ours.** Live Library neighbour notifications apply the [immediate kick](library-neighbour-kick.md)
during the terrain change (ADR-0710). Other room types and detached calls keep
the deferred mark adapter. Rebuild/owner stamps and a freed held tile are
still checked at the holder's next turn (ADR-0406, Q575). The handlers are `RoomEvictRules.BackIn` from `ResearchStep`, `WorkshopStep` and
`CasinoStep`. The Library's load slot `+0x11` kicks its readers after a load (`RoomLists.AfterRestore`), and its
books are shelved again with every change (`ResearchTreeRules.Reshelve`, version 708). The neighbour trigger is the common one in play: a wall dug, reinforced or
claimed beside the room. A jackpot winner leaves the Drink job (ADR-0396), so ours does not evict
it; DK2's kick reaches every place-holder in the room's list.

**`0x004E44E0` whole (2026-10-08).** `Tile_SetTerrain` calls it at `0x00450214` for each N/E/S/W
neighbour (`0x006BC350`) that is a room tile, on every call. Skipped under the LoadingLevel bit
(world `+0x7239` & `0x40`), and for a room whose definition lacks `SpecialWalls` (`+0x43E` bit 0, bit 8
of the flags word at `+0x43D`). Arms: Library 62, Training Room 113, Workshop 70, Torture Chamber 136
after a stop, Casino 154; the Prison has the flag and no arm. **One holder a call**: the loop steps
through the kicked creature's own next link, which the kick's release (`0x004E5E00`) has zeroed, so
it kicks the list's head, the latest claimant, and ends; the slot handlers re-read the head and reach
everyone. Six trainees and one wall dug beside the room: one goes to 113. The room-type table `0x006A1E9F` (41 bytes a type) gives the Torture
Chamber `0x004F1FB0` at `+0x05` and `+0x0D` (end the action, stop, 136) and `0x004F1F10` at `+0x09`
(136 first, then its device count). The load slot `+0x11` is the Library's `0x004E10D0`; the
Lair's and Workshop's are the bare `RET` at `0x00401200`, every other type's null.

## 2. 60 and 61: the research cheer — STRONGLY INFERRED

**Entry.** `0x004E0870`, called only by the research adder `0x004C2DC0` at `0x004C2FC2` when an item
is done: once `0x004E1AC0` finds a shelf in the chosen Library, every place-holder of that Library is
kicked to 60 (`0x004E08B0`), then the item is granted by its kind (`0x004E0D70` rooms, `0x004E0BE0`
doors, `0x004E0A50` traps, `0x004E0F00` spells).

**60** (`0x004761F0`): at `Age` 1 a running action is ended. With art slot 8 absent (`0x00494860(8)`,
`+0xB` bit 0), 0. While an action runs, 1. Otherwise action 35 for `random(2) + 1` plays
(`0x004969D0`, simulation stream, line `0x1A5` at `0x00476248`); started, `SetState(1)`,
`SetState(61)` (`0x00476267`, `0x00476272`) and 0, so the dispatcher sets 1 in the same call.

**The tick it is kicked.** The dispatcher `0x00476FC0` adds 1 to the state's `Age` (`+0x1C`,
`0x00477022`-`0x00477029`) after the Suspend (`+0x44`) early return and before the handler call;
`SetState` zeroes `Age` at `0x00476F98` (and Suspend at `0x00476F9B`), and its failure return
(`0x00476FAD`) skips the zeroing. A place-holder the research sweep has not reached yet that tick
therefore runs 60 at `Age` 1 in its own update, in the tick the item is shelved. HYPOTHESIS: the
kicker's own dispatch re-reads its state after the hook (`0x0047727F`), so it runs 60 at `Age` 0 in
the same call. With an action running that returns 1 and draws nothing, which matches Level 5's
tick 2145; otherwise it would draw. A capture of a researcher kicked in 53 or 54 with no action
running would settle it.

**61** (`0x00476290`): while an action runs 1; with a research target (player `+0x213`)
`SetState(53)` and 1; otherwise 0. Its one entry is 60's, which leaves it in the same call (as 69,
`refused-states.md` §2): its handler never runs, and the cheering researcher is idle, playing action
35, and back to research only through the job choice.

Owner, 2026-10-07: in play the researchers cheer, wander off and pick a new job, research again if
it is available, which is this reading.

**Ours.** `ResearchStep.Cheer` in `ResearchTreeRules.Deliver`, before the item's grant, and 60's arm in
`ResearchStep`. A kicked place-holder not yet updated this tick (not in
`SimulationContext.CreaturesUpdatedThisTick`) has `StateEnteredTick` backdated by 1 (ADR-0803); the
kicker runs 60 at Age 0 (version 708: its points are credited at `0x0047B084`, after the count, and its dispatch
reads the state again at `0x0047727F`), where a running action is left alone. The leave from the Research category releases the place. The action's length is the
counted clip (`AnimationTimingRules.CountedHoldTicks`), HYPOTHESIS. Not read: whether state 1's handler
cuts action 35 short.

## 3. 158: the Saturday-night dance

**Entry.** `0x004C5780`, which the player tick `0x004B9740` calls at `0x004B9B36` while world
`+0x723A` bit 0 is set: every creature of the player not in a group-1 state and not already in 158 is
kicked to 1 and then to 158 (`0x004C57BC`, `0x004C57C8`).

**The flag.** Its one writer, `0x0050A850` (called by the world turn at `0x0050A788`), clears it every
turn and reads the host's local clock (`GetLocalTime` through `0x005B5D20` and `0x005B5CD0`): it sets
it on a Saturday from 00:58:00 to 00:59:59 (`0x0050A8D7`), and at 00:58:00 exactly posts message 98
to the local player (`0x0050A8CA`). It returns at once, leaving the flag as it is, when
`[0x0075AD4B]` is 3 (`0x0050A858`), which is multiplayer. Its readers are 158 (`0x004576EE`), the
player tick (`0x004B9B2D`) and the Dungeon Heart's room update `0x004D9A60` (`0x004D9F89`), which
with the flag set plays sound `0x316` and sets room `+0x3D` to 1, and with it clear stops
it and plays `0x33E` once.

**158** (`0x004576E0`): with the flag clear, 0. At `Age` 1 a running action is ended. Whenever no
action runs: action 57 with art slot 28, else action 35 with art slot 8, else 0.

**Ours.** Built (ADR-0860, Q571). `HostClockCommand` brings the host's clock in as a recorded command; `SaturdayDanceRules` holds the
flag, the kick, 158's handler and the Heart's part. The kick also takes the dying, who fall again each turn and never dance
([004C5780](functions/004C5780.md), DK2-283). The Heart's `0x316` and `0x33E` are the Casino's party music and its end, and a ruined
Heart plays them too ([004D9A60](functions/004D9A60.md)). Two limits: three creature types have neither clip and only idle
([004C5780](functions/004C5780.md)), and a save made in the dance keeps it in a watched run ([0050A850](functions/0050A850.md)).

## 4. 72, 73 and 74: a walk to the Heart to pray — unreachable, STRONGLY INFERRED

72 (`0x00459320`) walks to a tile diagonally two from the keeper's Heart centre, resuming 73
(`0x004593C7`); 73 (`0x004593E0`) turns to the Heart, then `SetState(1)` and `SetState(74)`
(`0x00459445`, `0x00459450`); 74 (`0x00459460`) plays action 27 and after a game second spawns the
Heart room's effect (`+0x421`). 73 and 74 are entered only from 72 and 73, and nothing enters 72 by
any channel.

## 5. 207 and 208: an eight-turn stun — unreachable, STRONGLY INFERRED

207 (`0x00480FB0`) restarts action 20 each turn (its only start in the binary) and after eight turns
`SetState(1)`; 208 (`0x00480FF0`) the same wait without the action. No push, store or table slot of
`0xCF` or `0xD0` is a state: each immediate is an effect, a sound, a count or UI. Their only live
trace is the transition table, which refuses 77 and 255 from them.

## 6. 0, 2, 212, 213, 215, 245: no entry — unreachable, STRONGLY INFERRED

| state | handler | what it would do |
|---|---|---|
| 0 | none | the constructor starts a creature in 1 (`0x00476B62`); the dispatcher skips 0 |
| 2 | `0x00477660` | idle's inner body until a deadline (`+0x7E`), without a wait for an action |
| 212 | `0x004816C0` | a 15-turn pause, then 1 |
| 213 | `0x004816F0` | the same pause, playing sound `0xCB` each turn |
| 215 | `0x004818E0` | a walk off its room to a neighbouring tile, resuming 214 (the tile search `0x004E6D50` read only in part) |
| 245 | `0x00481850` | a grow-in: its scale up by 600 a turn to `0x1000`, then `+0x3CD` cleared and 1 |

No call, tail, register argument, `+0xDF` store or room-table slot gives any of them; each handler's
address appears only in its state-table fill. Ours uses `CreatureStateMachine.NoState` (−1), never 0.

## 7. 258 and 262: behind a gate that never passes — unreachable, STRONGLY INFERRED

Their only entries are in the Horned Reaper's proximity scan `0x0048FA70` (called from the creature
update at `0x00488DCC` for an `IsHorny` creature): a Skeleton in sight to 258 (`0x0048FBBA`), a Dark
Angel to 262 (`0x0048FC8D`). The scan goes on only when the Reaper's `+0x4C3` is at least now + 20
(`0x0048FA80`–`0x0048FA90`). `+0x4C3`'s writers are the constructor, which stores the creation turn
minus 20 (`0x004877DE`), and the scan's own three stamps past the gate, which store now; so the test
never holds, and the scan, with its Imp and Mistress sounds, is dead. The comparison reads as the
reverse of a 20-turn cooldown. The handlers (`0x00474DE0`, `0x00474EE0`) would play action 54 at the
Reaper in sight, 258 turning to it. A write to `+0x4C3` that the displacement scan cannot see (a
block copy, a load) is the remaining doubt; a loaded value is still at most the saved turn. Play can
settle it: Q573.

## 8. Thirteen more with no entry, and five that have one — 2027-01-01

**No entry — unreachable, STRONGLY INFERRED.** Scans behind it:

- every `SetState` (329), `0x0048AD30` (145), `0x00491830` (4), `0x00471890` (112), `0x00471A70` (22)
  and `0x004651A0` (45) site; a raw `E8`/`E9` scan gives the same counts;
- every instruction holding one of the ids, followed through jumps to those calls. The jumps matter:
  a push can reach its call through a shared tail, as 220's does;
- register arguments, which come to 1, the current state, a resume slot, a room-table state, or
  `0xD6`/`0xEB` (`0x004ADAA8`) and 1/`0xEE` (`0x004809EC`);
- the stores: the state id `+0x10` is written only by the constructor and `SetState`; `+0xDF` by the 16
  sites of `travel-states.md` §2.4; the tunnelling resume `+0xD3` by `0x00485B30` and `0x00485BEB`, whose
  callers pass a walk's resume or `0xE0`;
- the room table, which holds none of the ids.

| state | handler | what it would do |
|---|---|---|
| 49 | `0x00468510` | sets the creature's health to 0 (vtable slot `+0x20`, `0x004B2AD0`): it kills its creature |
| 50, 241 | `0x004B4C20` | returns 1: stays for ever |
| 132, 201, 253 | `0x00484940` | returns 0: the dispatcher idles it |
| 159 | `0x00463320` | on a Hero Gate Front End (room 21) of its own, action 57, or 35 if it has no 57; else 1 |
| 200 | `0x0045F030` | the fight itself, which 199's handler calls directly (`0x0045EC01`) |
| 219 | `0x00481970` | walks to the centre of the tile in `+0x439`/`+0x43B`, resuming 1 |
| 220 | `0x00476390` | runs to a near point; entered only by 206 (`0x004590DF`, tail `0x00459115`), itself unreachable (Q455) |
| 261 | `0x00461860` | follows a leader; only its own `+0xDF` store names it |
| 265 | `0x004769D0` | moves the body by its own velocity until its path ends |
| 268 | `0x00458680` | waits out an action |

`0x00462058` and `0x004565F4` push `0xFD` and `0x10A` as source line numbers for the random generator,
not as states. Not covered: a state id computed at run time or restored from a save.

States 198 (`0x004DD979`, a new Vampire rising, [0045A200](functions/0045A200.md)), 243 and 244 (`0x004898AB`, off the lava,
[004819E0](functions/004819E0.md)) were on the list below and are built (version 700).
States 209 (`0x004A48D6`, Stun Imps, [00481020](functions/00481020.md)) and 266 (`0x0046175F`, `0x00461776`, a marked
hero's withdrawal, [00461B50](functions/00461B50.md)) followed (version 702).

**Entered in DK2, not built in ours:**

| state | entry | what it does | question |
|---|---|---|---|
