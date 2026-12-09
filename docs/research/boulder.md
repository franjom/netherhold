---
systems: [doors-traps]
---
# Mechanic: the Boulder — the trap's shot, the rolling object and what it strikes

Source(s): DKII.EXE v1.70, pyghidra-mcp listings and decompiles on 2026-10-02; the shipped
`Traps.kwd`, `Shots.kwd`, `Objects.kwd` and the global variables (`BoulderOnRealDataTests`).
Original version: DK2 v1.70 (GOG)
Confidence: STRONGLY INFERRED (binary, static) unless a line says otherwise; nothing here was
watched in the running game (Q520).
Implementation: `BoulderRules`, `BoulderSystem`, `StatusEffectRules.StunInto` (ADR-0333).
Tests: `BoulderTests`, `BoulderOnRealDataTests`, `TrapsFireOnRealDataTests`.

The trap that fires it is traps.md (§12: Boulder Trap 2, sight selector, range 3, recharge 4 ticks,
no mana, shot 26). Shot 26 has health 1, flags `0x24` (counts down, launched), process events `0x40`
(first tick only), collide type 3 and no damage type.

## 1. The launch: process 22 (`0x004AEBD0`)

On the shot's first tick, before it moves (shots.md §4 step 1):

1. The world's vtable `+0x200` must pass the shot's position (the same spot test a shot's flight
   uses); otherwise nothing.
2. `0x004B7A90(74, shot owner, &position, &out)` makes object 74 at the shot's position.
3. The first class-3 thing on that tile (`0x00453670(3, …)`) is destroyed through its vtable
   `+0x20`: the Boulder trap is spent.
4. Health: two calls to `Thing_ModifyHealth` (`0x004B2CE0`), minus the object's own and plus
   `BoulderInitialHealth` (variable 157, `0x006F292A`, 4000). Wear `+0x156` := 0.
5. Speed `+0x152` := `BoulderSpeedTilesPerSecond` (158, `0x006F292C`, 4915) over ticks a second
   (`0x006F2590`), unsigned: 1228.
6. Direction: `Math_Atan2` (`0x0065FB54`) of the **tile** difference from the shot to its target
   point `+0x131`, masked to 11 bits; `+0x14A` := `(sin·0x1000) >> 16`, `+0x14E` := `−((cos·0x1000) >> 16)`,
   the sine table of traps.md §7. So the direction is a whole tile long, and quantised to the tile.
7. `+0x15A` := the sign of `+0x14E`, `+0x15B` := the sign of `+0x14A`. A sound and a bridge
   command (presentation). Returns 0.

## 2. The object

`0x0049B1C0`, every object's initialisation, seeds health `+0x40` from definition `+0x104` (Hp)
and the process state `+0x13A` from `+0x11B` (StartState). `ObjectDef_Load` (`0x0049DD60`) reads
source = file + `0x80`: `+0xF4` is Flags (file `0x344`), `+0xF8` the Width as a word (`0x32C`),
`+0x104` Hp (`0x348`). Object 74: flags `0x238200` (`BoulderCanRollThrough`, `BoulderDestroys`,
`Damageable`, `CanBeSlapped`, `Bounce`), Hp 4000, width 4096, StartState **17**.

The object process table is filled at `0x0049E686`: 20-byte entries from `0x006E4B38`, the state
id at `+0`, the update at `+4`. Entry 17's update is **`0x004A1390`**, the boulder's (13
`0x0049FC50`, 14 `0x0049FCB0`, 15 `0x0049FD80`, 18 `0x004A13F0` …). The union (objects.md §7) is
`+0x14A` x direction, `+0x14E` y direction, `+0x152` speed, `+0x156` wear, `+0x15A`/`+0x15B` the
y and x signs: 18 bytes, the widest member.

## 3. The update, state 17 (`0x004A1390`)

1. The strike (`0x004A0930`, §4).
2. The roll (`0x004A0E30`, §5) — which destroys a boulder whose health is 0 and returns first.
3. The terrain wear (`0x004A10E0`, §7).
4. Health `≤` wear: destroyed (vtable `+0x20`), a sound. Returns 1.

The object update `0x0049BD20` runs it through the state runner `0x0049EED0`, then the stepper
`0x004B2030`, which moves only `+0x104`/`+0x110` (zero on a boulder); its decay needs definition bit 0
or 1, which `0x238200` lacks. So nothing breaks a boulder at a wall but §6's tenth a turn (Q520). A slap (`Object_ReactToSlap`
`0x0049C2A0`, its object-74 arm `0x0049C4ED`–`0x0049C56A`, read 2026-10-03) sets the roll to the slap's
angle (`+0x14A` := sin·`0x1000` >> 16, `+0x14E` := −cos·`0x1000` >> 16, the signs untouched), writes the
angle to the heading `+0xF4`/`+0x102`, and costs `BoulderSlapDamage` (240, `0x006F29F8`, 400) through the
health routine with the boulder's own owner: ten slaps break it, as the owner recalls from a level played as golf.
The angle is slap action 6's (`0x004C0FE0`), whose source is unread.
**A slanted roll can enter a solid tile** (read 2026-10-03). The handlers run only on a centre line and
test only the tile ahead on that axis; the step moves through `0x004B5560` → `0x004B5020`, which relinks
the tile chains and tests no terrain. A launch at 45° (`+0x14A`, `+0x14E` = ±2896) from a tile centre
whose two side tiles are free reaches neither centre line in its first tick at 3·1228 a tick, and crosses
both tile boundaries at once into the diagonal tile, solid or not. At that tile's centre the later axis's
handler runs: going north with rock ahead and the free tile to the west, it turns west, wearing a tenth.
So it clips the corner and rolls on; nothing breaks it there. Ours does the same (`BoulderTests`).

## 4. The strike (`0x004A0930`)

For each offset of table `0x006BC3B0` — N, NE, E, SE, S, SW, W, NW, then (0,0) — each thing in that
tile's chain, by class, where `half = def+0xF8 >> 1` (2048) and distance is traps.md §5's squared
sum (each axis squared, shifted right 12, unsigned):

- **Creature (0):** not in state 76 (the drop's landing) or 256, not dying (`+0x3E6` bit 21), and
  distance `< (half + def+0x63A/2)² >> 12` (`def+0x63A` the footprint). Damage: its level-scaled
  `Hp` (level 1 raw, else `table[level] × Hp / 100`, table `0x006E4154 + 0xE1`), halved, × 100,
  over `BoulderToCreatureDamagePercentage` (159, 50): **its whole `Hp`**. Capped by the boulder's
  health less wear (unsigned), through `Thing_ModifyHealth` with the boulder's owner, so the stun
  and freeze multipliers apply and the invulnerable word is not tested. Wear grows by what landed.
  Still not dying: unless its state's group tag (`0x006DA8C6 + state × 25`) is 1 or it is possessed,
  `0x00491830(0x100)` — `SetState(256)`, action 52, creature event 15. Dying: a sound.
- **Object (2):** not itself, within `(half + other def+0xF8/2)² >> 12`, its definition carrying
  `BoulderDestroys` (`+0xF4` bit `0x20000`): damage its definition's `Hp`, capped; below its health,
  through `Thing_ModifyHealth`, else destroyed (vtable `+0x20`) and its health is what landed.
- **Trap (3):** completed (`+0x10C` bit 5 clear), not a Trigger of the boulder's owner, within
  `half² >> 12`: `0x004A7D90(boulder)` — readiness, and a trap that is ready fires **at the boulder**
  (`0x004A7FD0`) — then damage a quarter of its definition's health (`def+0xA2 >> 2`), capped, as the
  object arm. No owner test: a keeper's own traps fire and suffer.
- **Door (4):** completed (`+0x109` clear), within `half² >> 12`: damage its definition's health
  (`def+0x91`), capped, as the object arm. No owner test.

Shipped `BoulderDestroys`: the beds, the Chicken, the Dungeon Heart (13), the Arch Pillar, the
Dungeon Heart Plug, the Arch Construction, the Jack-In-The-Box object and the Boulder itself.

## 5. The roll (`0x004A0E30`)

Health 0: destroyed, return. Otherwise, `s` the speed, `r` `BoulderSpeedToHealthRatio` (160, 50),
`h` health and `w` wear, the tick's speed is `((s·r)/100)·(h−w)/h + ((100−r)·s·5)/100` — the first
quotient unsigned, the second signed, the third unsigned: 3·s whole, 2.5·s near breaking. `+0xDC`
:= speed·4096 / 12868 (2π·2048), the spin; presentation.

At a tile centre on y (`y & 0xFFF == 0x800`) the north or south handler runs by the sign of `+0x14E`;
at a centre on x, the west or east one by `+0x14A` (§6). Then `dx = speed·+0x14A >> 12`, `dy` alike,
and while either is nonzero, the step `0x004A0050` (§6) moves the boulder; when it stops on a centre
line, that line's handler (jump table `0x004A10C8`: 0 N `0x004A05B0`, 1 E `0x004A03E0`, 2 S
`0x004A0770`, 3 W `0x004A0210`) runs, and a turn that leaves it whole (`w < h`) ends the move with
a sound. **A turn that breaks it keeps going** with what is left of the old step.

Then the fear: `0x004B32A0(owner, threat, BoulderFearRange << 12)` (162, 4 tiles; traps.md §8) from
the boulder, with `threat` = `BoulderFearAmount` (161, 701) × `h` / `def+0x104` when both are
nonzero, else 701. Then the heading `+0xF4`/`+0x102` := `Math_Atan2(+0x14A, +0x14E)`; nothing in the
update reads it.

## 6. The step and the four handlers

**The step** (`0x004A0050(&dx, &dy, &dir)`): the next centre line ahead on x is
`((x ± 0x800) & ~0xFFF) + 0x800` (`+` when `dx ≥ 0`); if `x` and `x + dx` lie on different sides of it
(by sign, zero a side of its own) and `x` is not on it, the move stops there, `y` follows
proportionally (`(c − x)·dy/dx`, signed), and `dir` is 1 (`dx ≥ 0`) or 3. The same on y with the
possibly shortened `y`, recomputing `x` from the original `dx`, `dir` 2 or 0: the later axis wins. What
was not travelled is left in `dx`, `dy`; the position is set through `0x004B5560`. Returns whether it
stopped.

**The handlers** test tiles of the boulder's own tile `(x, y)` (`pos >> 12`) through `0x00453C10`
(§8). Going north: `(x, y−1)` free, return 0. Blocked: `(x−1, y)` then `(x+1, y)`. Both blocked: `+0x14E`
:= `+0x1000` (back), x untouched. West blocked only: `+0x14A` := `+0x1000`; east blocked only:
`−0x1000`; neither: `+0x15B << 12`, or with no sign `random(2)·0x2000 − 0x1000` on the world stream
(`0x005558D0`, `world+0x15A0`, lines `0x5BC`/`0x5F9`/`0x542`/`0x57F`); then `+0x14E` := 0. South is the
mirror (ahead `(x, y+1)`, back `−0x1000`); west and east test ahead, then north `(x, y−1)` and south
`(x, y+1)`, and take `+0x15A`. Every turn adds `h/10` (signed) to the wear and posts a bridge command
(presentation); returns 1. The four were diffed against north instruction for instruction.

## 7. The terrain wear (`0x004A10E0`)

On the boulder's tile: terrain flag `0x100` (lava), wear `+= h/6`; else `0x80` (water) `+= h/10`; else
a room of type 3, 13 or 16 whose floor height at the boulder (`0x004545C0`) is below `0x1000`,
`+= h/3`; never past `h` (unsigned). Each with effects and sounds; lava also sets `+0x91` bit `0x20`, cleared
on entry (`0x004A10EF`, set `0x004A122D`); the render arm of [005A3AA0](functions/005A3AA0.md) reads it and gives off effect 262 at the mesh's 2000-range points (`FireyHead.BoulderBurns`, drawn while object 74 is in state 17 on a lava tile; not seen in game, Q917). `0x004545C0` gives 0 on a Portal's
cell piece 4 (its hole), 0 on a Temple's interior cell (`+0xC == 0xFF`, `0x00454110`), `0x400` on a
Combat Pit's interior and `0x1000` or `0x1200` (the slopes) elsewhere on those rooms, so only those
cells wear it. The heart, Hatchery, Graveyard and Crypt floors are lowered too, but not tested.

## 8. What stops it (`0x00453C10`)

A tile blocks when its terrain has `+0x17B` bit 0 (`Solid`); when its room (`+2 & 0xFFF`) is type 11
(Prison) and its cell byte `+0xC` is `0xFF` (an interior cell), or type 20 (the 2×2 Hero Gate); or when
an object in its chain lacks `BoulderCanRollThrough` (`+0xF4` bit `0x10000`, 39 of 145 shipped).
Doors, creatures, traps and water do not block.

## 9. What reads nothing

`BoulderDeteriorationDamagePercentagePerSecond` (155, `0x006F2926`): a byte scan of every section,
`.text` and `cseg` included, finds its address once, the loader's store (`0x0051D2F4`); the same scan
finds the three readers of 161 and 160. An indexed read through a base was not ruled out.

## 9a. What a wall hit shows and plays (read 2026-10-31, Q520)

The "bridge command" of §1 step 7 and §6 is **command 10** (the id is the record's word `+0xC`,
`0x00517480`), not 20. The launch posts `(0x14, 10, owner, 10)` and every turn
`(0x14, 0x32, owner +0x28, 10)`. Command 10's handler `0x004483A0` adds word 0, **20**, to the camera-shake
counter `CBridge+0x132B` when the owner is the local player, and `0x00441250` spends one per
presentation update on a ±100 random offset: the owner's screen shakes for 20 updates (as Inferno's,
shots.md, which posts 1 a tick). Word 1 (10 or 50) is not read by that handler.

Sounds, through the sound manager (`0x0075B468` vtable `+0x20`) on the boulder's one handle `+0x2E`,
from its definition's bank (`+0x10E`): **335** (`0x14F`) at the start of every roll (§5), **329**
(`0x149`) after a turn that leaves it whole, and **244** (`0xF4`) when §3 destroys it. OpenKeeper's
sound list labels 329 `TRAP_HIT_WALL` and 335 `TRAP_ROLL`, both "boulder" (names only; the ids are the
binary's). The strike, wear and break sounds too, and their sites, are in
[sound-effects-objects.md section 3](sound-effects-objects.md#3-the-boulder); all are built.

So a wall hit has a crash sound and a screen shake but no break; a turn costs a tenth. **What makes
it break at a wall in play is the strike** (§4): wear grows by every point it lands on a creature, up
to that creature's whole level-scaled `Hp`. Once creatures have landed `h − h/10` (3600 of 4000), the
next turn — the first wall — breaks it (§5: the move goes on, and §3 destroys it that update with
sound 244). A boulder that hit nothing turns ten times first. This reconciles the owner's recollection
(Q520b) with the reading without changing it; watched in play in §9b.

## 9b. Watched in play (2026-11-01, Q520)

Level `Q520Corridors` (`tools/levelgen`): Secret4 with straight dead-end corridors, one Dwarf per
corridor. Secret4's own variables apply: health 10000, `BoulderToCreatureDamagePercentage` 100, speed
4096. The owner played it; capture and per-corridor trace in
`F:\DK2Evidence\studies\q520-corridors--2026-11-01--001\payload` (README).

**CONFIRMED (observed):**
- Every wall turn adds a tenth of the health to the wear (+1000), and the boulder rolls back down a dead end.
- A creature hit is its level-scaled `Hp` halved, × 100 over the percentage (§4): 500 for a level-1
  Dwarf, 3000 for a level-10 one, at 100%. Wear grows by the same amount.
- The speed matches §5: 0.75 of a tile a tick unworn, 0.64 at wear 9000.
- It breaks at a wall once hits have left less than one turn. The level-10 Dwarf at full health took
  wear to 9000, the next wall turn to 10000, and the boulder was gone that update. Boulders that killed
  a weaker Dwarf kept bouncing, a tenth a turn.
- There is a sound at the break, as §9a's 244 says. The owner first reported none, then corrected it
  after the second session.

**Second session, campaign values** (`Q520CorridorsGlobal`: health 4000, 50%, speed 4915, slap 400;
`F:\DK2Evidence\studies\q520-corridors-global--2026-11-01--001\payload`). CONFIRMED (observed):
- A wall turn is +400. An empty corridor's boulder and the short corridor's each broke at their tenth
  turn; the level-1 Dwarf's (one hit of 1000) broke at the turn that took it from 3800 to 4200.
- At 50% one hit is the creature's whole level-scaled `Hp`, capped by health less wear. The 1000 Hp
  Dwarf died from one hit (Q520a). Against the 3780 and 6000 Hp Dwarves the boulder broke on contact
  (wear 4000); the second Dwarf lived on 2000 and was stunned (state 256). There were no second hits:
  each boulder was gone.
- Two boulders meeting in a corridor were both destroyed in the same update. That is §4's object arm:
  the Boulder carries `BoulderDestroys`, so each deals the other its whole `Hp`.
- On a cross path with both sides free, a boulder took the launch's sign (§6): launched north, it turned
  north at the corner.
- A slap took 400 off the boulder's **health** (`+0x40`), not its wear (§3's `Thing_ModifyHealth`), and
  set a slanted roll (−289, −4085). At the next centre line the handler squared it (0, −4096), and that
  turn cost a tenth of the reduced health (+360). The capped hit that followed was health less wear
  (3600 − 760 = 2840).

**Third session, doors, traps and liquids** (`M7Traps`, campaign values;
`F:\DK2Evidence\studies\m7traps--2026-11-01--001\payload`). CONFIRMED (observed):
- Water wore it h/10 (+400) on each of the three turns it spent on water, and lava h/6 (+666) on each
  lava turn (§7). One boulder broke in the lava, another at the dead end just past it.
- A hero Wooden Door took a hit capped at its definition health, +2000. The boulder then broke on the
  hero Steel Door, which took the 2000 it had left (§4 door arm; no owner test).
- The keeper's own Sentry and a Hero Sentry each took a quarter of the definition's 3000 (+750) on every
  pass (§4 trap arm, no owner test). A Sentry with less than 750 left was destroyed, and the wear grew by
  what it had left (326).
- **The strike repeats on the next turn while the boulder still overlaps.** Two boulders ended against a
  Sentry: 750 one turn, then the capped remainder the next (600, 574), wear to exactly 4000, gone. §4
  keeps no memory of what it hit. This is also how the Dwarves of the first session were hit on two
  turns running.

**The second hits, explained (binary 2026-11-02, Q520):**
- **Why the strike lands again.** The Dwarf's `StunDuration` (`def+0x74C`, file `0xED0`) is 0. State 256's
  handler (`0x004810D0`) holds only while the turns since entry are under it, so at the Dwarf's next
  update it starts action 53 and calls `SetState(257)`. The strike skips only 76 and 256, so the next
  tick's strike lands on a Dwarf in 257. STRONGLY INFERRED (binary and data).
- **Why one doubled.** The health routine (`0x004B2CE0`) adds 128/128 for a stunned creature (209, 255, 256,
  257). The 6000 Hp Dwarf's second hit was 3000 × 2 = 6000, 3000 → −3000. CONFIRMED (binary and capture).
- **No floor at zero.** That routine does not clamp a negative result. Health stays below zero unless the
  creature has `GenerateDeadBody`, is not dying or possessed and no room it is in refuses; that sets the dying countdown (`creature-death.md` §2.1, which ours keeps as `DyingTicks`). What landed,
  and so the wear, is health before less after: 6000 here. Ours keeps the overkill in health since ADR-0764 but counts what landed from zero (`CreatureHealthRules.Apply`),
  so it lands 3000 and the wear grows by 3000 (Q725).
- **Open:** the 3780 Dwarf's second hit (780 → −2220) and the level-1 Dwarf's (500 → 0) were not doubled.
  So each was outside the stunned family when struck (`0x0048F350` tests only states 209, 255, 256 and
  257), though no longer in 256. Action 53 cannot be refused (`0x00496700` refuses only behind an action
  whose interruption byte is 0, and all 81 are 1), so a refused `SetState(257)` returning 0 and idling it,
  or a state change earlier in the Dwarf's update, remain. Not read.
  Ours, on a synthetic corridor (scratch probe, not a test), lands the second hit in 257 as DK2 does.

### 9c. Q737 recheck: stun duration does not establish the next state

Rechecked 2026-11-14 on master `0a9a4154`, hash 511, using the archived
`M7Q513a` level files, default campaign systems, no commands, Xoshiro seeds
1 and 7, and 170 completed ticks. In seed 1, the Troll enters 256 at completed
tick 9 and reaches 257 at 17. In seed 7, it enters 256 at 11 but leaves for
221 at 14 with 6 `StunTicks` remaining. The old claim that ours invariably
holds 256 for eight turns is superseded.

The original capture retains these sampled observations (CONFIRMED):

| Recorded label | Troll state | Health word | State-entry stamp | State age | Boulder wear |
|---|---:|---:|---:|---:|---:|
| 12 | 256 | 500 | 11 | 0 | 500 |
| 13 | 216 | 240 | 12 | 0 | 760 |

At label 12, fear is 1752, the threat tag is the live Boulder 1155, attackability
is set and the fearless deadline is zero. The Troll moves north before the
next sampled state; its persistent physical vectors remain zero. The loaded
definition's stun interval and intermediate state are absent from this legacy
capture. The dying health word is a countdown; wear accounting is also Q725
(§9b). These labels are not aligned modern completed ticks, and the native
seed and full initial state are unknown.

STRONGLY INFERRED: state 256 jumps to the ordinary-stun handler, whose hold
tests unsigned `now - entry < StunDuration`. However, the earlier fear prelude
excludes only 255 (`0x00489B84`–`0x00489B8F`), allowing fear to interrupt 256.
The missing 255 exemption in our mirror is corrected in hash 512 (ADR-0678
amendment); the paired 256 control still flees without spending its stun timer.
This guard leaves all twelve actor/object/trap/event traces of the two tested
seeds and seed-1 repeat unchanged.

The fresh native experiment below closes Q737. No change to the Troll's stun
duration is justified.

Evidence, observers, traces and verification receipts:
`F:/DK2Evidence/studies/q737-current-baseline--2026-11-14--001` and
`F:/DK2Evidence/studies/q737-stun-exemption--2026-11-14--001`.

#### Native update boundaries, 2026-11-14

Built the unchanged `M7Q513a` recipe with documented levelgen tooling; all six
files match the archived experiment byte for byte. A fresh no-input native
DX run, without seed injection, captured four consecutive before/after
`Creature_Update` calls for Troll 453 and full readable memory at every stop.
This reproduces the legacy phenotype, not its unknown seed or initial state.

CONFIRMED from independently decoded memory:

| Native boundary | State | Health word | Entry | Loaded interval | Boulder wear |
|---|---:|---:|---:|---:|---:|
| Turn 12 before update | 256 | 500 | 11 | 8 | 500 |
| Turn 12 after update | 6, resume 221 | 500 | 12 | 8 | 500 |
| Turn 13 before update | 216 | 240 | 12 | 8 | 760 |

The Troll leaves stun after one tick, with fear 1752, clears its threat tag and
moves north from y29694 to y29479. The loaded stun interval is eight, so this
is an interruption, not expiry. STRONGLY INFERRED from the already-read fear
prelude and strike gates: threat flight replaces 256 before dispatch, allowing
the next Boulder strike. Dying 216 and increased wear are present before the
following creature update. The dying health word remains a countdown; Q725's
separate wear-accounting gap remains open. Post-roll distance excludes no hit.

Evidence: `F:/DK2Evidence/studies/q737-native-experiment--2026-11-14--001`,
`run-002/verified.json` and `analysis.json`. All eight memory images, address
maps and source/input hashes verify. The owner reported an unresponsive game
and terminated it; the saved receipt contains all four pairs, no capture or
cleanup error and a closed owned child. Capture pauses are not timing data.
The first attempt failed at graphics startup and is retained as `run-001`.
Recorder and reproduction: [Q737 boundary experiment](../../tools/oracle/q737-boundary.md).

## 10. Built and not built (ADR-0333)

**Built:** §1; §2's fields as `ObjectState` (`Health`, `PosX/PosY`, `RollX/RollY`, `RollSpeed`, `Wear`,
`RollSignX/RollSignY`); §3–§8, with state 256 run as 255 (`0x004810D0` jumps to `0x004810E0`). Ours
orders a tile's things as creatures newest-linked first, then objects newest first, the heart, the trap
and the door; boulders update oldest first after the shots and before the traps; the coin is our stream.
The heart object is the owner's heart health at its centre tile (shots.md §7, Q363's stand-in). A trap
fires at the boulder's position with no target thing.

**Not built:** a shot striking the boulder (its predicate admits object 74, shots.md §4a; contact and
area damage then quarter or halve), and so a trap's forced hit on it; the slap (ADR-0341: ours slaps creatures and
the Call to Arms flag only, and carries no angle); creatures steering round a rolling boulder (unread); the heading, spin,
effects, sounds and the camera shake (§9a).

## Open questions

Q520 (the predictions in play), Q513 (Level 20's hero Boulder), Q398 (heights).
