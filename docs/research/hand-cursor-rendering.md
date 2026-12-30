---
systems: [hud-front-end, keeper-spells]
---
# Hand cursor and hover feedback

## Sprite resources and state (STRONGLY INFERRED, binary and shipped data)

Read 2026-10-18: cursor loader `0x0040C710`, state update `0x0040AAE0`,
transition `0x0040ABC0`, software-cursor publication `0x0040ACD0`, and table
`0x0068F638` (52-byte records). The loader reads named PNGs from the sprite
archive. The reference install stores these uncompressed in `Data/Sprite.WAD`.
Frames are stacked vertically, in this order from the top:

| State | PNG | Frames | Frame width × height | Hotspot x,y | Frames/second |
|---|---|---:|---|---|---:|
| 0 | none | 1 | 0×0 | 0,0 | 1 |
| 1 | Point.png | 41 | 82×53 | 2,17 | 30 |
| 2 | SmallPoint.png | 1 | 42×20 | 2,2 | 1 |
| 3 | Idle.png | 1 | 83×39 | 2,4 | 30 |
| 4 | PickAxeHold.png | 1 | 84×86 | 4,51 | 1 |
| 5 | PickAxeTag.png | 1 | 88×65 | 7,30 | 30 |
| 6 | PickAxeHoldTagging.png | 1 | 88×65 | 7,30 | 1 |
| 7 | HoldThing.png | 1 | 74×70 | 8,42 | 15 |
| 8 | DropThing.png | 14 | 88×103 | 2,64 | 30 |
| 9 | HoldGold.png | 1 | 63×43 | -18,7 | 15 |
| 10 | DropGold.png | 16 | 87×95 | 5,59 | 30 |
| 11 | Slap.png | 15 | 126×99 | 2,64 | 30 |
| 12 | Idle.png | 1 | 83×39 | 2,4 | 30 |
| 13 | SpellCast.png | 12 | 87×104 | 1,65 | 30 |
| 14 | SpellPossess.png | 6 | 64×64 | 32,32 | 15 |

States 12 to 14 were read from the table on 2026-11-05 (STRONGLY INFERRED). State 12's record is
state 3's, field for field: the pointing finger. A keeper spell's tool (mode 8,
`0x0040B7F0`) clears the contextual channel unless it holds 5 or 11, and requests
state 12 on the middle channel every frame, so the finger stays until the spell is
cancelled. Over the GUI, `0x0040BBE0` requests SmallPoint instead and skips the spell
arm. Built as `HandCursorKind.SpellPoint`. State 13, the cast hand, is asked by the mode-8
click in `Hand_Click` (`0x004075E0`) once it has posted a cast, except for Possession (spell 2).
Its callback `0x0040E5E0` asks state 12 back when the 12 frames end, and asks no sound. Built as
`HandCursorKind.SpellCast` and `SpellCastCursor`; ours gates the play on the cursor's No Go, the
same tests the click runs.

Width/hotspot-X scale by physical screen width/640; height/hotspot-Y by
screen height/480, with integer truncation. The loader resamples the complete
sheet to scaled width × (scaled frame height × frame count). The draw source
rectangle is `(0, frame*scaledHeight, scaledWidth, (frame+1)*scaledHeight)`;
the scaled hotspot is submitted separately. Native sprite presentation is
therefore screen-relative, not a world mesh. The height-based modern HUD may
choose a uniform scale, but that differs from DK2's separate axis scaling.

The loader sets a green colour key `0xFF00FF00`. Checked Point, Idle and
PickAxeHold PNGs are RGBA; their pure-green pixels already have zero alpha.
Preserve the supplied transparency through an asset abstraction.

The ordinary timer uses `floor((nowMs-startMs)*rate/1000)`. On reaching the
frame count it invokes the completion callback, resets start time to now and
frame to zero, then invokes the entry callback. Generic `0x0040E3C0` adopts the
requested state and resets time/frame when leaving a state. `0x0040E300`
completes state 5 into state 6; it is not a continuously swinging dig cursor.
The optional random-frame mode exists but is not the ordinary timer.

## Where the hotspot lands (STRONGLY INFERRED, 2026-10-23)

Read for the owner's report that our Hand feels "too far down and right" of the mouse.

- **DK2 (STRONGLY INFERRED, binary).** `0x0040ACD0` submits surface, frame rectangle and the scaled hotspot through `0x005B2BD0` -> `0x005BB2A0` -> `0x005DBAC0` -> `0x005DC120`. That function stores `-hotspot` as the draw offset (`+0x40/+0x44`). `0x005DC580` places the sprite at `pointer + offset`. So the top-left is `pointer - scaledHotspot`, and the hotspot pixel sits on the pointer.
- **The pointer source (HYPOTHESIS).** The point comes from a mouse source read through a vtable in `0x005DBB10`. That source is unread, so "it is the same point the world picker uses" is HYPOTHESIS, not CONFIRMED.
- **The art (STRONGLY INFERRED, shipped data).** The hand is drawn down and right of its hotspot on purpose. Point.png frame 0 has its hotspot (2,17) on a transparent pixel; its claw tip is at (6,33), which is (+4,+16) frame pixels from the hotspot. The claw reaches the hotspot only around frames 24-32 of the 41-frame loop (leftmost pixels (3,19), (0,12), (0,14)).

**Ours (read in our code).** `HandCursor.Place` uses the same rule, with uniform `H/480` scaling (ART_DIRECTION §13). The Unity UI Toolkit panel (ScaleWithScreenSize, 1024×768, match height) resolves its scale as `H/768` from the game view or display size (Unity 6000.6 `PanelSettingsUtility.ResolveScale`). `ClassicHandCursor.Draw` divides by the same factor, so it adds no offset; `HandCursorHud.Draw` (Godot) places the same rectangle through `HandCursor.Place` and scales it about the pointer by the HUD factor. `ScreenToTile` picks at `Input.mousePosition`, which was the hotspot, as in DK2, and since 2026-10-24 is the claw tip (below).

Claw-tip offset from the pointer in screen pixels (Point frame 0):

| Screen | DK2 rule | Ours |
|---|---|---|
| 2543×974 | (+17, +33) | (+8, +32) |
| 2560×1440 | (+16, +48) | (+12, +48) |
| 1024×768 (DK2) | (+6, +26) | (+6, +26) |

The DK2 column is ±1 px: the resampler's pixel centres are unread, and `0x0040C710`'s
hotspot division is a signed `idiv`, which truncates toward zero. The art was re-checked on
2026-10-23 by decoding Point.png (Adam7-interlaced RGBA): frame 0 has alpha 0 at (2,17) and the
claw tip at (6,33) (the finger column is 6-7); frame 28's finger reaches (1,12). The hotspot pixel itself is at offset 0 in both. Vertically ours matches DK2. Horizontally ours is the same or closer, because DK2 stretches the sprite by `W/640`. No placement defect was found. (These figures describe the placement before the 2026-10-24 decision below.)

**Owner decision (2026-10-24): the claw tip is the click point, a deliberate deviation from DK2.** On wide and high-resolution screens the hand felt too far from what it points at. `HandCursor.Anchor(kind, frame)` names the frame pixel drawn on the pointer, and `HandCursor.Place(kind, frame, pointer, H)` draws at `pointer - anchor * H/480`; the sprite table keeps DK2's hotspots. The pick, hover, cage and drops still use the pointer, so they now line up with the claw tip. A tip is the opaque pixel (alpha > 0) furthest along (-1, 0.25), the first in row order on a tie, measured from the shipped sheets; `HandCursorArtTests` re-measures Point, SmallPoint and Idle from Sprite.WAD when the install is present.

| State | Anchor | DK2 hotspot | Why |
|---|---|---|---|
| 1 Point | frame 0's tip (6,33) in every frame (`HandCursor.PointRestingTip`) | 2,17 | the resting claw tip |
| 2 SmallPoint | 0,2 | 2,2 | finger tip (faint edge pixel) |
| 3 Idle (pickup) | 0,4 | 2,4 | finger tip (faint edge pixel) |
| 4 PickAxeHold, 5 PickAxeTag, 6 PickAxeHoldTagging | hotspot | 4,51 / 7,30 | the pick is held above the hotspot and Tag's blade crosses it; pinning the blade point would jump the hand between Dig and Tag and lose the strike |
| 7 HoldThing | hotspot | 8,42 | already on the pinch |
| 8 DropThing, 10 DropGold, 11 Slap | hotspot, every frame | 2,64 / 5,59 / 2,64 | action swings drawn around the hotspot; a per-frame tip would pin the swing |
| 9 HoldGold | hotspot | -18,7 | no tip (a cupped hand) |

Point's claws flex over the loop (the tip ranges over x 0-15 and y 12-43 frame pixels), so pinning each frame's tip moved the whole hand about the pointer; the owner chose (2026-10-24) one anchor, frame 0's resting tip, so the hand stays still as DK2's does and the claw tip at rest is the click point. The hover tooltip keeps a fixed offset: `HandCursor.Reach` is the frame width minus the anchor X (Point 76, SmallPoint 42, Idle 83), plus 18, so Point's tooltip sits 94 units right where DK2's sat 98.

## Channel selection and hover eligibility (STRONGLY INFERRED subset)

Constructor `0x00402670` initializes three channels through `0x0040AAC0`:
base at interface `+0x12DA` starts at state 1, middle `+0x12F6` and contextual
`+0x1312` start at zero. `0x0040ACD0` selects nonzero contextual, then nonzero
middle, then base. Thus contextual zero falls back to the animated Point.
Hidden-HUD/presentation gates can publish a null cursor; modal semantics remain
separate from the supported ordinary dungeon view.

**The GUI pointer (2026-10-19, HYPOTHESIS).** The middle channel takes tool icon ids
(0xC, 0xD): these are cursor states 12 and 13 of the table above (corrected 2026-11-05). State 2 `SmallPoint` goes into the contextual
channel at `0x0040BCB6` and `0x0040BEFE`, when interface `+0x12B2` is non-zero
and `+0x10C` is zero, behind gates `0x0044D620` and player `+0x19A` == 0.

`+0x12B2` is written as follows:
- set to 1 at `0x00403D1C` for event 7 (unidentified);
- cleared when interface `+0xF5` is 0;
- otherwise set to 1 when `0x0052BFC0` on `+0x10C6` hit-tests the pointer against the visible widget list (screen coordinates scaled by 0xA00/0x780);
- failing that, set to 1 when `0x0041FDF0` hits one of the `+0x4E7D` icon rectangles (26-byte entries, count `+0x4F09`), and cleared otherwise;
- also cleared at `0x0040588B`.

That makes it a pointer-over-GUI flag. The widget list's coverage of the whole HUD is unchecked. A held item does not override state 2 over the HUD in DK2 (`0x0040BC9E`-`0x0040BCBC`, `0x0040ADA1`); ours draws the same order (`HandCursorFeedback.Resolve`, Q2275).
The owner sees the small pointing finger over the minimap corners and tabs; the
adapter uses it over the whole HUD in every tool mode: `0x0040BBE0` requests state 2
over the GUI before its tool-mode switch (read 2026-11-05).

For ordinary Hand mode, `0x0040AE80` retains transient states 5 and 11.
Otherwise `0x0040C1E0` tests a live creature/object through pickup permission:
success selects state 3. If it fails, target kind 1 with target-flags bit 0
selects state 4 and clears interface flag `+0x132E & 8`; otherwise it selects
contextual zero. This distinguishes dig-hover from the one-frame tag states.
`0x0040C290`'s solid-terrain hover validation is a separate predicate, not
the complete dig-cursor eligibility rule.

Picker `0x005992B0` sets tile target flag bit 0 from resolved terrain Taggable
bit 3, or an eligible secret-door branch. It intersects different native
planes, applies presentation visibility/terrain gates, first tries rendered
hit helper `0x00572820`, then calls `0x0044DEC0` as a fallback. Some implicit
register arguments in the picker remain unresolved; do not turn this reading
into an invented complete fog or ray-depth policy.

**The rendered hit (STRONGLY INFERRED, read 2026-10-23).** Only meshes enter it. The static and
animated mesh draws append themselves to a 256-entry screen list (`0x00769A78`: x, y, radius
squared, item) when they carry a thing tag ([0x00572820](functions/00572820.md)), and
[Thing_DrawRenderInfo](functions/0059B880.md) passes the tag only for: a creature whose definition
has CanBePickedUp (`+0x686` bit 1) and is not dying (`+0x3E6` bit 21), while the sink's `+0xD1` is
clear (unread); an object whose definition has CanBePickedUp, CanBeSlapped or Highlightable
(`+0xF4` & 0x400300); any door or trap. Dead bodies and sprites never enter. `0x00572820` offers
each listed item whose circle holds the pointer ([0x00588A60](functions/00588A60.md)) twice: first
to its triangle test ([0x00585AD0](functions/00585AD0.md), static twin
[0x00582D30](functions/00582D30.md)), which keeps the least mean vertex depth over the triangles
under the pointer in one winding; only when no triangle is hit, to the centre test, the nearest
mesh centre. Terrain is not in the list. The winner then becomes an entity hit only by its
owner (read 2026-10-23, [0x005992B0](functions/005992B0.md)): a creature always (kind 2 own, 3
other); a door (5) or trap (7) only the viewer's, another keeper's leaving the tile hit with no
fallback; an object (4) when the viewer owns it, or when the neutral player owns it and the tile under it belongs to the viewer or to the neutral player (built 2026-10-24 as `HoverPickRules.ResolvesObject`; a neutral gold pile on a rival's floor stays a tile hit); a dead body (6) never in practice,
since none is listed. See world-hover-text.md and Q634.

Fallback `0x0044DEC0` scans the clipped 3×3 neighbourhood row-major and each
tile's thing list. Distance is `max(abs(dx),abs(dy))+min(abs(dx),abs(dy))/2`.
Ordinary mode takes the first eligible creature strictly within half a tile,
rejecting definition byte `+0x36F == 0x2E`, flag `+0x3E6 & 0x200000` and states
`+0x25E` 0xD6/0x4C/0xD1. Otherwise it keeps the nearest eligible object
strictly within a quarter tile (definition flag `+0xF4 & 0x100` or object id13).
A creature supersedes the object candidate. Object-only mode instead searches
eligible objects within half a tile. This is not arbitrary same-tile picking.
Built (2026-10-23) as `HoverPickRules` (both stages' eligibility) and `RenderedPick` (triangle hit
over centre) in src/DK2.Presentation/HoverPickRules.cs, and driven by `WorldHoverPicker` (candidate offering, the rendered winner, the 3x3 sweep). `WorldPointerPick` (`src/DK2.Presentation`) runs the pick's steps for the Godot HUD and the pointer test harness: the bare-tile exits (Q962) and the 300 ms hover memory (Q967). The adapter, `WorldScene.PickHoverEntity`, only measures the meshes, through `PickBox`, `PickSphere` and `PickTriangles`.
**Picking leftovers (read 2026-10-24).** The screen circle is the projected bounding sphere
(STRONGLY INFERRED): the animated draw ([0x00584900](functions/00584900.md)) takes the model's KMF Origin
through the draw matrix plus the draw position as centre and BoundsScale times the draw scale
(`+0x60`) as radius; the static draw ([0x00580EC0](functions/00580EC0.md)) the same with its own
offsets (scale `+0x58`). [0x00575F10](functions/00575F10.md) projects it, radius = focal / depth
times the world radius; a sphere reaching behind the eye gets a 1e30 radius, so it always holds
the pointer. Built: `WorldHoverPicker.Holds` tests `HoverPickRules.CircleHolds` on the sphere
ClassicMeshes writes into UV2 (read once per mesh; `PickSphere.Of` makes it, and Godot takes it from the KMF model), with the sphere centre's view depth as the
centre-pass depth; a mesh without it uses its renderer bounds. Terrain occlusion is unchanged. A draw outside the view never reaches the list: 0x00575D70 culls a sphere outside any of the view's four side planes (so anything behind the eye), before the 1e30 case can apply. Ours tests each renderer's bounds against the camera frustum first (`WorldHoverPicker.TryAdmit` through `ViewFrustum.Excludes`: six planes, where [0x00575D70](functions/00575D70.md) takes four; added 2026-10-24 after the owner saw "Chicken" with no chicken on screen: an off-screen chicken behind the camera held every pointer).
The two gates in [0x005992B0](functions/005992B0.md): `[0x006ED540 + tag]` is the live-slot byte
of the thing table, which ours meets by looking every candidate up by id (nothing to build); sink
`+0xD1` is set while binding 26 is held (default PAGE UP, probably the manual's "Pick up Objects
(Not creatures)", see controls.md) through the setter [0x0059C130](functions/0059C130.md): creatures
leave the rendered list, the class-0 winner falls to the sweep and the sweep runs object-only.
Built: `GameAction.ObjectsOnly`, read in `InGameHud`. The entity arms run only with a tile under the pointer; ours
calls `PickHoverEntity` only when `ScreenToTile` returns one, the same outcome (HYPOTHESIS).

## Implemented cursor subset and limits

`HandCursor`, with `ClassicHandCursor` (Unity) and `HandCursorHud` (a `HudFrame` quad,
which Godot draws), uses the original Point, Idle and
PickAxeHold sheets, with uniform height-based scaling under ART_DIRECTION §13
instead of native per-axis integer scaling. The claw tip, not the hotspot, goes on the
pointer (owner, 2026-10-24, "Where the hotspot lands"). The runner captures hover state
before the worker tick starts; drawing reads retained presentation data only.
Pointer hiding is restored on focus loss, disable and disposal.

The adapter's rendered stage offers each eligible creature, object, door and trap whose renderer
bounds the ray crosses before the terrain plane, tests the posed mesh's triangles (either winding,
exact ray distance rather than DK2's mean vertex depth), and falls back to the nearest bounds
centre along the ray. The centre pass tests the model's sphere (`WorldHoverPicker.Holds`), as DK2's screen circles; terrain
still occludes, where DK2's list holds no terrain. The fallback sweep applies the native
exclusions; thing-list order within one tile is not reproduced. The held-item cursor
runs under the pickaxe, the pickup hand and the small finger as DK2's channels order them (Q2274); the transient tag and slap states run in `HandCursorFeedback`, with their sounds
([sound-effects.md section 6](sound-effects.md#6-the-hand-and-its-cursor)); contextual
Point/Idle/PickAxeHold selection does not change existing click commands.

## Rectangle publication and remaining outline boundary

`0x0040BBE0` resets interface rectangle `+0x132F/+0x1333/+0x1337/+0x133B`.
The ordinary Hand held-item arm in `0x0040AE80` fills it as
`(tileX,tileY,tileX+1,tileY+1)`, with invalid/drop-special flags separately.
The early dig-hover arm does not fill that rectangle. `0x0040ACD0` publishes
it through `0x0044E130` into bridge `+0x10..+0x1C`, and through `0x0044E1C0`
into `+0x4E..+0x5A`. Each call replaces the current bounds; the previous ones go
only to `+0x24..+0x30` / `+0x62..+0x6E`, through `0x005B7090` (unread) after the
first call. Both store the hover thing id
at bridge `+0x34`; bridge `+0x36` receives interface flag bit `0x10` as 0/1.
Every other caller passes a zero rectangle, so the secondary equals the primary here.
The tool arms that fill this rectangle (room/sell only while dragging; doors,
traps and spells never) and the tool icon, No Go and price overlay drawn by
`0x0040CAE0` are in [placement-cursor.md](placement-cursor.md) (2026-10-23).
With both rectangles empty, the one-tile cage under the pointer is the Hand
light `+0x33E`'s own kind3 art, which `Presentation_Update` shows (edge word
`0x1F`, or `0x3F` with `+0x36`). See placement-cursor.md §2a (2026-10-23).

## Selection outline rendering

STRONGLY INFERRED (2026-10-18, binary): `0x0043CC30` uses the primary rectangle,
falling back to the secondary when the primary is empty. Bounds are half-open.
For each boundary tile it moves bridge handle `+0x35D` to the tile centre at
height zero, then sets edge bits north=1, south=2, west=4, east=8, plus `0x10`;
bridge `+0x36 != 0` adds `0x20`. It submits through `0x00599C60`, then
`0x0059B880`: RenderInfo type7, procedural kind3, reaches `0x005A01A0`.

Kind3 constructs a 27-point grid using `0x0059F3C0`, with half-tile XY steps
and initial Z base -2. Its height bias is -0.05. The HighWalls levels are
-2.05, -1.55, -1.05 in renderer coordinates (positive Z points downward).
With terrain deformation enabled it applies the same terrain subpoint,
lean and wibble builders; these initial levels are not final world heights.
The endpoint table initialized by `0x0059F760` draws upper and lower perimeter
edges and vertical corners, each split at its midpoint. Thus it follows the
wall shape rather than filling the ground tile. The segment's required mask
must be wholly present in the tile edge mask.

Point index is `layer*9 + row*3 + column`. Each row below lists endpoint pairs
and their required mask (hex); `0x10` enables the lower edge/corner cage.

| Pairs | Mask |
|---|---|
| 0-1, 1-2 | 01 |
| 18-19, 19-20 | 11 |
| 2-5, 5-8 | 08 |
| 20-23, 23-26 | 18 |
| 6-7, 7-8 | 02 |
| 24-25, 25-26 | 12 |
| 0-3, 3-6 | 04 |
| 18-21, 21-24 | 14 |
| 0-9, 9-18 | 15 |
| 2-11, 11-20 | 19 |
| 8-17, 17-26 | 1A |
| 6-15, 15-24 | 16 |

`0x0059DD30` emits crossed textured ribbons around each segment, using radius
0.03 tile units and both triangle windings. RGB is `(pulse,0,0)` normally,
or `(0,0,pulse*0.61328125)` with bit `0x20`. The shared wall-clock pulse
changes by 0.004 per elapsed millisecond, reverses after strictly crossing 0
or 1, and clamps at those endpoints. It is updated after the kind3 draw,
not per simulation tick.
The texture handle comes from render sink `+0x8E`; its resource and final
blend/depth state remain UNKNOWN. Keep this separate from the persistent
dig-tag mesh tint in [tag-highlight.md](tag-highlight.md). The one-tile hover
cage is most likely the Hand light's (placement-cursor.md §2a). Its visibility flag is
interface vtable slot `+0x20`, `0x004096B0` (STRONGLY INFERRED, 2026-10-23): in Hand mode it shows
over a dig-taggable tile (blue) or with a full hand and no drop rectangle, and never over
plain floor with an empty hand.

What the Hand points at is tinted red by the hover-id rule of `0x0040C290` (with a creature held
over a Torture Chamber, the chamber's free device instead, below), and a hovered
gold object shows its `_HIGHLIGHT` texture; additive and alpha-blended materials get no red
([gold-hover-and-sparkle.md](gold-hover-and-sparkle.md) §1-2).
Ours shows the pickup hand over own creatures and loose gold and the pointing cursor over
doors, traps and store piles (owner, 2026-10-23).

Implementation: `TileHoverOutline` retains the full-height rest grid, endpoint
table, radius and blue peak, and `TileHoverOutline.Build` writes one camera-facing
quad per segment into a `TileHoverRibbon`, which Unity's `ClassicTileHoverOutline`
and Godot's `CageRibbon` upload. Native emits two crossed textured ribbons
with both windings; native UVs run 0..1 across the ribbon. Ours blends additively
with a bright-centre profile `centre^2.15` across that width (a third wider than
the cubic first tried, owner 2026-10-19), so the 0.06-tile band reads as a thin light line; both are matched to the owner's DK2 screenshot (2026-10-19,
"too thick and too blue" against the earlier opaque band), not read. The adapter samples the
existing terrain lattice at the unbiased layer positions, then applies the
-0.05 height bias; its reuse of the terrain sampler remains an approximation
until compared against the native procedural grid builder. The pulse draws
the previous level, advances only on active draws, clamps overshoot and retains
the native strict endpoint reversal.

The adapter clamps the profile input to 0..1 before the fractional power, so
MSAA edge extrapolation cannot produce a negative base and NaNs. The in-band
profile is unchanged. D3D11 finite/additive regression results and the isolated
launcher are documented in the probe guide in `git show 909a6c5e2:tools/classic-unity-probe/README.md`;
owner acceptance in the live scene remains open.

### Native cage observations

CONFIRMED (2026-11-20, native Level 7 captures, independently reviewed): a blue
cage appears over visible lava while the tooltip reads `Fog of War`. Evidence:
`F:\DK2Evidence\studies\godot-highlight-compare--2026-11-20--005\native-fixture\level7-1795176060060552800.bmp`;
receipt `run-1795176064036685400.json` in that fixture records SHA-256
`98fbcfff7293bd51f01c19c60052aa4eb67084d825d7223ac260d3731c070b2f`.
The image confirms this appearance; the fog/picking mechanism remains
STRONGLY INFERRED from the binary, rather than established by the image alone.

CONFIRMED (same review): the wall cage is visibly offset from the wall in
`F:\DK2Evidence\studies\godot-highlight-compare--2026-11-20--004\native-fixture\level7-1795175917517724800.bmp`
(SHA-256 `df48f9b7cf7f5d07a2c1e878df0ce6677c4bd2ee0bc01b1adc5f013aeaf0570c`).
This does not measure the exact 0.05-tile bias or establish adapter parity.
Reference crops are in `F:\DK2Evidence\studies\godot-highlight-compare--2026-11-20--006\crops\`
(`native-head-wall-reference.png`, `native-head-lava-reference.png`). They compare
native captures with unchanged HEAD using resampling and differing lighting and
simulation state; exact tile and camera projection were not independently matched.
They are not pixel-parity tests.
These captures establish expectations for those scenes; live-scene acceptance
across other views remains open. Native status-flower overlap with opaque
walls remains UNKNOWN.

## The device a held creature tints (STRONGLY INFERRED, binary 2026-12-03)

While the item the drop feedback tests is a creature (class 0), [Hand_UpdateOrdinaryFeedback](functions/0040AE80.md)
ends its arm at `0x0040B042..0x0040B0EF`: a hovered cell of room type 12, a Torture Chamber of
any owner, asks [0x004F2000](functions/004F2000.md) for a free device near the hovered tile's
centre, and one within a squared distance of `0x800` has its id stored in the hover id `+0x10BC`.
That is the id the hover tint draws (gold-hover-and-sparkle.md section 2), so the device shows the
ordinary red hover tint in place of whatever the pick published. A device whose tile holds a
creature in state 131 is not offered. The store does not depend on the drop gate's answer, the
creature's owner or the room's.

Only this one device is marked: not every free device, and no other room. The arm has no test
for a Prison, Training Room, Graveyard or Temple, and `0x004F2000` has one caller. Other
functions were not swept for a held-creature highlight of those rooms (Q894).

The bound keeps only the hovered tile's device: a chair or floor wheel sits at its tile's centre
and a wall wheel 0x7C0 toward its wall (furniture-placement.md), squared distance 0x3C1, while a
device on any other chamber tile is a whole tile away or more. The arm runs in the ordinary Hand
mode only (table `0x0040BD10`, index 0), not over the GUI. `0x0040BBE0`'s tail rewrites the id
only for a class-2 thing of type 0x5E, never a device.

Ours: `HeldCreatureDeviceTint.For`, carried as `HoverFeedback.DeviceTint`, takes the device on
the hovered tile. It reads the hand's top item; DK2 tests a pending pickup that is not yet
queued to drop first, a gap the drop cage shares. Not seen against DK2 in play.

## The held creature hangs from the pointer (STRONGLY INFERRED, binary 2026-12-04)

In Hand mode [0x0040CAE0](functions/0040CAE0.md) draws the held icons and then, unless
`0x0040C1E0` finds something under the pointer the hand may pick up, calls
[0x0040D670](functions/0040D670.md) with the pointer. The gates are the icons' own: `+0x132E`
bit 0x08 (cleared over a dig tile), pointer off the GUI, Options closed. It takes the hand's last
slot only. A creature gets its definition's art slot 11, the `-Swing` clip of every shipped
creature that can be lifted (`Imp_Swing(Picked_Up)`; the King, Horny, the Stone Knight and Jack
have none). An object without the gold flag gets its file art #3; gold gets nothing.

The art goes into the hand's own RenderInfo and is drawn as a screen mesh by the renderer's
animated arm ([0x0059B0C0](functions/0059B0C0.md), [0x00577F10](functions/00577F10.md)):
origin the pointer, each vertex turned as a row vector about Z by word 0x100 and then about X by
0x700 (word x pi x -1/1024), XY scaled by screen width x 200 / 640 pixels to the model unit,
a depth computed beside it and not used for perspective (whether it is tested: unread). The phase is the millisecond clock in
4096ths of a second wrapped to one second, so the swing loops once a second whatever its frame
count. Tint is white; a unique creature sets the texture-variant byte.

Ours: `HoverFeedback.Dangle` carries the gate and `HeldCreatureDangle` builds the triangles. The Godot HUD blits
them on the hand cursor's own layer at child index 0 (`ClassicHandCursor.AddUnderlay`), so the hand covers the
creature (HYPOTHESIS: DK2's hand is a save-under software cursor, [0x005DC120](functions/005DC120.md), drawn by
`0x005DBB10` on events 0 and 2 of `0x005DBCD0`; the mesh flush against that draw is untraced). Differences: scale is
height x 200 / 480 x the HUD factor, to follow our uniform hand (ART_DIRECTION section 13), where DK2's hand is
width / 640 across and height / 480 down (`0x0040C710`), 200 mesh pixels per hand pixel across and about 267 down at
16:9; ours matches the horizontal ratio only; triangles are sorted far to near by depth, the smaller nearer (HYPOTHESIS);
the mesh is unlit; the object arm and the unique variant are not built; ours keeps the HoldThing sprite over a
pickup target, where the dangle is hidden (Q897). Seen in Godot captures only; not owner-confirmed.

## Refused drop feedback (STRONGLY INFERRED, binary 2026-10-29)

The click arm of `0x00408EE0` tests `0x0040D8F0` before submitting a normal
Hand drop. Only success calls `0x0040DAB0`, whose tail at `0x0040DCF6..0x0040DD08`
requests cursor state8 (DropThing) through `0x0040ABC0`. A refused ordinary
drop does not reach that animation request.

Pending pickups first queue a drop on a successful gate. The dispatcher
`0x0040E0D0` checks actual hand membership through `0x004BCAE0` at `0x0040E175`.
Only with the queued flag at entry `+0x0C` set and the dispatched flag at
`+0x10` clear does it call `0x0040DAB0` (`0x0040E1A7`), then marks it dispatched.
Thus queuing the click does not itself request the animation. Pending-entry
dispatch and timeout are now mirrored; see [hand-pickup-turn.md](hand-pickup-turn.md).

**Built (ADR-0582):** `HandSystem` emits typed accepted-drop feedback after
its creature/object guards, including disposal and delivery routes. The local
cursor observer queues it for the render thread. Queued local pickups admit a
right-click drop before their tick; failed pickups, refused drops and empty
hand commands emit no feedback. Gold/thing art is chosen from the released
item rather than the pre-tick stack. `HandDropFeedbackTests` covers those
cases, mixed stacks, other-player filtering and worker-thread delivery.

**Click-time drop (2026-12-06, Q907):** a posted creature drop that passes `HandRules.CanDrop` (this gate) and `HandRules.CreatureLands` on the drawn world plays DropThing on the click
(`HandCursorFeedback.PlayDropOnClick`, from `PickupFlow`), as DK2 requests it at submission; the accepted-drop
event that follows within a second does not restart it. The owner's recording shows the hand opening on the
click and the creature leaving the dangle 0-4 frames later. Gold and object drops still start on the
accepted-drop event.
