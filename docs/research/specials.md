---
systems: [simulation-core]
---
# Special objects

Source(s):
- Retail v1.70 `DKII.EXE`, read in Ghidra (pyghidra-mcp), 2026-09-28 and 2026-10-09
- The shipped `Data/editor/Objects.kwd` (`dk2tools kwd objects`)
- The owner's play, 2026-10-09
- The owner's Level 1 capture (Increase Level, §4)

Original version: DK2 v1.70 (GOG)

Built: Increase Level and Receive Imps (`SpecialSystem`, `ActivateSpecialCommand`, ADR-0441), and the hand's arm
(2026-10-21): a hand click on a special on the keeper's own tile activates it, a special is never lifted, and
hovering one shows the pointing hand (owner report, 2026-10-21; [current cursor scope](#level5-special-hover-and-idle)); the activation `+0x74` predicate remains outside that cursor mirror. Locate Hidden Land (129) and Transfer Creature (140) are built (hash 311): 129 counts in `WorldState.Carry` and the host applies it to the profile; 140 runs in campaign mode only (`WorldState.GameMode`) and kills its target bodyless. The hand's targeting mode (`+0x13DB` = 5) is built in `PlayerInputTranslator.Targeting`: a click on 127 or 140 waits for a creature (140 an own one, 127 another's, `0x00408D07`), posts the activation with its target and returns to the hand; the right button or another tool cancels. The spells panel's route (`0x0040A280`) is built too: `BottomPanelView.StoredSpecials` lists the Libraries' specials after the visible spells (full-colour GUI icon, hover shows the plain name), a click posts action 88 or, for 127/140, enters the hand's targeting mode, and the Spells tab ignores specials as DK2 does (`0x00416E20`). The packet replay reads action 88's target, the low word of the action's second dword (`0x00513760`). Ours stands in for Room_AddObject's head push by listing a Library's newest object first (stored membership uses a room anchor, not native linked-list order) and filters to the keeper's own boxes, which DK2 does not test. No shipped level places 127 or 140, and 129 is on levels 5 and 7 only. The computer keeper's step is built (ADR-0743). Every other arm of `0x004A3FC0` is built in `SpecialSystem` (ADR-0747) and asks its §5 sound, and action 88 uses up any special, armless object 7 too. Not modelled: the effects, message 49, and the unread word `+0x10EE` (122). Make Unhappy (126) wears off after its 100 updates (§4). Increase Gold, Heal All and Stun Imps also differ from DK2 as the ADR lists.

## 1. What a player sees — CONFIRMED (owner, 2026-10-09)

A special is a magic box on the floor.

- When an imp claims the tile it stands on, the mentor says *"Ahhh, I see you have discovered a
  magical item"*.
- If the keeper has a Library with room to store it, an imp drags the box there. Its effect then
  appears in the spells menu as a single-cast item (answers Q495).
- With no Library, or no room, the box stays on its tile, and the keeper can click it with the
  Hand of Evil to cast its effect.
- A box on an enemy tile or on an unclaimed dirt path cannot be clicked.

## 2. The objects

Objects 117–129 and 140 carry `TypeSpecial` (definition `+0xF4` bit 2) in `Objects.kwd`, and so
does object 7, *Special [ <not used> ]*. No shipped use of 7 has been found; the dispatcher has no
arm for it and the hand's table rejects it, though action 88 would destroy it. The dispatcher
switches on the object's definition id (`+0x12C`).

| Id | Name | Arm |
|---|---|---|
| 117 | Increase Level | `0x004A42C0` |
| 118 | Reveal Map | inline in `0x004A3FC0` |
| 119 | Make Safe | `0x004A43E0` |
| 120 | Destroy Walls | `0x004A45F0` |
| 121 | Increase Gold | `0x004A4710` |
| 122 | Mana Boost | inline in `0x004A3FC0` |
| 123 | Stun Imps | `0x004A4870` |
| 124 | Receive Imps | `0x004A4980` |
| 125 | Make Happy | `0x004A4BD0` |
| 126 | Make Unhappy | `0x004A4C90` |
| 127 | Kill Creatures | `0x004A4D80` |
| 128 | Heal All | `0x004A4E50` |
| 129 | Locate Hidden Land | `0x004A4F70` |
| 140 | Transfer Creature | inline in `0x004A3FC0` |

## 3. Activation — STRONGLY INFERRED (binary)

Three inputs post action 88 with the object's tag and the player.

1. **The Hand of Evil** (`0x004075E0`, the object arm at `0x00407AD5`). For a special, the tile
   under the object must be owned by the clicking player (`+0x8 & 0xFFF`). The object's
   predicate at vtable `+0x74` must return 0 (§7). Then a jump table on the definition id posts
   action 88 for 117–126, 128 and 129. For 127 and 140 it enters a targeting mode instead
   (`+0x13DB` = 5, the subtype at `+0x13EA`, the object at `+0x13E8`). The ownership test is
   §1's rule: it lives in the input path, not in the action.
2. **The spells panel.**
   - `0x00411140` counts the keeper's spells. It skips any spell for which `0x004BAFA0` (not
     read) returns 1, and spells 5 and 14. The specials stored in the keeper's Libraries follow
     them: each Library (room type 6) is walked through its object chain (`+0xC`, next
     `+0x126`).
   - A click past the spells, while the panel word `+0x2722` is zero, selects the nth stored
     special (`0x00411790`).
   - `0x0040A280` then posts action 88 with no target, or enters the same targeting mode for 127 and 140.
   Of the four posters (the hand's mode-5 arm `0x00408D2A` writes the creature tag; the hand's object arm, this panel and the computer keeper write 0), only the mode-5 arm sets the action's word.
3. **The computer keeper** (`0x00500520`), `computer-keeper-management.md` §3. It keeps the last
   qualifying object of its scan, and never activates 127 or 140. Built (ADR-0743).

All three switch tables also list id 8, the Torture Wheel. It has no `TypeSpecial` flag, so the
action handler refuses it.

**The action** (`0x00513760`) requires a live object of thing class 2 whose definition carries
`TypeSpecial`. It checks no ownership, distance or reach. It decrements the world byte `+0x729F`
when the object's byte `+0x188` is set. It calls `0x004A3FC0` with the player and the action's
word parameter (the target's tag for 127 and 140). It then destroys the object **whatever the
arm returned**, so a refused Kill Creatures still uses the box up.

**The dispatcher** (`0x004A3FC0`) increments the player's byte `+0x183` before it switches.
Every arm except 127's and 140's returns 1.

## 4. What each special does — STRONGLY INFERRED (binary)

"The keeper's creatures" means the player's creature list (`+0x6`, next `+0x10`). "The other
players" means every player in the player list (`+0x10FD`, next `+0x3A`) other than the
activator. That includes allies, heroes and the neutral player.

- **117 Increase Level.** Each of the keeper's creatures gains one level (`0x0048B120`, which
  stops at 10). Then it gains its new level-scaled maximum health through the health routine,
  which in effect heals it fully. CONFIRMED by capture: the original Level 1 packet activates
  slot 1128 at turn 1708. The level's only placed special is subtype 117 at (12,13). All seven
  keeper Goblins read 1875 health on turn 1708, and one had 890 on turn 1707. That shows the full
  heal and the 1500 → 1875 level-2 maximum. Mapping slot 1128 to our object 1 is STRONGLY
  INFERRED (`build/verification/level1-observed-entity-map.csv`, local; Q444).
- **118 Reveal Map.** Only when the activator is the local player (world vtable `+0x264`), it
  calls `0x00451EF0`. That sets the explored bit (`+9` bit `0x20`) on every tile, refreshes
  each tile and posts a redraw. The reveal is permanent and per viewer, as discovery is
  (`fog-reveal-sources.md`). This answers Q194's Reveal Map half.
- **119 Make Safe.** For each tile the keeper owns that is not solid to navigation (world vtable
  `+0x208`, `0x00509200`, bit 3 of the route-map byte; `bridge-placement.md`), it visits the
  eight neighbours (offset table `0x006BC370`). A neighbour qualifies if it is a diggable wall
  (`0x00453D10`), its owner is the keeper or the neutral player, and its health differs from the
  terrain's `MaxHealth` (`+0x1AD`). It then receives tile work of `MaxHealth` less its health, in
  the keeper's name (`0x00452F60`). Tile work converts a tile at `MaxHealth` to its
  `MaxHealthType` (`tile-work.md`), so every wall bordering the keeper's open land becomes its
  reinforced form.
- **120 Destroy Walls.** It scans every tile on the map. A tile qualifies if it is not the
  keeper's, is a diggable wall, its owner is an enemy by the alliance test (`0x004BF390`), and
  its terrain is `PlayerColouredWall` (flag `0x800`). It then receives work of minus its health,
  so tile work converts it at zero (`tile-work.md`).
- **121 Increase Gold.** It spends `SpecialIncreaseGoldAmount` (27; 10000) over the keeper's
  Treasuries and Hearts in room-list order. A room's capacity is tiles × `MaxGoldPerTreasuryTile`
  (24) for a Treasury and `MaxGoldPerDungeonHeartTile` (178) × 16 for a Heart. It fills each up to
  that capacity through `Room_DepositGold` (`0x004F3C60`). Any gold left is put down at the
  special's position (`0x004510C0`; `gold-on-the-floor.md`).
- **122 Mana Boost.** It adds `SpecialIncreaseManaAmount` (28; 50000) through `Player_AddMana`
  (`0x004C19C0`, clamped at the ceiling `+0x10EA`). It also adds the same amount to the player's
  one-shot gain word `+0x10EE` ([004C1770](functions/004C1770.md)). Heart transfers now
  book that word, but Mana Boost's accounting write remains unbuilt (Q1285).
- **123 Stun Imps.** Every worker (`IsWorker`, definition `+0x686` bit 0) of every other player
  is kicked to state 209, *stunned*, after a state-move test (`0x00477310`, SetState's transition
  rule asked without a transition: `functions/00477310.md`). State 209's handler (`0x00481020`) plays sound 199, begins action 52 and sets state 255, whose handler (`0x004810E0`) times `StunDuration` from the state's start turn (`functions/00481020.md`). Workers in a hand and bodies are left alone. Built: the special only sets 209, and `StunStarterStep` runs the handler in the Imp's own turn, with the fall heading and the push off blocked edges.
  The owner's `Q747Specials` capture (2026-11-11, `q747a.dk2cap`): keeper 4's six Imps are in 255 the
  turn after the box, 257 the next, and up 12 turns later, about 3 s in all, as ours. 209 never shows
  in a captured turn. Off a room they then stand in 250; on a Heart they enter 71 (up at 48, 71's handler and then 11 a turn each later; Q759, ADR-0799).
- **124 Receive Imps.** It takes the first creature type with `IsWorker`, in the world's
  creature-type order: the Imp in shipped data. It creates `SpecialReceiveImpsAmount` (188; 10)
  of them for the keeper (`0x004B78D0`). They are spaced evenly on a circle of radius two tiles
  around the Dungeon Heart's centre (16.16 sine and cosine tables at `0x006C1488` and
  `0x006C1C88`, angle step 2048 / 10). Each one that is created gains **four levels** (level 5),
  faces a random direction drawn from the world stream, and is kicked to state 214.
  The owner confirms ten level-5 Imps (2026-10-12), and the Level 4 capture shows ten
  created on the turn the recording activates it, on the same ten tiles. Built as
  `SpecialSystem.GiveImps` (ADR-0441); state 214 is `0x00481750`, entered at floor level: the
  native current Z is clamped to the floor (absolute, ordinarily 4096), ours is floor-relative,
  so its first handler invocation runs 76's landing (Q1712).
- **125 Make Happy.** Each of the keeper's creatures gets `0x00486E20`. While the world anger gate
  (`+0x72A1` bit 0, trigger action 44) is set, that zeroes the six anger counters. The mood is
  recomputed either way (`creature-anger.md`).
- **126 Make Unhappy.** It applies to every creature of every other player. Unless the
  definition is `NeverAngered` (`+0x68A` bit 2), `0x0048B870` calls `0x00486ED0`. Under the same
  gate, that raises all six counters to their 65533 saturation, so the mood is angry. It also
  fires creature event 11. The creature's word `+0x457` is set to 100 regardless. Creature_Update counts
  it down and at 0 clears all six counters (`0x0048AAAF`), so the anger lasts 100 updates
  (`MakeUnhappySystem`, hash 620).
- **127 Kill Creatures.** It is targeted: it takes one creature, the action's parameter. If that
  creature exists and is not the keeper's, it plays its effect at the target and deals minus the
  target's health through the health routine. Otherwise it returns 0, and the box is still
  consumed (§3). A level-4 Dwarf died outright (owner, `Q747Specials`, 2026-11-11). Against an
  armoured target it is untestable solo: Armour is cast on one's own creatures and no computer
  keeper casts it.
- **128 Heal All.** Each of the keeper's creatures gains its level-scaled maximum less its
  current health. A knocked-out creature (`creature-death.md`) is not healed: the owner's Goblin lay
  bleeding after it (`Q747Specials`, 2026-11-11), as ours skips one at zero health. Which refusal stops
  it in DK2 is unread.
- **129 Locate Hidden Land.** It switches on the global `0x00759B38`. Values 5, 8, 11 and 16
  write 1 into slots 0–3 of the profile's `Secret Levels` registry value (`0x00561420`,
  `campaign-progress-registry.md`); any other value writes nothing. Either way it increments the
  byte `0x00759B7C`. `0x00759B38` is profile `+0xC`, `Level Number`, the launched map slot
  (STRONGLY INFERRED, `campaign-map-and-progression.md`), so the four values are levels 5, 7,
  10 and 13 and unlock secret levels 1-4. Implementation scope and gaps:
  [004A4F70](functions/004A4F70.md).
- **140 Transfer Creature.** It acts only in game mode 1 (`0x0075AD4B`, single player), on a
  creature the keeper owns. It writes the creature's type (definition `+0x770`) and level
  (`+0x403`) to the profile's `Transfer Creature ID` and `Transfer Creature Level` registry
  values (`0x00560820`, `0x005608B0`). It then clears the creature's flag `+0x3E6` bit 5 and
  removes it (vtable `+0x20`). The creature leaves the level for the next one. Whether
  `Objects.kwd` places 140 on any shipped level is unchecked.

## 5. What every arm also does

Every arm but 140 plays an effect (world vtable `+0x38C`) at the object, or at the target for 127
(built, Q1284). It posts message 49 to the activator with a variant per subtype, and plays a sound (`0x0075B468`
vtable `+0x20`) through the object's sound handle. Ours asks every arm's sound except 140's, which has none, and 127's unless it kills
(`SpecialSystem`, [sound-effects-objects.md](sound-effects-objects.md#1-objects-and-specials)).

| Id | Effect | Message 49 variant | Sound |
|---|---|---|---|
| 117 | `0xBA` | 2 | `0x80` |
| 118 | `0xBC` | 6 | `0x84` |
| 119 | `0xBD` | 7 | `0x85` |
| 120 | `0xBE` | 8 | `0x86` |
| 121 | `0xBF` | 10 | `0x88` |
| 122 | `0xC0` | 11 | `0x89` |
| 123 | `0xC1` | 12 | `0x8A` |
| 124 | `0xC2` | 13 | `0x8B` |
| 125 | `0xC3` | 14 | `0x8C` |
| 126 | `0xC4` | 15 | `0x8D` |
| 127 | `0xC5` | 16 | `0x8E` |
| 128 | `0xC7` | 18 | `0x310` |
| 129 | `0xC6` | 17 | `0x8F` |

Message 49 tells the user of the special in a message tab (message-tabs.md).

## 6. Discovery and storage

- **Discovery.** When a tile changes owner (`Tile_SetTerrain`, `0x0044FC40`: old owner against new
  at `0x0045002E`, loop at `0x00450043`), each special lying on it posts message 48 to the new
  owner with the object's tag. A terrain change with the same owner posts nothing. Claiming a
  dirt path is such a change, since unclaimed land is the neutral player's; the path taken when
  the old owner is 0 (`0x0044FCDA`) is not traced. This is the likely source of §1's mentor
  line; its consumer is not traced.
- **The carry.** The imp objects handler (`0x0046B9C0`, `imp-task-objects-and-walks.md` §1) sends
  a neutral `TypeSpecial` object to a Library with space. A Library treats bit 2 as a stored
  item (`library-and-research.md`).
- **Counts.** At level start (`Level_InitTriggersAndStart`, `0x0050B5B0`, `0x0050C3E1`–
  `0x0050C45D`), per player: the world dword `+0xA3B3` is zeroed, then each special in the
  player's object list (each first passed to `0x0049BEE0`) adds 1 to it and to the player byte
  `+0x184`, and a Locate Hidden Land (129, `BL` = `0x81`) also to `+0x185`. Since the world dword
  is zeroed per player, it ends holding the last player's count. Their readers are not traced;
  they may feed the end-of-level statistics (`SpecialsFound`, `SpecialsMissed` in
  `debug-dumpers.md`).

## 7. UNKNOWN

- The object predicate at vtable `+0x74`: `0x004B7250` returns bit 1 of the object dword
  `+0x146`, as in `computer-keeper-management.md` §3.
- The meaning of player `+0x183`. World `+0x729F` counts the generated specials
  on the level: the random-special placer `0x0050F8C0` adds one and marks object `+0x188`, and
  the action above removes one. The placer runs every turn but never places one in v1.70
  (`binary-census.md` §4).
- STRONGLY INFERRED: [00481020](functions/00481020.md) makes no direct event15 call. Indirect emission through state hooks and dependencies remains unverified; the helper records [0048F410](functions/0048F410.md), [0048F690](functions/0048F690.md) and [004B5560](functions/004B5560.md) do not establish transitive absence.
- Whether Heal All revives a knocked-out creature.
- Who consumes messages 48 and 49.

Direct terrain action43 is a separate dormant tool path, not a shipped Special
input; see [the sender audit](functions/00512770.md).

## Level5 special hauling (hash/save605)

The 1550 recording is `F:/DK2Evidence/studies/l5-owner-godot-20261213-1550`.
The baseline reproduces all 6997 hashes at 604. At tick 4000 object 1 is Heal All
(type 128), neutral owner 2, on keeper 3 terrain 8 at tile 2668, uncarried and
unregistered. The other four authored boxes are Mana Boost 122, Make Happy 125,
Receive Imps 124 and Locate Hidden Land 129; these are specials, not research books.
This is measured remake state, not native observation.

Fresh whole-body reads, **STRONGLY INFERRED**, cover the changed link:
`0046B9C0` neutral candidate → room search `004C6610` → capacity `004E53B0`;
arrival `00466BC0` checks neutral again → destination `0046E480` → Library
point selector `004E1D60` → slot test `004E1A10`. Delivery state 33 `00466F30`
drops the dragged thing, validates the room/point and calls `004E12A0` →
`004E5FF0` to register the object. Attachment `0048B5F0` copies the carrier
position and a half-turn heading. Draw dispatcher `0059B880` selects static
mesh `0059CCF0`; shipped boxes use type 5 art. Function records own the details.
Library validation `004E11A0`, task-pool, routing, floor-slot geometry and final mesh-constructor leaves have
not all been reread for this task; Q932 retains those boundaries.

Before: `ObjectCarryRules.IsLoose` accepted only owner 0, excluding these
neutral boxes both when taking a task and when arriving at it. Delivery
called the Library storage routine only for books, leaving a delivered special
outside stored membership. Fix: specials use neutral owner 2 and delivery calls
the existing `ResearchTreeRules.Shelve` for both books and specials; only books
request the book-storage sound. Other loose kinds retain their legacy owner 0
representation. No priority or destination approximation was changed.

Managed sites: `src/DK2.Simulation/ObjectCarryRules.cs:65`,
`src/DK2.Simulation/Systems/ImpTaskSystem.Carrying.cs:84`, `:212`, `:336`,
and `src/DK2.Simulation/ResearchTreeRules.cs:306`. The existing world draw is
`WorldView.Objects`; the existing spells panel reads stored specials through
`BottomPanelView.CaptureStoredSpecials`.

Four ownership regression cases distinguish neutral 2, owner 0, keeper and rival.
Before the predicate fix, neutral refusal and erroneous owner 0 retrieval fail;
after it, a separate membership assertion fails until the Library call is added.
All 31 carrying/pin cases pass with both corrections. The deterministic pin is
`0xFB0CA582E4F32E4D`; hash/save 605 changes no field layout.

Known remaining differences: Library destination/admission and two-object
shelf placement remain Q932. The [persistent appearance correction](special-object-display.md#process36-and-persistent-appearance-hashsave607)
now carries storage/release scale and lift; the zero stores at thing+0x58/+0x5C
from `004E12A0` remain outside that mirror. Common class-2 membership and
position-setter parity remains Q925. The
[ordinary carry-animation correction](l5-owner-fidelity.md#workshop-admission-work-and-carry-animation-continuation)
also covers hauled specials. These are not claims of complete hauling or
rendered equivalence.

With the fix, the same 6997 recorded input ticks at 605 show Heal All carried by
Imp 13 at sampled tick 2800 and stored by sampled 2875: owner 3, Library tile 1538,
stored-room anchor 1434, no carrier. Hashes diverge as expected across the
behavior/version change; this is a diagnostic replay, not native equivalence.
Room knowledge is regenerated and the Level 1 journal verifies 2794 hashes with
all 64 command frames and its header unchanged.
All six Release suites pass: 12730 tests passed, 5 skipped, including the Tools
style and Core license-header gates. The independent reviewer accepted the
bounded fix with no blocking findings.

At hash 605, the Level 1 playbook won seeds 1, 2 and 3 at ticks 1830, 1706
and 1860, respectively, each with finale ReachedPickup. The parameters,
current hash version and historical tuning revision are recorded in
[the playbook](../../knowledge/playbooks/level1.yaml).

## Level5 special hover and idle

See [special-object display](special-object-display.md) for the cursor, rocking, idle effect and shared identity chains.

## Library storage (hash/save608)

The bounded Special-hauling Library kernel is built. The earlier605 neutral-owner correction is
followed by destination, admission, refusal and pair-placement handling; broader boundaries remain
explicit below.

`0046B9C0` checks room feasibility by worker position before task filing; `00466BC0` releases the
matching task and asks `0046E480` to choose a destination. That helper uses `004C6610` owner-room
order, shared capacity, strict unsigned fixed-point distance to room2B/2C and options0 reachability.
It then uses `004E1D60` to find the valid shelf nearest the object, walking slab order without RNG.

Keep distinct predicates: randomized `004E1AC0` includes registered dragged objects; drop validation
`004E1A10` and pair placement exclude dragged objects. Both count type4 books/Special-flag objects
with matching stored-room membership, at most two per cell. `00454110` Library membership/interior
guards reach a direct success leaf.

`00466F30` drops before validating room/point, then requires `004E12A0`; any destination refusal
retries `0046E480`. Furniture admission `004E11A0` requires stored count < twice type64 bookcases.
Admission precedes owner change; later `004E5FF0` refusal reasserts the Library owner. Its capacity
check runs randomized shelf search before numeric shared6B capacity. Counted creature claims and
stored objects both contribute to6B; research delivery's separate `004E5480` uses object-only6F.
Independent native counters can diverge from membership sums after guarded release or uncounted
insertion. All15 shipped Specials have definition RoomCapacity0 and no SpellBook flag.

Exactly two eligible stored objects on a cell are repositioned in tile thing-chain order to
centre±(682,682), requestedZ0 through the ordinary setter. Single insertion retains the dropped
point. Successful Special display writes are in [special-object display](special-object-display.md).

Furniture-refusal notification25 is attempted only after unsigned room age exceeds four game seconds
and no build/sale queue is active. Native construction/size changes store the processed turn at
room+9F; engine initial0/runtimeT correspond to native initial1/runtimeT+1, so elapsed subtraction
uses the engine endpoints consistently. Save/load preserves the0x72-byte (114decimal) room block
containing+9F. Retained capturea01turn2 confirms all9initialized room stamps1;
`native-room-stamps-receipt.json` records hashes and null thing-table slot0.

Candidate [DK2-086](https://github.com/franjom/netherhold/issues/2#issuecomment-7680833046),
binary-read/defer: notification25 supplies room tag in Data1 and0 in Data2, but `004C4BE0` reads
Data2 for goto. Null resolution leaves no valid location; `00424660` hides goto and `00424720`
submits no focus. This was independently instruction-checked; the notification was not reproduced in
native play. Informational-only intent remains possible. Preserve the existing Data2 selector.
Generic speech playback and final rendering descendants remain outside this new reading.

Implementation: `LibraryStorageRules.cs:21` selects the worker's room and `:46` selects the object's
shelf; `:69` validates drop positions and `:101` enforces furniture admission.
`ResearchTreeRules.cs:316` uses execution hooks for capacity draws, preserves the refusal owner and
marks duplicate books health0. `ImpTaskSystem.Carrying.cs:235` waits for pickup-route completion;
`:367` drops before validation, retries refused storage and publishes success only after admission.
Successful storage returns to task-selection state10. `LibraryBookRemovalSystem` removes health-zero
books newest-first in the later class2 phase; broader generic object cleanup remains partial.

Stored books receive the common lift4864 without the Special scale override. Their process21 handler
is recorded at [004A15B0](functions/004A15B0.md), but its execution is not implemented. Legacy book
loose-owner0 handling, full route-backend parity, task-pool edge cases and native visual acceptance
remain outside this bounded Special correction.

The hash-free [owner command-prefix fixture](../../tests/DK2.Behavior.Tests/Fixtures/level5-owner-special/level5.yaml)
retains397 recorded command frames before tick4000, with source-study/hash604 provenance; it contains
no native assets or recorded hashes. [OwnerLevel5SpecialTests](../../tests/DK2.Behavior.Tests/OwnerLevel5SpecialTests.cs)
pins object1/type128: Imp13 picks it up at2786, storage succeeds at2863 on anchor1434/tile(7,29), and
it remains stored at4000. Disabling the Library floor predicate changes the store tick to2865 and
fails the regression. These ticks describe the current remake replay, not native timing or a
hash604 equivalence proof.

Verification at hash/save608: all six Release suites pass12796 tests with5 skips; Godot Debug builds
with zero warnings/errors. The pin is `0x03B234C4100929BB`. The Level1 journal retains2793 ticks
and64 command frames with2794 independently matching hashes; commands/header are unchanged. Playbook
seeds1/2/3 win at1830/1706/1860 ticks with ReachedPickup, without a build-receipt acceptance claim.
Targeted mutations of pickup waiting, common book lift and newest-first book removal each fail their
corresponding regression; restoring the implementation passes. These are remake regression results,
not native visual confirmation.
