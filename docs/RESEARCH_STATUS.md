# Research status

What is known against what is not. Its neighbours own the things this page
deliberately does not:

| for | go to |
|---|---|
| what the code currently does | `docs/HANDOFF.md` §*Current state*, and `dk2tools coverage` |
| every open unknown, and how to close it | `docs/research/open-questions.md` |
| built against the long-term goals | `docs/GOAL_ALIGNMENT.md` |
| the system-by-system table | `DK2_REIMPLEMENTATION_PLAN.md` §3 *Reverse-engineering status* |
| notes, ADRs, questions and function records counted per system | the generated wiki pages, `dk2tools wiki --out <dir>` (ADR-0643) |

Confidence tags are mandatory in every note: CONFIRMED / STRONGLY INFERRED /
HYPOTHESIS / UNKNOWN (AGENTS.md). **CONFIRMED is reserved for the running game**
— owner observation or a stopwatch. A binary read is STRONGLY INFERRED. Function
records use the same scale, plus DISPUTED (ADR-0642).

## Counts — run the command, never hand-maintain

| Figure | Command |
|---|---|
| ADRs | `grep -c '^## ADR-' docs/DECISIONS.md` |
| Questions (highest id) | `grep -oE '^\| \*{0,2}Q[0-9]+' docs/research/open-questions.md \| grep -oE '[0-9]+' \| sort -n \| tail -1` |
| Research notes | `ls docs/research/*.md \| wc -l` |
| Scenarios | `find scenarios -name '*.yaml' \| wc -l` |
| `HashVersion` / snapshot `FormatVersion` (kept equal) | `grep -n 'HashVersion = ' src/DK2.Simulation/GameSimulation.cs; grep -n 'FormatVersion = ' src/DK2.Simulation/WorldSnapshot.cs` |
| Tests, and how many skip without an install | `dotnet test DK2.slnx` |
| KWD record coverage | `dk2tools kwd corpus` |
| Trigger type coverage | `dk2tools kwd trigger-types` |
| Balance variables, terrains, rooms, creatures, objects, placed things | `dk2tools kwd vars \| terrain \| rooms \| creatures \| objects \| things` |
| Research notes built against research only, and stale claims | `dk2tools coverage` |
| Creature states and actions built, unreachable or unbuilt | `dk2tools coverage states`, `dk2tools coverage actions` |
| Function records by status (READ / PARTIAL / BUILT) | `grep -h '^status:' docs/research/functions/*.md \| sort \| uniq -c` |
| Function records with a `verified:` stamp: ok, not-ok, stale, and BUILT or PARTIAL with none | `dk2tools kb verified`; the next records to check: `dk2tools kb slice` |
| How much of DKII.EXE has no record | the census, `tools/kb/census.py` ([binary-census.md](research/binary-census.md) §1) |

## How much of the binary is read — measured 2026-12-10, updated 2026-12-16

From the census rerun ([binary-census.md](research/binary-census.md) §1) and the tools
above, at hash 587, with later counts where marked:

- **The simulation core** (`0x00401000`–`0x0051FFFF`, 3,565 functions) has a record for
  2,301 functions, which hold 85% of its bytes. **632 unrecorded core functions (79 KB, 7%)
  are reachable from the turn, the action table or the level loader**; 287 are over 64
  bytes. That is the upper bound on unread gameplay code: reachability over-reaches
  through vtables, and every lead read from the ranked list so far was presentation or
  plumbing. The largest groups sit beside World, Player, Object, Kwd-loader and
  ComputerPlayer functions.
- **Since the census (2026-12-16, hash 618).** Triage recorded 610 of the 632. Recounted on 2026-12-17
  (hash 633), the core range holds 2,968 records: 1,048 BUILT, 493 PARTIAL, 1,425 READ and 2 superseded.
  The 63 gameplay functions it found with work to do are finished; what is still missing from them is in
  [HANDOFF](HANDOFF.md#project-state-at-a-glance--2026-12-17-hash-633). The 451 non-gameplay triage
  records (plumbing, loader, debug, presentation, network) have had one reading and no review.
- **Read but not mirrored.** A READ record is read and not built, so it is also work to do, unless it is
  a helper whose output our code takes another way.
- **Built, and checked as built.** A BUILT or PARTIAL status is a claim that has had no second look unless the
  record carries a `verified:` stamp (ADR-0833). Of the 1,826 BUILT and PARTIAL records, 39 do: 5 ok, 27 not-ok, 7 stale
  (the pilot of 2026-12-16 stamped 50; a stamp is removed when the code its record mirrors changes and is set again by a later check; [verification plan §8](VERIFICATION_SWEEP_PLAN.md#8-the-deep-check-and-the-verified-stamp-pilot-of-2026-12-16)).
  `dk2tools kb verified` prints the counts.
- **Creature states:** 219 of 281 built, 38 unreachable in DK2, 24 unbuilt. **Creature
  actions:** 62 of 81 built, 5 unreachable, 14 never begun by any state.
- **Research notes (2026-12-16):** 178 of 369 name the code that implements them, 191 are research only.
- **Open questions:** 855 rows to Q919 when counted (863 rows to Q927 on 2026-12-13). About 560 are answered, built, withdrawn or cut.
  About 270 are open or partly open: 184 OPEN, 13 UNKNOWN, about 55 partly answered,
  and 13 waiting on the owner.
- **Outside the core**, the front end and interface (648 functions, 181 recorded) and the
  library and Direct3D engine (3,727, 714 recorded) are read only as far as the Godot
  adapter needs them. The C runtime needs no reading.

## Solved and built — each with its decision and its evidence

| What is settled | ADR | Research note |
|---|---|---|
| Gold lives in tiles; a player has no gold counter — only four per-place limits | ADR-0015 | `rooms-and-gold.md` |
| Where a room may go, from the ROOMS record's own placeable-on flags | ADR-0016 | `kwd-terrain-rooms.md` |
| Mana comes from owned land plus a flat 30 for a keeper's heart; three of 41 terrains carry a gain; the ceiling is a flat 200000 and never moves; a keeper has exactly one heart and its loss is defeat | ADR-0017 | `mana.md` |
| A tick is **250 ms** and a game second is **four ticks** — balance variable 19, written by the level loader from the LEVEL record and 4 in all 66 shipped levels, corroborated from inside the creature update and by the owner's portal stopwatch. `SimulationTiming.TicksPerSecond` is 4 | ADR-0089, ADR-0011 | `balance-variables-in-the-binary.md` |
| How a tile is worked: one data-driven rule for every work kind, landing **once a tick, `delta × efficiency ÷ 4`**. Q47's fifth was the *size* of an application, never its cadence. Efficiency is 80%, raised to 90% by a slap (25 s) or by dropping an imp onto marked work (a three-tile look, and the bonus lasts as long as that kind of work does). An upward job costs the terrain's health **deficit** | ADR-0020, ADR-0028, ADR-0069, ADR-0089 | `tile-work.md` |
| One measured behaviour may override one shipped number, under five admission conditions — `DigRockHealth` −5000 becomes −500 | ADR-0023 | `tile-work.md` |
| A room is a derived instance, claimed **whole** and never tile by tile, at `ConvertRoomHealth` −4000 | ADR-0027, ADR-0044 | `rooms-and-gold.md` |
| Not every player is a keeper: 0 unowned, 1 the hero side, **2 neutral — which is what an unclaimed room belongs to**, 3–7 keepers | ADR-0043, ADR-0052 | `kwd-terrain-rooms.md` |
| How an imp chooses a job, in **two tiers**: tier A walks a table of kinds whole-map one at a time; tier B, only when A is empty, ring-scans reinforce then gold, so a wall beats gold on the same tile and a nearer pile beats a farther wall | ADR-0058 | `imp-task-priority.md` |
| Where creatures come from: five gates, four in the data and one in the creature's own flags. A portal's arrival interval is **its own tally squared plus the level's base**, per room and never decremented except by an ownership change | ADR-0042, ADR-0047, ADR-0086 | `portals.md` |
| A portal's and a heart's centre tile is impassable; Portal disposal and shared leaving side effects are built at hash/save 346 | ADR-0084, ADR-0603 | `structure-blocks.md`, [leaving scope](research/creature-leaving.md#5-built-hashsave-346-adr-0603) |
| A creature has health, a hunger clock and regeneration; 32767 means "never" per *need* rather than per creature; own-land regeneration applies to two creatures of 46 | ADR-0048 | `creature-needs.md` |
| A creature walks to a lair and takes a tile on arrival. The sleeping adapter heals in its own bed; Sulking also runs the shared awake health/cooling hook (Q123; [scope](research/job-selection.md#sulking-implementation-hashsave546)). A lair's capacity is its tile count, which is *not* the general rule for rooms | ADR-0049, ADR-0060; state-84 adapter: ADR-0586 | `lair-acquisition.md`; [exit adapter](research/object-drawing.md#81-state-84-adapter-adr-0586) |
| A creature eats in its keeper's hatchery, nearest chicken by squared distance, `min(HpFromChicken, missing)`, nothing reserved | ADR-0067 | `eating.md` |
| Anger is **six counters** with a ceiling of **32767** (owner-measured twice by two methods) and the mood is the largest counter, not the sum; the ladder is content → unhappy → angry → leaves, or rebels if converted | ADR-0053, ADR-0081, ADR-0087 | `creature-anger.md` |
| Zero health is a **sixty-second window**, not death; a knocked-out creature holds the dying window (240) in its health, and a prisoner arrives with what is left plus a tenth (ADR-0628); a corpse is not an object but DK2's `CDeadBody` thing, and holds no state; the dying states are 216 then 217 | ADR-0051, ADR-0071 | `creature-death.md` |
| What raises a creature's level, and the 32 × 9 per-level scaling table that had been parsed and read by nothing | ADR-0083 | `creature-levels.md` |
| Job selection for non-workers: needs first, then the mood's chooser building cumulative ranges from the record's chances, re-rolled every five game seconds; the room → job map is read from the room table | ADR-0082, ADR-0088, ADR-0061 | `job-selection.md` |
| The Prison: a 3x3 holds **two** (inner tiles plus one, CONFIRMED off the game's status bar), the drain is hunger, a Skeleton never withers, and a prisoner shuffles its cell and races the others to a chicken | ADR-0064, ADR-0068, ADR-0070, ADR-0073, ADR-0074 | `prison.md` |
| The Hatchery: coops are `min(tiles / 6, 36)`, never adjacent; the room lays **object 47, the Egg**, which hatches after about two seconds; one chicken per room tile | ADR-0066 | `hatchery.md` |
| The Hand of Evil holds a thing, not only a creature; a creature goes down on the keeper's own ground and only a worker may be dropped anywhere else | ADR-0062, ADR-0075, ADR-0526 (supersedes ADR-0077) | `hand-of-evil.md` |
| Payday is a journey and the money comes off the room underfoot, from the creature's tile; being owed is the whole trigger | ADR-0078, ADR-0079, ADR-0220 | `payday.md` |
| Fog of war is simulation state, per keeper | ADR-0076 | `fog-of-war.md` |
| An object is one type with an 18-byte tagged union keyed on its definition id; a bed is a thing standing on a tile that knows whose it is | ADR-0054 | `objects.md` |
| Gold on the floor is an object, and the limit named after it is not a limit | ADR-0055, ADR-0056 | `gold-on-the-floor.md` |
| A level plays on its **own** VARIABLES layered over the global table; `Availability` is decoded — kinds rooms/creatures/traps/doors/spells, states unavailable/researchable/available, per level and per player | ADR-0040 | `kwd-variables.md` |
| The Library accrues research to the keeper, and three of its bonuses are not what their names say; the research tree that spends it is ADR-0247 | ADR-0090 | `library-and-research.md` |
| Training pays, and the experience model under it was wrong in three places | ADR-0083 | `training.md` |
| **M1: all 18 KWD/KLD record-type ids parse and every record image round-trips byte for byte** (closed 2026-09-07) | ADR-0091 | `kwd-record-fields.md` |
| A level's placed THINGS become world contents, and three transcribed field meanings were wrong | ADR-0101 | `placed-things.md` |
| Trigger parameter views follow DKII.EXE's reads, not the editor's labels | ADR-0092 | `trigger-semantics.md` |
| Trigger flags and timers are level state, and the byte called `Flag` is an opcode | ADR-0102 | `trigger-state.md` |
| **Action points are ordered world state**: all 1,152 shipped points enter `WorldState` in THINGS-file order with the rectangle, ids/link, the five loader-copied flag bits and the saved runtime words. There is **no** availability field — the earlier shared `Available` interpretation is refuted | ADR-0103 | `action-points.md` |
| **Doors and traps retain authored state**; construction, opening and route costs are built. Door contact and the door fight, hero gates, every shipped trap's firing, the Boulder, the Jack In The Box, the reveal, trap upkeep and damage, the Guard Post and creatures fighting a revealed trap are built; disarming is deferred (ADR-0329, Q455) | ADR-0106, ADR-0159, ADR-0250/0251, ADR-0318, ADR-0320, ADR-0321, ADR-0326, ADR-0330, ADR-0331, ADR-0333, ADR-0337, ADR-0338, ADR-0340 | `doors-and-traps.md`, `door-blocking.md`, `traps.md` |
| The keeper spells and their research upgrades: Create Imp, Thunderbolt, Heal, Call to Arms, Inferno, Chicken, Create Gold, Tremor, Turncoat, Summon Horny, OneShotReaper and Possession's simulation side are built; Sight of Evil casts with an empty effect | ADR-0279, ADR-0287, ADR-0302, ADR-0350, ADR-0352, ADR-0247 | `keeper-spell-*.md`, `library-and-research.md` |
| DK2's computer keeper, read from the binary and built as an input source: task machine, messages, threat response, battle step, retreat, attack planner, bridges, training moves, room needs and spell casts | ADR-0278, ADR-0283, ADR-0284, ADR-0298, ADR-0304, ADR-0317, ADR-0327, ADR-0353, ADR-0354 | `computer-keeper-*.md`, `docs/KEEPER_AI.md` |
| The Temple keeps the newest three offerings per room anchor and scans the 44 recipes for an exact ordered suffix | ADR-0149 | `sacrifice.md` |
| Every creature holds one of DK2's 281 state ids, its activity is derived from the state, and `SetState` dispatches the category hooks from one table | ADR-0209, ADR-0210, ADR-0308 | `creature-state-table.md`, `CategoryHooks.Slots` |
| **Hero parties and effect generators are ordered world state**: all 220 parties from the 48-level campaign, every nested member field and the one generator enter `WorldState` verbatim; party members are not placed creatures; parties spawn (ADR-0197) and generators run (ADR-0648) | ADR-0108 | `hero-parties-and-effect-generators.md` |
| The 1999 manual is a corroborating source, never an overriding one | ADR-0037 | `manual-1999.md` |
| DKII.EXE may be decompiled and its output may not enter the repository; binary facts rank **below** owner observation and never reach CONFIRMED alone | ADR-0046 | `binary-entrance.md` |
| A Flame name may be cited in a document and never appears in code | ADR-0080 | `wiki-as-a-source.md` |
| Ten mechanics DK2 built and switched off — and a live reader with a zero value is **disabled**, not cut | ADR-0085 | `balance-variables-in-the-binary.md` |

## Read, with no decision to make

Facts established and recorded, with no design decision left open. Some are built (the row names the code); the rest wait for it.

| What | Research note |
|---|---|
| **Level scripting.** The shipped corpus holds **3,753 generic trigger records** (tag 213, **46** types) and **5,408 action records** (tag 214, **38** types). *51 is the highest action type **id**, not a count of types.* Semantics are read for the shipped types; four unshipped action types have no body read, and the transcribed selectors and unread fields are Q225–Q227 | `trigger-semantics.md`, `dk2tools kwd trigger-types` |
| **The balance variable → global map.** The engine caches 181 of 240 variables in dedicated globals through a jump table indexed by `id − 3`, which makes *"what code reads variable N"* an answerable question | `balance-variables-in-the-binary.md` |
| **The original's own source-file names.** Every assert carries its `__FILE__`, so the executable lists DK2's 72 translation units — and its creature AI is one file per state (`LairState.cpp`, `HungerState.cpp`, …) | `source-file-map.md`, `executable-strings.md` |
| **The saved-game format.** A `.SAV`/`.QSAV` opens with a 0x134-byte header (level name at `0xC2`, game tick at `0x102`), then a fixed block, then the tile grid at `0x8861` — row-major, 10 bytes a tile, with terrain, owner, room instance id and health identified. Player gold is at `0x2dd4`. Entities are typed sections that serialise themselves; there is **no** 189-byte entity record | `sav-format.md` |
| **File formats:** WAD, KWD/KLD, KMF, STR, textures, video. `.str` string tables, all 92, decode through their `MBToUni.dat` code page (`src/DK2.Data/Text/Dk2StringTable.cs`); ids are table-local and zero-based and the header's second word is a file id running 1000..1091 | `wad-format.md`, `kwd-container.md` |
| **The Mentor's speech and the notification system.** One entry point turns an event into a spoken line plus subtitle, addressed as **(type, variant)** through a 100-entry table (all 100 rows and every call site of the entry point are read; 25 types have no poster; type 5, the King, is raised with variant 1 only, `message-table.md` section 6); a speech reference is stored **negated with a 10000 bias**, which is why no line's id appears as a constant. Type 89 is the taunt pool (27 of 33 authored `silly` lines); the idle taunt is keyed to **cursor stillness in real milliseconds**, not game time. Six recorded lines have no code path at all (Q282) | `mentor-speech-and-notifications.md`, `message-table.md` |
| **What each room is for**, in prose, from the shipped manual, paired with the balance variable that quantifies it | `manual-1999.md` |
| **How DK2 draws its walls** — solid mass with intersections cut into it, pieces chosen by the sides a room runs along, damage as a texture swap, and runtime vertex deformation (read from the binary 2026-10-09, Q72, `terrain-lattice.md`). The room wall chooser, the wall torches, plain terrain bent by the terrain lattice (`TerrainLattice`), room floors and liquids are built in the presentation layer and drawn in Godot from the install (ADR-0392, ADR-0391, ADR-0408). **Rendering only; no rule may depend on it** | `wall-rendering.md`, `wall-pieces.md`, `wall-torches.md`, `floor-and-terrain-pieces.md`, `terrain-lattice.md` |
| **Which fields never vary and which the engine never reads.** Balance variables and CREATURES are swept; OBJECTS is swept on the data side only. `dk2tools kwd fieldsweep` | `record-field-sweep.md`, `variables-corpus-sweep.md` |

## The largest unknowns

| What | Where it stands |
|---|---|
| **Pathfinding** (Q5) | The biggest risk, and now a measured one. DK2 routes over a **triangulated navigation mesh** and follows it with a **steering system** (ADR-0155, [navigation-and-steering.md](research/navigation-and-steering.md)); the algorithms are read (Q341–Q349) and the rebuild landed in three phases (ADR-0157), so every creature routes over the mesh and moves by the steering tick and the grid A* survives only behind `TryFindNearest`. DK2's own route log measures it: 21,288 of 21,298 requests on Level 7, and all but three of 86,140 on a played Level 10. A creature's steering body keeps its 16.16 position between mover calls, as native's does (ADR-0644, hash/save 392, [rule and outcomes](research/steering-body-retention.md)); Q736 holds the adapter limits. |
| **Combat** (Q8) | Melee is read and built end to end (ADR-0163/0164/0165): acquisition, approach, the swing's two clocks, the blow, retaliation, the heart as a target, fear — threat radiated, the back-off and the withdrawal — and the NonFighter arm with the Scout's alarm; the attack spells, their shots and the status effects they leave are built (ADR-0167/0168, `combat-spells.md`, `shots.md`, `creature-status-effects.md`); the approach as DK2's state 8, a walk resuming 199, and the victory pause as one play of the creature's clip are built too (ADR-0169, ADR-0483, ADR-0368, `combat-approach-and-victory.md`); the friendly arm — Heal, Haste, Armour, Invulnerable and Invisible on the caster's own hurt fighters — is built (ADR-0170, `spell-friendly-arm.md`). The [combat category award order](research/combat-experience-order.md) is built at391 (ADR-0640), with source/proof, controlled XP and [outcomes](research/combat-experience-order.md#outcomes-at-hash-391) verified; bounded Q734 is closed. M7 |
| **Heart defence and party arrival** | Q712 is answered through turn 1900 (the capture's draw log ends there); the rest is Q772-Q774, and the controlled replay now matches every draw through 2334 (Q772). Current controlled replay: ADR-0811, hash/save 524, described in [HANDOFF](HANDOFF.md#active-continuation) (controlled post-restore comparison, not an unconditional replay); independent manager order and its general restore adapter remain unbuilt (Q733d). Draw agreement remains separate from component parity and general restore-adapter completeness. Other keeper services, restore adapters, full-state and Heart-outcome parity remain incomplete. [Heart controls and adapter scope](research/heart-defence-parity.md); [party arrival](research/party-arrival-lifecycle.md); [phase scope and historical outcomes](research/fight-scan-initial-phase.md). Separate limits: Q713/Q719/Q723/Q736/Q738; [Q714 is a bounded restore](research/resync-heart-terminal.md). |
| **Heart destruction and opening Imp supply** | Integrated at hash/save 364 (ADR-0620), Q583 closed; free-imp ring placement and shot-made timing are built (ADR-0630, ADR-0635, hash/save 383, Q716 answered); native decoration limits remain in [scope and validation](research/heart-destruction.md), Q715. |
| **Trigger execution** | The world, player, action-point, party and creature roots walk once per game turn (ADR-0152, `trigger-walkers.md`). The creature per-turn dispatcher evaluates its three measurable conditions and preserves DK2's constant-false event arms; which action effects are carried out is in GOAL_ALIGNMENT row 2 and `trigger-walkers.md`; the owner's recorded games of Levels 1–4 replay headlessly over seeds and win on some of them (Q444, `F:\DK2Evidence\studies`) |
| **Torture and conversion** | The three torture fields are read (ADR-0193, 0196, 0200; `TortureRules`, `TortureSystem`); DK2 keeps torture's state on the creature, not on the room |
| **Why arrivals slow as a dungeon fills** (Q97) | The symptom is CONFIRMED. Two mechanisms produce it — the implemented interval scaling, and a draining eligibility weight the binary suggests — and they differ in whether lair size matters |
| **What a room does** | Rooms with behaviour are listed by `dk2tools coverage`. The ROOMS record carries art, size and cost and says nothing about behaviour, so for a room not yet built what is missing is the *shape*: capacity, per-creature eligibility, and what a room does with the state it changes. Do not assume capacity equals tile count — a temple's is its rim, `2(w+h) − 4` (Q60) |
| **Which rooms a keeper may build on a level** | `Availability` kind 1 says so; the computer keeper's need rules and a creature's idle job read it (`RoomNeedRules`, `CreatureJobSystem`), `RoomRules` does not, and nor does DK2's build path (`room-slab-chain.md` §2): the gate belongs to the build menu |
| **Spectator actions 69–70** | Counted lifecycle corrections and native-slot projection are built within the [state, chooser and presentation limits](research/combat-pit-spectators.md#actions-6970-implementation-hashsave-563). |
| **Crypt action 80** | Direct uncounted lifecycle, persisted timer and periodic effects are built within the [cut-room and helper limits](research/crypt.md#action-80-implementation-hashsave-568). |
| **Worker alarm action 79** | Live counted lifecycle and raw-slot projection are built within the [responder, chooser and visual limits](research/combat-alarm.md#action-79-implementation-hashsave-564). |
| **Casino actions 65–68** | Live counted lifecycle and native-slot projection are built within the [state, chooser and presentation limits](research/casino.md#casino-actions-6568-implementation-hashsave-562). |
| **Knockdown recovery** | Counted action64 and its handover to get-up53 are built within the [chooser and presentation limits](research/keeper-spell-tremor.md#knockdown-action64-implementation-hashsave-560). |
| **Destroying a room somebody else holds** | Read and built (ADR-0342, `room-health.md` §4–5): heroes knock a keeper's buildable rooms down tile by tile as they walk across them. Job 11 and action 11's clock are built within the shared routing and notification limits in `room-health.md` §5–7 (Q523) |
| **What defeat does** (Q40) | Built general consequences and hash-600 retained-object cleanup; optional skirmish/multiplayer handover. Local collapse and obstacle creation remain unbuilt; see [scope](research/heart-destruction.md#dungeon-handover-hashsave-600) and [defeat paths](research/win-and-defeat.md#7-alliances-what-a-defeat-does). |
| **Skirmish and multiplayer start** | `0x0050C800` read whole and built headless as `SkirmishStartupRules` (hash/save 616, ADR-0832): fog, impenetrable walls, gold density, time limit, the five lists, slots and teams. Not built: lobby screens, networking, the Godot side, game speed, `ManaRegeneration` and random Specials; see [skirmish-startup.md](research/skirmish-startup.md) §9 |
| **The computer keeper** (Q509, Q555, Q563) | Built and compared with DK2's own keepers on two maps; every verb agrees in kind and the open differences are timing (`computer-keeper-observations.md`). The researcher move and job placement (ADR-0735), the prisoner step (ADR-0726) and the trap and door step (ADR-0561) are built, and the nine personalities load (ADR-0410) (`docs/KEEPER_AI.md` §12) |
| **Front end, campaign map and progression** | F1–F9 implementations are merged to master from `codex/hud-completion-final` (2026-10-30): menus, campaign loop, remake save/load, startup/gallery, runtime audio and supported settings/key consumers. Evidence and owner acceptance: completion plan. Native research: `front-end-menus.md`, `campaign-map-and-progression.md`, `front-end-assets.md`; decoder/audio limits remain ADR-0583 |
| **Audio event semantics** | F8 supplies in-memory LayerI/II decode (on worker threads, level sounds prefetched at load: ADR-0686), event-map resolution, UI effects, queued Mentor/level speech, music and ambience (ADR-0583). Hidden startup message-tab sounds are corrected ([ADR-0621 scope](research/message-tabs.md#31-startup-sound-gate-binary-2026-11-01), Q717). Hearing acceptance remains open in [Godot](HANDOFF.md#current-state); music.md section10 and Q282 retain the unbuilt atmosphere, options music and idle-taunt boundaries. Audio container formats are inventoried in `front-end-assets.md`; movie playback (container, TQI video, EA ADPCM) is read and built as a decoder (`movie-format.md`, `src/DK2.Data/Media`) |
| **Possession's first-person view** | Read (STRONGLY INFERRED) and built as `PossessionSession`, `PossessionView`, `PossessionWorld`, `PossessionControls`, `PossessionCamera` and `PossessionFlight`: the per-frame step, the once-a-turn pose, ability selection and Fire, the timed camera move in and out, the model hide, and the view of a possessed Chicken; inspected in Godot captures, with owner play acceptance still pending (`possession-client.md`). Colour changes (Q745) are retained behind a developer-only switch, off by default (ADR-0822); [scope and limits](research/possession-colour-rendering.md). The special abilities and sniper are partly built; carry/throw physics remain unbuilt ([scope](research/possession-special-abilities.md), ADR-0819; trap flight consumer ADR-0820). The shared possession HUD and Godot canvas implement the reviewed 4:3 geometry and compositing, with height-fitted widescreen content (ADR-0821); [scope and limits](research/possession-hud.md). Authored foreground swings and creature filters are built ([scope](research/possession-foreground.md)); current-action and transition-pointer target highlighting with ordinary badges are built ([scope](research/possession-target-highlight.md)). Room-pillar roof support and its [entry gate](research/kwd-terrain-rooms.md#ceiling-the-possession-view-roof) are built. Entry-star and landing-HUD capture limits are recorded ([Q749](research/possession-entry-effect.md)); the unchanged flight move is [owner-confirmed](research/possession-client-completion.md#entry-and-return-observations). Remaining lighting, listener and mouse-calibration boundaries: [client completion](research/possession-client-completion.md). The possession camera's near clip is `PossessionCamera.NearClipDistance`, 0.01, a remake choice |

## Per-mechanic notes

One file per mechanic in `docs/research/`, on the Appendix B template
(`DK2_REIMPLEMENTATION_PLAN.md`). Three are the current model of the form —
tabular, with a provenance label on every row: `placed-things.md`,
`trigger-semantics.md`, `trigger-state.md`.

## Answerable by playing the game

`docs/research/observation-checklist.md` — the open questions a person in front
of DK2 can settle by looking, as concrete experiments with what each outcome
would mean, plus §7, the ones playing cannot settle. `docs/RESEARCH-QUEUE.md` is
the other half: what the binary and the shipped files can settle without the
game running.

Two routes into that list have both paid for themselves and both are worth
reaching for again. **Asking the owner for a batch of remembered answers** is
cheaper than designing a batch of experiments. **A recording of play turned into
a numbered question list** (`tools/footage/README.md`) reversed shipped
behaviour three weeks old that every test agreed with (Q56, the free-imp clock).
