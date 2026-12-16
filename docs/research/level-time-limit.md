---
systems: [campaign-triggers]
---
# The level time limit, and trigger actions 9, 15, 23, 31 and 47

- `DKII.EXE` v1.70 (GOG), read with Ghidra 12.1.4 on 2026-09-26.
- **Built:** ADR-0235, `TriggerState.LevelTimeLimit`, `TriggerState.LevelTimeUp`, `TriggerState.SpecialInfoNextRoomTypeId`; ADR-0236, `TriggerRunResult.CreatureActions`.
- Related: `trigger-state.md` §5 (timer id 16), `trigger-dispatch-tables.md`, `win-and-defeat.md`.

## Result in one sentence

Action type 23 sets a countdown, authored in seconds and scaled to game turns by the level
initialiser, that the world counts down once a turn. The "timer" conditions that name id 16 read
it. When it runs out, a world bit is set and, in game modes 2 and 3 only, every keeper loses.

## 1. Where the three actions go — STRONGLY INFERRED

The player action dispatcher `0x004C8620` (types 10–50, byte table `0x004C8A98`, jump table
`0x004C8A60`) has no arm for 9, 15, 23 or 47. Its default `0x004C8A3E` passes the record to the
world dispatcher `0x00518AD0` (byte table `0x00519930`, jump table `0x005198C4`). There:

| type | arm | what it does |
|---|---|---|
| 9 | `0x005191A3` | `Available` (byte 2) non-zero: `0x00510260(MakeType, TargetId, Value)`; zero: reset the block at `world+0x7291` |
| 15 | failure exit `0x00519893` | nothing at world level; the creature dispatcher handles it |
| 23 | `0x0051916F` | `world+0x72AA := Value` (dword 4, already in turns: section 2); the timer id byte is not read |
| 47 | `0x005197B1` | world slot `+0x378` = `0x005098C0`: `world+0x72BC := TargetId` (byte 0) |

## 2. `LevelTimeLimit`, `world+0x72AA` — STRONGLY INFERRED

- **The name** is DK2's own: the world dumper prints it at `0x0050ED6A` (`LevelTimeLimit %d`).
- **The countdown**, in the per-turn world update `0x0050A450`, at `0x0050A64E`:
  - a limit of zero is left alone;
  - otherwise it drops by one;
  - on reaching zero, bit `0x08` of the world options `world+0x72A1` is set.

  The countdown is skipped while `[[world+4]+0x284]` is non-zero. That word is the game's
  **suspended** flag, read 2026-09-26. The only writer seen to set it is the toggle
  `0x00527270(on)`. `0x00526090`, called from `0x00525370`, zeroes `+0x280` and `+0x284` together,
  as a reset would. The vtable methods `0x0052A8E0` and `0x0052AA10` also store to `+0x284` on
  objects that keep small codes at `+0x280`, and are not typed to this one. The toggle:
  - switching on saves `+0x4` into `+0x280` and sets `+0x284` to 1;
  - switching off restores `+0x4` and clears `+0x284`.

  The toggle has two callers:
  - game action `0x5C`, "the window lost or regained focus" (`0x005137E0`, `game-actions.md`
    §4), which refuses in game mode 3;
  - `0x0050E920`, which switches it off.

  So a suspended game's time limit does not run down. Ours has no window and advances only
  when ticked, so the gate stays clear.
- **Running out** (`0x0050A67A`). Only when the game mode `[0x0075AD4B]` is 2 or 3: for every
  player in the world list whose `Number` (`+0x10FC`) is 3 or more, `0x004BE630(3)`, the defeat
  verdict (`win-and-defeat.md`), then an event through the world's handler table at `+0x1684`.
  In single player (mode 1) only the bit is set.
- **The condition.** Type 2 with timer id 16 (`0x005184EB`) reads it through slot `+0x34C`
  (`0x00509660`, `MOV EAX,[ECX+0x72AA]`) and compares it with the `Value` dword under the
  record's comparison code. There is no started test and no flag test.
- **The unit** is turns, not the file's seconds. The level initialiser
  [0050B5B0](functions/0050B5B0.md) multiplies the `Value` dword in place by `[0x006F2590]`, the
  turns a second, for conditions of types 2 and `0x22` (`0x0050C2EC`-`0x0050C31D`) and actions of
  types `0x10` and `0x17` (`0x0050C32A`-`0x0050C35B`). The consumers read the scaled dword: action 23
  (`0x0051916F`), the type 2 test (`0x005184EB`, `0x005184F8`) and action 16 (`0x005191F8`-`0x00519248`,
  which keeps the low word, 0 meaning endless). STRONGLY INFERRED: the reviewer re-derived both loops
  and the consumers on 2026-12-16.
- **The other writers** are the world initialiser `0x005099A0` (`0x00509BFE`) and the level
  setup `0x0050C800` (`0x0050C9BC`), which stores the lobby's `GameDuration` minutes in turns
  ([skirmish-startup.md](skirmish-startup.md)). The initialiser's value is not read here. Besides slot
  `+0x34C`, it is read by the world dumper and by `0x0050F3D0` (`0x0050F567`), which is also
  not read.

## 3. `SpecialInfoNextRoomTypeId`, `world+0x72BC` — STRONGLY INFERRED

Named by the world dumper at `0x0050F102`. Its readers:
- the getter `0x005098B0`, world slot `+0x374`, which is called only from the interface at
  `0x00427BA0`;
- the world dumper;
- `0x0050F3D0` (`0x0050F4FF`), whose role is not read.

The only reader whose role is known is the display.

## 4. Action 9 is interface state — STRONGLY INFERRED

Action 9 is FLASH_BUTTON: a global, real-clock HUD flash request. Its descriptor and expiry are in
[hud-resources.md](hud-resources.md#scripted-resource-flashing--strongly-inferred). What it flashes (tabs,
panel slots, icon buttons, mana and gold) and what clears it are in [tab-alerts.md](tab-alerts.md).

## 5. Ours

- `TriggerState.LevelTimeLimit` is set by action 23, whose `Value` the executor scales to turns
  (`SimulationTiming.TicksFromSeconds`; the timer 16 condition scales its own, as every other
  type 2 condition does at comparison; hash 627). Level 6b's limit therefore runs 40 minutes, where it
  ran 10; those of Levels 9, 10, Secret1-5 and My Pet Dungeon also run four times as long as before. `GameSimulation.Tick` counts it down just
  before the trigger run, as `0x0050A450` does (`0x0050A64E` before the walk at `0x0050A745`),
  emitting `level_time_up` at zero; `LevelTimeUp` is the world bit.
- On running out in skirmish or multiplayer every keeper loses in active-list order through
  `VerdictRules.End` (ADR-0547); the campaign only sets the bit.
- A skirmish or multiplayer start sets the limit from the lobby's minutes (`SkirmishStartupRules`,
  [skirmish-startup.md](skirmish-startup.md) section 2); a restored game keeps its saved time, where DK2 starts the limit over.
- `SpecialInfoNextRoomTypeId` is set by action 47.
- The Mentor's countdown speech at 1800 to 1 s left (`0x004B9740`, switched by world action 51) is built as `TimeLimitCountdown` (ADR-0767; record `functions/004B9740.md`).
- Both are hashed and snapshotted (`HashVersion` 122).
- **Not built:**
  - action 9's generic icon flash and chime (the mana/gold, tab and slot flashes are built; see tab-alerts.md).

## 6. Action 15 in a creature's tree — STRONGLY INFERRED, built (ADR-0236)

The creature action dispatcher `0x0049AC80` (types 15–43, byte table `0x0049B19C`, jump table
`0x0049B170`) sends 15 to `0x0049ACC1`. It returns 1 on every path:
- **the owner is not the Good player** (`creature+0x28` against `[0x006F254C]`): nothing;
- **`+0x3CB` is non-zero** (the keeper binding shared by Prison, Torture and Combat Pit) **or
  `+0x3E6` bit 21 is set** (dying): nothing;
- **otherwise** `0x0048BE20(ObjectiveType, target, ActionPointId)` stores the `GoodJob` triple
  `+0x409`/`+0x40D`/`+0x40F`, then `0x0048AD30(1)` enters state 1. The target is the named
  player's tag (`player+0x4`, through the player array at `[world+0x84]`, stride `0x1125`), except
  for objectives 22 and 23, which keep the creature's own `+0x40D`.

`HeroJobRules.Dispatch` then runs the job from state 1 as it does a spawned hero's.
The binding guard and its tests are corrected by ADR-0814; see
[torture-captive-health.md](torture-captive-health.md).

## 7. Action 31 is a local camera request — STRONGLY INFERRED, stays partial

Player arm `0x004C886E`, read 2026-09-26:
- It does nothing unless the player's tag equals world slot `+0x264`, the local player.
- It looks up `ActionPointId` (world slot `+0x2C8`) and takes the centre of its rectangle
  (`+0x38`..`+0x3E`).
- It queues game action `0x73` through `0x0050E5C0`. The record carries `PathId`, with bit 31
  set when `Available` is non-zero, the centre and the player.

`0x0050E5C0` first offers a record to the listener at `[[world+4]+0x10]`, then to the world's
table at `+0x1684`. `0x73` is not among the 86 ids the game-action list registers
(`game-actions.md` §4). What fills `+0x1684` is unread, so that it has no world handler is
inferred. It names a path, only the local player issues it, and no simulation arm is known, so
it is taken to be a camera path for the interface. The executor keeps it partial.
