---
systems: [hud-front-end, imps-tile-work]
---
# The dig-tag highlight

How DKII.EXE draws a tile the viewing player has tagged for digging. Read
2026-10-10 from the binary (claude). The owner's screenshots show a static
blue-violet tint over the tile's whole visible mesh, texture still visible.

## 1. The state: presentation-grid bit 13

- The bridge's per-tile word grid (bridge +0x326, cell helper
  [0x004435E0](functions/004435E0.md)) carries the tag look in bit 13 (0x2000).
  [0x00443540](functions/00443540.md) writes it. STRONGLY INFERRED.
- Bridge command 7 ([0x00447D50](functions/00447D50.md)) clears it on every
  tile, then sweeps the map. On a Solid terrain (+0x17B bit 0) it asks the task
  list of the bridge's own player (thing table [bridge vt+0xBC] +0x1105) for the
  tile's task kind ([0x00508290](functions/00508290.md)). Kind 1 or 2 sets the
  bit; anything else clears it. Each change also calls world slot +0x1F8(x, y,
  on/off) (0x004481BD..0x00448268). STRONGLY INFERRED for the code; that kinds 1 and 2
  are dig and mine gold is HYPOTHESIS (the kind scan's own record).
- Two more writers: [0x0043D9B0](functions/0043D9B0.md) (Ghidra splits it at
  0x0043D9E3), called by the event handlers 0x00442570 (on) and 0x004425C0 (off),
  writes bit 13 over a rectangle under its own conditions (tile word +8 bit
  0x2000, byte +0xB bits 0x40 and 1, the terrain's Taggable and
  RevealThroughFogOfWar bits; not read further); 0x0043DC40 is called by
  0x00442610. All three handlers first compare the event's player (+0x10) with
  vt+0xBC, so vt+0xBC is the local player. So the rule above is read for the
  command-7 sweep only; ours keys the look on the viewer's tag.
- [0x004484A0](functions/004484A0.md) clears the bit when the terrain is not
  Taggable (+0x17B bit 3), for example once the tile is dug, on a tile that is
  explored (+9 bit 0x20), or unexplored with +0xB bit 0x40 on a
  RevealThroughFogOfWar terrain. STRONGLY INFERRED.
- So only the viewer's own tags show, and the look does not depend on the owner's
  colour. Tags of other players are never drawn. HYPOTHESIS (it follows
  from which task list is read).

## 2. From the tile to its pieces

- [0x0043E860](functions/0043E860.md) (non-room terrain) sets bit 0 of
  list +0x2EC, a flag for the whole tile, in either of two cases:
  - the cell has bit 13 (0x0043E928, 0x0043FC64); or
  - the tile lies inside the bridge's live drag rectangle (+0x10/+0x14
    inclusive, +0x18/+0x1C exclusive) and its terrain is Taggable. A closed
    secret door in the rectangle also qualifies when its tile word +8 & 0xFFF
    differs from world vt+0x264 (0x0043FC6A..0x0043FCD1). This is the live
    preview while the button is held.

  The 2026-10-06 reading that the flag is "set for every PlayerColouredWall"
  was wrong: the value tested at 0x0043FC9B is the secret-door result of
  0x004434F0, stored at 0x0043E8F8. STRONGLY INFERRED.
- Room walls use a per-piece bit 0 instead (+0x1A on a quarter, +0x15 on a whole
  piece). It is set when the wall tile outside the room face is tagged or is in
  the rectangle and Taggable (wall-pieces.md, Notes). So when a room wall
  replaces a tagged rock's face, that wall piece is tinted too. STRONGLY INFERRED.
- [0x0043C310](functions/0043C310.md) submits every quarter and whole piece with
  a mode:
  - mode 1 when the tile flag or the piece flag has bit 0;
  - otherwise mode 2 when either has bit 1;
  - mode 2 always when bridge +0x139B is set and world vt+0x2D8(x, y) is true.

  This covers the top and every face the builder emitted, so a face hidden by a
  solid neighbour (never emitted) shows no tint. STRONGLY INFERRED. Bit1's other producers
  remain UNKNOWN; +0x139B is the tutorial pulse described below.

## 3. The look: one colour, one overlay material, frame 0

- The sinks [0x0059A050](functions/0059A050.md) (whole piece) and
  [0x0059A200](functions/0059A200.md) (quarter) handle the modes:
  - **Mode 1** replaces the piece colour with **(128, 128, 200)**: floats
    0x3F008081, 0x3F008081 and 0x3F48C8C9, each a value /255. It sets render
    flag 0x200 and attaches the overlay {material id = global 0x006FCD77,
    frame fraction 0.0}. STRONGLY INFERRED.
  - **Mode 2** is **(255, 0, 0)** with the material id at global 0x006FCD73.
    STRONGLY INFERRED.
- The draw ([0x00586190](functions/00586190.md), slot 2 of vtable 0x0066FD8C)
  handles a highlighted piece (flags & 0x300) submesh by submesh. It resolves the
  piece's own texture and the overlay material's texture (0x0057C780), and pins
  the overlay to frame 0. Over an opaque base it queues one batch entry with two
  passes, one texture each: the base texture in the base state, then the overlay
  in the overlay state with 0x280 cleared. Over a translucent base it queues two
  entries, base then overlay. The base is always drawn first. STRONGLY INFERRED for the
  control flow. The flush is 0x0058F640 → 0x0058A150, which draws pass i with
  state i (§6).
- **No animation.** The overlay frame fraction is the constant 0.0, the colour
  is constant, and nothing in the path reads a clock. STRONGLY INFERRED for this path.

## 4. What the remake should do

For every emitted piece of a tile with bit 13 (top, faces, and the room-wall
pieces facing it):

1. add (128, 128, 200) to the piece's vertex lighting, in 0..255 units;
2. draw the usual texture × light;
3. draw an additive (ONE, ONE) pass of BlueTexture over it, without depth
   writes. Flat (63, 64, 255) is a HYPOTHESIS: if the pass reuses the base
   piece's diffuse, it scales with the light instead (§5, §6).

Do not animate it. The highlight follows the viewer's own dig/mine tasks on
Taggable Solid terrain: Rock, Gold, Gems, Reinforced Wall, and whatever else is
Taggable. During a drag, the Taggable tiles inside the bridge rectangle
(+0x10..+0x1C, half-open on the max side; Solid not tested) show it too. The
tag drag fills that rectangle, both corners inclusive and limited to `RubberBandAreaLimit` from the
anchor (`0x0040B160`), and ours previews the same tiles. A room or sell drag fills it too, and lights the rock inside it; a room's fills nothing while the pointer is on a tile that can be dug (Q2460). The terrain art 3 "… TOP TAGGED" (+0x60) is not part of this path: no piece
builder in 0x0043xxxx..0x0044xxxx reads terrain +0x60. Its consumer stays
UNKNOWN (floor-and-terrain-pieces.md §5).

## Scripted tutorial red flash

STRONGLY INFERRED binary reads (2026-10-23): world action16 in `0x00518AD0`
uses body byte0 as the action-point id and byte1 as enable. Disabled means
timer0; enabled, the low word of the Value dword is the duration in turns and 0
means -1 (endless). The file's Value is seconds: the level initialiser scales the
dword in place ([level-time-limit.md](level-time-limit.md) section 2). `0x00510040`, `0x005100B0` and `0x005101C0` own the four-slot
bank, its action-point rectangles and inclusive membership test; their records
describe first-empty-or-matching selection and invalid-id behavior.

`0x0050A450` decrements positive timers once per world update while the leave
flag (`0x00509850`) is zero, before triggers and outside the subsequent session
+0x284 gate; reaching zero clears
the slot. Negative timers persist until the script clears them. Save/load
`0x0050AA60`/`0x0050ADE0` preserve the bank. These rectangles give no dig orders
and do not disappear automatically when the player tags a tile.

Bridge initialization `0x0043AAD0` zeros timestamp+0x1397 and phase+0x139B.
`0x0043B220` toggles once when unsigned elapsed wall time is strictly greater
than200ms, replacing the timestamp; delayed updates do not catch up toggles.
While on, `0x0043C310` forces red mode2 for every emitted piece of a tile in
an active rectangle, overriding blue dig-tag mode1. The overlay itself retains
frame0 and its constant tint; the phase switches the mode, not the texture.

STRONGLY INFERRED shipped Level1 data: action16 enables with Value0, then explicit
disable records clear the guidance. Near the portal AP4 is tile(14,24),
AP7(14,23), AP10(14,22), AP11(14,21), AP12(15,23), AP13(16,23) and AP14(17,23).
The installed-data presentation test executes enable65456 and an authored
AP4 disable, checking pulse/clear changes without advancing simulation.

Built: `TileHighlightState` is saved/hashed; `WorldView` supplies the wall-clock
phase; `ScenePresenter` refreshes affected tiles even on a paused simulation.
`TerrainTileBuilder` keys a red-highlighted tile to pure-red base light and the `AA_RedTexture` overlay, ahead of
blue tags and behind creatures/flowers. Adjacent room-wall propagation beyond
the selected tile is unconfirmed and is not added.

### Action 16 visibility and observation boundary (R83)

STRONGLY INFERRED by fresh binary reads (2026-12-06): the slot writer
`0x005100B0` copies the resolved action point's four unsigned-short bounds
unchanged into minimum/maximum tile coordinates. It performs no swap,
one-based conversion or clamp; `0x005101C0` includes both endpoints. The upstream
loader `0x005211A0`, factory `0x004B7F20` and constructor `0x004B0420` likewise
transfer the low 16 bits of the four source dwords without normalization.
The bank belongs to the world, not a keeper: neither function takes an owner
or viewer, and `0x0043C310` queries membership without an ownership predicate.
Reissuing enable rewrites the selected slot and duration; explicit disable
clears only the first matching slot. There is no completion-by-digging test.

The red mode is applied after `0x0043E320` builds the tile pieces. That builder
substitutes terrain 27 for unexplored, unscanned terrain outside Sight and
possession visibility (scanned terrain follows its existing substitution
rules). Thus a red guidance mark can appear on emitted fog terrain: it neither
reveals the underlying terrain nor implies that a tile is explored. The
membership test alone does not guarantee a visible pixel; a terrain piece
must be emitted and in the rendered view. `TileHighlightState` mirrors the
bank, inclusive membership and simulation timer; its state is independent of
the wall-clock flash phase and dig tags.

Level1's AP20/AP21 trigger chains also require condition 72 in player
context: the existing [camera gate](trigger-walkers.md)
is freshly verified at `0x004C84B8`. Thus their authored timer and room tests
alone do not establish an activation tick. Native non-room MAP loading
(`0x0051EC60` through `0x0044FC40` and `0x00455B90`) preserves the requested
terrain id, including reinforced walls; this bounded trace does not establish
what every later startup callback does before the first playable frame.

Observation schema 16 (built as `PlayerObservation.GuidanceRectangles`): a list of active inclusive tile rectangles,
with coordinate bounds only, unioning duplicate rectangles. Project the
viewing presentation's guidance, without an own-tile filter or an exploration
side effect. Keep terrain, ownership and entities under their existing
visibility rules; do not attach action-point ids, timers, room types or the
wall-clock phase. The list expresses persistent guidance between flashes,
not instantaneous red pixels. This is our interface, not native data.

## Level 1 authored guidance and starting ground (R83)

STRONGLY INFERRED from the shipped Level1 records (2026-12-06): 85 action-16
records address these 14 inclusive rectangles. All have authored Value 0;
therefore enable persists until a clear under the native rules above. Record
ids identify the branches, not fixed activation ticks.

- AP4 (14,24)..(14,24): enable 65456,65357; clear 65520,65525,65418,65417,65332.
- AP5 (18,28)..(18,28): enable 65486; clear 65361,65483,65215.
- AP7 (14,23)..(14,23): enable 65443,65491,65384; clear 65500,65504,65442,65427,65426,65403,65402,65386,65385,65414,65408,65277.
- AP10 (14,22)..(14,22): enable 65440,65413; clear 65499,65438,65437,65401,65400,65387,65415,65275.
- AP11 (14,21)..(14,21): enable 65508,65492; clear 65503,65507,65444,65405,65404,65227.
- AP12 (15,23)..(15,23): enable 65430; clear 65429,65428,65409,65380,65221.
- AP13 (16,23)..(16,23): enable 65423; clear 65425,65424,65379,65220.
- AP14 (17,23)..(17,23): enable 65489; clear 65490,65422,65219.
- AP16 (19,28)..(19,28): enable 65485; clear 65360,65359,65214.
- AP17 (20,28)..(20,28): enable 65394; clear 65481,65358,65213.
- AP20 (8,26)..(10,30): enable 65351,65235; clear 65473,65466,65349,65333.
- AP21 (13,32)..(15,34): enable 65461,65202; clear 65468,65334,65293.
- AP9 (15,13)..(15,13): enable 65308; clear 65303,65284.
- AP22 (15,12)..(15,12): enable 65313,65310,65304; clear 65314.

AP20's main enable 65351 requires an owned Heart, timer 3 >= 25, no Lair slab,
flags 14/53/54 clear, and native condition 72's camera gate
([trigger-walkers.md](trigger-walkers.md)). Its GUI branch 65235 requires
target type 1/id 2, flag 56 set and that camera gate. Clears
65473/65466/65349/65333 follow flag 14, any Lair slab, flags 55/53,
or any Lair room respectively, with their ancestor conditions still required.
AP21's main enable 65461 requires an owned Heart, timer 3 >= 25,
at least 15 Lair slabs, timer 13 >= 20, flags 16/17/57 clear, no Hatchery slab
and the camera gate. GUI branch 65202
uses target type 1/id 4, flag 82 and the camera gate. Clears 65468/65334/65293
follow flag 17, any Hatchery slab, or flags 79/57 respectively. Other listed
rectangles guide individual corridor steps; their authored flag/timer/UI
branches likewise depend on what the player does. Full ancestor chains for
all 85 records are retained in OS-temp `dk2-r83-step1/level-data/level1-highlight-condition-chains.json`;
re-read those record ids in shipped Level1 triggers to reproduce them.

AP20 exactly matches the owner's Lair (8,26)-(10,30); AP21 matches the Hatchery
(13,32)-(15,34). Neither contains authored open floor: AP20 is 12 Rock and
three Reinforced Wall tiles at (10,27..29); AP21 is six Rock and three
Reinforced Wall tiles at (13..15,32). Level1's only keeper-3 non-room floor at
map load is (14,25), (11,28), (17,28), (14,31), beside the 25-tile Heart
(12,26)-(16,30). Clone `WorldState.FromMap` preserves every terrain id.
The native loader boundary above also preserves terrain; whether later native
startup callbacks alter it before the first turn remains Q913.

The owner's studies `F:/DK2Evidence/studies/owner-play-l01-layout--2026-12-06--001`
and `owner-play-l02-layout--2026-12-06--001` are Godot play, per each study's
README (master 26f286519, hash 574; exact existing Debug
build revision unverified), not original-game captures. At Level1 t206, seven
AP20 tiles and all nine AP21 tiles are already open: that is excavation
progress, not partly open starting terrain. At the final saves, own claimed
floor outside rooms is 46 on Level1 t1566 and 78 on Level2 t3512, checked
against the union of room tile indices. Glyph counts 40/64 miss occupied floor.
The brief's later layout limits remain 80/130.

Across all 23 shipped campaign maps, action-16 record counts are Level1 85,
Level2 19, Level3 2, Level4 3, all others zero. Level2 guides AP3 (12,15),
AP8 (13,15), AP5 (17,42)-(21,44), AP6 (23,37)-(25,39); Level3 guides
AP11 (26,32). Level4 uses Value 4 over AP17 (18,30)-(30,43), AP20
(1,46)-(12,58), AP21 (37,46)-(48,58), without authored clears. These broad
areas are further reason not to encode a room type in the observation.
Level2's owner room choices do not coincide with its highlighted rectangles.
Parsed source, save and reader hashes (91 files), starting-tile arrays and
room-membership checks are retained in OS-temp `dk2-r83-step1/level-data/`.

## Level 4's Guard Room area highlight (Q919, 2026-12-09)

The owner, playing DK2 Level 4 (`l4-owner-20261209-1730`), saw the area a claimed Guard Room guards flash for a long
time; ours flashes once. Our trigger dump reads triggers 22, 46 and 61 (timer 1, 2 or 3; repeat 1) as running action 16
on AP17 (18,30)-(30,43), AP20 (1,46)-(12,58) or AP21 (37,46)-(48,58) with Value 4, after the first Guard Room claim
(central AP1, west AP18, east AP19).

Binary read: the action-16 arm (`0x005191F8`) passes the low word of the Value dword, scaled from seconds by the loader, to [00510040](functions/00510040.md);
[0050A450](functions/0050A450.md) counts each positive slot word at world+0x7289 down once per turn while
`[world+0x723B]` reads 0 (`0x00509850`, vtable +0x4C). Read that way, Value 4 is 16 turns (4 s); ours ran it as 4
turns until hash 630 and now scales it.

Not established: whether 4 s matches the owner's "a long time", what sets +0x723B
(`0x00510E90` is a hypothesis), and whether anything re-arms the slot. Next: capture the slot bytes +0x7285/+0x7289
live after a Guard Room claim.

## 5. Open

- Other producers of tile/piece bit1; the scripted red path is resolved below.
- Where the final vertex light sum is clamped/packed; 0x0057BF00 adds point lights, see classic-lighting.md section1.
  Whether the overlay pass's vertices also carry its material's own colour
  term, which is (255, 255, 255) for an AA_ material.
- The hover outline at the cursor tile: not looked at.

## 6. The overlay material and the blend (2026-10-10, follow-up)

- **What the globals are.** 0x006FCD73 and 0x006FCD77 are world fields +0xA36B
  and +0xA36F of the world object 0x006F2A08. A custom base+displacement scan
  found every other base-and-offset pair empty. The world initialiser
  [0x005099A0](functions/005099A0.md) fills them through the render engine's
  load-material slot +0x54 ([0x0059A6A0](functions/0059A6A0.md)), with flags
  0x20000 (0x00509FDF..0x0050A0B7):

  | Field | Global | Texture | Kind |
  |---|---|---|---|
  | +0xA363 | 0x006FCD6B | RedTexture | 2 |
  | +0xA367 | 0x006FCD6F | BlueTexture | 2 |
  | +0xA36B | 0x006FCD73 | RedTexture | 3, the red highlight |
  | +0xA36F | 0x006FCD77 | BlueTexture | 3, the tag highlight |
  | +0xA373 | — | RedTexture | 1 |

  +0xA377 is BlueTexture, kind 1 ([structure-drawing.md §5](structure-drawing.md#5-blueprint-drawing-2026-11-05)); the table
  runs on after it, unread. STRONGLY INFERRED.
- **Material names.** Kind 1 names the material "S_<tex>", kind 2 "A_<tex>" and
  kind 3 "AA_<tex>". The kind sets material flags 0, 4 and 0x10 (0x0059A6A0). So
  the tag overlay is the material **"AA_BlueTexture"**, built on the texture
  "BlueTexture". STRONGLY INFERRED.
- **The texture.** The install has `DK2TextureCache\EngineTextures.dir/.dat`
  entry **BlueTextureMM0**: 16×16, no alpha, every pixel **(63, 64, 255)**.
  RedTextureMM0 is (255, 64, 65). STRONGLY INFERRED by decoding them with our
  EngineTextureArchive.
- **The blend is additive.** The material constructor
  [0x0057C420](functions/0057C420.md) gives flag 0x10 the render state
  (base & ~0xC0) | 0x201. That clears z-write (0x80) and forces the material's
  own colour to (255, 255, 255). The state applier
  [0x00589250](functions/00589250.md) maps state bit 0x1 to SRCBLEND = ONE,
  DESTBLEND = ONE with blending on: **additive**. For comparison, 0x20 ("A_",
  alpha) is SRCALPHA/INVSRCALPHA and 0x1000 is ZERO/INVSRCCOLOR. Texture stage 0
  is MODULATE(TEXTURE, DIFFUSE) at 1×, never 2× (0x005899F0, 0x00589250).
  STRONGLY INFERRED.
- **The colour is added light, not a multiply.** The vertex-colour loops
  (0x0057B6D0, 0x0057B0E0) build each vertex's diffuse as the sum of four terms:
  - the vertex's own light (+0x1C..+0x24);
  - the material colour (+0x21..+0x29);
  - the render item's colour (instance +0x14..+0x1C, from the sink);
  - the global ambient 0x00760A98..0x00760AA0.

  STRONGLY INFERRED for the sum. So mode 1 **adds (128, 128, 200)** (0..255 units) to the
  piece's lighting, which brightens and blues the base pass. The additive
  BlueTexture pass then adds about (63, 64, 255) × its own diffuse on top. Hence
  a tile brighter and more violet than its neighbours. RGB packing is in
  classic-lighting.md section6.
- **The colour of an untagged piece.** The builders write zero colour bytes
  (+8..+10), so it adds nothing. A terrain with +0x17B bit 0x20000000 copies its
  own +0x1B9/+0x1BB/+0x1BD in instead. So 128 means "+128 of light", not "half"
  and not 1.0 under a 2× modulate. STRONGLY INFERRED for the builders that were read
  (0x0043E860).

## Built (2026-10-10)

`TileView.Tagged` is the viewer's tag, or a Taggable tile inside a held tag, room or sell drag
(`WorldView.PreviewDrag`); the pieces no longer change with it (art 3 is not drawn). `TerrainTileBuilder`
keys every piece of such a tile, and a room wall facing one, to its
material's tagged twin (the tint is `TerrainMaterialLook.TagTint`, (128, 128, 200), added by `TaggedLight`; Unity builds it as `ClassicMeshes.Tagged`: URP emission of texture × that light, standing
for DK2's added light), then again with `AA_BlueTexture` as flat (63, 64, 255) (HYPOTHESIS, §4) additively, no depth
write (the `TagOverlay` key). URP's lighting is not DK2's, so the sum is the same shape, not the same numbers (step 5).

Tagged material variants replace terrain instance tint while retaining material
self-illumination. The isolated `ClassicTagMaterialProbe` reproduced the prior
ambient-plus-tag error and passes four cases after correction (2026-10-15).
