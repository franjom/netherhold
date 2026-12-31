---
systems: [heroes, campaign-triggers]
---
# Hero parties and effect generators: verbatim placed state

This note records the data-side evidence needed to stop discarding the last two
parsed THINGS record types, and then — in the last section, added later — how
action type 14 raises a party, read to its last instruction on 2026-09-24.

## Result in one sentence

The 48-level campaign contains 220 hero parties, and the shipped corpus contains
one effect generator; every parsed field now enters ordered, hashed and
snapshotted world state verbatim; the spawn is read (last section), and DK2's generation is read
and built (§ Effect generators in DK2, ADR-0648).
Across the complete 66-level shipped sweep, 35 levels contain a party.

## Record shapes

| record | fields stored | confidence |
|---|---|---|
| hero party | `Name`, `TriggerId`, `PartyId`, `Unknown_0023`, `Unknown_0027`, `Members` | **STRONGLY INFERRED from parser and shipped data** |
| party member | all `GoodCreatureThing` fields, including the two-byte `Unknown_001D` tail | **STRONGLY INFERRED from parser and tests** |
| effect generator | `X`, `Y`, four scalar unknowns, variable `EffectIds`, `Frequency`, `GeneratorId`, six-byte `Unknown_001E` | **STRONGLY INFERRED from parser and tests** |

Projection copies values without coordinate conversion, validation, flag masks
or scaling. Arrays are copied into world-owned storage so parser-side mutation
cannot alter state. List counts enter both hash and snapshot. Fixed tails are
written without lengths, so their state setters enforce the parser's two- and
six-byte widths; accepting another width would desynchronise every later field.

## Party members are templates

A party has sixteen `GoodCreatureThing` slots in shipped records. They describe
an unspawned party, not creatures standing in the level. Projection stores those
records under `HeroPartyState.Members`; it does not call `SpawnCreature`, and the
projection's creature count remains unchanged. Action type 14 is the route that
spawns a party, built as `HeroPartyRules` (ADR-0197, Q254).

`TriggerTree` still independently builds its 24 reduced party slots from the
source `HeroPartyThing` sequence. The same records therefore have two homes for
now. Refactoring that ownership without the spawn path would be speculation, so
Q256 records it rather than this change rewiring the tree.

## Behaviour

Parties spawn (ADR-0197; `HeroPartyRules`, the last section here is its brief).
Generators run (ADR-0648; `EffectGeneratorRules`, `EffectGeneratorSystem`). Three of the stored
fields are ones DK2 discards (below); ours keeps them for the round trip and, since hash 187,
does not hash them (Q259).

## Effect generators in DK2 (read 2026-10-05, Q255, Q259)

**Loader — STRONGLY INFERRED.** The THINGS tag-203 handler (`0x00521380`) reads the 36-byte
body and copies `X`, `Y` (as tile centres), `+0x10` → `Width`, `+0x12` → `Height`, `+0x1D`
→ `Id`, and, once the creator `0x004B81E0` succeeds, `+0x1C` → `Frequency` and the four
words at `+0x14` → the effect ids. Body `+0x08`, `+0x0C` and the six bytes at `+0x1E` are
never read. The runtime object (vtable `0x0066D814`; field names from its dumper
`0x004B1CF0`) adds the next due turn `+0x2E`, `Flags +0x3B` (0) and `Active +0x3C` (1);
init `0x004B19A0`, save `0x004B19F0`.

**Update — STRONGLY INFERRED.** `0x004B1B60` (vtable `+0x14`, outside any defined function):
when `Active` and turn > due, `slot = rand(4)` from the simulation seed
(`EffectGenerator.cpp` line 173); an empty slot returns without restamping, so it
draws again next turn. Otherwise `rand(Width << 12)` and `rand(Height << 12)` place a
point from the generator's corner; world slot `+0x20C`(point), `0x005090C0`, tests the
navigation byte's solid bit at the point's tile and, when set, returns again without
restamping; else `rand(0x800)` gives the angle, world slot `+0x38C` makes the effect for
the neutral player, and due = turn + `Frequency` × variable 19. So `Frequency` is seconds
and the four ids are picked uniformly, an empty slot costing a turn. The effect's own
internals past `0x00509580` are unread.

**Every level has one more — STRONGLY INFERRED.** `Level_InitTriggersAndStart` adds a generator
at `0x0050C265` (unless world `+0x7239` bit `0x40`): position (`0x1800`, `0x1800`,
`0x2000`), width and height the map's minus 2, `Frequency` 1, effect 90 in slot 0
only. Its id is the node count of the list at world `+0x16` (`0x0050C22D..0x0050C241`). The
only authored generator is Level 17's, yet `dk2-random.md`'s Level 1 census logs 2,982
draws at line 173: this level-start generator makes them.

**Built (ADR-0648, hash/save 397).** `EffectGeneratorSystem` runs after the action points
(thing list 7, last of the update walk, newest first) and adds the level-start generator on
a level start, not a restore. The seed-1 Level 5 draw log
(`F:/DK2Evidence/studies/q712-native-drawlog-level5-seed1--2026-11-03--001`) has line 173
once on each of 380 due turns, 179 and 180 105 times and 188 30 times, and every 188 is
followed by the next 173 exactly five turns later: the cadence is CONFIRMED. That capture
went out of sync on its checksum at turn 782 with the seed still matching and holds only the
level-start generator, so the authored-generator paths (tile-centre corner, four slots,
newest-first order) are STRONGLY INFERRED. Whether ours now draws as many numbers a turn as
that log is not yet measured ([neutral-ambient-effect.md](neutral-ambient-effect.md#the-remaining-draw-gap)).

Adding both collections changes the state shape even in an empty world, so
`HashVersion` and snapshot `FormatVersion` are 47. The pin is recorded in
`hash-versions.md`.

## Corpus gate

`PlacedThingsOnRealDataTests` walks all shipped levels, compares every projected
party, member and generator field with its parsed source, asserts 220 parties,
one generator and zero `NotYetProjected`, and proves party members do not inflate
the placed-creature count.

## Action type 14, read from the binary (2026-09-10, completed 2026-09-24)

The handler is `0x00519F90(world; PartyId, ActionPointId, PartyType)`, reached
from the world action dispatcher's arm `0x00519182` with the record's bytes
`00`, `04`, `01` — our `PartyId`, `ActionPointId`, `PartyType`
(`trigger-semantics.md`). Everything below is **STRONGLY INFERRED from the
disassembly** unless marked; the shipped-data facts come from all 947 occupied
member slots of the 220 campaign parties
(`PlacedThingsOnRealDataTests.APartyMembersTrailingBytesAreItsWanderRadiusAndItsPartyId`).

### The guard, when `PartyType` is non-zero

The hero player is the first record of the player array at `world+0x84`
(stride `0x1125`, `TagId` at `+4`). Its creature list (head `+6`, link `+0x10`)
is walked for a creature whose `PartyId` (`+0x417`) is the action's, whose
prison-owner word `+0x3CB` is zero and whose `CreatureDying` bit
(`+0x3E6` bit 21) is **clear**. One such creature and the handler **returns 1
having done nothing** — the party is alive, so it is not raised again. An
earlier draft of this section had the bit's polarity backwards; `trigger-tree.md`
had it right. With `PartyType` zero (244 of 259 shipped records) the guard is
skipped.

### Where the party appears

The action point is found from `world+0x12` (link `+8`) by its `+0x37` id. The
centre tile is `((x1+x2)/2, (y1+y2)/2)` with signed halving, and the position is
that tile times 4096 — the compiler adds and subtracts `0x800`, so the point is
the tile's **corner**, not its centre. No action point: the position stays (0,0).

The tile under it (world slot `+0x1D4` = `0x00508FE0`: `tiles + (y>>12 × width
+ x>>12) × 16`, unchecked) selects the position/effect adjustment below.
Arrival-state selection is [party-arrival-lifecycle.md](party-arrival-lifecycle.md#spawn-selection);
ADR-0622 corrects the old interpretation of that flag.

| tile's terrain (`+0x0A`) | what happens |
|---|---|
| 33, Hero Gate 2×2 | position moves (+4096, +4096) to the gate's centre point; effect `0x137` spawned there for the hero player |
| 37, Hero Gate 3×1 | position unchanged |
| anything else | position unchanged |

Then every thing on that tile whose class dword `+0x12` is 3 or 4 is finished
through its vtable slot `+0x20` (a creature's is the health-zeroing
`0x004B2AD0`, `creature-leaving.md`) and effect 1 is spawned at the position with
the thing's `+0x28` word. Class 3 is a trap and 4 a door: each constructor links its thing
into the world list of that type (`0x004A795A`, `0x004A508F`, through `0x004B4A10`); class 2 is
an object (`win-and-defeat.md` §3.1). The party's own subtree is armed
(`0x00519A20(word[world+0x4030+PartyId×0x208], 1)`).

### One creature per occupied slot

The runtime party record is 8 bytes of header (the trigger id first) and sixteen
32-byte members at `+8`, copied from the THINGS record: member `+0x1E` is the
party's own id in every shipped slot and `+0x1D` is 0 in every shipped slot, so
`Unknown_001D` is `{WanderRadius, PartyId}` — the dumper's names for the creature
fields `+0x418` and `+0x417` they are copied to (Q258). A slot whose `CreatureId`
(`+0x1C`) is 0 is skipped. For each other slot, in this order:

1. **Type.** `PartyType` 0: the slot's `CreatureId`. Otherwise slot 0 is always
   creature **14, the Dwarf**, and every other slot draws `RNG(count) + 1`
   (`0x005558D0`, `WorldTrigger.cpp` line 1586) until a definition exists whose
   flag dword `+0x686` has bit 30, `MpdRandomInvader`. The range `count` comes
   from world slot `+0xC4` — the number of creature definitions, STRONGLY
   INFERRED from that use.
2. **Creation** through `0x00519B20(heroTagId, type, &position, &out)` →
   `0x004B78D0` → `0x004B7900`: a unique creature (flag bit 27) is given the
   owner at `def+0x5B3` instead; the owner must exist and the world must hold
   fewer than `0x1C0` = 448 creatures, else the handler **returns 0 at once**,
   keeping the members already made. **The gate step-off** (read whole 2026-10-02,
   built, ADR-0320): only for the Good player `[0x006F254C]` on a tile whose room word is set,
   by room type, each time with effect `0xF` at the point through world slot `+0x38C`:
   - **20 (2x2):** the point becomes room `+0x2D`/`+0x2E` (the first slab) plus one tile on each
     axis, the 2x2's centre point;
   - **23 (3x1):** the centre of the tile the first slab's chain link (tile `+4`) names (a one-tile
     chain would name (0,0), unreachable for a shipped gate; ours then leaves the point);
   - **19 (Tile):** an open-side mask of the four neighbours (world slot `+0x208`, the navigation
     Solid bit; ours asks terrain solidity, its source but for doors, and does not read past the edge),
     built **north, west, east, south**; with none open it returns 0 and makes nothing; else
     `random(4)` (world RNG `+0x15A0`) is drawn until its bit is set, and the side is read from
     table `0x006BC350`, **north, east, south, west** — so a west opening sends the creature east
     (DK2's own mismatch). The effect is halfway to that side.

   20 and 23 write the point into both stack copies, so the creature is made there and not
   moved; 19 makes it where asked. Then `0x0048BE20(19, [world+0x84]+0x224E, 0)` sets
   `GoodJob` 19, which the party loop overwrites, and for 19 alone the creature is routed to the
   side's centre with `0x004D0F60(..., 6)`. Action 1 reaches the same code (`0x00518BB1`).

3. **King Reginald** (type 21): every player in the world's list (`world+0x7A`,
   link `+0x3A`) is sent notification type **5, variant 1** with the new
   creature's id — speech 1297 *"The King has entered your realm"*, 20 s
   (variants 2–4 are 1298–1300: *"killing your creatures"*, *"dying!"*,
   *"slain by your minions"*, but no code passes 2, 3 or 4; `message-table.md` §6).
4. **Level-ups to buy.** `n = (Level − 1 + bonus) mod 10` in byte arithmetic,
   where `bonus` is the party's **spawn count** `byte[world+0x70F0+PartyId]`
   (read by `0x0050FAD0`) when `PartyType` is non-zero and 0 otherwise. A random
   party therefore comes back one level higher each time it is raised, wrapping.
5. **Gold.** `0x0048AE70(creature, ftol(GoldHeld × 0.01 × MaxGoldHeld scaled to
   Level))`: the member's `GoldHeld` is a **percentage**; the setter caps at the
   creature's *current* level's maximum, and the creature is still level 1 here.
6. **Health.** `target = ftol(InitialHealth × 0.01 × Hp scaled to Level)`, applied
   as `0x004B2CE0(creature, target − current, heroTagId, 0)`; the creature arm
   clamps a positive delta at the current level's maximum, again level 1.
7. **`n` level-ups** through `0x0048B120`, each: nothing at level 10 or when the
   finished predicate holds; `ratio = (current << 12) / oldMax` (12-bit fixed),
   `new = (ratio × newMax) >> 12`, applied as a delta through `0x004B2CE0` with
   the source word unchanged; `+0x3AF` adjusted; effect `0x153` and sound
   `0x349`; a creature with `+0x3E6` bit 15 at or past `byte[0x006F2976]` calls
   `0x00476D30(1, 0)`. So a member's health percentage is applied at level 1,
   clamped, then carried up by the maximum's growth. `0x0048B120` is DK2's
   **only** level increment: its twenty call sites (eight in code Ghidra has not made a
   function of) include the experience adder
   (`0x004579D4`), so an earned level rescales health the same way (ADR-0234).
   Its mirror `0x0048AFA0` lowers the level with the same rescale (three
   callers; not built). With the constructor's 1 at `0x004875C9`, these are the
   only stores to `+0x403`.
8. **Party fields.** `+0x38 := 0` (dword, role UNKNOWN), `WanderRadius :=
   member+0x1D`, `PartyId := member+0x1E`.
9. **The job.** `0x0048BE20(job, target, value)` writes the triple at `+0x409`
   (`rebellion.md` §3): `job` is the member's `Objective`, except that a
   non-zero `PartyType` with `n == 0` forces **19, KillPlayer**; `target` is the
   `TagId` of player index `ObjectiveTargetPlayerId − 1` when that byte is
   non-zero, else 0; `value` is `ObjectiveTargetActionPointId`. Shipped
   objectives are 13, 18, 19, 22, 23 — `StealGold`, `KillCreatures`,
   `KillPlayer`, `Wait`, `SendToActionPoint` in our `JobType`.
10. **Flags.** Member `Flags` bits 0, 1, 2, 3, 5, 6, 7 go to the creature's
    `Flags` byte `+0x46F` through seven setters (`0x0048DF10`…`0x0048E030`);
    **bit 4 is not copied**, though 4 of the 9 shipped values set it. Every
    shipped member has exactly one of bit 1 (**leader**) and bit 2
    (**follower**). Member `Flags2` bit 0 → `DestroysRooms` (`+0x3EA` bit 7),
    bit 1 → `IsTool` (bit 8), bit 3 → `IsMercenary` (bit 9, mirrored at `+0xF0`),
    bit 2 → `DieInstantly` (bit 11). Shipped `Flags2` values are 0, 1, 4, 5. A placed hero's
    `Flags2` goes through the same four setters (`0x00520460`, ADR-0636).
11. **Trigger.** `0x0049A950(creature, TriggerId)` stores `TriggerRoot` and the
    record's repeat count at `+0x4F9`; a non-zero id arms that member's subtree;
    creature event **3** is fired (`0x0049AA30(creature, 3, 0, 0)`).
12. **Arrival.** The non-gate party branch selects 269 and clears the draw bit;
    [full lifecycle and terrain exception](party-arrival-lifecycle.md).

### After the loop

The spawn count `byte[world+0x70F0+PartyId]` is incremented. The hero player's
creatures with this `PartyId` are scanned for the **slowest** (`min def+0x5B4`)
and the **leader** (`Flags` bit 1, the last one found). Outside the two large gates, effect
`0x2B` is spawned at the leader's position with z `0x2000`. Then every member's
speed mode is set with `0x004887D0(0, slowest)` — the party walks at its slowest
member's pace — and each **follower** (bit 2) gets `MyLeadersId := leader` and
`PositionInParty := ++k`; finally the leader's `PositionInParty := k`, the
follower count. (No leader at all and that last write lands on address `0x3E1`;
no shipped party lacks one.) The handler returns 1.

### Action type 32: a gate's collapse (read 2026-10-02)

World action dispatcher `0x00518AD0` sends type 32 (index 31, jump entry 15) to `0x005196BB`. It
reads the one-based tile from its dword at `+4` (low word x, high word y), looks it up, and, when
the tile's room word is set, calls the ruin `0x004E9130(room, 1)`; it returns 1 either way. The
ruin acts on room types 5 (Dungeon Heart), 18 (Final), 20 (2x2, which first destroys the room's
objects) and 23 (3x1) only: it sets `room+0x9A` bit 0 and walks the room's slab chain redrawing
each tile (`0x004522A0`: minimap colour, tile notification 3, neighbour codes through `0x00450470`;
`0x004EDC10`: the room tile's construction piece, whose gate selectors 11 and 13 do not read the
ruin). The callees read so far write only the minimap word and the cell byte `+0xC` (on a 3×3
by `0x00450470`); four piece builders and the posted tile event's consumers are unread. The heart builder `0x004DB700` is a third
caller, for a heart loaded at zero health.
The ruin opens the claim test's second arm (`0x00454040`): a non-Attackable gate converts.

**CONFIRMED (owner, 2026-10-02):** a collapsed gate stays where it is and becomes claimable; an
embedded gate cannot otherwise be destroyed. Both agree with the read: the shipped gate terrains
are not Attackable.

**Shipped data (STRONGLY INFERRED):** 67 type-32 records on 17 levels name 65 tiles: 61 on 2x2 gates,
3 on 3x1 gates, and Level 7's (35,41), a Reinforced Wall, where the arm does nothing (a
prediction). Every shipped party raised on a gate (35 levels) already stands where the step-off
would put it, so the step-off moves no shipped spawn.

### What this settles and what it opens

Q254 is answered above. Q257: the runtime record keeps only an 8-byte header of
the 43-byte file header and the handler reads the trigger id alone, so
`Unknown_0023`/`Unknown_0027` are not consumed at spawn. Q258 is answered. Left
UNKNOWN: creature `+0x38` (the creature dumper does not print the thing header, and nothing
else names it, 2026-10-02); the player word at `[world+0x84]+0x224E` the step-off's `GoodJob` names;
where `PositionInParty` and `MyLeadersId` are read
(`travel-states.md` §2.3 has one reader).

### Built (2026-09-24, ADR-0197)

**Snapdragon startup (2026-10-10).** STRONGLY INFERRED shipped data: Level8 action 65492
raises party 5 at action point 1, the northern gate (33,4). Its six slots are the
Lord level 5, Dwarf 2, Guard 5, Giant 3, Dwarf 4 and Dwarf 4. A fresh decompile of
`0x00519F90` confirms that occupied slots are created and assigned their authored
levels. The owner's original-game screenshot shows this entourage in the gate room.
Our diagnostic raises it on tick 1 and retains all six nearby through tick 1000.
Unity previously supplied no trigger tree: every party remained unspawned through
tick 1000. `CampaignSimulationFactory` now supplies the level root, player roots
and party templates to the existing executor; the adapter uses that tested path.

`HeroPartyRules.Spawn` follows the list above; `CreatureLevelRules.LevelUp` is step 7's
arithmetic. Members stand on the point's tile corner, as DK2's (ADR-0490; CONFIRMED, and DK2's Level 4
capture shows a party at exactly (15.00, 29.00)); a 3x1 gate's step-off takes a tile centre.
The arrival lifecycle is built (ADR-0622); the existing created callback fires event 3.
King notifications are built by `HeroPartyRules.AnnounceKing` (Q1754). Effects
remain omitted (Q1711). The spawn tile's doors and
traps are zeroed by the spawn itself (Q1708, hash/save678), before the subtree arms and
any member is made; the ordinary door and trap updates remove them. The step-off and action 32 are built (ADR-0320); not
built: the Tile gate's walk (no shipped map has one), the 2x2 ruin's object destruction (no
object is placed on a gate) and action 32 on a heart. The fields the spawn writes are hashed on the
creature under the dumper's names, and `SpawnCount` on the party.
