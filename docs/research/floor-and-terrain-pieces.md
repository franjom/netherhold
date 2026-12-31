---
systems: [art-assets, presentation-unity]
---
# Format and engine: the floor and plain-terrain pieces DK2 draws for a tile (Q71)

Source(s):
- Retail v1.70 `DKII.EXE`, read in Ghidra (pyghidra-mcp), 2026-10-06, checked against the
  disassembly where the decompiler mis-tracks registers
- The shipped `Data/editor/Rooms.kwd`, `Terrain.kwd` and the names in `Meshes.WAD`

Original version: DK2 v1.70 (GOG)

Presentation only, and not built. The companion of `wall-pieces.md`, whose conventions (the
direction table, the piece list, the labels) and room art layout this note uses; its section
numbers continue from there.

## 4. 0x00443610's arms (TileConstruction +0x452)

Arguments: (x, y, tile, terrain, room, list). STRONGLY INFERRED (whole decompile, plain
switch).

| TC | Builder | What it draws | Calls the wall chooser |
|---|---|---|---|
| 1 Complete | inline | one whole piece, handle +0x2A (art 2 itself), rot 0; no shipped room uses TC 1 | yes |
| 2 Quad (bridges) | 0x00443910 | 4 quarters from pieces 0..3 by the tile byte +0xC neighbour mask, table 0x0066DDA0 (0x0066DE60 for type 0x11); then a water/lava bed under it through 0x0043E440 (`room-floors-and-liquids.md` §3) | no |
| 3 3×3 (Portal, Hero Portal) | 0x00446140 | one whole piece = piece (tile byte +0xC), rot 0 | no |
| 4 3×3 rotated | 0x00446210 | piece = high nibble of +0xC, rot = low nibble | no |
| 5 Normal | 0x00444970 | see below | yes |
| 6 CenterPool | none | nothing | no |
| 7 DoubleQuad (Prison, Temple, Combat Pit) | 0x00443F20 | see below and `room-floors-and-liquids.md` §4 | yes |
| 8 5×5 rotated (Heart) | 0x004462E0, or 0x004463B0 when room +0x9A bit 0 (destroyed) | piece = high nibble (4 = centre, nothing drawn), rot = low nibble; the destroyed variant draws Dungeon_Destroyed n (+0x280 + n·0x1B) for every n including the centre 4, and for n = 5 DUNGEON0 when room +0x63 is 0, else Dungeon_Destroyed5 (+0x307) (`room-floors-and-liquids.md` §2) | no |
| 9, 12 | 0x004464C0 | piece = high nibble, rot = low nibble; plus art 8 (+0x60, IMPEN ROCK TOP) at origin offset (1, 5) | yes (type 0x12 or 0x15 arm) |
| 10 | 0x00446640 | piece 0 on each open explored side, rot (s−2)&3, plus art 8 | no |
| 11 | 0x00446800 | piece = high nibble, or +0x280 + n·0x1B when room +0x9A bit 0; rot = low nibble | no |
| 13 | 0x00446800 then 0x00444F10 | as 11 | yes (type 0x17 arm) |

### Normal floor, 0x00444970

STRONGLY INFERRED in the decompile, which here does not depend on mis-tracked registers.

```
m = tile(x,y).byte0C                  # 8-neighbour same-type-and-owner mask, bit k = DIR[k] (`room-floors-and-liquids.md` §1)
if m != 0xFF:                         # edge tile: four quarters
    for q in 0..3:                    # dirs (2q-2, 2q-1, 2q): q0=W,NW,N  q1=N,NE,E  q2=E,SE,S  q3=S,SW,W
        i = bit(first)<<2 | bit(diagonal)<<1 | bit(last)
        (piece, rot) = T[i]           # T = 0x0066DDA0:
                                      # 0:(1,3) 1:(0,3) 2:(1,3) 3:(0,3) 4:(0,0) 5:(2,1) 6:(0,0) 7:(3,0)
        quarter += { piece, rot = (rot + q) & 3, quadrant = q }
elif Room_IsFloorSlot(...) (0x00454110) and not (Work Shop and furnitureChar == '.'):
    whole += { piece 9, rot 0 }       # interior furniture-slot centre
else:
    for q in 0..3: quarter += { piece 3, rot = q, quadrant = q }   # plain interior
```

- Piece 0 is the edge quarter, 1 the outer corner, 2 the inner corner and 3 the
  interior quarter.
- The Work Shop test uses the same position hash as §5: two calls to 0x005558D0
  (range 0x2286 seeded from y, 0x16F2 from x), XOR, then a third call below 3
  seeded with that XOR (0x00444A1E..0x00444A35). The result
  indexes the room's object list (definition +0x431 = file 0x39A, "10 0F 2E…").
  0x2E is object 46, which reads as '.', so a slot whose hashed object is 46
  gets no centre piece. STRONGLY INFERRED (disassembly 0x004449F8, 0x00444A16).

### DoubleQuad, 0x00443F20

Re-read in the disassembly on 2026-10-09: the rule and table 0x0066DDE0 are in `room-floors-and-liquids.md` §4.

---

## 5. 0x0043E860: non-room terrain

Arguments: (x, y, drawnAsFog, terrain, list). drawnAsFog = 1 when 0x0043E320
substituted terrain 0x1B or 0x26 for an unexplored tile. The frame was re-derived
at 0x0043E860..0x0043E8FC.

### Terrain loader 0x004F66E0

Intermediate = file + 0xB8. STRONGLY INFERRED: the flags at file 0x190 land at
intermediate 0x248 and runtime +0x17B.

- In the general case, **art 0 → handle +0x0F, art 1 → +0x2A, art 2 → +0x45,
  art 3 → +0x60**.
- **ConstructionTypeWater (0x1000):** "<art0>0..7" go to +0x88 + k·0x1B (handles
  +0x97 + k·0x1B) instead. These are WATER BED0..7 and LAVA BED0..7
  (0x004F6B6B..0x004F6BDC).
- **ConstructionTypeQuad (0x2000):** only when PlayerColouredWall (0x800) is
  also set, art 1 → +0x2A and art 3 → +0x60 (0x004F6BE3..0x004F6D2A). Arts 0 and
  2 are not loaded.
- **Specials** (0x004F6DCB..0x004F7020):
  - Mana Vault (id 0x1F): "MANA_VAULT" → +0x97, "MANA_VAULT_CLAIMED" → +0xB2.
  - Fog of War (0x1B): "Rock Wall" / "Rock Top" / "Rock Tagged" → +0x97 / +0xB2 /
    +0xCD.
  - Rock (2): "Rock Corner" → +0x97.
- **Definition +0x1CB bit 1 = art 1 and art 2 both named.** It is set at the
  end of the loader.

| Terrain (id) | Flags (relevant) | Art 0 (+0x0F) | Art 1 WALL (+0x2A) | Art 2 TOP (+0x45) | Art 3 (+0x60) |
|---|---|---|---|---|---|
| Impenetrable Rock (1) | AllowRoomWalls, RandomTexture, n = 2 | — | IMPEN ROCK WALL | IMPEN ROCK TOP | — |
| Rock (2) | RandomTexture, n = 3 | Rock Corner | ROCK WALL | ROCK TOP | ROCK TOP TAGGED |
| Dirt Path (3) | — | ROCK FLOOR | — | ROCK TOP TAGGED | ROCK TOP TAGGED |
| Water (4) / Lava (5) | ConstructionTypeWater | WATER BED / LAVA BED (→ BED0..7) | — | Water / Lava0 (type 2) | — |
| Gold (6) | RandomTexture, n = 3 | — | GOLD WALL | GOLD TOP | GOLD TOP TAGGED |
| Gems (7) | — | — | GEMS WALL | GEMS TOP | GEMS TOP TAGGED |
| Claimed Path (8) | Quad, PlayerColouredPath | CLAIMED FLOOR (not loaded) | — | — | (not loaded) |
| Reinforced Wall (9) | Quad, PlayerColouredWall, AllowRoomWalls, Decay, n = 4 | CLAIMED TOP (not loaded) | CLAIMED WALL | — | ROCK TOP TAGGED |
| Fog of War (27) | Solid | Rock | ROCK WALL | ROCK TOP | ROCK TOP TAGGED |
| Edge of Map (30) | AllowRoomWalls, RandomTexture, n = 2 | — | IMPEN ROCK WALL | IMPEN ROCK TOP | — |

n = intermediate byte 0x296, file byte 0x1DE (the record is 552 bytes) → runtime +0x1C3;
loaded as `TerrainDef.TextureVariants` (2026-10-22).

### The rule, in short

STRONGLY INFERRED in the disassembly at `0x0043F1B6..0x0043FC21` (sides), `0x0043FC21..0x0043FE30`
(top and water) and `0x0043FF5A..0x00440315` (quarters); the secret-door prelude
(`0x0043E8FC..0x0043F1A8`) remains HYPOTHESIS from the earlier decompile-only interpretation; the hero-wall scheme's run-on tests were
read from the instructions at `0x0043F3A0..0x0043F50F` (2026-10-21).

- A terrain with side art (`+0x1CB` bit 1) or PlayerColouredWall draws art 1 on each side whose
  neighbour is **off the map** (STRONGLY INFERRED, `0x0043F1F6..0x0043F224`: the flag set before the
  on-map call survives its failure), or explored and not nav-solid, unless that neighbour is a room
  that draws its own walls (room definition `+0x43D` bit 3, set for constructions 1, 5, 7, 9, 12
  and 13, `wall-pieces.md` section 1) and this terrain is AllowRoomWalls. A scanned neighbour
  whose terrain has `0x01000000` also qualifies before the nav-solid rejection
  (`0x0043F2A0..0x0043F2CC`, independently rechecked 2026-11-01). When the tile itself is
  unexplored (`0x0043E320`'s third argument, set at `0x0043E3A5..0x0043E42A` for fog, Claim Scan
  and scanned `0x01000000` terrain alike), an explored neighbour takes a face unless it is
  nav-solid, with no room-wall suppression (STRONGLY INFERRED, `0x0043F252..0x0043F275`, 2026-11-05); the room
  builds no wall against an unexplored tile (`wall-pieces.md`), so scanned Impenetrable Rock
  shows its own face to an explored room (built: `WorldView.DrawsFace`). Sight (`+0xDC`) and
  possession (`0x0044DB70`) are additional admission paths. A hero-owned Reinforced Wall draws
  `Herowall_LevelDefaultPart4..8` in `wall-pieces.md` §2's half/whole scheme with 4 and 5 swapped.
  The test is terrain flag `0x800` (PlayerColouredWall) and tile owner `+8 & 0xFFF` equal to the hero
  player `[0x006F254C]`. On face side s (direction d = 2s) the wall runs on toward A when the tile at
  d−2 is nav-solid (vt `+0x208`) or a closed secret door (`0x004434F0`) and the diagonal d−1 is
  neither; toward B likewise with d+2 and d+1. Both: one whole piece, 8 where (s even and x even) or
  (s odd and y odd), else 7. Otherwise two halves: quadrant s takes A ? 6 : 5, quadrant s+1 takes
  B ? 6 : 4, all turned to s. The pieces come from world vt `+0x2A0(n)`, [005097A0](functions/005097A0.md); the companion shared-phase getter is [005097D0](functions/005097D0.md). The names are the
  install's (Meshes.WAD holds exactly Part4..8). **BUILT 2026-10-21** (`WorldView.HeroWallFacesOf`,
  carried in `TileView.Walls`): Level 1's Lord's hall is ringed by hero Reinforced Wall, which DK2
  draws as brick where our plain "CLAIMED WALL" face was blue-grey stone (owner's SHOT0065..0078).
  Measured: the halves lie on z 0.25 and the wholes on z 0.5 from their anchor, so each meets the
  tile edge.
- A solid block then draws one art 2 top with the position-hashed texture variant; water and lava go
  to `0x0043E440` (`room-floors-and-liquids.md` §3); claimed and player-coloured tiles draw four player quarters from table
  `0x0066DA08` by an 8-neighbour mask; anything else draws art 0 whole (Mana Vault by owner).

### Scanned-liquid boundary correction (2026-11-01, ADR-0618)

The Level 7 startup report was reproduced in an isolated Unity render with a magenta
camera background: tile-sized openings along the lava were uncovered geometry.
`WorldView.DrawsFace` required exploration even where `TileAt` retained scanned
Water/Lava. It now admits the scanned reveal-through-fog neighbour above, leaving
the existing rejection of hidden or solid neighbours intact. This changes
presentation, not discovery state.
`FogOfWarViewTests.FaceAdmission0043F2A0IncludesScannedLiquids` has eight cases:
four liquid cases failed before the correction; all eight pass afterward.
The full Presentation suite passes 1,404 tests. Matched Unity captures with transparent
batches prepared close all 11 sampled tile-centre openings near the lava. Small
upper fog-edge openings remain outside those samples; their [under-wall geometry
trace](room-floors-and-liquids.md#residual-fog-edge-trace-2026-11-01) narrows Q643.
Matched native coverage and the earlier Level 2 report remain open.

### The quarters (STRONGLY INFERRED, `0x0043FF5A..0x004402F0`)

- Entered for PlayerColouredPath or PlayerColouredWall, for a hidden Secret Door (`0x0043FE35`), or for terrain 0x23
  (the Hero Lair, whose piece comes from world vtable `+0x2AC`; see *What each terrain draws*).
- The mask is the tile byte `+0xC` (written by `0x00450470`: a bit per neighbour off the map, or for
  an open tile of another terrain, or for a solid tile not nav-solid). PlayerColouredWall, or a
  hidden Secret Door's tile, scans live instead (`0x0043FFC8..0x00440088`): bit k when neighbour k is on
  the map, clear of `0x004434F0`'s grid bit 15, not nav-solid (vtable `+0x208`), and explored or
  a flag set. The remake (`WorldView.TopEdges`, 2026-12-08) sets bit k only for a neighbour the viewer
  sees (`IsVisible`: explored, possession view, and also a Sight region, which is ours, the scan has
  no Sight test), so a tile dug in the fog does not change a visible own wall's top trim. Grid bit 15
  of `0x004434F0` is not built; terrain solidity stands in for vtable `+0x208`.
- Each quadrant reads three bits, (first, diagonal, last) as bits 2, 1, 0, and takes its piece from
  table `0x0066DA08` = 3, 0, 2, 0, 4, 1, 4, 1: 3 the interior, 0 and 4 the two straight edges, 1 an
  outer corner, 2 an inner corner. **The rotation is fixed per quadrant**, not added to a table
  value as the room floors do: directions (6, 7, 0) give quadrant 0 at rotation 2, (0, 1, 2)
  quadrant 1 at 3, (2, 3, 4) quadrant 2 at 0, (4, 5, 6) quadrant 3 at 1. The entry stores the
  rotation at `+4` and the quadrant at `+0x16`.
- The piece comes from the owner's player object (`0x00455990`; an unowned tile gives the neutral
  player): `+0x10AA` + piece·4 for a floor, `+0x10BE` for a solid tile or a hidden door's. That
  set n of "Claimed Floor{n}_{i}" / "Claimed Top{n}_{i}" is player id − 1 is STRONGLY INFERRED from
  the sets' textures (set 0 T_Claimed_Good, 1 T_Claimed_Neutral, 2.. T_Claimed_Path1..); the
  loader of those tables is unread.
- Every quarter piece is modelled centred on its own origin, a quarter tile each way, at height
  1 (floor) or 2 (top) in the renderer frame; whole pieces span the tile, faces stand on the
  north edge from 1 to 2 (read from the install by `InstallArtProviderTests`).

### What each terrain draws

- **Rock, Gold, Gems, Impenetrable Rock, Edge of Map, Fog of War.** One
  "<X> WALL" (art 1) per face that is exposed, visible and not taken over by a
  room, rotated by side. One "<X> TOP" (art 2) on top. STRONGLY INFERRED.
  - Rock and Gold use a 1-in-3 texture variant and Impenetrable a 1-in-2
    variant, picked by a **position hash**. The hash is the LCG 0x005558D0
    (s = s·1664525 + 1013904223, then a 13-bit rotate, mod n), seeded from x and
    y and never from the synced seed 0x006F3FA8. It is deterministic per tile,
    not random. STRONGLY INFERRED for the computation. That +0x11 selects a texture
    variant is STRONGLY INFERRED.
  - "Rock Corner" (+0x97) and the TAGGED tops (+0x60) are not read by
    0x0043E860. Their consumer is UNKNOWN. The tagged look does not use art 3: list+0x2EC bit 0
    **is** the tag highlight. It is set by grid bit 13, or inside the drag rectangle on Taggable
    terrain. The "every PlayerColouredWall" reading was a misread of the secret-door test. It is
    drawn as +(128, 128, 200) of added vertex light plus an additive "AA_BlueTexture" pass on every emitted piece; see
    [tag-highlight.md](tag-highlight.md) (2026-10-10). The remake's art-3 swap is therefore wrong.
- **Reinforced Wall.** "CLAIMED WALL" per face, with +0x11 carrying the damage
  fraction from `004419D0` (Decay flag 0x20000, n = 4): `stage = max(0, health − 2) / (MaxHealth / n)`,
  then `00441990` returns `stage / n` in 12.12. Full health gives 3072. The authored list is
  Brick_DECAY3, Brick_DECAY2, Brick_DECAY, Brick; the [material consumer](#level5-hero-wall-degradation-investigation-q934)
  multiplies normalized phase by count 4 and selects index 3, Brick (**STRONGLY INFERRED**).
  The top is 4
  player-coloured quarters "claimed top{owner}_{0..4}" chosen by the live
  open-neighbour mask. For the hero owner the faces are HeroWall_…Part4..8
  instead, with the shared phase described below rather than tile-health decay on that builder path. STRONGLY INFERRED: the player tables at +0x10AA/+0x10BE were not
  traced to their loader; that they hold the "claimed floor/top P_i" meshes
  rests on the mesh names (7 players × 5).
- **Claimed Path.** 4 quarters "claimed floor{owner}_{i}". The mask is the tile
  byte +0xC, precomputed by the simulation, not a live scan. STRONGLY INFERRED for the
  switch; the names are STRONGLY INFERRED.
- **Dirt Path.** One whole "ROCK FLOOR" piece. STRONGLY INFERRED.
- **Water and Lava.** 0x0043E440 builds the bed from WATER/LAVA BED0..7 and the
  tile byte +0xC (`room-floors-and-liquids.md` §3); open water draws no bed.
- **Hero Lair (0x23).** Four quarters by the same mask, table `0x0066DA08` and fixed rotations as
  Claimed Path, but the piece is world vtable `+0x2AC`(table value) (`0x004401D2..0x004401FA`, taken
  when the terrain's Solid bit and `[ESP+0x28]` are clear) instead of the owner's `+0x10AA` set, so
  every owner draws the same five pieces. `+0x2AC` is `0x005097F0`, which returns world
  `+0xA34F`[n]; its setter `+0x2B0` (`0x00509800`) is called only by `0x004C2880`, which zeroes the
  five slots and then loads "hero_outpost_floor0..4" (format "%s%d", Meshes.WAD holds all five) when
  the live-thing byte `0x006ED540` of the thing at its object `+0x0A` is set. `Player_Initialise`
  (`0x004B8640`) calls it only for the hero player (`+0x10FC` == 1), right after loading the
  Herowall_LevelDefault faces. STRONGLY INFERRED for the piece choice (disassembly) and the loader
  (decompile, strings); which thing `+0x0A` names is unread, so the gate on `0x006ED540` is a
  HYPOTHESIS. **BUILT 2026-11-25** (`QuarterKind.HeroLair`, `AssetCatalogue.HeroLairPiece`): the
  remake drew nothing on terrain 0x23, so Level16's opening flew over a black hole where the hero
  lair island stands. The arm has no fog test of its own; in the remake a fogged Hero Lair is drawn
  as the fog terrain before this point.
- **Mana Vault.** MANA_VAULT when owned by the neutral player, else
  MANA_VAULT_CLAIMED. STRONGLY INFERRED, and the owner sees the two looks (2026-10-09). **BUILT 2026-12-31**
  (Q2102, `AssetCatalogue.ManaVaultTerrainId`).

### Room walls versus terrain faces

Room walls are drawn only against AllowRoomWalls terrain (Impenetrable Rock,
Reinforced Wall, Edge of Map) or a closed secret door. Against such a tile the
terrain's own face is suppressed. Against Rock, Gold, Gems and the rest, the
room draws no wall, and the rock tile shows its own ROCK WALL face to the room.
STRONGLY INFERRED (both sides of the test).

### Randomness

Nothing here reads the synced RNG or the game turn. The RandomTexture variant and the Work Shop
centre test are position-hashed (`0x005558D0` seeded from x and y); the Reinforced Wall's damage
frame, the Prison door piece and the Heart's destroyed set follow state.

---

The room tile codes, the remaining room builders, the liquid beds and the liquid surface
(read 2026-10-09) are in `room-floors-and-liquids.md`.

## Level5 hero-wall degradation investigation (Q934)

**STRONGLY INFERRED**, binary/shipped data: the whole face builder
[0043E860](functions/0043E860.md) reads ordinary decay through
[004419D0](functions/004419D0.md) → [00441990](functions/00441990.md).
Hero faces require PlayerColouredWall flag 0x800 and hero-player ownership;
they replace ordinary health decay with world slot +0x2A8,
[005097D0](functions/005097D0.md), copied from world +0xA34B into piece +0x11.
The whole loader [004C2620](functions/004C2620.md) loads Parts4..8 and, in
campaign mode, initializes phase to floor(((LevelNumber%20)*4096)/20).

The material consumer is now read: `0043C310` → `0059A050`/`0059A200` →
`00585F90` → vtable 0066FD8C+8 = `00586190`. The sinks divide the fixed phase
by 4096; the item stores it at +0x1C. Critical 00586341..0058638F combines it
with material frame count+0x15, converts/clamps the index and selects the
four-MIP texture surface from material+0x4. It does not geometrically scale
the wall. Tile health is not an input on this hero branch. Authored material
order follows `0057D390` → `0057C340` → `0057C850` → `0057C420`.
Parts4/5/7/8 have two-frame ordinary/DECAY lists; Part6 also has single-frame
materials and a20-entry Hero_id list. Profile slot5 gives phase1024: frame0 for the
two-frame lists and frame5 for the20-entry list. The profile slot is not necessarily
the loaded map's number: **CONFIRMED** retained nativea01turn2 loads packet Level5
while profile00759B38 is1 and world+A34B is204. The add-only study's
`native-hero-material-phase.json`, reader and hash receipt retain this observation
in `F:/DK2Evidence/studies/l5-tooltip-mode-20261213-a01`.

The writer census finds two direct phase stores, both in 004C2620, and no
absolute-world aliases. Indexed adjacent setters could alias the phase at
hero-piece index 9 or Hero Lair index −1, but their analyzed call sites use
0..8 and 0..4 respectively. Whole constructor, initialization and save/load
wrapper reads found no inspected bulk range overlapping this phase. Loading
reconstructs the level; transitive subsystem loading and arbitrary computed
aliases are not universally excluded. Function records retain those scopes.

A fresh hash 604 replay matches all 6997 hashes. A whole-session terrain 9
census and lifecycle watch of 46 initial hero-owned PlayerColouredWall tiles
find 20 removals, each full-health 9/900 → neutral Rock 2/165, with no settled
partial-health hero 9 sample. The event log contains no DigEnemyWall entry.
First examples: `(18,40)` and `(19,40)` at 1628, while the adjacent floor
`(18,41)` is destroyed by AttackTile 8→3. Those Rock tiles remain Rock until
player reinforcement at 2291/2343; the intermediate terrain is not skipped.
The other removals coincide with hostile-floor destruction, except 1699's
Wooden Bridge room conversion. These observations identify support release,
rather than proving a damaged-wall attack episode.

Native support chain read: `00465F20`/`00497670` and room transfer
`004E5650` → `00455030` → `0044FC40` → `00455B90`/`004559D0`.
The callback checks unsupported direct neighbors and the full-health,
non-gold diagonal retaining pairs (`00453B30` support predicate). It directly
replaces terrain/owner and writes destination StartingHealth at 0044FDE7..FDF4,
bypassing health applier 00452F60. Thus the recorded 9/900→Rock 2/165 release
has no damaged-wall stages in native either. No wall destruction effect is
requested; room transfer's separate effect 8 is floor capture.

Managed ordinary health decay remains in `WorldView.cs:1020`, face transport
in `TerrainTileBuilder.cs:208`, and rebuild comparison in `TerrainTileState.cs:25`.
Previously `AddHeroFaces` fixed all materials to frame0, omitting the campaign phase.
`HeroWallMaterial.CampaignPhase` (`HeroWallMaterial.cs:15`) reads the stored
`CampaignProfile.LevelNumber`. Godot session setup (`InGameHud.cs:384–392`) freezes
it before the first turn; `WorldScene.cs:148` and `TerrainChunkScheduler.cs:103`
pass it to the builder. Whole and half hero faces (`TerrainTileBuilder.cs:292–298`)
ask `InstallTerrainPieces` (`TerrainPiece.cs:111`) for that phase, using a separate
cache. Each material selects its own frame through the existing exact conversion
(`ClassicMaterialRecipe.cs:56`). A missing profile uses the existing session loader,
including direct launches.
Later profile changes do not mutate the loaded world's phase. Noncampaign name-derived
phase branches remain unbuilt and retain the prior first-frame adapter behavior.

Support predicates are in
`WallSupportRules.cs:23`, replacement in `TileWork.cs:224`, and destination
health in `TileWork.cs:908`. Adding health-driven hero face stages would
contradict the native branch and would not fix these recorded releases.

Q934 retains exact support-callback tick comparison: native state 20 waits
for its action-running gate; `TileWorkSystem.cs:98` also releases immediately
on floor destruction. Other attack/action-runner paths and a native rendered
comparison are not claimed closed. The campaign material correction changes presentation;
simulation health and support scheduling are unchanged.

Verification: 13 focused hero-material cases pass, including the shipped Part6
20-entry material. Removing phase transport fails both whole/half face cases; forcing
frame0 fails the synthetic and shipped per-material cases. Restored code passes.
Independent review reproduced the native extract/hash and checked profile lifecycle,
material conversion, phase caches and Godot texture binding. All six Release suites
pass 12809 tests with 5 skipped; Godot Debug builds with 0 warnings/errors. Logs are
in `%TEMP%/l5-seven-tests-hero-material-final`. Hash/save 608 is unchanged; native
rendered acceptance remains open.
