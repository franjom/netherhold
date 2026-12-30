# Handoff

Current work and entry points for the next session. Decisions, evidence and open
questions live in their canonical documents; this file links to them.

## Project state at a glance — 2026-12-28, hash 648

Figures are measured by the commands in [research status](RESEARCH_STATUS.md#counts--run-the-command-never-hand-maintain);
goal-by-goal detail is in [goal alignment](GOAL_ALIGNMENT.md).

- **Built.** The dungeon loop runs headless from shipped data: tile work, rooms, economy,
  needs, jobs, moods, combat with spells, heroes, doors, traps, the Hand, fog, research, all
  thirteen keeper spells, triggers, winning and losing, and our own save. 219 of 281 creature
  states and 62 of 81 creature actions are built. Pathfinding is DK2's navigation mesh and
  steering. The computer keeper runs DK2's task machine. The classic look, HUD, front end,
  campaign loop, speech, music and world sounds play in Godot from the install. The campaign
  bot wins Levels 1–4 on seeds 1–3 ([current Level 1 proof metadata](../knowledge/playbooks/level1.yaml)). Test and ADR counts are in the
  [generated project status](../DK2_REIMPLEMENTATION_PLAN.md).
- **To build.** 24 creature states: 9 read or partly read and not built (109, 200, 209, 220,
  261, 265, 266, 268, 271), 9 unread (49, 159, 198, 219, 243, 244, 247–249), 5 whose
  handler does nothing and that nothing enters, and 158, left unbuilt by choice. Also: the
  trigger types nothing carries out (`dk2tools kwd unreached`), possession's carry and
  throw, the remaining room-effect stream draws (Torture, Temple, Graveyard), DK2 `.SAV`
  import, a level-editor UI, an external mod format, replacement assets beyond the Imp, the
  debug tooling of gap 10, and multiplayer transport (M14). The skirmish start is built headless
  (ADR-0832, scenario `skirmish:`); its lobby screens and a Godot session are not. The eight typed
  cheats and the cheat mark's copies in the profile and hi-scores (ADR-0589) are not either; the
  developer console is. Research-only notes are
  counted in [research status](RESEARCH_STATUS.md).
- **Needs analysis.** Parity past Level 5's matched prefix (Q772, Q853 at turn 2335; Q773,
  Q774), Level 4's Guard-room exposure (Q710), Level 7 Imp casualties (Q582, the owner's
  standing priority), the bot's Levels 5–6 passes, and the remaining [open questions](research/open-questions.md).
  Owner acceptance of the classic presentation (ADR-0497) and of possession is open.
- **Binary still to read.** The census (2026-12-10, before the triage records) found
  records for 2,301 of the core's 3,565 functions, 85% of its bytes, and at most 632 unread
  core functions (79 KB) reachable from the turn, the action table or the loader; triage
  then recorded 610 of those. Current record counts are in [research status](RESEARCH_STATUS.md);
  breakdown and method: [binary census](research/binary-census.md) §1.
- **Unread core functions: done.** The reviewed todo of 63 functions (2026-12-10 to 2026-12-16, hash 587
  to 618) is finished and deleted; each result is in its function record. Nothing in it was checked
  against the running game. Twelve stay unbuilt because shipped data or play cannot reach
  them; for game actions that rests on a search for direct senders. Parts of built rows still missing:
  - **Hand and dragging:** a dragged casualty is off the map for about 25 consumers (Q924), object dragging
    (Q925), the creature walk of the [Hero Lair control](research/functions/005136E0.md).
  - **Spells on objects:** every [object cast](research/functions/004BBBC0.md) is refused before payment
    (`ObjectCastRefusal`), so no Chicken possession.
  - **Heart loss:** the rest of [Heart_OnDestroyed](research/functions/004DA560.md) (message 0x57, Specials) and the local campaign collapse `0x004DAE40`.
  - **Temple:** reward placement and some reward branches ([004F1660](research/functions/004F1660.md)).
  - **Health after a Lair rescue** (Q728) and the alert timer `+0x45B` of the Lair guard's busy gate
    ([00491880](research/functions/00491880.md)).
  - **Workshop sale:** crates are re-adopted once, not once for each remaining tile
    ([004F58A0](research/functions/004F58A0.md)).
  - **Floor changes:** a room attack's close and a creature caught in the air
    ([004EDF20](research/functions/004EDF20.md)).
  - **To watch in Godot:** the camera turning after a queried creature, and a loose Special when a Combat
    Pit is built under it.

## Current state

- Level 5 owner-session interaction corrections and remaining Q928–Q930: [audit and verification](research/l5-owner-fidelity.md).
  The second recording's [Sentry waiting episode](research/l5-owner-fidelity.md#second-recording-sentry-construction-investigation-q931) and initial admission are explained. Ordinary hauled objects now select native drag art 19; remaining pipeline comparison is Q931, with no manufacture timing fix justified.
  Special-box hauling now includes the [Library destination, admission and pair-placement correction at hash/save 608](research/specials.md#library-storage-hashsave608); broader route, lifecycle and visual boundaries remain Q932.
  Godot excavation debris survives the [event-time navigation gate](research/terrain-digging-debris.md#godot-event-time-navigation-gate-owner-level-5-recording); rendered acceptance remains open.
  Timed pickup now completes in the [following keeper phase at hash/save 606](research/hand-pickup-turn.md#level-5-owner-session-delay-correction-hashsave-606). [Ordinary hand-fall yaw interpolation is built at hash/save 609](research/drop-heading.md#hand-fall-interpolation-hashsave609); broader hand/drop parity remains Q930.
  The [special-object display](research/special-object-display.md) now includes the contextual cursor, ordinary stationary rocking, shared-tag idle emission and persistent scale/lift at hash/save 607. Constructor-phase equality and other integration/visual comparisons remain Q933; the bounded Library kernel is built; broader hauling boundaries remain Q932.
  The [hero-wall investigation](research/floor-and-terrain-pieces.md#level5-hero-wall-degradation-investigation-q934) records the support releases and implemented profile-derived campaign material phase. Support callback timing, noncampaign phases and native visual comparison remain Q934. No health-stage patch is justified.
  The [tooltip-size investigation](research/world-hover-text.md#level5-tooltip-size-investigation-q935) leaves font/render behavior unchanged; physical-size measurement and remaining layout/display mapping are Q608/Q935.

- Level 6b owner play (2026-12-16, recording `D:/DK2Play/l6b`, hash/save 630): trigger actions 16 and 23 and the timer 16 condition read
  their Value as seconds, so the level's time limit runs 40 minutes ([level-time-limit.md](research/level-time-limit.md) section 2; Q919 narrowed);
  the Torture Chair shows its seated model between pulses ([0048BE50](research/functions/0048BE50.md)); a carried body is drawn between
  its carrier's points ([l5-owner-fidelity.md](research/l5-owner-fidelity.md)); a Prison's Door Bar is a hand target
  ([prison-gate.md](research/prison-gate.md#5-the-door-bar-as-a-hand-target)), and nothing is pushed
  through its bars any more, a step back being the physical pass itself since hash 635 (Q938-Q940 answered, Q947).

- Function records checked against the code use ADR-0833 and the `verify-function` skill.
  `dk2tools kb verified` and `kb check` report current stamps and gaps. Slices use ADR-0840
  and the [slice plan](plans/2026-12-17-kb-deep-check-slices.md); measured results and costs are in
  [verification plan §8](VERIFICATION_SWEEP_PLAN.md#8-the-deep-check-and-the-verified-stamp-pilot-of-2026-12-16).
  Slice 07's second repair is accepted; its scope, results and costs are there, with
  the [accepted handback](../build/verification/slice-07/HANDBACK.md). The separate returned-u03
  redo awaits handback/acceptance (2026-12-22): see the [redo handback](../build/verification/slice-07-u03-redo/HANDBACK.md)
  and verification plan. No executable fix or native runtime scene accompanies the redo;
  Casino wheel RNG (Q1234) and zero-windup timing (Q1235) remain open.

- Milestones and acceptance criteria: [reimplementation plan §8](../DK2_REIMPLEMENTATION_PLAN.md).
  Generate counts with `dk2tools status`; use `dk2tools coverage` for implementation
  coverage. Neither counts nor historical test totals are maintained here.
- Imp task-walk teleporting (Q418): [ADR-0825](DECISIONS.md#adr-0825---let-veteran-imps-teleport-to-work); scope and limitation in the [wrapper record](research/functions/004651A0.md).
- Current simulation/save composition and proof status: [hash/save 651](research/hash-versions.md#versions).
- Q1895's [award checks](research/heart-destruction.md#last-keeper-award-hashsave-645) and [verdict-before-consequences sampling](research/level-statistics.md#1-life-cycle) are built; only real combat-attack-to-verdict coverage remains open. The clean-commit Level 1 playbook is re-proven ([proof metadata](../knowledge/playbooks/level1.yaml)).
- Fallen-keeper services and continuation (Q1893/Q1594/Q1606) share the reviewed guard ([scope](research/heart-destruction.md#keeper-services-after-heart-loss-hashsave-644)). The clean-commit Level 1 playbook is re-proven ([proof metadata](../knowledge/playbooks/level1.yaml)).
- Q1927 Heart mana transfer and one-shot gain accounting are built ([scope](research/heart-destruction.md#mana-transfer-hashsave-643)); the clean-commit Level 1 playbook is re-proven ([proof metadata](../knowledge/playbooks/level1.yaml)).
- Q656 Heart Portal Gem branch and saved ruined-floor flag are built ([scope](research/heart-destruction.md#campaign-portal-gem-hashsave-642)); the clean-commit Level 1 playbook is re-proven ([proof metadata](../knowledge/playbooks/level1.yaml)).
- Heart-loss hand cleanup and remaining object/hover boundaries: [scope](research/heart-destruction.md#hand-cleanup-hashsave-599);
  room/tile handover and retained-room cleanup: [scope](research/heart-destruction.md#dungeon-handover-hashsave-600).
  Keeper-spell clocks and dense table defaults: [scope](research/keeper-spell-casting.md#1-availability-and-clocks);
  object-target boundary and remaining chicken control: [scope](research/keeper-spell-casting.md#6-object-targets-and-the-shipped-selector-census).
  Official MPD launch and result-return preview: [scope and remaining limits](research/front-end-menus.md#mpd-launch-and-result-return-preview).
  Collapse action62 lifecycle and remaining animation/pit adapters: [scope](research/death-fall-heading.md#collapse-action62-implementation-hashsave-553).
  Whip action63 lifecycle, native-slot binding, authoritative pose and static exit mesh: [implementation and limits](research/creature-action-table.md#whip-action63-implementation).
  Spectator actions 69–70 retained art, live clock and presentation limits: [scope](research/combat-pit-spectators.md#actions-6970-implementation-hashsave-563).
  Crypt action 80 direct lifecycle, periodic effects and cut-room limits: [scope](research/crypt.md#action-80-implementation-hashsave-568).
  Worker alarm action 79 live clock, retained art and visual limits: [scope](research/combat-alarm.md#action-79-implementation-hashsave-564).
  Casino actions 65–68 live clock and state/presentation limits: [scope](research/casino.md#casino-actions-6568-implementation-hashsave-562);
  lever command and persisted room setting: [scope](research/casino.md#12-ours).
  Knockdown action64 clock, recovery handover and presentation limits: [scope](research/keeper-spell-tremor.md#knockdown-action64-implementation-hashsave-560).
  Get-up action53 clock and authoritative-pose scope: [implementation and limits](research/hand-drop-landing.md#get-up-action53-implementation).
  Room-search order and recovery handler timing: [ADR-0827](DECISIONS.md#adr-0827---preserve-room-search-and-drop-handler-order).
  Stun action52 lifecycle and remaining entry/starter adapters: [scope](research/creature-action-table.md#stun-action52-implementation).
  Torture actions36/37, chair phases and update-order scope: [implementation and limits](research/creature-action-table.md#torture-actions3637-implementation).
  Device entry, re-strap wheel timing and the floor-chair handler: [00484110](research/functions/00484110.md), [00484CE0](research/functions/00484CE0.md); remaining room-change kick timing: [004F1F10](research/functions/004F1F10.md).
  Sleeping state83/action24 and remaining bed/animation adapters: [scope](research/idle-action-clock.md#sleeping-action24-implementation-hashsave548).
  Held state78/action18 and remaining hand/animation adapters: [scope](research/creature-pickup.md#held-state-and-action-implementation-hashsave-547).
  Sulking job15/state85/action25 and category-10 modifiers: [scope and shared limits](research/job-selection.md#sulking-implementation-hashsave546).
  Possessed floor action6 lifecycle and remaining adapters: [scope](research/possession-arms-and-inputs.md#possessed-floor-action6-implementation-hashsave545).
  Repair action8 clock and retained-loop/missing-art limits: [scope](research/imp-claim-action-clock.md#wall-repair-action8-hashsave544).
  Wall-attack job12, action9 and remaining adapter limits: [scope](research/creature-action-table.md#wall-attack-implementation).
  Reaper idle, chicken interaction and remaining combat/helper limits: [scope](research/special-role-idle.md#implementation-boundary).
  Hero Portal arrival scope and remaining lair limits: [arrival lifecycle](research/party-arrival-lifecycle.md#hero-portal-implementation).
  Door/trap death-effect requests and newest-first door health updates are built (hash/save 529;
  [doors](research/door-blocking.md#6-health-recovery-and-the-two-kills), [traps](research/traps.md#3-the-update-0x004a84e0-in-its-order)).
  Mana running words and non-training experience loss are built
  ([mana](research/mana.md), [training](research/training.md#10-implementation));
  multiplayer mana controls and their admission/launch limits: [scope](research/mana.md#multiplayer-mana-gifts).
  A hand drop into a Lair remembers no job (ADR-0815). The possession branch has merged
  that change and renumbered its three bumps above 530; see the current composition above.
  Captive healing and state-flag mood guards are built (ADR-0814),
  preserving master's Heart-defense behavior. [Evidence and historical campaign measurements](research/torture-captive-health.md)
  distinguish the measured bot revision from master's bot.
  Combat Pit completion and remaining parity limits: [canonical scope](research/combat-pit.md#9-what-is-built-adr-0213-hashsave-523); its fighters' combat awards: [0047A870](research/functions/0047A870.md).
  Behavioral parity with DK2 remains incomplete; bounded replay controls do not
  establish full-state, campaign-outcome or interactive-play acceptance.
- Possession colour ramps and the final Godot scene/HUD pass are built (ADR-0818);
  colour output defaults to normal gamma under ADR-0822, with an explicit developer launch path;
  implementation and acceptance limits: [possession colour rendering](research/possession-colour-rendering.md).
- Classic rendering, HUD and front-end integration are on master. Owner acceptance is
  open, and ADR-0497 stays proposed until it is given: hear the title, both intros and the
  menu sounds; play a new campaign through Level1's map, briefing and Go; hear the opening
  Mentor speech and the first fight's music; compare objective, save/restart/load, live
  settings and Continue with the original; play abandon, loss and win through to the
  statistics and hi-score; check readability at 1024×768 and 2560×1440. Documented limits:
  credits, page 26's paragraph (Q686), native overwrite/disable policies (Q683),
  sensitivity mapping (Q687) and the distant full-map preview's lighting.
  The owner's first Level 1 play-through in Godot (2026-12-06, `dc28f5026`, Debug build) reached
  the briefing and won the level but is not acceptance: the findings are Q898–Q907 (Q907's Reaper
  clips, fades and result prompt fixed; the stuck end was Escape's continue) and the windowed
  launcher's clipping bug Q908 (fixed).
  Lighting rules: [classic lighting](research/classic-lighting.md).
  Not yet checked in Godot (2026-11-28): the environment pass over a plan, a faded
  plan and the cage key, the ambient keys live, a non-default brightness, and the
  map wrap past 83 tiles.
- Godot is the presentation adapter (ADR-0824); the move to Godot and .NET 10 is
  complete. The [Godot guide](../godot/README.md)
  covers the pinned toolchain, gameplay, capture and export.
- OpenKeeper clean-up (owner, 2026-11-14): [ADR-0003](DECISIONS.md) makes OpenKeeper facts only and has code taken
  earlier rewritten from the binary one item at a time. The engine-texture decoder is rewritten and matches DKII.EXE's
  own block decoders run in emulation ([texture codec](research/texture-codec.md); Q812, the loading-screen precision,
  is open). Remaining: the items in ADR-0003's audit list, as `THIRD-PARTY-NOTICES.md` lists them.
  The [#1795–#1804 review](research/openkeeper-pr-audit-1795-1804.md) led to the hero-party succession, conversion and capture fixes in hash 634. Q927 still awaits native visual acceptance as of 2026-12-20. The [#1806–#1915 review](research/openkeeper-pr-audit-1806-1915.md) found one bug, terrain health once a second instead of every turn, built at hash 636 (ADR-0849), and five gaps (Q1277, built 2026-12-30; Q1278 and Q1279, not built). The [#1916–#1984 review](research/openkeeper-pr-audit-1916-1984.md) found one bug, a captured Torture Chamber freed its victims (fixed at hash 637, not yet confirmed in DK2: Q1753), and three gaps (Q1750-Q1752), not built. The [#1985–#2147 review](research/openkeeper-pr-audit-1985-2147.md) found one bug, a body used by Raise Dead skips its flies sound and Graveyard burial (Q2466), and one gap, the Portal key (Q2467); neither is built.
- The presented world (frame and tick apart) was built for Unity; Godot runs the tick on the main thread. Measurements and
  performance targets: [performance policy](PERFORMANCE.md#the-frame-and-the-tick-2026-11-06-unity).

## Active continuation

- Sequential Qwen-assisted corrections: [active plan and current verification state](plans/qwen-reviewed-fixes.md).
- Personal [Q2075/Q1253](research/functions/00492320.md) anger-rate correction is implemented at hash648 for shipped divisor4, outside the Qwen batch. [Proof metadata](../knowledge/playbooks/level1.yaml) identifies the proven code commit. Custom-rate amounts/clocks remain Q1243, watcher lifetime Q1254 and contact-origin coverage Q2201; Training contact/state109 remains Q438.
- The modern-rendering audit's replacements are done: the chunk upload tweak (12) landed after items 9, 11, 16 and 17; see [what was kept and why](../godot/README.md#rendering-choices-already-measured). Open: the owner's choice of default lighting.

Q712, the Level 5 draw-continuation investigation, is answered through turn 1900.
At hash 524 with ADR-0811, with the replay inputs including the five hero guards
and the keeper's research points restored at turn 1400, the controlled replay matches all 8466 native draws of the
capture's log, turns 1401-1900 (the log ends there). The result is in
[Q712](research/open-questions.md), with its causes in
[the Heart's pillars and centre-tile objects as obstacles, and the lava centre's refused route](research/structure-blocks.md#53-the-hearts-obstacle-is-forwarded-by-the-room-not-found-on-its-tile-q355) (ADR-0750, ADR-0751, ADR-0755),
[the mover block for every non-Imp](research/steering-behaviours.md#75-the-creatures-tick-0x004d5a40-and-its-callers) (ADR-0751),
[the generic stop self-point](research/stop-self-route.md#every-non-imp-stops-the-same-way-q712-adr-0751) and
[a hero's arrival at an action point](research/stop-self-route.md#a-hero-arriving-at-an-action-point-keeps-its-self-route-q712-adr-0750) (ADR-0750),
[a follower's turn toward its leader](research/hero-party-walk.md) (ADR-0751),
[an Imp's alarm walk ends on its last step](research/combat-handler-handovers.md) (ADR-0752),
[an attacked floor's claim clip](research/imp-claim-action-clock.md#an-attacked-floors-claim-starts-its-own-clip-adr-0746-hashsave-472) (ADR-0746),
[a fallen creature's stale body](research/steering-body-retention.md#state-217-leaves-its-body-where-it-fell-adr-0745-hashsave-471) (ADR-0745),
[possessed pick heights](research/possessed-pick-heights.md),
[step-back speed mode](research/step-back-speed-mode.md),
[a speed a handler sets, and the low-health half speed](research/speed-set-turn.md) (ADR-0737, ADR-0756),
[the body's blocker bits a fight sets](research/navigation-and-steering.md#32-three-of-the-eight-do-nothing-and-separation-is-read-to-its-store) (ADR-0756),
[the hand drop's fall and its landing in the creature's own update](research/hand-drop-landing.md) (ADR-0730, ADR-0753),
[the shot finder's tile window and first-match order](research/shots.md#4a-collision-0x004abd60) (ADR-0754),
[the pick-up's turn](research/hand-pickup-turn.md) (ADR-0731),
[the fall heading and the fall's step](research/death-fall-heading.md) (ADR-0732, ADR-0741),
[the shot's probe and the hit's heading](research/shot-probe-and-hit-heading.md) (ADR-0741),
[the drop's heading](research/drop-heading.md) (ADR-0733, ADR-0736) and
[the fight's step 5](research/combat-fight-state.md) (ADR-0734, ADR-0736),
[the stored attackable bit](research/combat-acquisition.md#4-isattackable-is-a-stored-bit-refreshed-at-four-sites-0x0045a8b0) and
[the collapse's action end](research/functions/0048B770.md) (ADR-0757),
[the head count's collapsed creature](research/combat-fear.md) (ADR-0758),
[the flee state's turn toward its target](research/combat-fear.md#4-state-203-fleeing-0x004602e0-in-order) (ADR-0766),
[a guard post's target, read by the slot's facing](research/guard-room.md#1-state-97-to-the-nearest-post) (ADR-0780),
[the steering crowd probe and separation query count a creature by its tile link](research/steering-behaviours.md#54-the-seek) (ADR-0781),
[the needs clocks' constructor stagger and the hunger stamp checked first](research/creature-needs-routine.md#5-implementation-adr-0198) (ADR-0782),
[the hunger retry as a stamp and the hatchery walk's arrival draw](research/eating.md#9-implementation) (ADR-0784),
[state 92 running a turn after the shortcut, choosing the bird by the original's ranking, walking to it and preparing it](research/travel-states.md#8-worked-example-a-hungry-creature-eats--strongly-inferred) (ADR-0785),
[state 93's turn toward the bird and its 0x1000 reach, and the stance route's point on the 16.8 grid](research/stopped-waypoint-precision.md) (ADR-0786),
[the previous-position copy before the state handler](research/creature-update-order.md) (ADR-0787),
[a creature's floor height and the physical pass's fall](research/creature-height.md) (ADR-0788),
[an eaten chicken stays until its own update removes it](research/hatchery-roaming.md#6-how-a-meal-removes-the-bird--strongly-inferred-q796) (ADR-0789),
[a Hatchery's laying capacity counts only its room list](research/hatchery.md#3-where-an-egg-appears) (ADR-0790),
[a floor egg's clip first advances the turn after the lay](research/chicken-birth-clock.md#floor-egg-the-clip-starts-the-turn-after-the-lay-adr-0791) (ADR-0791),
[a creature the eating handlers drop to idle chooses a turn later](research/travel-states.md#8-worked-example-a-hungry-creature-eats--strongly-inferred) (ADR-0792),
[a chicken's reaction passes over a creature above its floor word, and a portal arrival stands at height 0](research/hatchery-roaming.md#4-implementation-boundary) (ADR-0793),
[a guard's walk arriving holds its next handler a turn](research/guard-room.md#8-built-and-not-built) (ADR-0794),
[a struck object's state 18 runs in the object pass, in thing order](research/object-drawing.md#8-furniture-eggs-and-chickens) (ADR-0795),
[the eating states' stores overlay a held Library target point](research/library-states.md#4-the-finder-0x004e1ed0--strongly-inferred-the-variant-seed-strongly-inferred) (ADR-0796),
[a torturer's arrival and state 7's arrival into 92 hand over a turn later, and 92 with no bird sets 91](research/travel-states.md#8-worked-example-a-hungry-creature-eats--strongly-inferred) (ADR-0797),
[a room walk's point passes over a Hatchery pillar corner](research/hatchery-pillar-steering.md#room-walks-adr-0798) (ADR-0798),
[the portal's entrance rules: notice only a weighted type, decay per definition index, a Unique definition as a second candidate](research/portal-creature-action.md#the-portals-type-pick-built-2026-09-28-adr-0272) (ADR-0801),
[a finished research goes to a random Library with a place-holder, and an unreached place-holder cheers the same tick](research/research-tree.md#4-delivering-it-a-book-on-a-library-shelf) (ADR-0803),
[a wall repair's side slot outlives its holder, and its strike runs before the fight scan](research/imp-task-stealing.md#4-reinforce-gold-and-tier-b-q2) (ADR-0811),
[own-land regeneration every turn](research/creature-needs.md) (ADR-0759),
[the fighting arms' candidate walk order](research/combat-target-selection.md) (ADR-0761),
[the melee hold's end, the lifted creature's bit, own-land healing and the collapse booking](research/open-questions.md)
(ADR-0762 to ADR-0765, Q768 to Q771); earlier prefixes are
[possessed melee draw](research/possessed-melee-draw.md) and
[store-gold steering](research/store-gold-steering.md). The continuation is split into
Q772 (past turn 1900: draws match through 2334 at hash 524; turn 2335 draw 1 differs, Q853), Q773 (five creatures with small position
offsets and no draw affected) and Q774 (state words that differ in representation: held
78, a collapsed creature's health countdown, Imp 440's states 10 and 22), besides
Q764 to Q767 and Q733(d). Build only behavior supported
by the binary or a capture; do not tune rules to outcome averages.

The controlled prefix does not establish full-state or Heart-outcome parity.
Restore and adapter gaps remain separate: Q713, Q719, Q723, Q736 and Q738
in [open questions](research/open-questions.md). The broader M6 work is in
[Heart defence parity](research/heart-defence-parity.md) and
[resync replay](research/resync-replay.md); Level 4's remaining Guard-room
exposure is Q710; the [fighter-decision study](research/q710-fighter-decisions.md) records the controls and [remembered Guard memory](research/guard-job-memory.md) is built. The [route/body inventory](research/q710-fighter-decisions.md#routebody-inventory-at-65a0290c) is complete; next prepare a source-bound short continuation guarded for arrival/stop, refill, stuck requery and new routes, with neighbour/action/mesh/world-history limits explicit. No matched result or global closure is established; no new native recording is prescribed.

## Other pending work

These are entry points, not a new priority order.

- Owner's standing priority: Level 7 Imp-casualty comparison, Q582. See
  [combat acquisition](research/combat-acquisition.md) for the matched encounter
  checks still needed.
- M12 keeper acceptance and remaining decisions: [Keeper AI §12.7–12.8](KEEPER_AI.md),
  [native keeper comparisons](research/computer-keeper-observations.md), Q563.
  Enhanced AI remains outside Classic fidelity scope.
- M7 trap/door comparisons: Q732's survey correction and bounded results are in
  [combat spells](research/combat-spells.md#q732-current-trap-comparison-2026-11-14);
  Q737's native closure and scope are in
  [boulder](research/boulder.md#9c-q737-recheck-stun-duration-does-not-establish-the-next-state).
  Owner observations are in [traps](research/traps.md); original-game acceptance remains open.
- Level6a torture-death scene: the shared speech override is built (ADR-0809); Q824 retains native playback/subtitle and live-scene checks
  ([evidence](research/torture-information.md#7-level6as-opening-guard-2026-11-15)). The owner's corpse-placement change remains deferred under
  [ADR-0807](DECISIONS.md#adr-0807---defer-moving-torture-corpses-clear-of-their-devices).
- Possession first-person view: built, unit-tested and inspected in Godot captures; owner play acceptance remains. Rules are in `PossessionSession` (`DK2.Presentation`, ADR-0805). `InGameHud.Possession.cs` supplies the input and applies its result. The room-pillar roof is built; remaining
  lighting, listener, object-death bridge and mouse-calibration boundaries are recorded in
  [client completion](research/possession-client-completion.md). Godot uses `PossessionCamera.NearClipDistance`, 0.05, a remake choice. Evidence and remake choices:
  [possession client](research/possession-client.md), plan;
  simulation side and owner play questions: [possession arms](research/possession-arms-and-inputs.md).
  The special abilities and sniper are partly built; carry/throw physics remain unbuilt ([scope](research/possession-special-abilities.md), ADR-0819; trap flight consumer ADR-0820).
  Authored foreground swings and creature filters are built ([scope](research/possession-foreground.md));
  current-action and transition-pointer targets use the existing hover pass, with ordinary world-space badges ([scope](research/possession-target-highlight.md)).
  The shared possession HUD and Godot canvas implement the reviewed 4:3 geometry and compositing, height-fitted widescreen content (ADR-0821), settled-only shortcuts and native-stamp recharge display; [scope and limits](research/possession-hud.md).
- Open: the owner's visual acceptance of `--light-perpixel`, continuous per-pixel DK2
  lighting (the classic per-vertex look stays the default, ADR-0813); scope, limits and
  cost: [torch-light artifacts](research/godot-torch-light-artifacts.md).
  Campaign play, options, saves, HUD, possession, sound and media are described in
  the [adapter guide](../godot/README.md). The
  [performance targets](PERFORMANCE.md) cover the tester export, draw clock and
  gameplay frame budgets.
- World sounds are built; what still waits is marked *waits* in the [sound notes](research/sound-effects.md) and its
  four companions. **No listening check by the owner is recorded.** To hear in Level 1 or 3: the hand (tag, slap, lift,
  drop); digging, claiming, building and selling; Imps carrying, storing and installing; creatures eating, training,
  praying, gambling and being paid; doors, traps and a rolling boulder; each spell, melee by weapon and target;
  footsteps on land and in water, and the hum of water and lava; chimes, sliders and the campaign map. Open: whether
  an Imp's carrying, digging and mining sounds repeat as busily as the original's, and whether the boulder's roll
  drowns its crash.
- Autonomous playtesting: stages A–C are built (ADR-0552; [what is left](plans/2026-10-18-crash-and-debug-tooling.md#left-from-autonomous-playtesting-adr-0552)).
  Input replay/extraction
  and rendered-HUD automation remain follow-up work; use the completion acceptance
  record above for the integrated walkthrough and its journals.
  Approved design: [agentic campaign playtesting](plans/2026-11-07-agentic-campaign-playtesting-design.md).
  The stages 1-2 plan is built and merged
  to master. Task 1, the detached player contract
  (`DK2.Simulation.Players`, `DK2.AI.Players`), task 2, the visibility-safe observation
  (`PlayerObservationBuilder` in `DK2.Presentation`), and task 3, bounded action admission
  (`PlayerSession` in `DK2.PlayerRuns`, `PlayerActionAdapter` in `DK2.Presentation`), task 4,
  the tick-loop integration (`RunOptions.PlayerRun`, `PlayerRunCoordinator`, replay of
  `player.run.schema=1` journals, `PlayerRunManifest`), and task 5, the observation-only
  `CampaignPlayer` strategy (`DK2.AI.Players`), and task 6, `run --campaign-player` with its
  limits, evidence folder and verdicts (`PlayerRunCommand`, `PlayerRunReport`; see
  [`DK2.Harness`](../src/DK2.Harness/README.md)), are built. Task 7, the Level 1 acceptance
  (`scenarios/campaign-player/`, `CampaignPlayerLevel1Tests`; run with `run --campaign-player 3`),
  is built on top of the Portal Gem fix (ADR-0725, hash 456, merged into this branch from fix/reaper-gem-pickup): from the unmodified
  start the player won seeds 1, 2 and 3 (ticks 2360, 2244, 2216), each with the finale reaching the
  gem pickup (ticks 2490, 2346, 2316), and every journal replayed all hashes without the controller.
  The study is `F:/DK2Evidence/studies/campaign-player-l01-acceptance--2026-11-09--002`.
  This is Level 1 only, headless, not a whole-game or rendered
  acceptance. Build the receipt with `tools/build_receipt.py`; a run given `--player-receipt <dir>`
  can claim acceptance under the conditions in the [harness README](../src/DK2.Harness/README.md),
  and prints `not claimed: <reasons>` otherwise.
  Next (owner direction, 2026-11-14): stage 3 of the design, a capable bot that needs no model
  and plays every campaign level as it becomes playable
  ([plan](plans/2026-11-14-campaign-bot-stage3.md): strategy, per-level playbooks, a self-play tuner).
  Tasks 0a-3b are built: `PlayerStrategy` drives the routines, and the player develops (grows
  outgrown rooms, builds the other offered rooms, digs within `BreachMode`; carrying creatures to
  rooms is `UseRooms`, empty by default) and reads keeper knowledge: `knowledge/rooms.yaml`
  (generated by `DK2.Harness keeper-knowledge`; a test compares it with a fresh run) and the acting
  rules of `knowledge/rules.yaml` size its rooms and set a Library's shelves from the level's
  research (`--player-knowledge <dir|none>`). A level's playbook (`knowledge/playbooks/<level>.yaml`,
  `--playbook <file>`; format and loader in the plan's Task 3b) holds what the level offers
  (generated by `DK2.Harness playbook-available`, checked by a test), the rooms and rules to plan,
  bounded integer tunables, notes, events and caps; `level1.yaml` holds its available section, `layout: closed` (R83, now the default anyway)
  and a room-hint wait, `level2.yaml` the same layout with the owner's room order and no rules or tunables of its own (the Training Room's cap and size are general, R90 and R91), `level5.yaml` also names a room to take (`plan.take`, R66), a tile to attack (`plan.attack`, R20) and seven gold fields across the water (`plan.gold`, R105). The bot wins Levels 1-3 on accept seeds 11-20 (10/10 each,
  hash 519); Level 4 stays out of the driver choice while Q710 is open (the bot won 3 of 3
  diagnosis seeds there after the economy and assault work below). Historical hash 562 results
  were Level 6a 3/3, Level 6b 10/10 and Levels 1-5 36/36 reported raw runs. R82's remote guard base policy and
  second visible gold field were measured there; see the [Level 6 plan, steps 23-25](plans/2026-11-18-campaign-bot-level6.md).
  Step 27 records the accepted hash 574 mining hardening and its qualified baseline (Q909).
  The hash 574 R85 trial remains rejected in Step A stash `8ce2ea7a8`.
  On merged base `d85319e55` (master `26f286519`), the advance candidate also
  failed campaign gates and independent review; all nine source/test files are
  parked in stash `f810a75f9b888e6c41ecc9580f98be2fcb06f5cb`
  (`park rejected advance hardening, step 30`). The docs-only parking commit is
  `f72b6b851`. All six suites passed on the base integration;
  candidate checks and the fresh 31-case comparison are recorded separately in
  [Level 6 plan, step 30](plans/2026-11-18-campaign-bot-level6.md), with blockers,
  qualified diagnosis and two restored overlay probes. Steps 28–29 retain the
  earlier R85 evidence; old advance/report stash `9da4899` remains parked.
  The restored frozen mining policy is accepted for the hardening commit under the owner's explained
  non-persistent-stall exception: corpse-off remains a numerical 82.27% FAIL against 90%, with the
  shortfall reconciled to floor overflow and trap-excluded gold. All six suites pass; see step 27.
  See [Level 6 plan, steps 26-27](plans/2026-11-18-campaign-bot-level6.md) for the historical diagnosis and mining hardening.
  R83's closed layout is every level's default for campaign runs (`CampaignPlayerSetup.DefaultLayout`; a playbook may say
  `layout: base`; `CampaignPlayerOptions.DefaultLayout` stays Base for unit tests), with the rooms Lair, Hatchery, Workshop,
  Treasury (R99), on hash 595 (trigger condition 68, added at 587, starts Level 3's Sentry tutorial; selecting the Sentry trap, GUI button
  Trap 3, lights action point 11 at (26,32)) and observation schema 17
  ([Level 6 plan, steps 33-35](plans/2026-11-18-campaign-bot-level6.md)). The owner chose (2026-12-09) to accept that
  Levels 5 and 6b stop winning until their own passes (base-layout results: Level 5 won 12325, Level 6b
  11665; Level 6a had no result either way). Level 4's pass is built (R104, "find the fort": with nothing left
  to take or attack and the army ready, `CampaignPlayer.ExploreGoal` sends the narrow take route to the fogged tile
  beside another keeper's known ground, else toward the largest fogged region; an enemy door on the way is a door
  assault; a blocking trap the party can land beside is assaulted first). A door pass follows (owner's watch of
  the bot, 2026-12-09): no door beside gold or a tile marked for digging, a sound corridor choke point goes to a door
  while one more is wanted, and schema 17 shows the bot its own door blueprints (`PlayerVisibleDoor.Blueprint`; it
  placed a fourth door and trapped a blueprint's tile before). At hash 595 Level 4 seeds 1-3 win with
  the closed layout at 6634, 7005 and 10462 (no result in 57600 ticks before
  R104; base layout seed 1 won 12707), from the
  owner's won recording `l4-owner-20261209-1730` (turn 8913; the run was long only because no Goblins came for a long
  time). Level 1 seeds 1-3 won 1830, 1706 and 1860, Level 2 2785, 2665 and 3062, Level 3 2711, 3088 and 2833.
  Level 5's pass has begun ([Level 6 plan, steps 36-39](plans/2026-11-18-campaign-bot-level6.md)): with the closed
  layout the bot bridges along its take route once four fighters can hold the crossing, and R105 sends it across the
  water to a gold field when the gold within reach on foot runs low (needs a claimed Portal). The route toward that
  field was never found before (`FindTakeRoute` kept one cheapest path, through the Portal's floor, and hid the west
  corridor onto the water); it no longer searches onward from own room floor for that goal only (broader versions were
  measured and rejected). The bot's fog hid most gold, so a playbook's `plan.gold` names a tile in each field and
  R105 falls back on the nearest one (set aside for 6000 ticks when the dungeon's open ground comes no nearer for
  1600); `level5.yaml` names the seven fields the owner bridged to in his Godot play (`l5-owner-godot-20261213-1550`,
  replayed tick for tick; a played game uses `random: modern`, a bot-watched one `random: dk2`). Level 5 seeds 1-6 (hash 606, closed layout, 57600 ticks): the bot's rooms, planned at tick 5 while the land was fog,
  walled the Heart in on every side and no take route reached the hero Prison, so a 10-tile corridor out of the Heart
  toward the nearest take target is kept free of room sites ([step 38](plans/2026-11-18-campaign-bot-level6.md)): all
  six win (11496, 10408, 10406, 8418, 10264, 13506; two before) and 97k-121k gold is released by tick 10000 per seed
  (12k-105k before). Level 6b seeds 1-6 are identical to the build before (3 wins), Level 4 seeds 1-6 win, Level 1 seed 1
  wins at 1830. With no corridor floor, a closed dungeon's take route may start out of the Heart or Portal through its
  wall, and the span toward its own gold field no longer waits for the payday reserve ([step 39](plans/2026-11-18-campaign-bot-level6.md),
  measured before the hash 611 merge): Level 5 seeds 1-18 win 17 (16 before, 10 with the wall route alone), no defeats,
  seed 4 no result (10-20k gold, no walled rectangle for the Training Room, five fighters). Level 6b still wins 3 of 6.
  Next: Level 5 seed 4, Level 6b, R107's patrol defence (Dark Elf cap six, owner 2026-12-15) and R106's Skeletons on Fear
  traps (R106 and R107 are proposed, not built; the owner's won
  recording is `l5-owner-20261211-1526`). Level 6a seeds 1-3 no result; Level 6b with its playbook: seed 1 Defeated
  at 6261 (identical without the trap change), seed 2 won at 31405, seed 3 no result ([step 35](plans/2026-11-18-campaign-bot-level6.md)). Measured before ADR-0831 (hash 585, the slap and hand-drop change), on
  this work's former 585: Level 1 seeds 1-3 won at 2141, 2005 and 2104, Level 2 seed 1 at 4802, Level 3
  seeds 1-3 at 2619, 2683 and 3416 (no result with the closed layout before R98-R102, 4073 on seed 1 with the base
  layout). On master at hash 585 (ADR-0831, before this work's Level 3 changes), Level 1 and Level 2 seeds 1-3 all won,
  ending at 2251, 2091 and 2264, then 5089, 4318 and 5647. Rules R87-R102 (owner's Level 2 and Level 3 play) are proposed. The all-levels candidate of step 32 (hash 582)
  failed the Level 2 outside-floor cap and the idle-gold limit; those two gates are not re-measured. Open: R100 (a
  Hatchery sized by creature count, 5x5 for Bile Demons) is not built; passes for Levels 5, 6a and 6b; the door and
  trap budgets are untested on Levels 5 and 6; the Level 4 Dwarf lookout (the owner sniped it with a possessed
  Dark Elf; a possession task, not built) and the Guard Room highlight's duration (Q919) are open. R83 (closed dungeon layout, default as above),
  R84 (one-corridor entrance, strongest door and two Sentry traps) and R86 (carrying
  an unhappy creature to the Hatchery, a Lair or the Treasury) remain proposed.
  Levels 7-10 remain open.
  Level 5 is won with its playbook under the base layout (below, [ladder](research/campaign-bot-ladder.md) sections 7-8). Open
  from Tasks 3a and 3b: Q813-Q818. Task 4, the observation and action additions, is built one row per
  branch: each own creature's level, petals and mood, every offered spell with `CastSpell`, then door and trap
  offers with `PlaceDoor` and `PlaceTrap` (Q819, Q820, Q825 and Q826 open, Q821-Q823
  answered by the owner). Its observation and action rows are all built, Possession included (`PlayerPossessionDriver`); the routines that
  use them: the Combat Pit routine is built (`strategy.pit-fighters`, off by default; on Level 15a it never acts: the peaceful
  routines now stop only for a threat within `strategy.enemy-near-tiles` (8) of home or the room, but the bot's own
  Black Knights are prisoners, a level objective not built, Q843; Q827, Q828, Q831, Q836 and Q844-Q846 open) and so is Imp scouting (`strategy.scouts`, off by default; Level 6a
  seeds 1-3 show no gain yet; Q834, Q835, Q838 open). Imp creation, R8, is built too
  (`strategy.create-imps`, on by default with `strategy.min-imps` 10 since the owner's rule R17; Level 6a seeds 1-3 showed no gain; Q842 open;
  [plan](plans/2026-11-14-campaign-bot-stage3.md)). The bot defends its whole dungeon (an enemy within 8 tiles of own ground, the one nearest the Heart
  first, Q847) and drops fighters in a formation by fighting style (the defence plan's D1-D4, built;
  Q848-Q850 answered by the owner). It also places traps on the corridors the
  attacks take (`strategy.max-traps`, 8; the trap for a site follows its kind, Q851; Q852 open). The
  [economy and assault plan](plans/2026-11-16-campaign-bot-economy-and-assault.md) is built through E3, A2, A4's push and recruiting
  (Q870-Q873 answered by the owner): payday, beds, hunger and enemy traps are observed, the bot
  budgets gold, carries Heart gold to a dry Treasury, bridges water and lava when nothing is left to dig, grows the Lair
  by beds and the Hatchery by hunger (capped), builds the rooms that cap Portal creatures when nobody arrives while gold
  idles (`strategy.recruit-gold`), keeps out of enemy traps' reach, sends an assault party at them and, in a
  siege far from home, drops the army together instead of one fighter at a time (`strategy.rally-party`). Every run
  writes `player-*.tsv` diagnostics and a `player-map.txt` of its last observation ([harness README](../src/DK2.Harness/README.md)).
  Levels 1-4 win 12 of 12 (Level 4 before 1 of 3; with the closed default again since the Level 6 plan's step 35). The [Level 5 plan](plans/2026-11-17-campaign-bot-level5.md) has steps 1 to 4 and 6 built (dig to
  a room to take, R66, from a playbook's `plan.take`; an Imp dropped on each enemy collapsed on own ground while a
  Prison is owned, R16; a Wooden Bridge of at most 3 tiles under a creature collapsed on water so that capture or rescue can take it, R65 (`BodyBridge`); Thunderbolt on the strongest enemy on own ground in a fight; an attack on a playbook's
  `plan.attack` with a fit, free wave that meets `strategy.attack-party` and the readiness checks (Level 6 plan, step 9).
  On a free hand, ahead of rally and attack, an Imp is dropped on an own creature down (R70). Hurt fighters are healed
  or lifted out of the fight (R67). With
  `--playbook knowledge/playbooks/level5.yaml` seeds 1-6 all win (the Lord killed at ticks 10024-15038; hash 525), Level 4
  seeds 1-3 still win and Levels 1-3 27 of 27; with no `plan.attack` the bot never attacks (Level 5 was 0 of 3: the wages
  drain the gold to 0 by about tick 30000). Step 5 (live within the income) is open, as is
  the unit coverage of attack approach bridging and playbook parse (plan, step 6). The [Level 6 plan](plans/2026-11-18-campaign-bot-level6.md)
  has steps 1 and 2 built: against three or more attackers the hand lifts and drops a party that outnumbers them (R19, R67, R69),
  hurt fighters go to a Hatchery or Lair out of the fight, and a `Torture` routine heals converts on the rack (and nurses
  weak ones in the Prison with Heal or a chicken), converts heroes within 75% of the evil creatures while the gold pays six
  paydays, and tortures informants for map information (owner R71-R73; R74 recorded, not built).
  R75 keeps unhappy converts out of the shared Training Room, and R76 unlocks the Torture Chamber's locked doors.
  Step 5 adds the Level 6b playbook with `plan.then-attack` and R78 door assaults. Step 8 adds the playbook's
  home defence and R79 reach routine. Step 9 reserves wages and checks the first attack against the actual
  wave. A follow-up objective gathers the full available fit group. Step 10 lets the 6b playbook pursue visible
  Ironhelm from owned ground. Step 11 posts a road guard before opening the castle attack. Step 12 follows
  the observed route to the western Portal. Step 13 adds visible seam hints and safe frontier scouting.
  Step 14 suppresses repeat surveys until local fog changes. Step 15 routes through the owner's eastern waypoint.
  Early western Portal recruitment remains open, as do plan steps 3-4. See the
  [Level 6 plan](plans/2026-11-18-campaign-bot-level6.md) for the comparisons.
  The observation (schema 17; `GuidanceRectangles` since 16, own door blueprints in `Doors` since 17) lists completed own traps and marks visible creature corpses with `IsCorpse`;
  the bot excludes those corpses from threats. It also carries the briefing and all Mentor lines
  spoken so far, which the bot logs as "listen" thoughts (Level 6 plan, step 6). Doors in view carry their lock
  status (an own blueprint is marked `Blueprint` and never locked), and `ToggleLock` is the Hand's lock click. Reachable Treasury funding and R74 remain open. Later work includes
  a routine that leads a strike party by possession (A3, R35), D6 attack spells that never hit
  own creatures or walls, a counters table for R20/R23, and D5, measuring Levels 7, 11a and 15a. Open owner questions: does DK2
  pay wages from Heart gold, is a Sentry's reach its range plus two (plan, "Questions for the owner"). Guide-derived rules R21-R64 are in `knowledge/rules.yaml` as proposed (owner, 2026-11-17), their guide claims to verify in `knowledge/guides.yaml`.
  Agent supervision (now stage 4) and skirmish playtesting (stage 8) come after it.
  The Godot game can show the controller playing (`-- --campaign-player 3`, `DK2.PlayerRuns`; [guide](../godot/README.md#the-watched-campaign-player)): built and checked byte for byte against the harness on Levels 1 and 6b; the level's computer keepers play too (Q1913), and a saved game keeps their state.
- Modern Imp asset proof of concept: [asset pipeline §10](ASSET_PIPELINE.md)
  and [image-to-3D trial](plans/2026-10-07-imp-image-to-3d-trial.md).
  Read [art direction](ART_DIRECTION.md) before asset work.
## Workspace and evidence

- Check `git status` and `git worktree list` before editing. Another session may
  own a checkout; do not switch branches in the shared main checkout. Retained
  worktrees and their branch names must be discovered, not copied from this file.
- Irreplaceable native captures, extracts and replay rigs belong in
  `F:/DK2Evidence/`. Follow AGENTS.md's add-only, no-links and cleanup-approval
  rules. Do not rely on legacy `reverse-engineering/dk2runs/` paths;
  the 2026-10-18 cleanup lost captures and rigs. Follow each research note's
  external evidence path and verify availability before planning a replay.
- Which original-game tool serves which job: [tools/oracle/README.md](../tools/oracle/README.md). Exact full-memory
  recordings use the [complete recorder](../tools/oracle/native-capture.md).
  Research setup and tools: [reverse-engineering README](../reverse-engineering/README.md)
  and [research queue](RESEARCH-QUEUE.md). Read function records before binary queries.
- The reference install is `E:/GogGames/Dungeon Keeper 2`; `DK2_DIR` overrides
  discovery. Install-dependent checks skip without data unless
  `DK2_REQUIRE_INSTALL=1`. See [build/test guidance](../README.md#build-and-test).

## Where to work

- Project boundaries and simulation order: [architecture](ARCHITECTURE.md).
  Rules and mutable state belong in `src/DK2.Simulation`; `src/DK2.AI` observes
  and emits commands. `src/DK2.Harness` runs headless scenarios, and Godot
  presents the game.
- Tool and scenario entry points: [tool commands](../src/DK2.Tools/README.md)
  and [scenarios](../scenarios/README.md).
- Follow AGENTS.md for verification, reviewer/documenter passes and documentation
  gates. Read [traps](TRAPS.md) before long work. Evidence belongs in research
  notes, decisions in ADRs, function findings in their KB records, and remaining
  unknowns in [open questions](research/open-questions.md).

## Run and verify

From the repository root, the verification gate list is:

```sh
dotnet build DK2.slnx -c Release
dotnet test DK2.slnx -c Release --no-build
dotnet build godot/DK2.Godot/DK2.Godot.csproj -c Release
dotnet run --project src/DK2.Tools -c Release --no-build -- verification-ledger --check
dotnet run --project src/DK2.Tools -c Release --no-build -- kb check
dotnet run --project src/DK2.Tools -c Release --no-build -- coverage --check
dotnet run --project src/DK2.Tools -c Release --no-build -- docs --check
dotnet run --project src/DK2.Tools -c Release --no-build -- status --check
```

Build/test prerequisites and install-dependent skips: [root README](../README.md#build-and-test).
Use the [pinned Godot workflow](../godot/README.md#verifying) for editor checks.
Check the changed diff with `git diff --check`.

A simulation state change requires matching `GameSimulation.HashVersion` and
`WorldSnapshot.FormatVersion`, a new determinism pin, and a
[hash-versions row](research/hash-versions.md); an observation-format change
requires a schema bump.
