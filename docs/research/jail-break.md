---
systems: [rooms, creatures]
---
# A Prison's door and a jail break: states 122 and 121

- `DKII.EXE` v1.70 (GOG), read with Ghidra 12.1.4 on 2026-09-25.
- **Built:** ADR-0229, `JailBreakRules`.
- Related: `prison.md`, `state-category-hooks.md` §3.3 (134, the Torture Chamber's rescue),
  `room-object.md` (the Prison's fields).

## Result in one sentence

A rescuer that steps into an enemy Prison holding an ally goes to **122**. It walks to the Prison's
**door**, faces the cell, unlocks and opens the door, and releases every prisoner of its own side.
Each released prisoner walks out in **121** and is free once it stands off the cell's floor.

## 1. The door, `0x004E32C0` — STRONGLY INFERRED

The room's `DoorTileX`/`DoorTileY` (`+0x51`, `+0x55`, named by the room dumper):
- The door is the tile **north of the first floor tile**, in the room's tile chain, whose three
  northern neighbours (N, NW, NE) are all off the floor.
- Floor is the cell test `0x00454110` = 1.
- With no such tile, (0, 0), which every reader takes as "no door".

The same routine places object `0x6D` (109) and object `0x74` (116) on the door, their frames
following `DoorOpen` and `Activation`. It runs from the room's rebuild `0x004EDFC0`. The reset
`0x004E2910` zeroes the door, the auto-close count and `DoorOpen`.

**The chain is build order** (Q439, answered 2026-09-26, `room-slab-chain.md`). A dragged room is
laid as a diagonal wave from the corner released, so the door is at that corner's end of the top
interior row. The owner's two builds of one 5×5 showed it: dragged top-left to bottom-right, the door
is in the east column; top-right to bottom-left, the west. A room the map places is chained
row-major, which puts its door at the west end. The earlier "camera" reading was a drag that looks
the same on screen but runs the other way on the map. Ours walks `SlabChain.Order` (ADR-0240). The
NW and NE tests never decide for a rectangle, so a negative control that drops them survives.

## 2. The room's door state — STRONGLY INFERRED

- `Activation` (`+0x59`): toggled by `0x004E3680`. Off to on posts message `0x3F`; on to off
  closes the door and posts `0x3E`. The keeper's toggle is `0x00514280`, sent by the Hand's click on
  object 116 (`0x00407C92`). The toggle needs no door tile: a Prison with none keeps its bar at (0, 0)
  (`0x004E32EB`..`0x004E32F1`) and the toggle still works. Turning it off first closes an open door
  through `0x004E35C0`, which requests sound `0xE8` before message `0x3E`. `0x004E35C0` opens a shut
  door (`0xE7`) and shuts an open one (`0xE8`); ours is `JailBreakRules.OpenOrShut`, at every caller ours has.
  The toggle also sets the bar's own process state, 46 on unlock (`0x004E3732`) and 47 on lock (`0x004E36CF`);
  at its first update (`0x004A3760`, `0x004A3840`) the state asks the bar's echo, `0xE7` on unlock (`0x004A3819`)
  and `0xE8` on lock (`0x004A38E9`), on the room's handle `+0x14` in the room definition's category (`+0x449`)
  at the bar, while the bar's room word `[obj+0x138]` names a live room. The door object's own states 44/45
  (`0x004A3640`, `0x004A36D0`) only start its animation and are silent. A Prison's bar is created with no
  state (Objects.kwd StartState 0; `0x004E32C0` writes none), so building asks no `0xE7`.
  Ours: `JailBreakRules.ToggleLock`, used by every caller, with messages
  62/63, sounds `0xE9`/`0xEA` at the bar and, right after them on the same room voice and in the same tick
  (DK2: the bar's next update, the same or the next turn), the bar's echo `0xE7`/`0xE8`; the voice rule
  (`SoundVoiceBindings.CanRetain`, mirroring `0x00608C20`'s live-handle priority test) refuses or replaces it.
- `DoorOpen` (`+0x5D`): toggled by `0x004E35C0`, which plays the door's sounds.
- `DelayAutoCloseDoorCount` (`+0x61`): set to `var19 × 2` only by the imps' two door arms
  (`0x004E2940`, `0x004E29E0`), and counted down by `0x004E2AC0`, which closes the door at 0.
- `PrisonJailBroken` (`+0x4D`): `0x004E2D40(1)`, once per creature released (§4). Its first
  setting plays sound `0x3F` at the room's centre, and any change redraws every tile. The lock
  toggle `0x004E3680` and `0x004E2B30` both start with `0x004E2D40(0)`, which clears it
  (corrected 2026-09-26).

## 3. The way in, `0x004E8660`'s Prison arm — STRONGLY INFERRED

Run when a creature steps onto a new room tile. For a Prison, the stepping creature (`EDI`) must:
- not be a worker;
- have a Prison with prisoners in it (`+0x6B`, used capacity, non-zero);
- have `Flags` bit 5 (`+0x46F & 0x20`);
- not be allied with the room's owner, or the owner is the neutral player;
- not be in category 14 (a captive), and not in or walking to 122;
- not be in category 22.

Then, over the room's attached list, a prisoner that is not dying, is of a side allied with the
rescuer, and is not the neutral player's: **`SetState(122)` on the rescuer**
(`MOV ECX,EDI` at `0x004E879C`). The Torture Chamber's arm is the same shape with 134.

## 4. State 122, `0x00473C60` — STRONGLY INFERRED

1. Off a Prison tile: return 0.
2. No door: return 0.
3. Not on the door tile: `0x00471890(door, 122, 0x80)`.
4. On it: turn toward the room's `+0x27` tile, returning 1 while turning.
5. `Activation` off: `0x004E3680` turns it on.
6. `DoorOpen` off: `0x004E35C0` opens it, return 1.
7. Open: `0x004E2E70(1, rescuer's owner, 0)`, then `SetState(1)` and `SetState(87)`, a wander.

## 5. The release, `0x004E2E70(message, player, all)` — STRONGLY INFERRED

Over the room's floor tiles, each thing on the ground, not dying, whose owner is `player` (or
any, with `all`):
- **With a door:** a random point of the tile **south of the door** (`random(0x1000)` on each
  axis, x first), walked to resuming 121: options `0x68` if `0x0048EBF0` accepts the tile,
  `0x6C` as the retry if that route fails, no route if it refuses the tile
  ([004E2E70](functions/004E2E70.md), Q972).
- **Without:** a random rim tile (`0x004E8430`), walked to resuming 121.

With `message` it posts `0x42` to the room's owner. It calls `0x004E2D40(1)` inside its loop, once
per creature it releases, and on the no-door path only when a rim tile is found. Its callers:
- 122 (the rescuer's side);
- `0x004E2E60`, which is `(1, 0, 1)`, everyone. That is called from the claim `0x004E5A70`, the
  **overcrowding break**, and from `0x00514462`;
- `0x004E2C30` (`(0, room owner, 0)`, after setting the attached list to 126).

## 6. State 121, `0x004739E0` — STRONGLY INFERRED

1. Off a Prison's floor: return 0, idle. **This is how a prisoner goes free.** Idle leaves category
   14, and the captive is its own side's creature again.
2. No attached room: return 1.
3. No door: a random rim tile, resuming 121.
4. On the door tile: 1, then a walk resuming 87. See [004739E0](functions/004739E0.md)
   for the current origin limit.
5. On the tile south of the door: a walk to the door's centre resuming 121. Taken, `Activation` and
   `DoorOpen` are turned on if off. The accepted-step dropped-job correction is scoped in [004739E0](functions/004739E0.md).
6. Anywhere else on the floor: a random point of the tile south of the door, resuming 121.

## 7. Ours

- The door's three flags are one byte, `PrisonDoor`, on the room's lowest tile, like
  `HatcheryLastGeneratedTick`.
- The overcrowding break is rolled inside the claim and releases through the door (Q1447); the captive put in last stays.
- A prisoner on a 3x3 Prison's rim is not on its floor, and no release reaches it, as in DK2.
  `PrisonTests` now puts all three on the floor tile.
- The release takes every creature of the side standing on the floor, captive or not, and 121
  runs for any of them (Q976, hash 632). A Prison that changes owner releases the new owner's
  creatures after the kick (`0x004E2C30`, Q971).
- The imps' door arms open the door with the auto-close count, which `PrisonDoorStep` counts down
  from the turn of the opening (Q975, ADR-0834).
- A prisoner pushed past the door off the room is freed by the cell-gone check instead.
- **Not built:**
  - the door objects and their frames;
  - the shut when the room's tiles change (`0x004E2B7E`);
  - message `0x42`, the redraw, and the bar's states 46/47 (the view draws the bar at the pose of its placement, last frame for a locked Prison, and keeps it across toggles; HYPOTHESIS, Q974);
  - the `0x68`/`0x6C` option choice: ours asks `0x6C` for its three walks (DK2 has a fourth, `0x80` on the door tile; see the origin limit in [004739E0](functions/004739E0.md)) (it asked `0x80` until
    2026-12-03, which cannot cross a shipped Prison's cell edge; the fixture's Prison had no wall).


## 8. Standing job 27 and the shipped-level scan

STRONGLY INFERRED from DKII.EXE and the shipped data, reread 2026-12-11.
The handler's selection, owner-list order, distance filter and travel are in
[its function record](functions/0046E8E0.md). The dispatcher is
[0x00478800](functions/00478800.md); the destination helper is
[0x004E3290](functions/004E3290.md).

Assignment sources are placed Good creatures' Objective, occupied hero-party
members' Objective, and creature trigger action 15's ObjectiveType, written by
[0x0048BE20](functions/0048BE20.md). Non-default party modes can replace the
member's job with KillPlayer (19), not JailBreak. Direct trigger creation also
starts Good creatures with 19. Keeper job choices come from the global happy,
unhappy and angry preference tables; none contains 27. The install has no
level-specific Creatures file; all 66 typed level references select
`Data\Editor\Creatures`, which the test also pins.

`JailBreakJobOnRealDataTests.ShippedLevelsCannotAssignTheJailBreakJob` uses
`GameDatabaseLoader` for every one of the 66 level KWD names and asserts the
following job-27 counts, plus absence from all creature preference tables:

| Level | Placed | Party members | Action 15 |
|---|---:|---:|---:|
| Alcatraz | 0 | 0 | 0 |
| Bottleneck | 0 | 0 | 0 |
| Caverns | 0 | 0 | 0 |
| Circlet | 0 | 0 | 0 |
| Clover | 0 | 0 | 0 |
| FrontEnd3DLevel | 0 | 0 | 0 |
| Frosty's Castle | 0 | 0 | 0 |
| Frosty's Lair | 0 | 0 | 0 |
| Frosty's Realm | 0 | 0 | 0 |
| Furnace | 0 | 0 | 0 |
| Gonzalez | 0 | 0 | 0 |
| HeroCove | 0 | 0 | 0 |
| Hopping | 0 | 0 | 0 |
| Islands | 0 | 0 | 0 |
| King Of The Hill | 0 | 0 | 0 |
| level1 | 0 | 0 | 0 |
| Level10 | 0 | 0 | 0 |
| level11A | 0 | 0 | 0 |
| level11B | 0 | 0 | 0 |
| level11C | 0 | 0 | 0 |
| level12 | 0 | 0 | 0 |
| Level13 | 0 | 0 | 0 |
| Level14 | 0 | 0 | 0 |
| Level15a | 0 | 0 | 0 |
| level15b | 0 | 0 | 0 |
| Level16 | 0 | 0 | 0 |
| Level17 | 0 | 0 | 0 |
| level18 | 0 | 0 | 0 |
| Level19 | 0 | 0 | 0 |
| level2 | 0 | 0 | 0 |
| Level20 | 0 | 0 | 0 |
| level3 | 0 | 0 | 0 |
| level4 | 0 | 0 | 0 |
| level5 | 0 | 0 | 0 |
| Level6a | 0 | 0 | 0 |
| Level6b | 0 | 0 | 0 |
| level7 | 0 | 0 | 0 |
| level8 | 0 | 0 | 0 |
| Level9 | 0 | 0 | 0 |
| mpd1 | 0 | 0 | 0 |
| mpd2 | 0 | 0 | 0 |
| mpd3 | 0 | 0 | 0 |
| mpd4 | 0 | 0 | 0 |
| mpd5 | 0 | 0 | 0 |
| MPD6 | 0 | 0 | 0 |
| mpd7 | 0 | 0 | 0 |
| No Mans Land | 0 | 0 | 0 |
| Olympia | 0 | 0 | 0 |
| Onslaught | 0 | 0 | 0 |
| Patrol | 0 | 0 | 0 |
| Platform | 0 | 0 | 0 |
| Pressure | 0 | 0 | 0 |
| Secret1 | 0 | 0 | 0 |
| Secret2 | 0 | 0 | 0 |
| Secret3 | 0 | 0 | 0 |
| Secret4 | 0 | 0 | 0 |
| Secret5 | 0 | 0 | 0 |
| Siege | 0 | 0 | 0 |
| Small | 0 | 0 | 0 |
| Spiral | 0 | 0 | 0 |
| Swiss Cheese | 0 | 0 | 0 |
| The Deep End | 0 | 0 | 0 |
| The Pass | 0 | 0 | 0 |
| TrapTime | 0 | 0 | 0 |
| U Turn | 0 | 0 | 0 |
| Warrens | 0 | 0 | 0 |

The dispatcher also retries the hand-dropped and remembered jobs; their
nonintroducing sources are recorded in [idle 89](functions/004778E0.md),
including the [static room-drop table](functions/004E8DA0.md).

Job 27 is unreachable on shipped levels through these assignment sources;
its arm remains unbuilt, with no simulation/hash change. This does not disable
ordinary room-contact rescues: §3's existing state-122 path runs on room entry
independently of a standing job, and job 27 itself only requests travel resuming
idle. Arrival alone is not an unconditional state-122 transition; the room-contact
gates still apply.
