---
systems: [combat]
---
# Mechanic: shots — what a creature spell fires, how it flies, and how it lands

Source(s):
- `DKII.EXE` v1.70 (GOG), read with Ghidra 11.0.1 on 2026-09-23. Addresses are
  **facts about the binary in our own words**; no decompiler output enters this
  repository (ADR-0046). Offsets were checked against Flame's structure map
  (ADR-0080: facts only; none of its names is used here). The executable's own
  strings name the file: `ShotProcess.cpp`.
- The reference install's `Shots.kwd` (65 records) and `CreatureSpells.kwd`,
  read with `DK2.Data`'s layouts — a roster, never copied here.

Original version: DK2 v1.70 (GOG)

Questions: answers Q392 for the damaging shots and the status shots' hooks; opens
Q395–Q397. `combat-spells.md` §7 is the caster's side — action 16 makes the shot
this page follows. Traps fire the same things (`doors-and-traps.md`, `0x004A80E0`).

## 1. The shot thing

Class vtable `0x0066D86C`, 0x173 bytes, made by `0x004B7CD0(things, type,
owner, &origin, &heading, &out, flag)` when the definition exists: allocate,
construct (`0x004B7D60`), owner byte `+0x124`, then `0x004AAC90` initialises from
the definition `+0x125`: position and last position, heading `+0xF4` and last
angle `+0x102`, zero velocities, air friction `+0x11E`, **health `+0x40` = the
definition's health**, **`+0x13D`/`+0x141` = the definition's two data words**
(the spell's `ShotData1`/`ShotData2` overwrite them, `combat-spells.md` §7),
speed through the vtable, age `+0x12D` 0, max range `+0x155` 0. The caller sets
caster `+0x145`/`+0x16D`, target `+0x147`, target position `+0x131`. The
per-tick handler is vtable slot `+0x14`, `0x004AB180`; slot `+0x2C` returns the
last position, which is what `combat-spells.md` §7's lead reads.

## 2. The definition as the game holds it (`0x004ACDF0`)

| runtime | file | field (`ShotDef`) | note |
|---|---|---|---|
| `+0x37` dword | 152 | `Unknown_0098` | **data1's default** |
| `+0x3B` dword | 156 | `Unknown_009C` | **data2's default** |
| `+0x3F` dword | 160 | `ShotProcessFlags` | which events run the process type (§5) |
| `+0x43` dword | 168 | `Flags` | §5 |
| `+0x47` word | 188 | `Health` | health; lifetime with Flags bit 2 (§4) |
| `+0x49` word | 144 | `Mass` | gravity applies when nonzero (§6) |
| `+0x4B` word | 148 | `Speed` | **position units a tick**, unconverted |
| `+0x4D` word | 140 | `AirFriction` | |
| `+0x4F` word | 164 | `Radius` | slot `+0x3C` returns twice it |
| `+0x51` byte | 200 | `AttackCategory` | 4 fire, 6, 7 (§7) |
| `+0x58` byte | 190 | `ShotId` | |
| `+0x59`/`+0x5B`/`+0x5E`/`+0x61`/`+0x64`/`+0x67`/`+0x6D`/`+0x6F` words | 174/176/180/182/184/186/172/178 | creation, death, hit-solid, -lava, -water, -thing, general, timed effect | |
| `+0x5D`/`+0x60`/`+0x63`/`+0x66`/`+0x69` bytes | 191/193/194/195/196 | death, hit-solid, -lava, -water, -thing **shot** | chained (§4) |
| `+0x6A` byte | 198 | `CollideType` | 1 friends, 2 enemies, 3 both, 4 bodies (§4) |
| `+0x6B` byte | 197 | `DamageType` | 7 contact, 1–4 and 8 area, 0 none (§7) |
| `+0x6C` byte | 199 | `ProcessType` | the handler table (§8) |
| `+0x71` byte | 192 | `TimedDelay` | timed effect every N ticks |

No copy into the word at `+0x52` was found; §8's radius calls pass it (Q397).

## 3. Launch (`0x004AB8A0(shot, &aim)`)

Speed `s = Speed << 4`. Heading = atan2 to the aim in the horizontal plane, 2048
steps a turn, stored at `+0xF4` and `+0x102`. Pitch = atan2 of the aim's height
difference against `isqrt(horizontal d²) << 6`. Velocity `+0x104` = `s` turned by
pitch and heading through the sine table at `0x006C1488`/`0x006C1C88` (16.16),
plus `0x400` upward when the vtable's `+0x68` says so; `0x004ABA10` applies it.
Because the stepper adds a sixteenth of the velocity a tick (§6), **the shot
advances `Speed` position units a tick**: Fireball 3686 (0.9 tile, 3.6 tiles a
second), Arrow and Knives 4915, Firebomb and most others 2048, Grenade 1228.

## 4. The tick (`0x004AB180`), in order

1. `age++`. **First tick only:** the creation effect (`+0x59`) at my position and
   heading; with `Flags` bit 7 it is given my velocity × ticks-a-second / 20 as its
   carried velocity ([shot-effects.md](shot-effects.md) §2); `DamageType` 5 calls square damage directly once (`0x004AB278`, §7);
   **process event 0x40**; then `processedAtStart = 1`.
2. `health ≤ 0` → the tail (step 8).
3. Last position and angle := current. If `+0x155` (max range, position units)
   is set and my distance² from `+0x159` (start) exceeds it → destroyed
   (`vtable+0x20`, `0x004AB308`).
4. **Process event 0x2** (before movement); the handler returning 0 ends the
   tick here.
5. **Collision** (`0x004ABD60`, §4a) — with a thing, or a move along the
   velocity.
6. **Per-tick damage** by `DamageType` (`0x004AC3C0`, §7).
7. **Physics** (`0x004B2030`, §6). Returns 0 = stopped by the world: the
   hit-solid effect (`+0x5E`) and **hit-solid shot** (`+0x60`, inheriting target
   position, data words, caster, target and the possessed flag), sound, **process
   event 0x8** (returning 0 ends the tick), and with `Flags` bit 0 → destroyed
   (`vtable+0x20`), tick ends; **without bit 0 it falls through to the countdown
   below**, as a flying shot does (`0x004AB4B6`, re-read 2026-10-01 for Inferno,
   `keeper-spell-inferno-chicken.md` §4). Returns 1 = flying, and the fall-through:
   `Flags` bit 2 → `health−−`; health still > 0 → the tail; else **death**: sound,
   death effect (`+0x5B`), **death shot** (`+0x5D`, inheriting), **process event
   0x80**, and if that returns 0 the tick ends.
8. **Tail:** an attached effect follows me; the timed effect (`+0x6F`) every
   `TimedDelay` ticks; render update; sound position.

So `Health` is a lifetime in ticks when `Flags` bit 2 is set (Fireball 60,
Knives and Arrow 40, Freeze 50 — Fireball flies at most 15 s), otherwise it remains health, not a separate hit counter. Collision does not decrement it;
Firebomb 128 with bit 1 set is destroyed on its first thing.

### 4a. Collision (`0x004ABD60`)

**Who is hit.** A forced collision (`+0x14D`, set by the instant handler §8) hits
the target `+0x147` if it is alive. Otherwise the `CollideType` routine
(`0x006E4FF0`, filled by `0x004ABCA0`) calls the overlap finder
`0x00451570(index, shot, predicate, 0, &out)` (STRONGLY INFERRED, instructions
re-read 2026-11-12, ADR-0754):

- **Window.** Radius is the shot's vtable `+0x3C` (`0x004B7E10`, definition `+0x4F`
  doubled), shifted right 1 at `0x0045158D`. The tiles run from (position − Radius) >> 12
  to (position + Radius) >> 12 on each axis, clamped to 0..W−1 and 0..H−1 (lower clamp
  `0x0045159B`/`0x004515B8`, upper `0x004515E4`/`0x004515F3`). A thing overlapping the shot
  from a tile outside it is not found. Level 5, turn 1841: a Fireball's half-move probe at
  (82962,60503) overlaps a Thief at (81814,60314) by the box (footprint 880, Radius 819), but
  the window starts at tile x 20 and the Thief is on 19; native flew on, the Thief kept its health.
- **Order.** y outer, x inner (`0x00451621`, `0x0045170C`..`0x0045171B`), each tile's chain
  from tile word 0 (`0x0045165B`, next `+0x0C`). It returns the FIRST thing that passes the
  overlap test (`0x004B5590`) and the predicate (`0x0045172D`, `0x00451742`), not the nearest.
  The shot path is class `+0x12` == 1.
- **Caster.** When the target word `+0x147` equals the caster word `+0x145` only the thing
  with that id is considered (`0x00451669`), else any thing but the caster.
- **Type 3** (`0x004AC330`, filled by `0x004ABCA0`; type 1 is `0x004AC2D0` with the friends
  predicate `0x004B58E0`, type 2 `0x004AC300` with the enemies `0x004B5800`) does a whole
  enemies walk (`0x004AC34C`) and, only if that returns nothing, a whole friends walk
  (`0x004AC369`): an enemy anywhere in the window beats an earlier friend.

Predicates: **1 friends** (`0x004B58E0`): a creature of my owner that is
not dying (body bit 21, `creature-death.md`), a closed door of any owner, an Arch Pillar
(object 94) of another owner or object 74; **2 enemies** (`0x004B5800`): a
creature whose owner is hostile to mine (`0x004BF390`) and not dying, or a
Turncoat; the same doors and objects; **any completed trap**, whoever owns it (re-read
2026-10-02); **3 both** (two walks, above); **4** a dead body (class 6).

**The overlap test (`0x004B5590`, read 2026-09-23)** is a box, not a circle: on each
axis the distance between the two things is strictly under **half the sum of their
radii**, and the height difference under the sum of their heights. The shot's radius
here is **twice** its `Radius` (`0x004B7E10`), 1638 for every creature shot; a
creature's is its footprint (STRONGLY INFERRED: the only radius it has); objects add zero
width (object vtable `0x0066D654`, `+0x3C` = `0x00402AD0`). Only an enemy trap gets width
0x800; any other trap adds zero. A door with `+0x10D` or `+0x109` set never
overlaps; a thing never overlaps itself. Sampled once a tick, so a shot at 3686 units a
tick can pass a standing creature between two positions where a 2048 one cannot.

**On a hit:** the hit-thing effect (`+0x67`) — on a creature the effect's `+0x133`
set to the creature's tag, so it follows the creature ([shot-effects.md](shot-effects.md) §2); the **hit-thing shot** (`+0x69`) inherits my target
position, data words, caster, target and possessed flag and is aimed at my target
position; **process event 0x4**; `DamageType` 7 → **contact damage** (§7);
per-class sounds; on a creature with `Flags` bit 8 (the flags dword `+0x43` mask `0x100`) the
creature's heading `+0xF4` is set to the angle distance of the shot's `+0xF4` from `0x400`
(`0x005119F0`), with its hit sound (`0x0048FF70`, `0xDB`), whether or not the damage collapsed it;
`Flags` bit 1 → health 0 (the shot dies). **No hit:** the shot probes ahead: the collide
function is called again at the start and after half the velocity (twice), a thing found there
cuts the velocity to the distance covered so far, and the start position is restored; the move
itself is the mover's (§6). **Training Target (STRONGLY INFERRED, 2026-12-13):**
nonforced collide types 1–4 with `CastByPosessed +0x151` search through `0x004B5980`:
class 2, type 29, layer other than 2. At `0x004ABE09` an overlap requests effect 1,
without hit, damage, bounce or target reaction; at `0x004AC1BF` the probe discards the result.
Only possessed free-aim action 15 sets the word (`0x004984D0`); chained shots inherit it.
Training action 31 (`0x00498870`), ordinary enemy, keeper and trap casts leave it clear.
Shipped Fireball 1 (flags 0x127, collide 2, process 0) reaches it; state 109 is no dependency.
Built by `ShotRules.FindTrainingTarget`/`ShotSystem`, with the existing flat overlap and
view-height approximation (Q398). Evidence, heading and the order deviation (DK2 runs the
per-tick damage and then the mover after Collide; ours moves first):
[shot-probe-and-hit-heading.md](shot-probe-and-hit-heading.md) (ADR-0741).

## 5. The flags, as read

`Flags` (`+0x43`): bit 0 dies on hitting solid; bit 1 dies on hitting a thing;
bit 2 health counts down each tick; bit 3 bounces off solid (slot `+0x60`, `0x004AB810`);
bit 4 is the lobbed launch (slot `+0x68`, `0x004B7E30`); bit 6 removes the trail at once on
teardown; bit 7 the creation effect gets my velocity; bit 8
turns a struck creature. Bit 5 launches a shot: a trap's fired at a target (`0x004A7FD0`) and
a door's, tested in the door code at `0x004A6390` (
`traps.md` §7); the Fireburst, Spike and gas clouds lack it.

`ShotProcessFlags` (`+0x3F`) are **events**: 0x40 first tick, 0x2 before each
move, 0x4 on hitting a thing, 0x8 on hitting solid, 0x80 at death. `0x004AD730
(event)`: with the bit set, the `ProcessType`'s routine runs and its result is
returned; with the bit clear, `0x004B32A0(shot, +0x52, owner, 1)` runs (Q397)
and 1 is returned. Bits 0x1 and 0x100 were not tested by any routine read (Q395).

## 6. Physics (`0x004B2030`, the moving-thing stepper), read for the shot's needs

Above the floor and not flying (`vtable+0x88`), gravity `GravityConstant`
(variable 130, 240) × 256 is added downward — the shot's hook applies it only
with `Mass` (Grenade 8192; every other creature shot 0, so **they fly flat**).
The drag hook `vtable+0x64`; force and transitive velocities summed; the step is
divided into `|v| >> 14 + 1` sub-steps, at most 16; each sub-step tests the next
spot (`vtable+0x200`) and lava/water; a blocked spot with slot `+0x84` set → health
0 and return 0 — slot `+0x84` is `0x00402AD0`, 0 for every shot — otherwise, without the
bounce slot `+0x60` (bit 3), return 0 (the solid hit of §4 step 7), and with it one part of the
velocity is halved and turned (y when the y-only step is refused, else x) and the tick goes on from the
last free sub-step (`ShotSystem.MoveBouncing`, hash 628). A shot slower
than 0x80 a tick returns 0 too. Each sub-step's position is set through
`0x004B5560`; the last position is the previous tick's.

## 7. Damage

**Contact, `DamageType` 7 (`0x004AC420(shot, thing, owner)`):** `damage =
+0x13D` (data1), **doubled in sniper mode** (`+0x165`); the target's slot `+0x34`
must allow. A creature: refused while its `+0x445` (invulnerable ticks, §8) is
set; **`AttackCategory` 4 (fire) on a creature below a fifth of its level-scaled
`Hp`, not standing on water (terrain flag bit 7), sets it on fire**
(`0x0048EBD0(creature, 10, owner)`, Q396). An object of type 74: a quarter of
the damage for categories 4 and 6, nothing otherwise; any other object or a
door of the shooter's own owner: nothing. Then `0x004B2CE0(target, −damage,
owner, 0)` — the melee blow's routine (`combat-fight-state.md` §4), so a heart's
killer is stamped the same way. **Nothing scales with the caster's level.**

**Area, per tick (`0x004AC3C0` by `DamageType`; 1 `0x004AC5A0`, 2 `0x004AC6D0`,
3 `0x004AC940`, 4 `0x004ACAF0`, 8 `0x004ACCA0`; 0, 5, 6, 7 nothing).** Type 2
(`0x004AC6D0`, STRONGLY INFERRED from the listing 2026-10-02): over the tiles within
±`data2` of me, clamped to the map, rows outer, each tile's thing chain in order,
every thing **not of my owner** — a creature with `+0x445` clear, any object, a
**trap or a door** unless my `AttackCategory` is 7 (gas) — within `data2` tiles
takes `d × (R − dist) / R` through the health routine, `R` and `dist` in position
units, where `d` starts as `data1` and **is overwritten by each result**
(`0x004AC8BF`), so each later thing in the tick takes less. Object 74's quarter only
gates the hit; the damage uses `d`. Ours: objects are not hit. Type 1, the Spike's
(`0x004AC5A0`, read 2026-10-02): over the tiles from my tile less `data2` to **below** it
plus `data2` on each axis — half-open, so `data2` 1 is the 2×2 square to the north-west —
in the map, a creature not of my owner with `+0x445` clear takes `data1` flat and object 74
`data1 / 2`; no falloff, no trap or door. Types 3 and 4 hit non-owner creatures with `+0x445` clear, doors and objects, not
traps, and format a debug *"Creature Damage, %d"* per non-owner creature visited. **3** ([`0x004AC940`](functions/004AC940.md)):
`data1 × remaining health (+0x40) / def+0x47` over a square of the definition's `+0x3B >> 12` tiles. **4**
([`0x004ACAF0`](functions/004ACAF0.md)): full `data1` every tick over a filled square that grows with age, not a
ring. **8** ([`0x004ACCA0`](functions/004ACCA0.md)): `data1` of dig work through `Tile_ApplyWork` on every diggable
wall in the `data2 >> 12` square, no things hit. None is built in `ShotRules`; the shipped-data gate below leaves them inert.

**Shipped-data gate (2026-12-11, STRONGLY INFERRED).** The repo's `KwdReader` /
`KwdAdditionalRecords.ParseShots` read all 408 `.kwd` and `.kld` files under
installed `Data/editor`. Only `Shots.kwd` contains SHOTS: 65 definitions,
DamageType counts **0: 40, 1: 1, 2: 10, 7: 14**. Types **3, 4, 5 and 8: zero**,
including overrides, so shipped play has no such defined shots; no names,
data defaults, radii or health divisors apply. The real-data test
`GameDatabaseTests.ShippedShotTables_UseOnlyDamageTypesZeroOneTwoAndSeven` pins
this inventory. Types 3/4/8 remain READ and unbuilt; no hash/save change.
Type 5 bypasses the per-tick dispatcher and calls square damage on its first
update (see [`0x004AB180`](functions/004AB180.md)); there is no conflict.

**The Firebomb's explosion hurts nobody in v1.70.** Action 16 writes the spell's two
words over the definition's defaults with no zero test (`0x00498A9D`), the hit shot
copies its parent's words unconditionally (`0x004AB433`), and the area handler reads
the shot's own `+0x141` (`0x004AC6DA`); the Firebomb spell's `ShotData2` is 0, so the
explosion chained on the hit has a zero radius. The Firebomb is a 600-point contact
hit with a display (STRONGLY INFERRED binary 2026-09-23; the owner recalls no splash, Q398).

## 8. Process types read (table at `0x0069E84F`, filled by `0x004AD1B0`)

Each runs with the shot as `this`; the target is `+0x147`, `t/s` variable 19.

| type | who | what it does |
|---|---|---|
| 3 | Modify Health (shot 4, the Heals' death shot and the keeper Heal's own shot; shot 43 Disruption) — `0x004ADB30` | a live creature target that is not `IsHorny`; a fire-category shot on one under a fifth of its health, not on water, ignites it ([shot-effects.md section5](shot-effects.md#5-the-inferno)); **shot 43** sets health to five percent of the level-scaled `Hp` (`health := 5% — health` through the health routine) or destroys a target already under it; **any other** heals `min(data1, max — health)` through the health routine, after an eligible target's idle request through `0x0048AD30(1)`; interruption guards and custody scope: [torture-captive-health.md](torture-captive-health.md) |
| 4 | Haste Creature (150, 15), Slow (20, 15), Imp Haste | `0x0048CAD0(creature, data1, data2)` — the speed modifier and its duration; then, faster than `def+0x5B4` → body bit 23 set, bit 16 clear, `+0x4DD` = data2; slower → bit 16 set, `+0x4DD` 0 |
| 5 | Cast Armour (80, 50) | creature `+0x443` = data1 |
| 8 | no shipped shot — `0x004AE7C0` | a creature target, dying or not, but no corpse: hunger + 5 × its level-scaled `HungerFill`; returns 0. Partial (Q1172 producer audit) ([record](functions/004AE7C0.md)) |
| 9 | Lightning (300) | `0x004B32A0(shot, +0x52, owner, 2)`; the target alive, an object only if an Arch Pillar or untagged; a creature whose second flag word `def+0x68A` bit 0 is set is immune; **damage data1, doubled on water**, through the health routine; then `+0x4E3` = 20 and, unless `PrisonOwner` (`+0x3CB`) is set, in resolved category 23, `IsHorny` or `Possessed`, `0x00491830(creature, 0xFF)`; detailed refusals: [Thunderbolt section 3](keeper-spell-thunderbolt.md#3-effect-and-limits--strongly-inferred) |
| 10 | Invulnerable (5) | creature `+0x445` = data1 × t/s — the word the melee blow and §7 refuse |
| 11 | Mistress and Fairy Freeze (10, 15) | `0x004B32A0(shot, +0x52, owner, 2)`; not `IsHorny` → `0x0048CB60(creature, data1 × t/s)` |
| 12 | (keeper) | effect 0x2F at the tile; a UI call for the local player |
| 15 | Chicken (keeper spell 11) — `0x004AE2A0` | a live, non-`IsImmuneToChicken` creature target: `ChickenTimer` `+0x44B` = data1 × t/s, then `SetState(96)` (`keeper-spell-inferno-chicken.md` §3) |
| 20 | the Invisibles (15) | creature `+0x44F` = data1 × t/s; `0x0045EE60(creature)` drops every attacker's hold on it and its targetable bit clears while the ticks run (`creature-status-effects.md` §2) |
| 28 | the Guided Bolts | every eighth turn the velocity is re-aimed at the target with the shot's speed; wired to event 0x4, the hit, only in the shipped flags, so it flies straight ([004AF3A0](functions/004AF3A0.md)) |
| 30 | Inferno (keeper spell 9) — `0x004AF660` | each tick before the move: every creature of any owner on non-solid tiles within data2 tiles, unless `CanWalkOnLava` without `CanFly`, takes data1 and one tick of burning; first tick at half the radius² (`keeper-spell-inferno-chicken.md` §4) |
| 34 | the Heals, Hail Storm, Skeleton Army | **instant**: the shot is moved onto the target and `+0x14D` forced, so §4a hits it this tick; no target or a room → health 0 |
| 35 | Drain (25) | `d = min(target health, data1% of its level-scaled Hp)`; the target loses `d` and the caster gains `d`, both through the health routine; refused on a dying target |

Read since, in `creature-status-effects.md` §2: 29 Reaper Fireball (the stun), 38 Poison
Spit. Read for the traps (2026-10-02, the table's entries 17 bytes from `0x0069E84F`, the
handler at +1): **12** `0x004AE120` the Alarm, message 47 to my owner with my tile, plus a
UI call for the local player; **21** `0x00484940` the Fear, a stub returning 0; **22**
`0x004AEBD0` the Boulder, object 74 made at me and rolled toward my target point, the trap on
my tile destroyed (built, [boulder.md](boulder.md)); **31** `0x004AF8E0` the gas, a threat at radius 2 that counts nobody and,
for damage type 0 only, workers kicked to state 210 — every shipped process-31 shot has
damage type 2; **39** `0x004B02E0` the Jack In The Box, data1 to the worker named by data2,
then a creature of type 0x2E in state 273, the trap destroyed (built, [jack-in-the-box.md](jack-in-the-box.md),
which also has the area damage's 32-bit arithmetic). Since recorded: **1** `0x004AD7A0`
(creature creation) and **17** `0x004AE990` (Wind: area turn, damage and knockdown; built, `Combat/WindRules.cs`). **37** `0x004B0050` the
Web (2026-10-04): `0x004B32A0` fear at the shot, then over the tiles within `+0x141`
of it, each creature strictly inside that radius other than the thing tagged at `+0x16D`
gets `0x0048CAD0(−90, +0x13D)`, `+0x4DD` = 0, and body bit 15 cleared and bit 16 set.
`0x0048CAD0` divides unsigned, so −90 writes the top speed (variable 19 `<< 12`), not a
slow. Slow sets the same bit 16, which `creature-status-effects.md` §2 reads as display;
what, if anything, holds a webbed creature is unread (HYPOTHESIS).
**18** Raise Dead `0x004AE880` (Ghidra 2026-11-20, STRONGLY INFERRED, OpenKeeper #1243): for every
class 6 thing on the shot's tile it makes a creature of type shot `+0x13D` for the shot's owner, plays
effect `0x144` and zeroes the body's lifetime, so the removal walk destroys it with its sound and burial (`0x004B1070`); no owner test. Built, `Combat/RaiseDeadRules.cs` ([record](functions/004AE880.md)).
**Shot 40** (Raise Dead): speed 2048, flags `0x23`, health 1, collide 4, process 18, `ShotProcessFlags` `0x4` (the hit
event, raised at `0x004ABFC1`), timed effect 286. **Shot 41** (Wind): `ShotProcessFlags` `0x2`, the per-tick pre-move event
(`0x004AB30F` in [`Shot_Update`](functions/004AB180.md)), speed 1024, health 128, flags `0x25`, collide 0; a creature's
Wind has no range cutoff (`+0x155` stays 0, [combat-spells.md](combat-spells.md) section 12). What makes a creature cast
Wind is built, and so is what makes one cast Raise Dead (Q886, [combat-acquisition.md](combat-acquisition.md) section 6.3); collide type 4 finds the first body in the finder's walk (`ShotRules.FindHit`, [`0x004AC390`](functions/004AC390.md)). On every non-forced finder hit `0x004AB830` copies the struck thing's position into the aim (`+0x131`), so Raise Dead raises on the struck body's tile; ours does it for creature, trap and body hits (`ShotSystem.AimAtHit`). A body hit also sounds `0x31A` in the shot's category at the body.
Unread: the buff table `0x006E4AC8` (Q394). Area damage types 3, 4 and 8 are read (section 7).

**The events.** `0x004AD730`'s five direct callers raise 0x40 (`0x004AB281`), 0x2
(`0x004AB30F`), 0x8 (`0x004AB4A5`), 0x80 (`0x004AB662`) and 0x4 (`0x004ABFC1`): none raises
0x1 or 0x100 through it (other readers of those bits were not searched). Type 28's
handler `0x004AF3A0` is referenced only from its table slot (`0x0069EA2C`).

## 9. The shipped creature shots, compressed

| shot | speed | hp | flags | collide | damage | process | data1 (spell overrides) |
|---|---|---|---|---|---|---|---|
| 1 Fireball, 47 Spit, 52 Reaper Fireball | 3686 | 60/50/128 | 0x127/0x127/0x123 | 2 | 7 | 0/0/29 | 300/150/300 |
| 12 Arrow, 11 Knives | 4915 | 40 | 0x127 | 2 | 7 | 0 | 300–450 |
| 16 Firebomb → 34 explosion on hit | 2048 | 128 | 0x123 | 2 | 7 → 2 | 0 | 600; explosion 250 in 3 tiles |
| 18 Grenade → 19 explosion | 1228, mass 8192 | 16 | 0x13C | 0 | 0 → 2 | 0 | 60 in 2 tiles |
| 23 Gas Missile → 55 cloud | 2048 | 16 | 0x123 | 2 | 0 → 2 | 0 → 31 | 100, cloud 50 in 2 tiles |
| 3 Gas Cloud (Bile Demon) | 4096 | 5 | 0x4 | 2 | 2 | 31 | 60 in 1 tile |
| 8 Freeze, 38 Slow, 6 Haste, 9 Armour, 7 Invulnerable, 22 Invisible | 2048–4096 | 1–76 | 0x23–0x27 | 2 / 1 for buffs | 0 | 11/4/4/5/10/20 | see §8 |
| 30 Lightning | 0 | 8 | 0x104 | 0 | 0 | 9 | 300 |
| 35 Guided Bolt, 36 Chicken Arrow, 43 Disruption | 2867/1638/2048 | 60/96/128 | 0x127/0x127/0x23 | 2 | 7 | 28/0/0 | 300/300/990 |
| 53 Heal, 37 Hail Storm, 54 Skeleton Army | 0 | 1 | 0x2 | 2 / 1 | 0 | 34 | 3000/10/9 |
| 42 Drain, 61 Web, 62 Poison Spit, 41 Cyclone, 40 Raise Dead | 2048/1024 | 128/16/20/128/1 | 0x27/0x23/0x123/0x25/0x23 | 2/2/2/0/4 | 0 | 35/37/38/17/18 | 25/15/200/3/9 |

Every creature shot has radius 819 (a fifth of a tile).

## 10. Built and not built

**Built (ADR-0167):** `ShotState` is the thing, `ShotSystem` its tick after the
creatures have moved, `ShotRules` its rules: §3's launch at `Speed` a tick along the
line to the aim; §4's order — a hit, else the probe ahead (ADR-0741) and two half-steps refused by solid
tiles, a bounce for flags bit 3, else a stop that kills a bit-0 shot; the lifetime
counting down; death chaining the death shot, none for a shot the world stopped;
§4a's collide classes over creatures by alliance and owner, in the finder's tile order (ADR-0754); §7's
contact damage flat and the type-2 linear area; chained hit shots inheriting the data
words. Corrections from the build's last read: flags **bit 3 bounces** (slot `+0x60`,
`0x004AB810`), **bit 4 is the lobbed launch** (slot `+0x68`, the `+0x400` of §3), a
**zero mass flies** (slot `+0x88`, `0x004B7E40`), slot `+0x84` returns 0 for every shot,
and air friction scales the velocity by `(4096 — AirFriction) / 4096` a tick, no
lower than a half.

**Built since (ADR-0168):** §4's process events 0x40 (first tick) and 0x4 (the thing
struck, written into the target word first) for the nine types with a creature side
(`creature-status-effects.md`); §7's invulnerable refusal and the health routine's
multipliers on contact and area damage. **(ADR-0170):** the pre-move event 0x2 with the
instant handler 34 (the shot moved onto its target, dying with no live one) and the Modify
Health handler 3 (§8, the heal and the Disruption); the finder's overlap box (§4a).
**(ADR-0287):** §4a's forced collision as `ShotState.ForcedCollision`, set by the instant
handler and a keeper's cast at a thing, hitting the target tag if live and spent either way;
handler 3's `SetState(1)` with its four exclusions (`keeper-spell-casting.md` §4).
**(hash/save 614):** the solid-hit event 0x8 is raised for a stopped and for a standing shot, and handler 8 (hunger, §8) is
the one handler whose 0 result ends the update, where DK2 tests it at `0x004AB314`, `0x004AB4AA` and `0x004AB667`
([004AB180](functions/004AB180.md)).
**(ADR-0596):** shot view requests and trail lifetime are built without changing gameplay,
state hashing or simulation draws. Scope, restored-pose fallback and remaining effect-engine
work: [shot-effects.md section7](shot-effects.md#7-ours).

**Remaining approximations (Q398):** a creature's targeted cast keeps a height and a pitched,
massless climb read by possessed picks and live-creature overlap (ADR-0728);
[004B5590](functions/004B5590.md) tracks the overlap implementation and remaining target-class gaps.
Gravity, the lob and the floor stop are not built; the finder's chain holds only creatures and traps in ours, with a trap ranked after its tile's creatures and a
creature's rank possibly a turn stale (ASSUMED, ADR-0754, Q761);
objects and bodies as things hit (doors since ADR-0318, traps since ADR-0326) — a shot sent at a heart strikes within a
quarter tile of its tile (ours, a stand-in: Q363); process type 28 (guided) and the unread
ones (Q394, Q395); a stopped or standing shot counts its lifetime down where DK2's physics returns 0 and does
not. Process 34 retains its early gameplay removal, with its native view tail projected separately
(ADR-0596). **Thing order (2026-10-04):** `0x004B7830` updates list 0 (creatures)
before list 1 (shots, kind 1 from `0x004AAC90`), each newest first (`0x004B4A10` links at
the head, the next pointer read after each update), so a creature-fired shot should move
the turn it is made (STRONGLY INFERRED 2026-10-26: every shot is linked kind 1 through `0x004AAC90`, see
[004B7830](functions/004B7830.md); a shot created after list 1 has been walked first updates the next turn), as ours
does for a creature-fired shot; ours walks `world.Shots` newest first too (ADR-0367). Every shot creator ours builds
was checked on 2026-10-27 (ADR-0551). Same turn: a creature's spell and free-aim shots (`CombatSystem`) and
its training spell (`TrainingStep.PollAction`), all before `ShotSystem`.
Next turn: our trap firing (`TrapSystem`, and a boulder strike setting one off), after it, which matches DK2's
`Trap_Update` `0x004A8C54` and `Trap_TriggerPropagate` `0x004A90A2`/`0x004A9210` (list 3) and the boulder strike
`0x004A0B58` (object list 2); and a chained or death shot, made while `ShotSystem` walks its snapshot. DK2 also has a same-turn creature-disarm path ours does not build
(`State206_DisarmAttempt` `0x00458F60` -> `0x004590BB` -> `Trap_FireAt`, list 0). The packet-driven trap slap
now fires before the sweep through `HandSystem`; see [Trap_OnSlapped](functions/004A7E70.md). **The Jack's explosion:** DK2 makes shot `0x41` in
`Thing_ModifyHealth` (`0x004B3132`) whenever a dying type `0x2E` is hit, from any caller; ours makes it only in
`JackInTheBoxSystem` (before `ShotSystem`) when the Jack's health is <= 0 (`JackInTheBoxRules.Explode`). Killed by
the travel toll or in melee (list 0), it is made the same turn in both. Killed by a shot (list 1) or a trap (list 3),
DK2 makes the shot that turn and first moves it the next; ours explodes it the next tick and moves it that tick, so the
first update lands on the same tick but DK2's explosion is made a turn earlier than ours. **Not accounted:** the
`Shot_Create` caller `0x004A32C6` (shot `0x3F`, an unnamed thing-update function using fields `+0x13E`, `+0x14E`,
`+0x14A` and sound `0x2F9`); its list and role are unread. The Bile Demon's idle shot (`CreatureJobSystem`) is made in
the creature sweep, before `ShotSystem`, so it moves the turn it is made (ADR-0551, ADR-0554). A player's cast moves the turn it is
made, as packet actions are dispatched before the sweep ([005119C0](functions/005119C0.md), HYPOTHESIS). The
computer keeper casts from the player frame, which in DK2 is after the sweep; its commands reach ours at
the head of the next tick, before the shots. Ours makes no door-fired shot.

## Confidence

**STRONGLY INFERRED (binary):** §1 creation and defaults; §2's mapping; §3's launch
arithmetic; §4's order and every branch; §4a's finder, predicates and hit
handling; §7 contact and type-2 area arithmetic; §8's ten handlers as tabled.

**STRONGLY INFERRED (data):** §9 and the radius.


**STRONGLY INFERRED (binary, 2026-11-12):** §4a's finder window, tile and chain order,
first match, self-target branch and type 3's two walks (ADR-0754). **ASSUMED:** where a trap and
a creature already on its tile stand in the chain (Q761).


**STRONGLY INFERRED (binary, 2026-10-04):** §8's Web body and the five raised events; §10's list
order and shot kind.

**UNKNOWN:** Q395 (handler 18, body bit 16), Q397 (`0x004B32A0` with the never-loaded word
`+0x52`).
