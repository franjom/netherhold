---
systems: [art-assets, presentation-unity]
---
# How DK2 draws a placed object

**Status (2026-10-10, claude):** draft. Read from DKII.EXE by decompile and disassembly;
each claim names its function. Confidence words as in AGENTS.md. The object thing's
field names are in `object-thing-object.md`; the definition loader is `0x0049DD60`.

## 1. The draw path

**STRONGLY INFERRED.** The per-tile presentation pass `0x0043CC30` walks both thing chains of the
tile and, for each thing whose vtable `+0x18` and `+0x34` tests pass and which is in sight
(or has thing `+0x90` bit `0x10`), calls the render sink's slot `+0xEC` (sink vtable
`0x00670574`, so `0x00599C10`) with the tile and the thing.

`0x00599C10` asks the thing for two pointers through its vtable — slot `+0x54`
(`0x004B5D50`, returns `&thing+0x102`) and slot `+0x2C` (`0x004B5D40`, returns
`&thing+0xF6`) — and calls `0x0059B880` on the thing's RenderInfo (`thing+0x44`) with
`&+0xF6`, `&+0x1A`, `&+0x102`, `&+0xF4` and the thing. It then calls `0x005953D0` (not read).

`0x0059B880` is the draw dispatcher. It draws nothing unless the installed runtime art
(RenderInfo `+0x28`) has runtime flag bit 0 (loaded) **and** RenderInfo `+0xAF` bit 0 is set
(the draw bit; thing `+0xF3`). It then switches on the art's type byte (`+0xA`):

| type | routine |
|---|---|
| 5 (static mesh) | `0x0059CCF0` |
| 6 (animated mesh) | `0x0059C880`, then `0x004B4550` if flag 4 |
| 4 | `0x0059D010` (not read) |
| 1, 2, 3 with runtime flag `0x100` | `0x0059C720` (not read) |
| 1, 2, 3 otherwise | `0x0059C360` (not read) |
| 7 | `0x0059C2A0` then `0x005A01A0` (not read) |

An art with runtime flag `0x40000` is skipped entirely while the global `0x00759ADC` is 0.

## 2. The art slots

The file record has nine 84-byte ArtResources at `+0x20` (name 64, flags u32 at `+0x40`,
12 value bytes at `+0x44`, type at `+0x50`, bytes `+0x51`/`+0x52`). The runtime definition
has **eight** 27-byte slots, filled by `0x00504D80` (`0x0049DD60`, **STRONGLY INFERRED**):

| runtime slot (def offset) | file art | use found |
|---|---|---|
| 0 (`+0x00`) | #1 | GUI icon by its data (`gui\rooms\Treasury`); use not traced |
| 1 (`+0x1B`) | #4 | not traced |
| 2 (`+0x36`) | #3 | **the in-hand mesh** (§3) |
| 3 (`+0x51`) | #0 | **the floor art**, installed by `Object_Init` |
| 4–7 (`+0x6C`, `+0x87`, `+0xA2`, `+0xBD`) | #5–#8 | state art, `0x0049BD00(n)` = slot n+4 |

File art #2 (`ObjectIcons#N`) is not loaded into any slot by `0x0049DD60`. When a slot's
flags have bit 8 or bit `0x10`, the loader also loads `<name>Start` / `<name>End` (strings
`%sStart`, `%sEnd` in the binary) into slot `+0x13` / `+0x17`. For ObjectId 8 (Torture
Wheel) and 61 (Electric Chair) the floor art's name gets a `g_` prefix unless
`0x00759ADC` is 1.

## 3. Which art is drawn

- **Default: file art #0.** `Object_Init` (`0x0049B1C0`) installs def `+0x51` into the
  RenderInfo through `0x004B37D0` (scalar `0x1000`, animation id 0, immediate). **STRONGLY INFERRED.**
- **Gold on the floor (ids 1 Gold, 2 Gold Bag): one mesh, scaled by GoldHeld** (§5). No art
  switch. **STRONGLY INFERRED** (`0x0049C760`).
- **Treasury and Heart gold (Gold Pile 1): art by fill.** `0x004F4440` (it requires def
  `+0xF4` bit `0x40`, which Gold, Gold Bag and Gold Pile 1 all carry), called by the three
  store/deposit routines `0x004F3C60`,
  `0x004F4090`, `0x004F4510`, takes the tile cap — `MaxGoldPerDungeonHeartTile` (1000) for a
  room of type 5 with `+0x9A` bit 0 clear, else `MaxGoldPerTreasuryTile` (3000) — and
  installs: GoldHeld < cap/3 → file art #5 (`Gold Urn1`); < 2·cap/3 → #6 (`Gold Urn2`);
  else #0 (`Gold Chest`), each only if that slot is loaded. Treasury: 0–999, 1000–1999,
  2000+; Heart: 0–332, 333–665, 666+. #7 `Gold Chest2` is not chosen here. **STRONGLY INFERRED.**
- **In the hand:** the hand's pick-up visual `0x0040D670` installs def `+0x36` (file art #3)
  into the hand's own RenderInfo for an object without def flag `0x40`; a creature gets its
  definition's art 11 instead (`0x00494860(0xB)`), not the floor mesh. **STRONGLY INFERRED.** An object *with* flag `0x40` (the three gold objects among them)
  gets no art from this routine; what the hand shows for gold: not read. Built for the creature
  only, `HeldCreatureDangle` ([hand-cursor-rendering.md](hand-cursor-rendering.md#the-held-creature-hangs-from-the-pointer-strongly-inferred-binary-2026-12-04)); an object's art #3 is not built (Q897).
- **Chicken, coop, egg, book case, training dummy, beds:** §8.
- **Call To Arms (id 10):** `0x0049C6A0` and `0x0049BC00` test type 10 and install file art
  #7 or #5–#7 by process state; the process-state handlers `0x0049FBA0` and `0x0049FDC0`
  install #5 and #6. Live selectors are state12 floor0, states13/14 art5,
  state15 art7, and states20/19 art6. Post-load restoration differs for19/20
  (art7). The activation and removal handlers wait for ended/wrapped art flags;
  state14 keeps its loop while recalling. **STRONGLY INFERRED**, 2026-10-11.
- **Dungeon Heart (id 13):** its art #0 is `Dungeon centre`, type 6, 70 frames at 30 fps,
  flags `0x201`. `Object_Init` installs the floor resource with scalar 4096;
  `0x004B37D0` stops looping only for flag `0x80`, absent here. Rechecked in the
  binary on 2026-10-11. The classic Heart now plays this loop (ADR-0437), for both
  room decorations and represented objects; arches and steps remain static.
  Its real decoded vertices differ between phases 0 and 0.5. The health-dependent
  pulse, vertical scale and material texture selection are established in
  heart-health-visuals.md; that document also bounds the separately loaded decay meshes.

## 4. Position and rotation

**Position: STRONGLY INFERRED.** `0x0059C2A0` builds two points, one from thing `+0xF6/+0xFA/+0xFE`
and one from the position `+0x1A/+0x1E/+0x22`, each plus the RenderInfo offset words
`+0x51/+0x53/+0x55` (zeroed on install), divided by 4096, the third component negated. The
object is drawn at **its own coordinates, not the tile centre**, in 12.12 fixed point
(`0x1000` = one tile). `Object_Init` copies `+0x1A..+0x24` into `+0xF6..+0x100`.
STRONGLY INFERRED: `+0xF6` and `+0x102` are the previous turn's position and heading, and
the engine interpolates between the two.

Height is whatever `+0x22` holds; the draw adds nothing. A resting object sits at its
tile's floor height (`Tile_FloorHeight` `0x004545C0`: `0x1000` on ordinary floor, Hatchery
`0xE00`, Temple 0, Graveyard/Crypt `0xF00`, Combat Pit `0x400`, bridges `0x1199`) because
`Object_FallAndLand` (`0x0049EF90`) drops it until it reaches that height. STRONGLY INFERRED.

**Rotation: STRONGLY INFERRED.** Yaw comes from the heading word thing `+0xF4` (and `+0x102`):
radians = −(h + 0x400) · π / 1024, so **2048 units per turn** with a half-turn offset.
Under the row-vector matrices below and the `(x, −z, −y)` frame conversion, Unity yaw is
**+(h + 0x400)**, pitch is negative and roll positive. The half-turn is required: at Prison
heading 0x400 the shipped door and bar face the south cell entrance with identity rotation.
Two more RenderInfo words, `+0x20` and `+0x24`, are passed as angles × −π/1024; `+0x22`
is not used by the mesh draw. The hand's hover jitter `0x004B4430` (a hovered special only,
definition `+0xF4` bit 2) keeps all three within `0x7FF`. `Object_Init` zeroes `+0xF4` and `+0x102`.

**Axes and order: STRONGLY INFERRED** (2026-10-10). RenderInfo is thing `+0x44`, so thing `+0x64` is
`+0x20`, `+0x68` is `+0x24`, and thing `+0x95/+0x97/+0x99` are the offsets `+0x51/+0x53/+0x55`.
`0x00580480` builds per-axis matrices with `0x0041C580` (axis 0 X, 1 Y, 2 Z), each angle
interpolated between previous and current, and multiplies them with `0x00594CB0`
(out = B·A) into M = S · Rx(`+0x20`) · Ry(`+0x24`) · Rz(yaw), S = diag(`+4`, `+8`, `+4`)/4096.
Vertices are row vectors (`0x00594DB0`: v·M, used by `0x00580EC0`). So a mesh is scaled, turned
about its own X by `+0x20`, then about Y by `+0x24`, then yawed about the vertical Z. The engine
frame has Z down (height negated); a model's floor is z 0 and its top negative z. The
`+0x51..+0x55` offsets are added to the point in world axes, unrotated, height before the
negation (so a positive `+0x99` lifts).

Applied (mesh bounds read from `Meshes.WAD`): `Torture_Wheel_Wall` is a disc of radius 0.364 in
model X–Z, 0.036..0.11 thick along +Y. With `+0x64 = 0x600` (−1.5π, row-vector y' = z, z' = −y)
the floor wheel lies **flat**, 0.04..0.11 tile above its point, and its heading spins it about
the vertical. A wall wheel (`+0x64 = 0`) stands upright, lifted half a tile by `+0x99 = 0x800`,
and state `0x1E` turns `+0x68`, the disc's own axle.

## 5. Scale

**STRONGLY INFERRED.** The mesh draw uses RenderInfo `+0x04` and `+0x08` (thing `+0x48`, `+0x4C`)
divided by 4096; 4096 is 1.0. The animated draw `0x0059C880` passes them as (`+4`, `+4`, `+8`) (`0x0059CCA1`), so `+8` scales model Z, the height. The other mesh draws were not reread; §4 has (`+4`, `+8`, `+4`) for `0x00580480`.

- Installing a type-5 art (`0x004B37D0`) sets both to the art's value at file `+0x44`
  (runtime `+0`) unless RenderInfo `+0x4E` bit `0x40` is set. Every type-5 object art read
  (Gold Pile, Gold Bag1, Gold Chest, the Urns, Anvil, Skull, …) holds **4096**.
- **Gold and Gold Bag:** `Object_AddGold` sets both to `0x800 + floor(GoldHeld / 2)` while
  GoldHeld < 5000, else `0x11C4` (4548) — a scale of 0.5 at zero rising to 1.11 at 5000,
  continuous at the cap — and zeroes the ramp steps `+0x14/+0x18`.
- **Chicken:** `Object_Init` sets both to `0x1000 + random(0x800)` — 1.0 to 1.5 — before
  installing its type-6 art, which does not reset them. The saved simulation birth
  scale is [built at 439](chicken-birth-clock.md); presentation does not yet consume it.
- `0x004B3B40` (every animation tick) ramps `+4`/`+8` toward `+0xC`/`+0x10` by the steps
  `+0x14`/`+0x18`; who sets a ramp for an object: not traced.
- The definition's Width/Height (`+0xF8`/`+0xFA`) are **not** read by the draw path above.

Tint and alpha: bytes RenderInfo `+0x48..+0x4A` (RGB) and `+0x4B` (alpha) are passed ÷255.

## 6. Resource flags the draw tests

Runtime flags = file flags | (type ≠ 0). Proved by use (names only where the binary has them):

| bit | where | effect |
|---|---|---|
| `0x1` | `0x0059B880` | art loaded; not drawn without it |
| `0x4` | `0x004B37D0`, `0x004B3AD0`, `0x0059CCF0` | texture animation: phase `+0x34` advances by `0x1000/frames` (type 5: frames = file `+0x48`) and is passed to the mesh draw |
| `0x8` | loader, `0x004B37D0`, `0x004B3C10` | start segment `<name>Start` played first |
| `0x10` | loader, `0x004B3C10` | end segment `<name>End` played after the main loop |
| `0x20` | `0x004B37D0` | random starting texture phase, `random(frames) · 0x1000/frames` |
| `0x80` | `0x004B37D0` | with type 6 or flag 4, sets RenderInfo `+0xAD` bit 3, which the dumper names **StopLooping** |
| `0x100` | `0x0059B880` | types 1–3 drawn by `0x0059C720` instead of `0x0059C360` |
| `0x200` | `0x0059CCF0`, `0x0059C880` | ORs `0x4000` into the engine flags |
| `0x400` | `0x004B37D0` | 50% chance to swap in an art from a creature's definition (`+0x370`, `+0x46E`) |
| `0x10000` | `0x0043BE7D` | while the Hand hovers the thing, texture phase forced to `0xFFF`: the last texture ([gold-hover-and-sparkle.md](gold-hover-and-sparkle.md) §1) |
| `0x40000` | `0x0059B880` | skipped while `0x00759ADC` is 0 |

Bits `0x2` and `0x40` are **not tested** anywhere on the object draw path read here;
whether something else tests them: UNKNOWN.

## 7. Animated objects on the floor

**STRONGLY INFERRED.** A type-6 floor art plays on the floor: the object update calls the
RenderInfo tick `0x004B3AD0`, which runs `0x004B3C10` for type 6. Install resets the phase
`+0x94` to 0, so the main loop starts at **frame 0** (the random-start bit affects only the
texture phase, §6). The phase is a 0..`0x1000` fraction of the segment, advanced per turn by
the rate from `0x004B41E0` (frames, fps at runtime `+6`/`+4`, turns per second). At the end
it wraps if `+0xAD` bit 0 is set and StopLooping is not; otherwise it plays the end segment
(flag `0x10`) or holds the last frame and installs the queued art (`+0x2C`), if any. The
type-6 draw `0x0059C880` blends the current and next frame by the phase.

## 8. Furniture, eggs and chickens

Object process states run their handler from the table `0x0049E600` fills (state *s* at
`0x006E4B3C + s·0x14`). The art each one installs, read 2026-10-10:

**Sleeping in a bed (STRONGLY INFERRED).** Creature state 83 (`0x0046FA60`) does the presentation
for every sleeper, and only when the creature's own art 12 (`0x00494860(0xC)`) is loaded and a
world hand-membership call on the bed (at `0x0046FAF9`, [record](functions/0050E420.md)) returns 0:
- *Ordinary bed:* the bed's draw bit is cleared (the bed is hidden) unless the creature's
  LairObjectId (`+0x771`) is 6, the Hero Creature Bed. The creature stays drawn and runs
  creature action 24 (its own sleep clip). On waking, both draw bits are set and the creature
  is put at the bed's own position plus an offset of at most one unit (a 16.16 table entry at
  angle `(−410·h) & 0x7FF` shifted down 16, no radius; `0x0046FD71..0x0046FDD9`), not in front
  of it.
- *Mistress bed (object 23):* on the first turn it installs the bed's file art #7
  `door_opens`; normalized 12.12 phase greater than 25 moves the Mistress onto
  the bed (the shipped clip crosses this on its first advance). When it ends it sets her draw
  bit, clears the bed's, and starts action 24. On waking it goes to state 84.
- **State 84:** native handler verdict and exit-art evidence live in
  [0046FE90](functions/0046FE90.md). The built adapter and its completion pose
  are described in [object-drawing.md section 8.1](object-drawing.md#81-state-84-adapter-adr-0586).
- **A bed's #5 swing:** no bed-specific installer was found. The generic "struck"
  state 18 (`0x004A13F0`) would install any object's #5. Beds also hold the swing in file
  #3, the in-hand art the hand installs (§3), so a bed in the hand swings. Whether a bed's
  #5 ever plays on the floor: UNKNOWN.

**Book Case (64): STRONGLY INFERRED.** `Room_Rebuild` (`0x004EE6A5` arm) picks n = 0..2 from the
tile-coordinate selector and installs def + (n+4)·0x1B: file art #5, #6 or #7
(`book_case1..3`). It stores n at `+0x14A` and sets the heading to `(y & 1) << 10`.
Books and research play no part. #0 and #8 `book_case4` are not chosen there.

**Coop (35) and Egg (47), STRONGLY INFERRED.** `Hatchery_LayEgg` (`0x004DE620`, `hatchery.md` §3) has two paths.
- *Coop path, the room full:* coop state 29 and egg state 24; the lay routine sets both.
  - State 29 (`0x004A1BD0`) installs the coop's #5 `Coup-Wobble(Give_Birth)` (77 frames
    at 15 fps), then #0 when it ends.
  - The egg is created hidden. State 24 (`0x004A21C0`) waits 4 s (4 × turns per second).
    It then shows the egg at z `0x13E8`, heading = the coop's + `random(0x100)` − 0x80, and
    launches it (0x6000 along the heading, 0x3000 up). In flight it adds 0x40 per turn to
    three RenderInfo angles. Landed (|vx|+|vy| ≤ 0x1000), it goes to state 32.
- *Free-tile path, capacity left:* the egg goes straight to state 32 with #0, installed fresh in the room pass and not
  advanced on its lay turn; the clip first advances next turn ([chicken-birth-clock.md](chicken-birth-clock.md), ADR-0791).
- State 32 (`0x004A1CF0`): while #0 `Egg-Hatch_Start` (45 frames at 30 fps) is installed
  and RenderInfo `+0xAD` bits 1–2 report it ended or wrapped, it installs #5
  `Egg-Hatch_End`. On the next turn, with any other art installed, it creates the Chicken
  and destroys the egg, with no wait for #5 to finish; the chicken survives only on a non-solid tile its egg's keeper owns (`0x004A1D62`-`0x004A1F26`, `HatcheryRules.TryHatch`). STRONGLY INFERRED read; worth checking by eye.
  Whether bit 2 is ever cleared after the first wrap: not checked.

**Chicken (9).** State 8 (`0x004A24A0`) shows #5 `Eat`, or #6 `Scared` when `+0x152` is
set, for random(16)+8 counts, then #0 `Walk`. State 25 (`0x004A17E0`, no type test) flees
with #6 and returns to #0 when slowed. Nothing read installs #7 `Idle`: UNKNOWN.

**Training Dummy (14): STRONGLY INFERRED.** The training blow (`0x00498CA0`) sets state 18
(`0x004A13F0`). It installs #5 `Recoil_back` if loaded (sound 0x311 for type 14), spins the
heading with a decaying speed until below 0x40 per turn, and reinstalls #0 when the clip ends. It runs in the object pass in thing
order (the update order below), so its first `random(2)` falls among the birds' draws (Q803, ADR-0795).

The same pattern elsewhere: object 109 states 44/45 (#0, #5 played once, toggled by
`0x004E35C0`); the Prison door object 116 states 46/47 (#0, toggled by `0x004E3680`);
object 95 states 48/49 (#5, #6 while playing; [setter and playback boundary](functions/004D6890.md)).
The classic Prison door view retains its opening stamp and plays #0 once
when the simulated door opens; its closing lifecycle is not yet modelled (ADR-0438).

**Object update order (STRONGLY INFERRED, 2026-10-11).** `0x0049BD20` runs the process,
then physical movement (`0x004B2030`), then animation (`0x004B3AD0`). The process runner `0x0049EED0` has no type test, and the one object vtable's slot 0x14 reaches it for every object the thing sweep visits, so every object type's process state, state 18 included, runs in the sweep's object pass in thing order (STRONGLY INFERRED, ADR-0795). The object
vtable `0x0066D654` has ground response `0x0049CD70` at +0x64 and mass test
`0x004B7230` at +0x88. Mass's runtime low signed word zero suppresses gravity.
Gravity subtracts variable 130 × 256 from persistent vertical velocity while
above the floor. An Egg on the floor with horizontal speed sum above 4096 adds
a temporary upward impulse 12288. Other ground objects clear vertical velocity.

During state 24's wait, `0x004DEA50` requires a room and a Coop on the Egg's
tile, restores the Coop point at z 5096, and adds temporary vertical velocity
`gravity × 256 − persistent vertical velocity`. Physics then cancels that
temporary velocity against gravity. On turn 16, the launch impulse is added
before the same physics pass; the persistent vertical velocity still includes
the previous gravity accumulation. This is not a conventional ballistic reset.

Physical velocity is the sum of persistent (+0x104..0x10C) and temporary
(+0x110..0x118) vectors. Motion uses that sum divided by 16, subdivided by
`min(16, (vector length >> 14) + 1)`. Solid collision first offers the object's
[break callback](functions/0049CD00.md); without a break it reflects the blocked
horizontal component at half speed and continues the remaining substeps.
Afterward horizontal components retain `(4096 − low-word air friction)/4096`,
truncated toward zero; a negative multiplier becomes 2048. Vertical velocity
is restored without this drag. `0x004B5020` clamps below-floor position and
clears an Object's vertical velocity; positions above 12288 become 8192.

**Built:** state 29's Coop clip, state 32's two Egg arts and one-turn hatch-end
lifetime, with [art-stamp retention and birth draws at 439](chicken-birth-clock.md);
state 24's hidden wait, launch and tumbling, state 18's recoil and
decaying heading, Casino setting clips with their final poses, and Call to Arms
activation, recall and removal. Integer
animation metadata comes from the nine file resources. A slapped object other than an Egg slides and reflects through `ObjectPhysicsRules` (hash 635; gravity and the floor response stay open, Q949). Launch collisions use
the engine's terrain solids, with the [Egg break callback and bird interleaving](neutral-ambient-effect.md#built-at431-adr-0699) built at431. Original voxel volumes, liquid contacts and floor
geometry outside the Hatchery remain absent. The Hatchery ground zones follow
`0x004545C0`; other room floors retain the engine's existing approximation.

### 8.1 State 84 adapter (ADR-0586)

State 84 is built in `CreatureSleepSystem`, with classic bed/creature drawing in
`WorldView`. The native verdict is [0046FE90](functions/0046FE90.md); Q685 owns
the remaining native timing and resource questions. Completion uses
`FirstCycleHoldTicks` and `StateEnteredTick`, an inferred clock. Saved and hashed
`LastBedExitTick` (default -1) selects a static first walk pose for the completion
simulation turn only; several rendered frames can occur in that turn. Other
idle actors keep their existing selection. Tests: `MistressBedExitTests` and
`ObjectPlacementTests.MistressBedExitUsesTheInferredClipClockAndRestoresBothOnCompletion`.

## 9. Torture victims on wheels

**STRONGLY INFERRED (2026-10-10, 0x00484110 and 0x00484590).** Strapping places the creature
at its device's point and starts action 36, using creature art 17. This is catalogue
slot 16, `Mis_Torture` for both Mistresses; its mesh contains the body, not the wheel.
Wall victims face inward with the device, roll about its axle, and get draw height
`0x800`; numeric mode 1 also moves their drawing `0x1C2` inward. Floor victims are
placed at the tile centre with z 0, then `0x004B5020` clamps them up to floor height.
They pitch `0x600` and spin with the wheel; mode 1 adds draw height `0x200`.
The mode global is the "Torture Details" option, 1 by default
([torture devices](sound-effects-combat.md#6-the-torture-devices)).

**Electric Chair (STRONGLY INFERRED, 2026-12-03).** 130 and 131 put a floor-slot chair's victim
at the tile's centre with z 0, heading 0 and no draw offsets, and 131 starts action 37 on art 25
(`wiz-elec` for a Wizard). While a pulse holds the victim's variant byte the chooser shows an
electrocute art instead: the creature's own where its record names one (Bile Demon, Salamander,
Maiden), else the world's `Electrocute1` to `Electrocute6` by variant
([0048BE50](functions/0048BE50.md)).

**Built:** simulation attachment uses the device's wall position ([timing and admission](functions/00484110.md)); the classic view
draws the first torture frame with the wheel's transforms and mode-1 offsets. Ordinary
floor therefore draws the victim at `0x1200`, a wall wheel at `0x1800`. Full clip
playback remains classic look step 4. Chair pulse/variant simulation is built
([scope](creature-action-table.md#torture-actions3637-implementation)), and the view gives a
chair's victim its seated `electrocuted` model (art 25, a still, so also the model drawn) or the `electrocute_flash_N` clip while a pulse holds.
Built: the chair's sparks while `TortureChairPulse` holds ([record](functions/005A3AA0.md); rate Q896).
Unbuilt: the pulse art's per-turn restart and scale (Q895), the `g_` art and hidden device. ADR-0420.

## 10. Flat sprites

Read 2026-10-16. STRONGLY INFERRED. `0x0059B880` sends any art other than types 4, 5 and 6
whose resource flags have `0x100` to `0x0059C720` (`0x0059BAA7`), before the
billboard `0x0059C360`; the shipped elements with the flag are 2 of type 2 and 12
of type 3.
`0x0059C720` takes the thing's point (`Draw_ThingPoints`), the heading as −h·π/1024, the
RenderInfo scale `+4`/4096 and the tint `+0x48..+0x4A` and alpha `+0x4B` ÷255, and
the texture phase under flag 4, into the draw item `0x0057FAF0` (vtable
`0x0066FCF4`). Its draw `0x0057FB80` lays a square of corners (−s,−s), (s,−s),
(s,s), (−s,s), s the scale, in the x-y plane, with UVs (0,0), (1,0), (1,1), (0,1).
The turn: `Mat3_SetAxisRotation(2, a)` (`0x0041C580`) with the row transform
`0x00594DB0` turns clockwise by a, and a is −h·π/1024, so the square turns
counter-clockwise by h·π/1024 in the DK2 x-y plane. It lights
each corner by the tint ×255 plus the radial term of the nearby lights at the
centre (`0x0057C080`, see Sprite light below). No descriptor dimension enters its size. Fourteen shipped
effect elements carry the flag: the Heart plug's overlay (407) and static (383),
blood pools, the fire ring, the Portal's white disc, the inferno carpet, the
Horny end rings, the arch mist. Built (ADR-0492 amendment, ADR-0493): the Unity
effects renderer draws them so, lit as below. Unread: the texture and frame pick
(vtable slot 2, `0x0057FF30`, whose lighting is read below, through `0x0057C780` and `0x0057F090`; ours takes
the particle's age through the stored frames as the billboards do).

**Billboards** (read 2026-10-17, STRONGLY INFERRED). `0x0059C360` sizes a camera-facing
sprite as scale `+4` × descriptor width and scale `+8` × descriptor height
(`Fixed_Multiply`, then /4096: tiles), and with art flag `0x40` moves it by half
its height on the camera's vertical (`+0x59`/4096 − h/2; `+0x57` is the
horizontal offset). Its item `0x0057F1E0` (vtable `0x0066FCCC`) is drawn by
`0x0057F3D0` as a quad of ±w/2 by ±h/2 about the point in camera space, turned
by `+0x10`. So a billboard spans the full product and a flat square twice its
scale: both of ours match. 496 of the 511 effect sprites have a 4096 × 4096
descriptor; the rest (drips, eye glow, door flames among them) now take theirs.
The six with flag `0x40` are flames, splashes and a mist, so the shift is drawn
as a lift onto the point. STRONGLY INFERRED: `0x0057F3D0` gives the corner with the
smaller camera y the UV v 0, the image's top row in D3D, so camera y runs down and
−h/2 raises the quad; `0x00594E10`'s axes are not read. The shipped flame frames are upright, so a billboard draws unflipped: Godot's `TorchFlames` does, while Unity's `ClassicTorchFlames` sets `SpriteRenderer.flipY`, which `ClassicEffect.shader` never applies (URP applies it only in its own sprite shaders), so Unity's wall flames drew upside down until 2026-11-17, when it began loading the frames bottom row first instead. Both scales come from one
value for an effect element (`0x00435F20` sets the width and height targets
alike), and the offset words `+0x51..+0x59` are zeroed by the reset `0x004B3610`
with no effect-element writer found, so ours takes them as zero.

**Sprite light** (read 2026-11-05, STRONGLY INFERRED; Q609, ADR-0665). `0x0057F3D0` and `0x0057FB80` light
the whole sprite by its tint × 255 plus, at its point, each listed light's radial term (`0x0057C080`: no
normal, the distance bins of the vertex lighting, the full colour in the first bin), the list being
`0x0057BCB0`'s from the draw item's `+0x50`/`+0x38`. The point is the item's interpolated world point
`+0x1C`, not the lifted centre. The prepares fill the list: `0x0057F7E0` (billboard, vtable `0x0066FCCC`
slot +8, `+0x50` at `0x0057F8B2`) and `0x0057FF30` (flat, `0x0066FCF4` slot +8, `+0x38` at
`0x0057FF98`) compute state = (mask & material `+0xC`) | or from `0x0057F090` of the item flags, and only
under state bit 0x40 add the ambient globals `0x00760A98..A0` to the item colour and take draw context `+8`
as the list; otherwise the list is the empty `0x00765648`. The context is the drawn tile's:
`0x00572CF0` calls vtable `+8` of every item on the tile cache entry's lists `+0x2C` and `+0x30` with
(x, y, entry `+0xC4`, the tile's light table, the terrain's), and `0x00571AE0` queues a sprite item on
`[0x00760B80]+0x30`, the entry TerrainCache_UpdateDynamicTile sets before the per-tile thing draw
(`0x0043CC30`, view vtable `+0x134`), so a sprite sits on its own tile.

Which sprites have bit 0x40: `Material_Construct` (`0x0057C420`) starts every state at 0x1C0 (descriptor
bit 0x100) or 0x5C0, bit 0x40 set, and only descriptor flags 0x10 (also the white base) and 0x40 clear it.
`RenderEngine_LoadMaterial` (`0x0059A6A0`, vtable slot `+0x54`, called with the art type byte by
`0x0043670F` and, for shots, `0x004ACE8E`) gives sprite type 1 no flag, type 2 flag 4 and type 3 flag 0x10:
types 1 and 2 are lit, additive type 3 never. `0x0057F090` clears it for item flags 2 (mask 0xFFFFFF1F)
and 4, not for 1, 0x2001 or 0x20. An element's item flags are its effect's `+0x81` (copied at `0x004363BA`
into render info `+0x5B`, zeroed by `0x004B3610`): `0x00436430` ORs bit 1 when a flag-8 element fades
(harmless), `0x0043CC30` writes 0x800 for the torch effect and edge bits 1/2/4/8 | 0x10/0x20 for the hover
cage (selection boundary) effect at view `+0x35D`, where bits 2 and 4 would unlight it. The material id is
the art's `+0xF` (stored by `0x00504D80`), passed by `0x0059C360` to `0x0057F1E0` as item `+0x44`; render
info `+0x5B` is item `+0x4C`. The default ambient is RGB 0 (classic-lighting.md section 8).

Shipped data: the Heart plug's dust 381, static 383, sparkles 384 and 408 and the claim mist 142 and 143 are
type 3, which explains why summing the lights turned them wrong (ADR-0493's amendment); the plug's dust 382
is type 2 and is lit; element 99 is type 2, 1 type 1, 411 type 3. Built (ADR-0665): `SpriteLighting.IsLit`
(types 1 and 2); `ConstructionParticle.TakesLight` set by it in `EmitElement` (type 1 starts white,
`0x00436311`) and `ShotBodyParticles.Create` (type 2 keeps RGB 0); Unity's
`EffectDrawList.SpriteColour` (DK2.Presentation) adds `ClassicPointLight.RadialAt` over the tile's table from
`ClassicWorldLightCache.TryGetVisibleTable` at the unlifted point. Not mirrored: the ambient, the hover
cage's edge bits, and an effect's own art (footprints, the room-border flame), which takes the same native
path and is lit natively where ours leaves it unlit, its native starting tint unread.

## 11. Open

- `0x0059D010`, `0x005A01A0` (terrain mesh, procedural) and `0x005953D0` are not
  read in full.
- The Heart's decay meshes; the chicken's Idle art; the
  setter of RenderInfo `+0x4E` bit `0x40`.
- What writes an object's heading besides the boulder, beds (random) and book cases.
