---
systems: [imps-tile-work, hud-front-end, presentation-godot]
---
# Special-object display

## Hover, rocking and idle

The contextual cursor, ordinary stationary rocking and process36 idle204 emission are built. Shared
thing tags follow the represented construction/release events; exact native-session phase equality
remains a separate comparison boundary. The binary findings below are **STRONGLY INFERRED**, not
native visual confirmation.

Cursor chain: `0040AE80` → `0040C1E0` → `0049C160` → `004B7250`; binding `004B7190`, vtable
0066D654+0x74; neutral-player producer `0051EF80` → `004C2340` (level-loader read `00513870`).
Context/channel publication follows `0040ABC0`/`0040E3C0` → `0040ACD0` → `0040AAE0` → `005B2BD0` →
`005BB2A0` → `005DBAC0` → `005DC120`, placed by `005DC580`. A qualifying special uses contextual
state 3, `Idle.png` (the finger). The use arm has no health or hand-capacity gate.

Rendered picking is read through `005992B0` → `00572820` → `00588A60` → static vtable
0066FD1C+0xC=`00582D30`; fallback `0044DEC0`. Mode 1 admits triangles by oriented edge tests and
ranks mean vertex depth; mode 0 uses mesh-centre depth only if no first-pass candidate accepted.
Generic screen-plane intersection, lazy mesh loading and final backend parity are not claimed
closed.

Rocking/reset chain: `0049B1C0` installs floor art immediately through `004B37D0`; the immediate
tail resets private seed/readiness. Deferred installation bypasses that reset. `0040C290` invokes
`004B4430` before use/publication ownership permission. First refresh captures angle bases and
consumes no randomness; later refreshes make three range 50 calls to `005558D0` on the private
render seed, applying `base + draw − 25` modulo 2048. World randomness is not consumed. Static
drawing uses pitch/roll+0x20/+0x24; jittered +0x22 is unused by this mesh path. The function records
contain the exact field/reset writes.

Cadence is host-based: `00525370` → active getter `00559670` (`005567F0`/`005B4330`) → `00526590` →
interface slot+0x10=`004039A0` → `0040BFF0` → `0040C290`. All three normal HUD passes refresh the
pointer; `00406530` adds refreshes for unconsumed physical-button edges, not mouse axes. This
happens before the simulation-turn loop and accepted-render gate, including while paused. A
stationary qualifying hit captures once then jitters twice in the first host iteration, and jitters
three times in later iterations, plus eligible pointer events.

On the ordinary stationary path, `004B7830` → `0049BD20` → process 36 `004A2C00`, physics `004B2030`
and auxiliary animation `004B3AD0`/`004B3B40` retain the jittered pose. Static `0059B880` →
`0059CCF0` supplies identical previous/current pitch and roll. There is no unhover reset on this
inspected path; immediate art installation resets seed/readiness without restoring current
pitch/roll. Moving, held and externally altered-state lifetimes are not promoted to that same
conclusion. Neutral specials do not receive ordinary red hover tint: rocking precedes the ownership
gate. Do not invent a red glow or zero angles when hover ends.

Idle chain: process 36 table arm in `0049E600`; `0049B1C0`, `0049BD20` → `0049EED0` → `004A2C00` →
`00509580` → `0050E490` → `00440420` → `00440350` → `00434700`. The handler emits fixed effect 204
when `(turn + nativeTag) & 15` is zero. The tag is not included in its effect payload. Shipped
Special Crate Idle 204 generates Sparklea element 370/type 3; its recipe already exists. Sprite
drawing was followed through `0059C360` → `0057F1E0` → `0057F7E0` → `0057F3D0`; final
projection/light/backend helpers remain scoped.

Identity chain: `004B7A90` → `004B7190` → `004B5EF0` → `00507850`. The allocator scans shared
occupancy from its cursor; release `00507920`/ `00507970` does not rewind it. Loader `00513870`
establishes players, then 448 creature slots (`004B5A10`), then 672 room slots
(`004EC000`/`004E3790`) before the final KWD pass. With a fresh empty table and no intervening
constructor, 7+448+672 persistent reservations occupy 1..1127; creature/room reuse retains tags.
Dynamic objects, shots, doors, traps, action points, effect generators and bodies share subsequent
allocation. NativeThingSlotPool preserves existing managed entity IDs while recording the shared
cursor and occupancy. Represented construction/release events feed it; save/load and render copies
preserve its state. This is a partial mirror: native chronology and exhausted-factory behavior
remain explicit comparisons. A frame-snapshot reconciliation does not establish constructor order.
`ObjectState.Id` is not an established phase substitute.

At hash/save 607: `SpecialHover.CanUse` (`src/DK2.Presentation/SpecialHover.cs:17`) mirrors flag
0x100, no drag, viewer/neutral object ownership and own floor. `HoverCursorResolver.cs:196` uses it;
`HandCursor.cs:60` maps the result to `Idle.png`. ObjectState.BeingDragged is separate from carried
identity; take-hold sets it and put-down clears it. Rocking follows the resolved special hit rather
than this stricter use predicate.

Eight owner/floor/flag/drag cases plus two health/full-hand controls cover that cursor predicate.
Restoring only the old resolver fails the two permitted cases; the fixed hover-resolver set passes
33 cases. This does not claim that a full hand's contextual channel overrides its visible holding
animation.

Implementation: `SpecialRocking.cs:30` mirrors first capture, private draw order, wrapped pitch/roll
and retention. `InGameHud.Specials.cs:13` refreshes the existing resolved special hit before use
permission; three host calls precede simulation, plus unhandled Left/Right/Middle/fourth-button
edges. Motion and wheel add none. `WorldScene.Hover.cs:20` updates the actual model rotation;
`WorldScene.Objects.cs:242` retains it through normal pose updates and resets seed/capture on
changed art identity. Immediate same-art installation, external rotation writes and moving/held
lifetimes remain integration boundaries. Q933 retains those, pick/backend and native comparison
work. The recording's object 1/tick 4000 identity is in the [hauling
section](specials.md#level5-special-hauling-hashsave605).

Event route: `005DDA90` → axis `005DDE50`/vtable00672900 → `005DD8B0` → sink+14=`005BB660` (forward
only); buttons `005DDF30`/vtable006728F8 → `005DD8C0` → sink+18=`005DC920` →
callback-table+4=`00406530`. `005BB5A0`/`005BB0A0` bind the sink; `00402D00` binds the callback.
Queue `005BC6C0`/`005D9990` slot20=`005D9FE0` invokes event slot0; wrappers and helper boundaries
are in their records.

Verification: five private-sequence/reset/retention tests fail with the identity pose and pass with
rocking. The real Godot event probe fails with the broad mouse filter and passes 19 button/axis
cases. All six suites pass 12765 tests with 5 skips; Godot Debug builds with zero warnings/errors.
Independent review approved the bounded static implementation. That rocking-only commit retained
hash/save 606; idle state below uses 607.

## Process36 and persistent appearance (hash/save607)

`SpecialIdleRules.Tick` (`src/DK2.Simulation/SpecialIdleRules.cs:19`) dispatches before generic
hand/health gates. It preserves the drawn bit while dragged; otherwise lava clears drawing and
returns before emission. A non-lava tile sets drawing. Native turn is the processed turn
(`CurrentTick.Next` in this engine), not the pre-turn stamp. Fixed204 requests carry logical XYZ,
owner and heading0, without consuming world randomness. Restarting process0 selects the authored
StartState without dispatching it until the following turn.

`0049B1C0` post-art initialization writes render lift819 for definition flags0x1C. `004E12A0`
Library storage writes special scale2400/lift4864; `004E1590` release restores scale4096/lift682 and
neutral ownership. Generic membership unlink does not perform those appearance writes.
`ObjectAppearanceRules.cs:19` stores them persistently. Immediate same-art installation can also
clear them; that notification remains unrepresented.

`0048B4A0` → object slot+6C=`0049C250` sets the distinct dragged bit; `0048B5F0` copies previous
position then attaches exact carrier XYZ and opposite heading, and `0048B500` → slot+70=`004B7260`
clears the bit after placement. Our carrier height is ordinary-floor-relative; object logical Z is
absolute. `0059C2A0` adds the current render lift to both previous/current draw points.
`PoseInterpolator.cs:58` adds it after logical-height interpolation; effects retain logical
coordinates. Common position-setter clamps and full class2 membership parity remain partial.

`NativeThingSlotPool.cs:61` initializes the shared allocator; ordinary allocation visits1..4094,
wrapping before4095; release does not rewind. Fixed player/creature/room reservations occupy1..1127
in the represented fresh-level prefix. Objects, shots, doors, traps, action points, generators and
corpses consume subsequent tags. Creature-pool reuse retains reservations; `00487C70` allocates the
corpse before bed release. Allocator exhaustion is represented as missing metadata, without claiming
native factory failure behavior is settled.

**CONFIRMED capture:** `F:/DK2Evidence/studies/l5-tooltip-mode-20261213-a01`, turns1..2, contains
five neutral process36 Specials with tags1174..1178, scale4096, offsetZ819 and logical Z4096.
Tags1128..1163 are already free; their constructor/release history is unread. Do not insert an
arbitrary36-tag gap to align a snapshot. The add-only `initial-specials-extract-receipt.json`
records the source capture/memory and extract hashes.

Library destination/admission remains incomplete: `0046E480` chooses a room by worker position
through `004C6610`, then a valid shelf point by object position through `004E1D60`. `004E11A0`
admits fewer than two stored books/specials per type64 bookcase. `004E1A10` permits two registered
undragged objects per valid shelf cell; `004E12A0` positions a pair at opposite682 XY offsets. The
remake still uses nearest empty tiles and does not implement these gates/pair placement. These are
Q932, not a closed hauling claim.

Verification: removing only the idle dispatch fails six SpecialIdleTests cases; restoring it passes.
Snapshot/copy tests preserve tag phase, flags and appearance; the render-copy allocation budget
passes. The Level1 journal refresh retains64 command frames and2793 ticks, with2794 independently
matching hashes. Level1 playbook seeds1/2/3 win at1830/1706/1860 ticks with ReachedPickup (test
policy, no build-receipt acceptance claim).

All six Release suites pass (12780 passed, 5 skipped), including the refreshed Behavior and
Presentation runs and style/license gates. Godot Debug builds with zero warnings/errors. Hash/save
are 607; pin `0xC7DB99E4CA21609B`.
