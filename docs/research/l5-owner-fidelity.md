---
systems: [creatures, keeper-spells, hud-front-end, presentation-godot]
---
# Level 5 owner fidelity audit

## Evidence and scope

Owner's Godot recording, hash 602, SDK 11.0.101:
`F:\DK2Evidence\studies\l5-owner-godot-20261213-1310\session-20261213-121056-505-Level5`.
Both journals were opened read-only. The command journal ends at turn 3725;
the frame journal contains 106840 frames. It records seed 1, Campaign mode,
player 3, fog enabled and startup turn 1; the source commit is unknown.

The diagnostic replay used the current hash-604 campaign composition and all
recorded commands. It is not a hash-602 equivalence proof,
an original-game capture, or a rendered Godot frame replay. There are 68 pickup
commands and 71 drops. Across five Dark Elves, all 34 get-up runs advance their
simulation phase monotonically; none restarts its phase. This is measured
remake behavior, not evidence about DKII.EXE.

Native claims below are **STRONGLY INFERRED** from fresh binary reads and shipped
data. The owner's six observations describe the remake. No new native visual
comparison was made. Function records own the detailed native contracts; the
chains below identify the paths read, including the remaining boundaries.

## 1. Pickup count

Read path: `004075E0` creature press → `0040DD20` local queue/hide →
`00513480` command → `004C09F0` hand-state entry → `004C0BE0` → `004BFBD0`
preparation. Hand timing: `004C06F0` table, `004C0B50` interrupted exit,
`004BB2A0` → `004C0AA0` timed exit → `004C0EA0` → `004BC500` insertion.
Held state/action: `0046F360` → `00496700`/`00499A40`.
Panel: `004185E0` → `0040DF80` → `004BCAE0` → `00417850` count draw.
World drawing: `0059B880` tests the local draw bit before `0059C880`.

DK2's local disappearance and panel subtraction precede authoritative hand
insertion. Its one-turn preparation remains intentional; see
[pickup timing](hand-pickup-turn.md). Pending rollback is `0040E0D0`'s 2001 ms
window. The panel subtracts pending membership as well as actual hand membership.

Before: `CreatureOverview.Suppressed` knew only its own panel-click preview and
`InHand`; `WorldView.Creatures` already used `LocalPickups` for world hiding.
World clicks therefore hid the mesh before the count changed. The panel's
one-tick preview could also expire before insertion.

Fix: [CreatureOverview](../../src/DK2.Presentation/CreatureOverview.cs) shares the
same `LocalPickupFeedback` used by world clicks and pending held icons.
[InGameHud](../../godot/DK2.Godot/InGameHud.cs) supplies that instance before input
is processed. Counts and next-target selection exclude the same pending ids,
through acknowledgement or rollback, without changing simulation hand timing.
When supplied, the shared queue is the sole pending source: its rollback expires
even if the legacy overview preview remains and no simulation tick advances.

## 2. Repeating partial get-up

Read recovery path: `004810E0` → `004969D0` → `00496700` →
`00494860`/`00494880` → `004B37D0` → `004B41E0`; poll `00496AA0`,
advance `004B3C10`, wait handler `00481200`, chooser `0048BE50`.
Draw: `0059B880` → `0059C880` → `00496960`/`0043D730`, `004B44E0` →
`00583120` → `00585ED0`; interpolated positions `0059C2A0`.
Drop-to-recovery entry is documented in [landing](hand-drop-landing.md).

DK2 runs action 53's get-up once and draws the interpolated authoritative phase.
The replay's non-restarting simulation clock agrees with that contract.

Before: `ScenePresenter.CreatureVisual` omitted `CreatureView.AnimationPose`.
A stationary creature's changing phase did not trigger `UpdateCreature`.
`WorldScene.DrawCreatureClip` repeatedly sampled the first retained interval as
the turn interpolation fraction restarted: the observed partial rises did not
require a repeated simulation state.

Fix: [ScenePresenter](../../src/DK2.Presentation/ScenePresenter.cs) includes the
pose in equality and hashing. [CreatureAnimationPose](../../src/DK2.Presentation/CreatureAnimationPose.cs)
has value equality. The existing Godot authoritative pose consumer now receives
each interval. Unchanged poses remain deduplicated.

## 3. Guard response gliding

Read response path: Guard Post update `004A84E0` → route `00471890` resuming
254 → run-speed setter `004887D0`; report handler `004759A0` → chooser
`0048BE50` → clock/draw path in section 2. Ordinary moving run mode selects
art 2 at `0048C3EA..0048C410`.

Before: `WorldView.IsTravelAnimation` omitted `Reporting` and `RaisingAlarm`.
The route moved the creature while `PlaysMappedAnimation` returned false, and
the activity key fell back to ordinary walk art rather than the running key.

Fix: [WorldView](../../src/DK2.Presentation/WorldView.cs) classifies both routed
activities as travel, enabling the existing run mapping and movement playback.

This closes the demonstrated presentation defect. The entire guard-job and
ordinary fight-detection chain has not been independently re-read to every
callee. `TrapRules.ReportToRoom` also sets `Running` before routing, whereas the
native response sets explicit run speed and its stamp after successful routing.
That separate simulation correction remains Q928; no speed rule was guessed.

## 4. Imp dragging a downed creature

Read attachment path: `0048B4A0` takes hold; `0048B5F0` saves the victim's old
position, copies the carrier's position and turns the victim half a turn.
The chooser's `0048C22A..0048C247` arm selects carrier art 19.
`00494880` resolves missing 19 to 9; `004B41E0` leaves its nominal rate intact.
The dying chooser selects art 7 while busy and art 41 when free.

Update-order reading: `0050A450` → `004B7830` visits every creature through
vtable slot 0x14; `00488930` copies previous position before its state handler.
There is no dragged-creature skip in that sweep or at the copy. A victim updated
after its carrier can overwrite the attachment's previous point in DK2 too.
Changing that order merely because it looks wrong would be unsupported.

Ours draws a carried body between its carrier's previous and current points (`WorldView.Creatures`),
because the body's own previous point is already this turn's when it updates after its carrier. That
is our presentation choice; DK2's look is not captured (owner's Level 6b play, 2026-12-16).

Before: `ArtSourceMap` mapped `carrying_body` to walk art. The view supplied walk
speed scaling; the shipped `Imp-Drag1` has movement scale zero, so changing only
the resource would freeze its clock. A settled dying creature also kept the
dying animation instead of projecting the simulation chooser's static art 41.

Fix: [ArtSourceMap](../../src/DK2.Art/ArtSourceMap.cs) maps body carrying to art
19, with native fallback 9. `WorldView` gives an actual carrier this clip ahead
of ordinary standing/velocity selection, without walk scaling or walk footsteps;
it also draws the selected downed art 41 as a static mesh. No spatial offset was
invented. The authored drag clip is 12 frames at 30 fps.

The full casualty acquisition/delivery chain, victim geometry against a native
frame, height clamping and the attachment's explicit previous-position save
still need closure under Q929. This is a bounded presentation correction, not
proof that every reported forward-body case is resolved.

## 5. Remaining pickup/drop feel

Fresh reads cover the pickup chain in section 1, held state/action
`0046F360`/`00499A40`, pending rollback/queued drop `0040E0D0`, and dangle draw
`0040D670` → `00494860`/`00494880` → `004B37D0` → `0059B0C0`.
The dangling mesh uses the last actual hand member and its own wall-clock phase;
pending icons are a separate local-feedback path. The held action's sound gate
is cycle-based and limited to the viewer's last held creature.

Newly identified differences are fixed in sections 1, 2 and 4. Existing fall,
release/contact sounds and cursor timing findings retain their canonical
[drop presentation comparison](hand-drop-presentation.md#7-ours-against-this-adr-0831-built-2026-12-09-not-watched).
The [ordinary fall turn is now interpolated at hash/save609](drop-heading.md#hand-fall-interpolation-hashsave609).
Temple-slot and flyer descent remain in that comparison.

The bounded input/state/draw chain for ordinary fall yaw is read in the linked
heading section. General drop-input/fall/sound parity, cursor lifetimes and
cooldowns remain Q930; this interpolation correction does not close them.

## 6. Thunderbolt target highlight

Read targeting path: `0040B7F0` → selector metadata `005177B0` → creature
permission `004BBA40` → Thunderbolt location/target validators
`00517B80`/`00517930`; publication `0040ACD0` → hover arm of `0043B220` →
`004B45B0` → `0059D4B0` → animated material gate in `00584900`
(`00584FC9..00584FE3`, scoped disassembly).

Valid creature targets receive the existing red material overlay, not an
outline. Additive/alpha-blended materials are skipped. Thunderbolt's ordinary
target selector admits a creature owned by neither caster nor neutral,
including allies, on qualifying self/allied land; mana and cooldown still gate
permission. Objects do not publish their ids through this creature hover path.
Q537's object-cast path remains a separate [boundary](keeper-spell-casting.md#6-object-targets-and-the-shipped-selector-census).

Before: `HoverCursorResolver` emitted only the ordinary Hand pickup tint, so an
eligible enemy spell target had no highlight and an ineligible own creature
could retain the pickup tint.

Fix: [HoverCursorResolver](../../src/DK2.Presentation/HoverCursorResolver.cs)
emits the existing tint for a permitted creature hit while a thing-target spell
is armed, off the GUI and with world input enabled. It suppresses ordinary Hand
pickup tint during spell targeting. `InGameHud.DrawFrameHover` and
`WorldScene.DrawHoverOverlay` consume that flag through their existing red pass.
Native retained-hover-id behavior and reverse-target flag 4 remain existing
[adapter limits](possession-target-highlight.md).

## Code locations

| Problem | Changed boundary |
|---|---|
| 1 | `src/DK2.Presentation/CreatureOverview.cs:246`, `godot/DK2.Godot/InGameHud.cs:429` |
| 2 | `src/DK2.Presentation/ScenePresenter.cs:151`, `src/DK2.Presentation/CreatureAnimationPose.cs:11`; consumer `godot/DK2.Godot/WorldScene.Creatures.cs:234` |
| 3 | `src/DK2.Presentation/WorldView.cs:2724`; remaining speed difference `src/DK2.Simulation/TrapRules.cs:368` |
| 4 | `src/DK2.Art/ArtSourceMap.cs:408`, `src/DK2.Presentation/WorldView.cs:2125`; unchanged attachment `src/DK2.Simulation/CarryRules.cs:185` |
| 5 | `HandSystem.cs:708`, `WorldView.cs:2230`, `PoseInterpolator.cs:68`, `SceneFrame.cs:170`, Godot `WorldScene.Creatures.cs:227`; regression `OwnerLevel5HandTests.cs:18`. [Bounded hash609 correction](drop-heading.md#hand-fall-interpolation-hashsave609); remaining drop comparison linked above |
| 6 | `src/DK2.Presentation/HoverCursorResolver.cs:227`; consumer `godot/DK2.Godot/WorldScene.Hover.cs:100` |

## Verification

Presentation-only changes; hash/save remain 604. No simulation-state or layout
change requires the hash-bump artifacts.

All 12 new regression cases fail with the fixes disabled. They cover pending
counts/rollback/acknowledgement, pose deduplication, both responder activities,
spell tint/refusal, drag art/rate/standing priority, and static downed art.

A frame-schedule replay consumed all 106840 recorded frames, matching each
recorded start tick and executing 3724 ticks after startup. It ended at world
tick 3725, current-code hash `A0EC442B49DF7DF2`. All 68 pickups reduced their
panel count immediately; 477 authoritative pose snapshots reached the
presenter's retained target; 408 moving responder-ticks selected running
playback and 131 carrier-ticks selected drag art, with no mismatches in those
checks. The probe did not reconstruct pointer hits or render Godot pixels.

The six Release suites pass with no failures: AI 1042, Behavior 842 (5 skipped),
Simulation 6750, Presentation 3776, Tools 247 and Core 60: 12717 passed, 5 skipped.
The Tools/Core runs include the repository-wide C# style and license-header gates.
The final Godot Debug build has zero warnings and errors. The independent reviewer
accepted the bounded presentation scope with no remaining blocking findings.

The documentation gate reports `no budget violations in what changed since HEAD.`
The KB gate reports `kb check: 3868 records, no findings.` Its unchanged-citation
reading notices remain informational. The generated function index was refreshed.
Rendered owner-session and native visual acceptance remain open.

## Second recording: Sentry construction investigation (Q931)

Evidence: `F:\DK2Evidence\studies\l5-owner-godot-20261213-1550`,
`replay/level5-modern.yaml` and `replay/tied.journal`. The unmodified
hash-604 replay matches all 6997 recorded hashes. Its `destroyed` ending is
the window closing, not a reproduced gameplay failure. This recording is
separate from the earlier session above.

Initial whole-body reads: placement `004C3860` → queue `005066E0`;
job entry `00470080` → finder/room-route calls; category hook `0047B190` →
credit `004C3200` → destination search/head pop/crate-maker calls.
The five function records own those **STRONGLY INFERRED** body-level findings.
The continuation below extends delivery, installation and drawing reads;
Q931 retains the unclosed boundaries. Existing downstream research is in
[Workshop crates](workshop-crates.md).

Measured remake behavior: the first two blueprints are at `(19,37)` on
tick 2017 and `(17,37)` on 2022. The sampled world contains no Troll at 2025;
Troll 29 appears at 2149. The owner drops it in the Workshop at 2207;
after landing, stun and getting up it selects Manufacture at 2221;
the first crate is made at 2321. Imps build these traps at 2812 and 2410.
Frame-log tick → play-time pairs are 2017 → 504.608 s, 2022 → 505.853 s,
2221 → 555.607 s, 2321 → 580.606 s, 2410 → 602.851 s and 2812 → 703.356 s.
These are not independently aligned desktop-video times.

All 23 queued trap/door items are manufactured in the recorded prefix.
At tick 4000 the queue is empty, while Sentry blueprints 18 `(25,39)` and
19 `(24,39)` remain. Crates 218 and 224 are loose on neutral-owner-2 **Water**
tiles 1958 `(20,38)` and 1908 `(21,37)`. A fresh hash 604 diagnostic replay
matches all 6997 hashes and pins both losses: Imp 11 drops 218 at 3884 and
Imp 24 drops 224 at 3891, each leaving the delivery walk for threat-flight
resume 221. Imp 11's recorded source is hero Sentry trap 8 (type 14, owner 1,
`(25,36)`); its fear reaches 74. These are replay observations, not native captures.

The owner builds Wooden Bridge over `(21,37)` at 4947. At 4950 that tile is
owner 3 / terrain 17 and crate 224 is claimed again. Imp 13 carries it to the
Workshop, stores it at 5016, fetches it for the blueprint at 5023, and `(25,39)`
is built at 5099; `(24,39)` is built at 6207. Water under 218 remains unbridged
through 6975. The corresponding blueprints are waiting for delivery, rather
than an unfinished manufacture order.

The independently reread recovery chain is **STRONGLY INFERRED**:
`00468520` kind 8 → `00468D10` → `0046B9C0` → `00468910`.
`004502D0` suppresses liquid tiles from the outer ring; the centre and dig/mine
exceptions remain. The object handler itself admits own ground or Water.
Kinds 9/10 instead use `0046BD70` and Workshop stored-list leaves
`004F5B00`/`004F5B70`, which cannot supply the unlisted loose crates.
The recorded waiting/recovery therefore agrees with these native gates;
no manufacture or water-recovery rule change is justified.

Installation read: `00467040` → `004651A0` → optional `004559B0`/`004F5860`
→ `0048B4A0` (object slot+6C=`0049C250`); then `004671B0` → `0048B500`
(slot+70=`004B7260`) → crate slot+20=`004B2AD0` → `004A96D0` → sound 328,
blueprint/task removal. The crate dies in the later `004B7830` removal pass,
through `004B5C30` → `0049BEC0` → `004B7B10`; managed removal is immediate.
Completion clears the blueprint override through `004A9F10` → `004B4610`.
Shipped `Traps.kwd` trap 3 art 0 is `Trap_Sentry(Static)`, type 5, flags 1,
scale 4096: ordinary `004A84E0` → `0059B880` → `0059CCF0` → `00580480`
submits the static Sentry. There is no separate type 6 construction animation.
The individual function records carry the helper/vtable readings.

Relevant managed boundaries: `ManufactureRules.Credit`
(`src/DK2.Simulation/ManufactureRules.cs:197`), `TryTakeBlueprint` and
`UpdateCarryingCrate` (`src/DK2.Simulation/Systems/ImpTaskSystem.Crates.cs:33`
and `:358`), and `CrateRules.Unlist` (`src/DK2.Simulation/CrateRules.cs:334`).
No manufacture timing or priority change is justified by these observations.
Q931 retains the native threat/route and generic action-clock
comparison. Generic mesh-loader/GPU, route/task-pool and sound-interface
internals are not claimed closed. The water waiting episode is explained;
this is not a claim that the full trap pipeline has been proved equivalent.

Continuation verification: all six Release suites pass, 12749 tests passed and
5 skipped, including the Tools style and Core license-header gates. The
independent reviewer accepted the findings after three precision corrections.
Hash/save remain 606; the recorded-session diagnostics use the isolated
hash-604 baseline. The continuation below adds a presentation fix.

### Workshop admission, work and carry animation continuation

**STRONGLY INFERRED**, complete bodies except the explicitly scoped
reads in their records: idle `00476FC0` → `004778E0` first tries
Lair acquisition (`0046F390` → `00491880` → `0048F380` → `00477B40` →
`0048F350`/`004888C0` → `004E0470` → route `00471740`/`00471A70`, resume 80).
Happy choice `004780E0` → `00478800` → job 5 `00470080` → `004F6200` →
`00471A70` → `00476D30` → category 5 enter `0047B0A0` → `004E7F80`/
`004E5A70` → `004E53B0`/`004F6140` checks own reachable Workshop, queue,
crate space and capacity. Availability 3 gates failure messages, not valid
admission. The dispatcher blocks voluntary Manufacture during Call To Arms;
room drop `004E8DA0` checks hated job before state 63. Default shipped Troll
happy job 5 has weight 100 and manufacture 60; this is not an exhaustive audit
of campaign overrides or a fixed species list.

The strict hash-604 diagnostic has no owned positive-rate maker at 2017 or 2148;
Troll 29 is the first at 2149. The owned Workshop already has 11 tiles, capacity 4,
used 0 and crate space. At 2168 the Troll is seeking a Lair, not refusing a
manufacture order. It is dropped at 2207, finishes get-up at 2220, starts state 63 at 2221
and credits 15 each turn from 2222, including its walk to the machine. Work state 65
starts at 2239; crate at 2321 follows 1485 points at 2320 against cost 1500. Loader
`00492320` normalization makes 60/4 = 15; `0047B190` → `004C3200` does not divide
again. Our `ManufactureRules.Credit` uses that normalized rate. Neither the
initial delay nor the later Water episode establishes a manufacture bug.

Machine/action chain: `00470110` → `004F5BE0` → route to state 64 → `00470470` →
action 32 (`004950C0` setup) → `004969D0` → `00496700` → `00494860`/
`00494880` → `004B37D0`. Troll art 22 falls back to art 5, `Troll_Melee`,25 frames at 30 fps.
Post-crate `00470B20` starts action 35/art 8 (`Troll_Happy`,23 frames at 30 fps);
`00496AA0` distinguishes action 32's handler-completion latch from action 35's
animation completion. No fixed cheer timer was read. Managed work selection
is `WorkshopStep.cs:245`, `WorldView.cs`'s working arm and `ArtSourceMap.cs`'s
22→5 fallback. The post-crate action 35 projection remains unbuilt. Machine
retry reachability is separately Q936; the independently reviewed failed-entry
maker-count defect is [DK2-085](https://github.com/franjom/netherhold/issues/2#issuecomment-7678475315),
whose evidence is [the maker-count section](leave-hook-bodies.md#4-the-workshops-maker-count-player-0x8a).

**Carry animation fix:** `0048BE50`'s ordinary drag arm chooses art 19 when creature +0x3C5 is nonzero,
before ordinary action selection, with missing art 19→9. `004B37D0` defers replacement;
`004B41E0` scales only requested slots 1/2, so art 19 uses nominal clip rate despite
`0048D000` supplying speed. Imp art 19 is `Imp-Drag1`,12 frames at 30 fps. Portal gems
are excluded: action 20 in `0049AC80` → `0048B350` stores +0x3C3; factory `004B7A90`
→ constructor `004B7190` installs object vtable 0066D654, whose +0x78 leaf
`0049C290` only sets object +0x146 mask 0x4. It does not set creature +0x3C5.

Previously `WorldView.cs:2299` selected drag only for carried creatures; hauled
objects fell through to walking. It now resolves attachable carried objects
through the world, preserves higher-priority death/creation/form/chair choices,
and projects drag before ordinary GetUp/work choices, looping and deferred at
nominal rate with no walking footsteps or unrelated action pose/start stamp.
The same fix covers the special carried by Imp 13 at 2800 and trap-crate carriers
at 3813/3839 in the replay. The generic native pending-animation/action-clock
lifecycle is still outside this bounded ordinary-hauling projection.

`DraggedCreatureRenderingTests.cs:71` pins crate/special movement, stationary
and retained-standing-art cases, GetUp priority, creation precedence and the
gem exclusion. Eight tests failed before the production fix; all 16 focused
tests now pass. All six Release suites pass 12760 tests with 5 skipped; Godot
Debug builds with zero warnings/errors. Simulation/save hashes remain 606.
