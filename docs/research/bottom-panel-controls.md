---
systems: [hud-front-end]
---
# Bottom panel controls

Read2026-10-18 from DKII.EXE static menu/widget records, callbacks and the
shipped KWD/interface resources. Confidence applies to each contract below.
Function-level readings and revisions live in their knowledge-base records.

## Geometry and category controls (STRONGLY INFERRED)

The virtual coordinate system is2560x1920; the presentation reference transform
is height/1920, preserving the original bottom and left anchors. Static menu18
at0x006938C8 provides the tab widgets at0x00690C58. Open-panel y comes from
[the height setter](functions/00417170.md), rather than the static initial y1360.

| visual order | localized label id | category | local tab x | art catalogue id |
|---|---:|---:|---:|---:|
| Creatures |2153|4|0|4|
| Rooms |2155|1|136|5|
| Keeper Spells |2157|2|272|6|
| Workshop Items |2159|3|408|7|

The tab strip starts(472,1460); tabs are128x128. The single-category grid starts
at(472,1600), with draw extent1800x300 and hit extent1800x432. Native layout
shares that width when several categories are locked open; see
[category placement](functions/00417310.md) and [tab selection](functions/00416C20.md).
Built 2026-10-23: Shift-click pins one tab, and the pinned panel shares the strip with the
current one (`BottomPanelTabs`, `BottomPanelLayout.PanelOf`; [tab-alerts.md §3](tab-alerts.md)).

[Grid layout](functions/00417470.md) puts264-unit cells at local(76,12), then
steps272 horizontally in the normal expanded layout: six columns, one row.
Page-back/forward artwork is catalogue11/10. The64x132 arrows occupy local
(0,12) and(0,144). The grid switches to 128-unit cells when the entries outgrow the
264-unit capacity, also with a single panel (7+ entries; read 2026-10-23,
[tab-alerts.md §3](tab-alerts.md)): 13 × 2 per page. Built (`BottomPanelLayout.Grid`); each
open panel has its own arrows at its left edge.

On wider screens the panel fill extends to the right anchored control block;
the grid and tab strip retain their reference positions. Added width is fill,
not additional category slots. Native bitmap64x64 Panel-BG is tiled through
the retained image pool. The last partially visible tile is stretched; exact
edge cropping remains a presentation limitation.

## Room state and action (STRONGLY INFERRED)

The visible resolver is [0x00410AE0](functions/00410AE0.md), the widget updater
is [0x00410990](functions/00410990.md), and selection is
[0x00410860](functions/00410860.md). They distinguish:

| availability | displayed state | selection |
|---:|---|---|
|1|absent|none|
|2|unknown-room icon|unknown widget state2|
|3|room icon|room-placement tool|
|4|only present if keeper owns that room type|clears active tool|

Only Buildable definitions participate. A researched room remains selectable
when unaffordable: the click callback does not test gold. The renderer
[0x00412FC0](functions/00412FC0.md) separately compares room cost with stored
gold and tints an unaffordable icon RGB100. Selected feedback uses native
selected-room artwork. The current adapter preserves an existing selected
room while its availability changes; simulation placement still rejects
invalid construction. Clicking a visible availability4 entry clears the tool.

The room name comes from RoomDef.NameStringId, cost from RoomDef.Cost and icon
from its first84-byte art descriptor. Page ordering is STRONGLY INFERRED: service
virtual+0xA8 is [0x0050D150](functions/0050D150.md), which finds the definition
whose runtime+0x466 byte matches the ordinal. The room loader copies that byte
from intermediate+0x496, file+0x3C2, the existing RoomDef.OrderInEditor field.
The model sorts by that field. Secondary room-slot navigation uses the separate
[callback](functions/004118B0.md); its adapter ordering limitation is below.

### Availability 4 and construction (Q700)

**ANSWERED, STRONGLY INFERRED (binary recheck 2026-11-14).** Owning a room
changes the visibility gate above, not its selection gate. The selector pushes
the resolved room type at `0x004108C3..0x004108CA`; its comparison at `0x004108CF`
branches on 4 to `0x00410971`, which clears tool mode `+0x13DB`. It does not enter
room-placement mode. [Visible count](functions/00409CF0.md) uses the same ownership
filter as the resolver, and [HUD refresh](functions/00407260.md) consumes that count.

Construction has a separate boundary. The reviewed room-mode release of
[Hand_Click](functions/004075E0.md) submits action `0x2F` from the selected room;
the [packet/queue/wave path](room-slab-chain.md#2-building-the-action-and-its-wave--strongly-inferred)
tests placement, cost and queue capacity, not room availability. An admitted
request is therefore not rejected solely for value 4. This does not prove that
an existing tool survives every HUD or hotkey transition.

[OpenKeeper PR #681](https://github.com/tonihele/OpenKeeper/pull/681), merged
2026-11-09 with source head `5042d17bd54383e69a5fbf92991190f14dd67484`, asserts that
owning such a room enables building it through the panel. Its description and
comment thread provide no native capture or reproducible observation; that
assertion does not override the selection instructions. No original-game build
was observed here. The modern selector and build-command boundary already match
the reviewed paths, so Q700 requires no gameplay change.

Auxiliary setter-callers were also checked: [category grant](functions/004E12A0.md),
[category removal](functions/004E1590.md) and [record dispatch](functions/0051CAE0.md).
They do not establish every possible table write or the live value after a room
is captured; the answer above conditions on availability actually remaining 4.

## Spells and workshop (partially STRONGLY INFERRED)

### Unknown-slot brightness (2026-10-25)

STRONGLY INFERRED binary: [spell updater](functions/004113B0.md), `0x00411563..0x004115C7`,
maps availability 2 or 4 to widget state 2 before the affordability call.
[Slot drawing](functions/00412FC0.md) initializes RGB255 at `0x004130AA..0x004130B4`;
the state-1 guard at `0x00413878` bypasses affordability dimming, recharge and flash
for state 2. Its draw at `0x00413E02..0x00413E46` retains that base tint for spells.
The separate research-progress overlay still applies. Unknown spell slots are
unselectable, but brightness must not depend on their hidden mana costs.
Level2's initial visible spells are Create Imp and Thunderbolt, both availability 2.
At 3000 mana their costs (1500 and 6000 in the reproduced initial world) straddle
affordability: the former adapter drew Create Imp bright and Thunderbolt RGB100.
The adapter now applies affordability tint and slot
flash only to selectable slots; both unknown slots retain the base artwork and
reject clicks, while their research overlay remains available.
The binary reading and reproduction were independently checked by `verify_arrivals`.
The owner accepted the corrected appearance on2026-10-25.
The isolated `SpellSlotStateProbe` failed on RGB100 before the fix and passes
18 real-panel tint/selection cases afterward, plus unknown flash suppression and
retained research overlay. Run `run-tag-overlay.ps1 -SpellSlotStates` under
`tools/classic-unity-probe`; this checks retained Unity widget state, not native pixels.

### Tab rendering and slot catalogue

The tab strip's background is [0x00418EE0](functions/00418EE0.md): Bar-00 wood tiled from x0 (read;
the minimap draws over it, and the stone fill also spans the full width), then Bar-02/Bar-03 metal whose
width depends on the screen width; the adapter's last-480-units placement is a 4:3 reading (HYPOTHESIS).
[0x00412260](functions/00412260.md) draws the selected tab's alternate art (`+0x40`: catalogue
173/174/175/178, `gui\icons\selected-creature/room/spell/workshop`) over the icon. The Workshop
tab's tint and progress sector are covered in [panel indicators](panel-indicators.md#10-main-workshop-tab-and-main-spells-tab). A hovered tab draws catalogue121 `gui\icons\hilight` over itself with render flag8 (read as additive; built as a lightening overlay). Tab hover follows the widget text id (`+0x30`,
2153+2i; status 2154+2i via [0x0042DB60](functions/0042DB60.md)).
The fifth strip widget `0x00690D98` (catalogue44 `GUI\Icons\i-mise`, local (544,0), 128x128,
text2161 "Resize Panel", callback [0x004167D0](functions/004167D0.md)) collapses and expands the panel
(BUILT 2026-10-20). Collapsing hides category menus1..4, the creature menus5..17 and menus41/44 (41 the
Reaper, 44 the Hero ToolBox, ADR-0670); [0x00417170](functions/00417170.md) moves the strip (menu18), menu39 and menu43 from y0x5B4
to y0x6EC, places menu40 above them, and ends the 3D viewport 0x98 below the strip, so the camera's
centre moves with it ([classic-camera.md](classic-camera.md) §2). Expanding restores the remembered
categories and menu41 and relays out ([0x00416FD0](functions/00416FD0.md)). Not built: the pointer
jump onto the moved button (legacy input cannot move the pointer), sounds 0x134/0x135, and menu40's
move (the query/entity panel). A tab click while collapsed expands the panel first
(0x00416C20, read 2026-10-23, [tab-alerts.md §3](tab-alerts.md)); the adapter changes the
category with the grid hidden.
Menu39 at (1112,1460) 948x156 holds eighteen 88x128 widgets: Review Objective (text2163, art139,
`0x004288C0`), a second button (art153, `0x004247F0`), and sixteen message slot widgets (art127,
`0x00423F50`/`0x00424220`) of which at most eight are used: [message-tabs.md](message-tabs.md)
(BUILT 2026-10-21, ADR-0525). Menu43 is at (2080,1472) 480x140.
Tab visibility is [0x00416E20](functions/00416E20.md) (STRONGLY INFERRED): Creatures and Rooms
always show; Spells and Workshop show only while one of their filtered choices has
availability other than1, and a hidden tab keeps its place.
The common renderer's spell branch excludes spell5 and14 from the normal grid.
It uses separate unknown icons, upgrade state, cooldown wedges and the
scripted FlashButton flash ([tab-alerts.md](tab-alerts.md)). Workshop enumeration places doors before traps and excludes
availability1. Trap selection also excludes definition flag0x2000
([trap slot resolver](functions/00411080.md)). The no-Workshop tint is RGB128 on the tab, subject to the
[manufacture-progress override](panel-indicators.md#10-main-workshop-tab-and-main-spells-tab), and on
every door and trap slot (at widget state 1 only while widget +0x41/+0x45 are zero, at state 2 always; held-channel latches in
[0x00528610](functions/00528610.md)), over the unaffordable RGB100; without a Workshop the cursor marks every
tile invalid ([0x0040B3C0](functions/0040B3C0.md), [0x0040B4F0](functions/0040B4F0.md)) and the
hand places nothing ([Hand_Click](functions/004075E0.md); BUILT 2026-10-21 as tint and refusal). These slot facts are in
[the common renderer record](functions/00412FC0.md).

The adapter routes supported choice keys to the host's existing command
interfaces. Affordability is display feedback; simulation rules remain the
authority for cast/placement validation. Create Imp cost uses the existing
ImpSupplyRules.CreateImpCost, including the live additional-imp multiplier.
Cooldown wedges and research/manufacture progress are built (`BottomPanelChoice.Indicators`, `BottomPanelHud` with `HudSector.Fan`). Their native contract (three clockwise texture sectors drawn by the slot draw,
no digits or crate counts) is in [panel-indicators.md](panel-indicators.md) (read 2026-10-23). The FlashButton tab/slot flash is built ([tab-alerts.md](tab-alerts.md):
level-script only, never raised by research). Default creature overview roster, counters and input use a separate model, `CreatureOverviewHud`;
see [creature overview](creature-overview.md) for confirmed producers and the
remaining alternate-mode presentation boundary.

The bottom-right menu41 is the Reaper talisman, not a creature portrait.
Its control contract lives in [keeper-spell-reaper.md](keeper-spell-reaper.md).
The adapter supports regular spell5 when availability5 is3, and campaign
spell14 when LevelDef.Flags bit0x10 is set and the player has not spent its
one-shot use. Selection refuses while an owned Horny creature remains.
Normal unlock is latched after availability3; noncampaign initialization also
sets it for any availability other than1, preserving the native interface state.
It draws catalogue122's background and123/124/125 native states in menu41's
264-square local(0,12) rectangle, anchored288 virtual units from the right.
Campaign LevelDef.TalismanPieces supplies the quarter count. Retained masked
textures render its native90-degree sectors and500ms unused-one-shot blink.
The active one-shot Reaper countdown uses its retained ReaperTicks divided by
OriginalTicksPerGameSecond and native Gui/spells/rt-0..9 sprites. The native
draw positions are local x128 for one digit,64/192 for two, y72, with128-square
sprite extents. Treating flag2's x as the horizontal centre is STRONGLY INFERRED
from the symmetric positions and screen-edge fit; owner comparison must verify
it. Values above99 remain undisplayed because the native resource-index behavior
outside the ten digit descriptors has not been established.

## Install asset metadata (STRONGLY INFERRED shipped data)

All original artwork remains in the install and is accessed through
IClassicBottomPanelAssets (an `IBottomPanelArt`). Rooms use the existing art catalogue. Additional
records are read with KwdReader and their known record sizes; no bitmap is
written to the repository.

| table | size | id byte | localized name word | icon descriptor | order byte |
|---|---:|---:|---:|---:|---:|
|KeeperSpells|406|0xEE|0xE6|0x20|0xDB|
|Doors|616|0x244|0x23C|0x74|0x245|
|Traps|579|0x20C|0x208|0x74|0x230|

Native door and spell ordinal iterators are [0x0050D6F0](functions/0050D6F0.md)
and [0x0050DE00](functions/0050DE00.md). These match runtime display-order bytes,
rather than ids. The file field positions were corroborated against OpenKeeper
KwdFile.java at4f2ab401; see THIRD-PARTY-NOTICES.md. No source was copied.

The shipped Text.str resolves these to names such as Sight of Evil, Wooden Door
and Gas Trap; the corresponding descriptor names resolve directly through
EngineTextures.dir/.dat. GUI art catalogue0x006A7DF0,69-byte records, confirms
tab ids4..7, unknown icons118..120, selected-room/spell/door/trap ids174..177
and Panel-BG id71. The panel exposes a retained HoverTextSnapshot containing
the localized name and current price; the existing native status HUD draws it
with BF4 glyphs. It creates no additional text strip or typography.

## Input contract and verification

BottomPanelHud (ADR-0805) retains the widgets and captures the pointer from primary press
to release/cancel; the Unity adapter `ClassicBottomPanel` forwards pointer events and caches
decoded native textures. Release outside the
pressed control cancels activation. SetVisibility cancels when ordinary input
is disabled; the host must also call CancelPointerGesture on focus loss and
cancel any in-progress world gesture on a HUD press. ContainsPointer includes
capture outside the panel, so the host can block world commands and camera
input for the entire gesture; otherwise it is true anywhere from x 472 to the right edge,
from the tab strip down, bare stone included (menus 18, 39, 43, 1 to 4 and 41, Q2423). Wheel events page only while over the panel.
Room secondary presses use the same capture/cancel path and emit typed
NavigateRoom requests; the host cycles owned rooms using their retained
CentreFieldX/Y camera position. Native [0x00415F00](functions/00415F00.md) retains
one last-room id across all room types, tries following links of that room
while ownership/type match, and otherwise wraps to the owner's chain head.

The adapter retains one last room but cycles derived rooms in ascending minimum
tile order: the simulation does not store native room ids or owner-chain links.
This is an explicit ordering approximation. Identity uses the room's minimum
tile; a split/merge can therefore restart the cycle. Camera targets use the
existing CentreFieldX/Y and native glide rather than inventing new room centres.

Door and trap secondary presses (Q741) are the Workshop record's
[0x00416070](functions/00416070.md): [0x00416150](functions/00416150.md) cycles
the viewer's doors of the slot's kind and [0x004162A0](functions/004162A0.md) its
traps, each keeping its own last thing. Unlike the room cycle, the walk goes on
from the last thing whatever its kind. ThingNavigation builds both, blueprints
included, newest first as DK2's owner lists are (0x004B4C30 links at the head);
ours orders by descending id. Each press also posts the GUI button (4, kind), ADR-0670.

BottomPanelViewTests cover localized names, live costs, unknown/absent entries,
selected tool cancellation, native grid coordinates, read-only capture and
steady-state allocations. Owner comparison at1024x768 and2560x1440, adapter
allocation profiling and original-game interaction comparison remain required.
