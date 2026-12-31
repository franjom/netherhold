---
systems: [rooms, navigation]
---
# The hole in a portal, and the heart on its platform

Source(s):
- The owner, 2026-09-07, answering Q88
- The owner, 2026-09-13, distinguishing portal disposal from Imp disposal
- `DKII.EXE` v1.70 (GOG), read with Ghidra 11.0.1 on 2026-09-07
- The reference install's `Objects.kwd`, via `DK2.Data`

Original version: DK2 v1.70 (GOG)

Questions: **Q88 and Q209 (closed)**, Q137 (a clause confirmed), Q52
(reused as evidence).

---

## 1. What the owner said, and it was three answers

Asked whether a portal's centre tile is walkable (owner, 2026-09-07):

> *"no it is not walkable, dungeon heart's center is also not walkable. portal's
> center is reserved for creature's 'arriving' animation and for hand of evil to
> throw creatures in, removing them from dungeon"*

1. A portal's centre is not walkable.
2. A dungeon heart's centre is not walkable either — which nobody had asked.
3. **Dropping a non-Imp creature into a portal's centre removes it from the
   dungeon.** Imps are refused there and discarded through the Heart instead.

None of the three was reachable from the shipped data.

## 2. The two shapes, and why they are different sizes

| Room | Blocked | Why that many |
|---|---|---|
| **Portal** | the **single** centre tile | It is the tile `PortalRules.EntranceTileIndex` already spawns arrivals on (ADR-0042). The owner's answer names that as the arriving animation, so the tile was already special. |
| **Dungeon Heart** | the centre **3x3** | Q52, and the evidence has nothing to do with walking. |

**The heart's nine is borrowed evidence.** A keeper with no treasury tops out at
**16000** gold — CONFIRMED by the owner off the game's own counter — against a
`MaxGoldPerDungeonHeartTile` of **1000** (`dk2tools kwd vars`). So **16** of
a heart's 25 tiles store gold and the other **9** do not, because the heart's
structure is standing on them. A tile that cannot hold gold because there is a
heart on it is not a tile a creature can stand on either.

`RoomInstance.IsCentrePlatform` is the same predicate the gold rules use
(`GoldStore`), so "16 storable tiles" and "16 walkable tiles" are one fact and
cannot drift apart.

### 2.1 A room with no middle has no structure

Both cases refuse a room narrower than 3 in either direction. For the heart that
is `IsCentrePlatform`'s own guard, and it keeps a half-destroyed heart from
trapping the creatures standing in it. For the portal it was added after a test
failed: **the first version of this change walled off a deserter**, because the
anger tests paint a **1x1** portal as a convenience and blocking its only tile
left nothing to walk to. A portal below 3x3 does not exist in DK2 — so the guard
is right on its own terms and the test failure was the messenger.

## 3. Arriving on an unwalkable tile works, and by luck

A creature is spawned **on** the hole and has to walk off it. That needs the tile
to be a legal place to stand and an illegal place to walk *through*, which
sounds like it needs a special case and does not:

- **`GridPathfinder` tests the destination and every neighbour it expands, and
  never the start.** So a creature standing on the hole routes off it while
  nothing can route onto it.
- **`CreatureMovementSystem.KeepOffTheCorner`** already nudges a creature that
  finds itself somewhere unwalkable toward its next waypoint.

Both were written for other reasons — the second for diagonal corner-cutting —
so the behaviour is asserted by a test rather than left to that coincidence.

## 4. The Hand had to be asked in the right order

`HandSystem` refuses to drop a creature on an unwalkable tile, so making the
hole unwalkable made it undroppable — the opposite of what the tile is for.

**There are two unwalkable disposal targets:** the portal hole for non-Imps and
the Dungeon Heart for Imps (owner, 2026-09-13). **Built 2026-09-15 as ADR-0148**,
in `DisposalRules`, asked before the walkability refusal. The two are **exclusive**:
a worker is refused the hole, and anything else is refused the centre. Neither
bypasses ownership, so a rival's heart is refused the way a rival's portal was.

**All of it seen, 2026-09-15** (owner, two screenshots; Q312 closed). It is the
heart's **single centre tile** that disposes of an imp — not the raised 3x3. The other
eight take a held Imp as a **normal drop**: a blue cage with the ordinary held-Imp icon, and
the Imp stays and walks off; on the centre the cage is blue with a red rubbish-bin icon and the
Imp dies with the Imp death effect (owner, three photos, 2026-10-23). CONFIRMED by play and by the
binary: the drop gate `0x0040D8F0` accepts all nine, and 76's keeper-worker arm sends only the
centre (cell byte `0x40`) to 71 (refused-states.md §3). Ours refuses the eight, and any object on
all nine, at the owner's request (ADR-0830); the centre still disposes. The imp's **gold vanishes with it**.
A **goblin is refused** the heart outright, so the two tiles are exclusive both ways.
And a dungeon heart is **always 5x5**, so the size guard is defensive, not a case.

### 4.1 Portal disposal and gold

Portal disposal now enters state 197 and shares the leaving side effects at
hash/save 346 (ADR-0603). The native path, owner observation and Q137 distinction
are recorded in [creature-leaving.md section 2](creature-leaving.md#hand-drop-entry-and-direct-call-2026-10-31).

### 4.2 A captive is refused the tile

An **enemy prisoner cannot be sent through a portal** (owner, 2026-09-13).
`HandSystem.Drop` already refuses it, leaving the creature in the hand and still
imprisoned. This is CONFIRMED, not the former conservative UNKNOWN fallback.

## 5. Objects collide continuously; the navigation cache is separate (Q209)

DK2 has no room-level walkability override and does not turn furniture into a
blocked tile. Its object table instead drives a continuous obstacle system:

| Fact | Evidence |
|---|---|
| `objDef+0xF4` is the runtime flags word | `0x004D12B0` reads it |
| `objDef+0xF8` is a 4096-fixed-point size used as `size >> 1` | same function; file offset `0x32C` from loader `0x0049DD60` |
| shipped diameters include Dungeon Heart Obstacle 12288, Dungeon Heart 4096, most beds 2048, Work Bench 3276 | `kwd objecthex 32C 2 -w` |
| 15 definitions carry `SolidObstacle`; forwarded flags also depend on query order | `kwd objects`; `0x004D1439`–`0x004D14A7` |
| 58 objects carry `Obstacle`, including every creature bed and gold pile | `kwd objects` |
| `FirstPersonObstacle` counts only while mode global `0x006ECA78` is set | `0x004D12B0` |
| object 100 is skipped by the per-tile walk and forwarded once through the heart-tile path | `0x004D13EA`, `0x004D1503`–`0x004D15AD` |

`0x004D12B0` walks the objects overlapping a tile rectangle, gates them on
`Obstacle`, and forwards position, size and flags to a callback. Its consumers
operate on continuous geometry: `0x004D1AB0` performs a ray cast,
`0x004D2B80` separates two things using their summed radii, and
`0x004D27F0` tests approximate distance against a query threshold.
`0x004D1170` enumerates creatures through a tile rectangle; see [creature-neighbour-query.md](creature-neighbour-query.md).

**STRONGLY INFERRED (2026-10-10, decompile and assembly).** The query initialises its callback
flags once. `SolidObstacle` ORs bit 0; its absence **XORs** bit 0, retaining the previous
callback's flags. Thus the first ordinary soft-definition object is forwarded solid,
the next soft one clears that bit, and a solid-definition object sets it again.
Eligible objects run in row-major tile order and tile-head link order; skipped objects
do not toggle. No distance filter runs before forwarding. The rectangle uses half the
query range, capped at one tile. `Repel_Obstacle` supplies radius plus one tile.
Definition flags alone therefore do not determine slide versus shove. ADR-0423.

This explains the owner's 2026-09-11 observation that a creature routes around
a bed, bookcase and anvil. `Obstacle && size > 0` is not an impassable-tile
predicate; it is the gate and geometry for object collision. Portal and Dungeon
Heart tile blocking is separate room/terrain geometry (§5.4).

### 5.3 The heart's obstacle is forwarded by the room, not found on its tile (Q355)

The gated enumerator walks the query rectangle's tiles and remembers the last
one whose slab type byte `+0xA` is 14, Dungeon Heart terrain. Its per-tile walk
forwards every `Obstacle` object **except type 100**. After the walk, if a heart
tile was seen, it takes the room's stored centre (`room+0xB43`, set by
`0x004C5F60`), lists that tile's things and forwards the `Dungeon Heart
Obstacle` standing there: its own position, size `width >> 1` = 1.5 tiles, flag
bits 0 **and 1** (`OR AL,3`). So `Repel_Obstacle` records one slide contact per
query whenever the query touches heart terrain, wherever the body stands.
The heart's construction code spawns object 100 at the centre tile
(`0x004DAC87`, `0x004DB154`: position `(tile << 12) + 0x800`).

**Measured (Level 7 capture, 2026-09-17, 119,445 creature samples):** the
nearest-approach histogram peaks in the 1.375–1.625 band around both hearts, and
imp 427 rode that ring for nine ticks before turning in to a job on the platform
(arrival exemption, steering-behaviours.md §2). Imp 428 jittered eight ticks at
the heart's wall, then walked straight across the platform at full speed,
passing 0.64 tiles from the centre: **escape mode does switch the obstacle off
in DK2**, as ours does. **The Level 10 object dump (2026-09-18)** lists what
holds the last half tile: three objects on each heart's centre
tile — type 100 (flags `0x03014000`, width 12288), the visible `Dungeon Heart` 13
(`0x00234000`, width 4096) and `Arches` 86 (`0x00014000`, width 2457). The
Level 5 capture and the builder show three `Big Steps` (88, `0x00014000`, width 2457)
as well (below), and the owner confirms they are always on a Heart (Q760, 2026-11-12):
the Level 10 dump missed them. Their
definitions lack `SolidObstacle`, but the retained callback flag can make any of them a
slide contact (§5).
Over 564,231 Level 10 samples the ring
peaks in the same 1.375–1.625 band and the closest approaches are 0.64 and
0.95 tiles; Level 7's were 0.50–0.60.

**Modern reproduction (2026-10-11):** Level7, seed 1, 3,000 idle ticks reaches
0.02118 tiles from a live Heart centre at tick 1390, worker 67, state 6,
stuck escape set, arrival clear, no obstacle contacts. The owner reports an Imp
passing across that Heart. This proves our penetration, not original-game parity.
The owner subsequently reported a Level1 Goblin on the glowing platform, and on 2026-12-06 asked for
the area under the arch to be off limits. ADR-0830 makes object 100's whole 1.5-tile disk a hard
keep-out for a live Heart: no step enters it (a blocked one slides along the rim), a target inside
moves to the rim point nearest it, and chickens, eggs, knock-back and Hand drops stay out. It
replaces object 13's half-tile core guard (ADR-0439, ADR-0505) and keeps the routing bytes, since
ADR-0452's square mask changed native routes ([imp-boundary-route.md](imp-boundary-route.md)).
An explicit deviation from DK2's arrival and escape exceptions; ruined Hearts lose it. A Heart that fell in play
keeps DK2's own push: its fall deletes the Heart's things and puts a new object 100 on the centre
(`0x004DAC54`-`0x004DACBE`), which `CollectObstacles` returns (Q1856, hash 668). One built ruined has none.
Tests: `HeartPlatformMovementTests`, `HandDropGateTests`, `LooseChickenTests`, `EggCollisionTests`.

**A route to a live Heart's centre is refused first (Q712, ADR-0755; STRONGLY INFERRED
from a re-read, the outcome CONFIRMED in capture).** Object 13's disk, width 4096, is a
0.5-tile radius, wholly inside the centre tile, which carries the lava byte 3 (§5.4). The
target move now applies only to a route that exists: `WorldSteering.Route` asks the router
for the raw point first and a refusal is final, and a refused route keeps the raw point as
its target (DK2's `0x004D5100` stores it at body `+0xA4/+0xA8` on failure). A non-lava walker
therefore gets no route to the centre; the edge move still ends routes of lava walkers,
bodies already in that triangle, and worlds that stamp no byte 3 (synthetic worlds, so
`HeroWalkTests`' `KillCreatures_WithNoCreatureLeft_WalksToTheLiveHeartsEdge` holds only
there). Capture (Level 5, seed 1): Dwarf slot 435 (ours id 21), state 90 on 1816, drew the
Heart tile `random(25)` = 12 (draw 249796340), the centre (16,25); DK2 entered state 186 on
1817 aimed at (67584,104448) where ours had walked in state 6. `Travel_RouteToPoint`
(`0x00471890`, [record](functions/00471890.md)) sends a refusal to its failure path:
nothing without option bit 0, state 186 with it for a creature allowed to tunnel.
Not read: the search's impassable-seed handling and the region pre-check `0x004C9400`.
Open for the owner: Q762, and Q585 must cover heroes refused at the centre. Test:
`HeartCentreRouteOnRealDataTests`; study
`F:/DK2Evidence/studies/q712-heart-lava-target--2026-11-12--001`.

**The Heart's Arch Pillars are enumerated like any object (Q712, ADR-0750; STRONGLY
INFERRED, the outcome CONFIRMED in capture).** The tile walk
(`0x004D13B8`..`0x004D14B6`) takes a thing of class (`+0x12`) 2 whose definition
flags (`+0xF4`) hold `Obstacle` (`0x4000`), whose type byte `+0x12C` is not `0x64` and
whose definition word `+0xF8 >> 1` is nonzero; size is that half-width shifted up
four and position the thing's `+0x1A/+0x1E` shifted up four. Object 94 has
`Obstacle` and not `SolidObstacle`, width 1228, so size 9824. Bit 0 comes from the
retained byte: OR 1 for a `SolidObstacle` (`0x004D1439`), XOR 1 otherwise
(`0x004D14A1`); the tail (`0x004D1503`..`0x004D15AD`) forwards only object 100,
with OR 3. Ours adds a live Heart's three pillars at the builder's positions
([furniture-placement.md](furniture-placement.md) §6) as the oldest thing on their
tile, skipping a tile that holds a physical object 94 (`WorldSteering.AddVirtualHeartPillars`).
Capture (Level 5, turn 1778): object slot 1221 (type 94) at (72089,106906) and
Imp 446 at (72937,107133), 877 units apart. Emulator
(`F:/DK2Evidence/studies/q712-heart-pillars--2026-11-11--001/emulator1778`, the
turn-1400 process dump overlaid with the turn-1778 frame): `Repel_Obstacle`
`0x004D31D0` returns (96483,25827), the pillar-to-Imp direction at about maximum
force, with two recorded contacts; Avoid_Walls and Separation return zero. One
query; the match of positions is a fit, not a read.

**The centre tile's other objects are walked too (Q712, ADR-0751; CONFIRMED in capture).**
Level 5 native capture, turn 1400, Heart centre tile (16,25), chain head first: six
Chickens (type 9, no `Obstacle`), 86, 88, 88, 88, 13, 100. This matches the builder's
order ([furniture-placement.md](furniture-placement.md) §6: `0x004DB700` index 12 makes
100, 13, 88 three times, 86, the newest at the head). Objects.kwd: 13 width 4096 flags
`0x234000`; 86 and 88 width 2457 flags `0x14000`. All are `Obstacle` and not solid, so
the tile walk forwards each with the retained bit toggled (`0x004D14A1`); the tail
(`0x004D1503`..`0x004D15AD`) forwards only 100, with OR 3. Ours
(`WorldSteering.AddVirtualHeartCentreObjects`) puts 86, 88, 88, 88, 13 into the tile
walk as the oldest things on the centre tile, in that order, and the tail emits only
100. Study `F:/DK2Evidence/studies/q712-heart-centre--2026-11-12--001/chain1400`;
replay in [steering-behaviours.md](steering-behaviours.md) §7.5.

### 5.4 The navigation cache and all known writers (Q209)

The tile predicates are a family of world virtual methods. They read the
one-byte grid whose descriptor is at `world+0x9F2` (stride `+0x8`, base
`+0x10`) and, in three variants, slab word `+0x8` bit 14. The grid byte is
an enumeration: whole-byte comparisons use 4 and compare neighbouring values,
while bit 3 is the blocked test. Off-map lookup returns 8.

The binary has two central byte setters:

- `0x004D1930` stores only on change and then invalidates the changed one-tile
  rectangle through `0x004CE770`.
- `0x004D1970` performs the same conditional store without notification; it
  is used during bulk map work.

Their caller graph accounts for these producers:

| producer | value written |
|---|---|
| map initialization `0x0044F370` | 8 on every tile |
| terrain update `0x0044FC40` | terrain flags `+0x17B`: bit 0 → 8, else bit 7 → 1, else bit 8 → 3, else 0 |
| door update `0x004A66F0` | owner number in the high nibble, plus low bits 1 and 2 from map/door state; removal clears it to 0 |
| door state change `0x004A6800` | toggles bit 2 in the existing byte |
| room-side wrapper `0x00454FD0` | 4 on DoubleQuad floor slots (`0x004EFDE0`) and a portal's centre (`0x004DCD20`); 3 on a heart's chain tile 12, its centre (`0x004DB700`, Q601) |

The terrain writer selects the silent setter while world flag
`+0x7239 & 0x40` is set and the notifying setter otherwise. The door paths
always notify. None of these writers reads an object definition, object flags,
or object size, and the door overlays never set bit 3.

Byte 3 on a heart's chain tile 12 decides routability for a walker that cannot cross lava:
the step cost `0x004C8BD0` is 0 entering a lava tile from a non-lava one with the lava flag
`0x006EC9DC` clear, and the route to the centre is refused (§5.3, ADR-0755; STRONGLY INFERRED).

**STRONGLY INFERRED:** furniture is not turned into an impassable *tile*.
Q209's premise was wrong. The nav cache holds terrain, door, and a few
room-geometry categories; furniture remains continuous collision geometry.
The object enumerator at `0x004D12B0` gates on `Obstacle`, supplies object
position and radius to its consumers, and the movement-side separation path
works in that continuous space. This accounts for the observed routing around
beds, bookcases and anvils without a furniture write to the tile cache.

The slab word's separate bit 14 path is room/terrain geometry: four sites clear
bit 14, and no independent setter exists. Its low 12 bits are the tile's owner,
not the room: the room id is the low 12 bits of `+0x2` (`runtime-map.md`, Q514).
It is therefore written with the room id and punched out for structures
(STRONGLY INFERRED); this is not an object predicate either.

### 5.2 What this corrects in Q88

The portal centre and Heart platform belong to room/terrain navigation
geometry. Furniture belongs to continuous object collision. A faithful
replacement therefore needs both mechanisms; projecting furniture into the
tile path grid would merge two distinct DK2 behaviours.

## 6. What is built

`WorldSteering.CollectObstacles` forwards all linked normal-mode `Obstacle` objects
using width/2, actual positions, query bounds and retained flags in tile-chain order.
Tile-represented stored gold joins that stream through its
[geometry and shared link-order adapter](store-gold-steering.md). The wheel's
width is 3686; a first-in-query wheel supplies a slide contact despite
its definition lacking `SolidObstacle`. Arrival, escape and zero-distance
exceptions remain elsewhere; ADR-0830 keeps a separate hard keep-out on object 100's disk.
First-person-only obstacle classes are deferred. The virtual three-object
Heart approximation remains separate; authored Heart/Arches objects can also qualify
in the ordinary stream. On rectangular modern worlds upper Y uses height rather than
the binary's width-based clamp. ADR-0423 records these boundaries.

`StructureBlocks`, consulted by `WorldPathGrid.IsWalkable`, plus
`PortalRules.IsHoleTile` and one branch in `HandSystem.Drop` (ADR-0084). The
missing Heart disposal exception and portal's missing Imp refusal are known gaps.

**The router does not use the block** (2026-09-17). DK2's own navigation
cache, captured from a running Level 7 (2026-09-17; a fresh load holds 3 on the centre, Q601), holds plain floor on every one of a
heart's 25 tiles (the Heart builder writes 3 on the centre, and Levels 4 and 10 hold it there: Q601) and byte 4 on a portal's centre (a Hero Portal's too: both run the tile
pass `0x004DCD20`, and ours blocks both since 2026-09-30), and the cost function
crosses a bit-2 boundary only for a state that passed option bit 2 (§5.4,
navigation-mesh-and-search.md §4). `WorldSteering.ByteOf` follows the cache:
the router walks the heart's platform and enters the hole only for a leaving
creature, while the path grid and the Hand keep the owner's blocks. What keeps
creatures off the platform in play is §5.3's forwarded obstacle — record 100,
size 1.5 tiles, flag bits 0 and 1 — with the visible heart and the arches as
shoves inside it, three obstacles on the centre tile
(`WorldSteering.CollectObstacles`). Off the heart's axis a walker rides
the ring and arrives; aimed at the centre it stalls, and escape mode carries it
across, as Level 7's imp 428 did. The owner's screenshot of 2026-09-17 marks the
last half tile not entered in the recorded samples (§5.3); ADR-0830 makes object 100's
disk a hard keep-out in modern movement, a blocked step sliding along its rim.

The mask costs one byte compare per tile plus a flood fill over portal and heart
tiles only. `CreatureMovementSystem` builds a grid per creature per tick, so it
computes the mask once for the tick and passes it in.

**Verified on real geometry**, not only on the fixture: scenario
`creatures-a-portal-fills-a-dungeon-001`
(`scenarios/creatures/a_portal_fills_a_dungeon.yaml`) runs campaign level 1,
which has a genuine 5x5 heart and a genuine 3x3 portal, and imps dig, claim the
portal and four Goblins arrive through it with no route failure and no creature
stuck.

## Confidence

CONFIRMED, and BUILT — both tiles unwalkable; non-Imps, including converted goodly
creatures, leave with their gold through a portal; Imps are refused there and go
through the heart's single centre tile, gold and all, while a non-worker is refused
that tile; in DK2 an Imp dropped on the eight platform tiles around it lands (owner, 2026-09-07,
2026-09-13, 2026-09-15 and 2026-10-23; ADR-0084, ADR-0148, ADR-0526 amendment), which ours
refuses by the owner's choice (ADR-0830).
Owner, 2026-10-31: Hero Portal does not change the cursor or accept a creature
thrown into it. The earlier answer referred to an ordinary Portal and is void.
The hand tests type 3 only at `0x0040AFF9..0x0040B00D`; Q704 retains the
ordinary Portal's falling-timeline question.
STRONGLY INFERRED — Q209: furniture collision does not write the navigation
tile cache; the binary's writer graph and continuous obstacle consumers are §5.

## Implementation

`DK2.Simulation.StructureBlocks`, `WorldPathGrid.IsWalkable`,
`PortalRules.IsHoleTile`, `HandSystem.Drop`, `RoomInstance.IsCentrePlatform`.

## Tests

`DK2.Simulation.Tests.StructureBlocksTests`, plus the scenario above.
`StructureBlocks` carries `[Dk2Behavior(Confidence.Confirmed,
"docs/research/structure-blocks.md")]`, so the pointer is enforced from the code
side.
