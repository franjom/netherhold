---
systems: [rooms]
---
# The research tree

Milestone M6. What a keeper's banked research points buy. The accrual that banks them is
[library-and-research.md](library-and-research.md).

**Implementation:** `DK2.Simulation.ResearchTreeRules`, advanced from the research
credit in `Systems.CreatureJobSystem` and chosen each turn by `Systems.ResearchSystem`;
Create Imp's level in `ImpCreationRules.FromShot`, from the shot's death event (ADR-0247, ADR-0635).
**Tests:** `ResearchTreeTests` (`DK2.Simulation.Tests`) and
`ResearchTreeOnRealDataTests` (`DK2.Behavior.Tests`).
**Questions:** Q447.

Read from DKII.EXE on **2026-09-28**, after the owner reported from play that
spells must be researched before they can be cast, that research then upgrades
them, and that an upgraded Create Imp makes level-4 imps. The binary agrees on
all three points and adds the parts play cannot show. Every claim in this document
is **STRONGLY INFERRED** from the instructions unless it says otherwise.

## 1. The list: Variables id 17

The Variables dispatcher (`0x0051AA90` fills a `{id, handler}` table at
`0x006A5CD0`) sends id 1 to the creature pool, id 2 to availability and **id 17
to `0x0051DB00`**. That handler appends the record's three payload words
`{kind, typeId, cost}` to a per-level list at world `+0x72EC`. Id 17 was one of
the unnamed ids in [kwd-variables.md](kwd-variables.md). The list is sized at
level start (`0x00506D60`) to one slot per room, door, trap and spell type, and
its count starts at zero. Entries are addressed **1-based**, and index 0 means no
target.

The shipped data has **29 entries, all in `GlobalVariables.kwd`, and every one
costs 1000**. None of the 66 level Variables files carries an id-17 record
(counted 2026-09-28), so every level researches the same list in the same order:

| Order | Kind | What | Type ids, in list order |
|---|---|---|---|
| 1–12 | 4 | keeper spells | 4, 6, 2, 10, 1, 3, 8, 7, 5, 13, 9, 11 |
| 13–18 | 2 | doors | 1, 3, 6, 2, 4, 5 |
| 19–29 | 3 | traps | 3, 1, 11, 8, 7, 4, 10, 2, 9, 6, 5 |

Spell 4 is Create Imp, 6 Thunderbolt, 2 Possession and 10 Heal. No shipped entry
has kind 1 (room), so **rooms are never researched**. A level unlocks them
directly. Spell 12 has no record and 14 (OneShotReaper) is not on the list.

**Research kinds are not availability kinds.** The list uses 1 room, 2 door, 3
trap, 4 spell, which are the four player tables (`RoomInfo +0x56`, `DoorInfo
+0x5E`, `TrapInfo +0x66`, spells `+0x6E`). The Variables availability records
use 1 room, 3 trap, 4 door, 5 spell (kwd-variables.md).

**The spell records' own research times are not what research costs.**
KeeperSpells.kwd carries a research time at `0xD8` (500 for every spell but
OneShotReaper's 1000) and a bonus research time at `0x111` (1500). The loader
`0x004F7CE0` converts both to ticks at runtime `+0x5E` and `+0x60`. No reader
was found for either in a spell context. Research completes against the list's
1000 instead (§3). A scan proves nothing outside its range: this one covered
the functions that fetch a spell through the world's `+0x110` getter.

## 2. Choosing the target: `0x004C3000`

Two passes over the list, in list order:

1. The first entry whose item is **RESEARCHABLE (2)** in the keeper's table for
   its kind.
2. Failing that, the first **spell** entry that is AVAILABLE (3), **not yet
   upgraded**, and whose spell record has a **bonus shot** (runtime `+0x4B`, file
   `0x113`, non-zero). This is the upgrade phase. Doors and traps are never
   upgraded by research.

If neither pass finds one, the target becomes 0, and the keeper is sent message
**0x18** when a target had been set before. The chooser runs:

- from the per-turn player update (`0x004BB2A0`, at `0x004BB62C`) **whenever the
  target is 0**, so an item that becomes researchable later (a lost book, a
  trigger) is picked up on the next update;
- from the adder, when the current target stops qualifying (below);
- from the adder, after a completion.

Summon Horny (5) and OneShotReaper (14) have no bonus shot, so they are never
upgraded. That matches the owner's report that Summon Horny cannot be upgraded.
Every other shipped spell can be.

## 3. Paying for it: the adder `0x004C2DC0`, after the credit

The credit to `player+0x20F` (§1) always comes first. Then:

1. If the target is 0, stop. Points keep banking; the per-turn update will choose.
2. If the target no longer qualifies (`0x004C30F0`: its item is not state 2), keep
   it only when it is a spell that is AVAILABLE, not upgraded and has a bonus shot
   (an upgrade target). Otherwise choose again.
3. If the points reach the entry's cost (`0x00507040`: `cost <= points`), pick a
   Library (§4). If one takes the result, add 1 to `player+0x17B`, **reset the
   points to 0** and choose the next target. If none takes it, nothing is spent,
   and the next credit tries again.

Progress for the interface is `points × 100 / cost`, capped at 100 (`0x00507060`).

## 4. Delivering it: a book on a Library shelf

`0x004C6CF0` (called from `0x004C2FB0` with type 6 and the Spell Book definition's byte `+0x114`
as units, read at `0x004C2F9E`) walks the keeper's room list (`table[player+0x36]`, next at `+8`)
twice. Pass 1 counts each room of type **6 (Library)** for which `0x004E5480(units)` accepts the
book (`0x004C6D19`) and whose place-holder list head `room+0x0A` is non-zero (`0x004C6D22`): a
Library nobody holds a place in is not counted. It then takes a **random one** (`0x005558D0`
draws `random(count)`, line `0x462` at `0x004C6D55`; no draw and 0 returned when the count is 0).
Pass 2 re-tests each room the same way (`0x004C6D7C`, `0x004C6D85`) up to the drawn one
(`0x004C6D8E`) and hands it the result (`0x004E0870`, this = the room):

- **No storage position** (`0x004E1AC0`, §7) means refused. After a timer, and
  only if the keeper has no other room that could take it, message **0x19** is
  sent.
- **An upgrade** (the item is a spell already AVAILABLE and not upgraded) sets
  the spell's `Upgraded` flag (`0x004BB070`) and sends message **0x17**. **No
  book is made.** The room, door and trap grants (`0x004E0D70`, `0x004E0BE0`,
  `0x004E0A50`) have the same upgrade branch for their own tables, but the chooser
  never makes a door or trap an upgrade target and no room is on the list.
- **Otherwise a book is made**: object type **4** (the Spell Book, objects.md),
  created for the neutral player at the storage position, with its union set to
  `+0x14A` = the research kind and `+0x14E` = the type id. The room then takes it
  (`0x004E12A0`): the book becomes the room owner's, and the keeper's table sets
  that item **AVAILABLE (3)**. A spell also sends message **0x16**.

**The room test `0x004E5480` and the draw order.** Its Library arm runs the shelf search
(`0x004E54B6`, one draw) and refuses when there is none; any room then needs
`+0x6F + units <= +0x67` (signed, `0x004E54E3`), `+0x6F` being the units of the objects linked into
the room (`Room_AddObject` `0x004E5FF0` adds the definition's byte `+0x114` to `+0x6B` and `+0x6F`,
`0x004E6130` takes it off); type `0xA` tests crate space instead. Native's draws at Level 5
seed 1 tick 2145, one Library: `Library.cpp:1068` (pass 1's shelf search), `PlayerRooms.cpp:1122`
(the chooser's `random(count)`), `Library.cpp:1068` (pass 2), `Library.cpp:1068` (`0x004E0870`'s own
search, `0x004E088C`), `ResearchState.cpp:421` ([60's cheer](room-return-states.md#2-60-and-61-the-research-cheer--strongly-inferred)).

**Ours (hash 600).** `ResearchTreeRules.Takes` searches for a shelf, checks registered stored-object
units against total capacity, then checks `HeldPlace.In(library)`. The `research_no_shelf` event
fires when no Library takes the result (ADR-0803). `Shelve` registers books and `Unshelved` releases
their membership. `StoredMembershipCapacityBlocksLibraryChoiceUntilUnlinked` covers the production
capacity gate. Native independent counters, preplaced-book admission and split/merge re-registration
remain unrepresented; loose floor books are not automatically stored members. Native admission
evidence is in [004E12A0](functions/004E12A0.md). The chooser's other caller `0x004C3CA4` in
`0x004C3B50` remains unread ([state-category-hooks.md](state-category-hooks.md)).

**The book on the shelf is the availability.** When a book leaves the keeper's
possession (`0x004E1590`), the game looks for another book of the same kind and
type among the keeper's objects. If there is none, the item goes back to
**RESEARCHABLE (2)**, and the chooser will research it again. This is the
mechanism behind the manual's *"researched spells are lost with the Library"*.
`Upgraded` is not touched when a book is lost, so a re-researched spell comes
back already upgraded. That consequence is read from the code, not observed.
The callers of `0x004E1590` are the Library's freed, owner-changed and after-tiles methods (`0x004E17E0`,
`0x004E1830`, `0x004E10D0`) and the stealing-booty state 162 (`0x00482880`, which calls it for any object whose definition has the book flag `0x8`, then lifts the object; [record](functions/00482880.md)). The routine also writes the object's `+0x99`, `+0x95`, `+0x97`, calls process state `0x35` for a type-4 object and resets a Special's `+0x48`, `+0x4C`, `+0x58`, `+0x5C` ([record](functions/004E1590.md)); ours does none of those. Ours calls it
for the objects on a Library tile that leaves the room (`ResearchTreeRules.ReleaseShelvedOn`);
the other callers and the re-shelving of the surviving tiles' objects (`0x004E1890`) are not built.

## 5. What an upgrade changes

The keeper's spell table is **17 bytes** per entry, not 9: `TypeId@0`,
`Availability@1`, `TimeLastCast@5`, a second cast time `@9`, and **`Upgraded@0xD`**.
The room, door and trap tables are 9 bytes. The cast stamps `@5` and `@9` with the
current tick. [player-object.md](player-object.md) reached the same layout
independently the same day, from the lookup, the cooldown reader and the cast
writer. This reading adds the flag's own reader `0x004BB0D0` and writer
`0x004BB070`.

The position and creature casts (`0x004BBD30`, `0x004BBF90`) read `Upgraded` and,
when it is set, fire the **bonus shot with the bonus data** instead of the normal
ones. The object cast's constructor mismatch is in [004BC290](functions/004BC290.md).
The fields are:

| Runtime | File | Field |
|---|---|---|
| `+0x42` / `+0x43` / `+0x47` | `0xF0` / `0xD0` / `0xD4` | shot type, data 1, data 2 |
| `+0x4B` / `+0x4C` / `+0x50` | `0x113` / `0x114` / `0x118` | bonus shot type, data 1, data 2 |
| `+0x58` | `0x11C` | mana cost |
| `+0x5C` | `0xE2` | mana upkeep per second |
| `+0x75` | `0xEE` | keeper spell id |

The runtime record is 122 bytes (`0x7A`), stored at world `+0x1604` and filled by
`0x004F7CE0` from the file record (the source sits at file offset + 0x78).

**Create Imp** fires shot 2 with data `(1, 1)`, or upgraded shot 60 with data
`(1, 4)`. Data 1 is the creature type (1, the Imp) and data 2 its level, so the
**upgraded imp is level 4**, as the owner saw. The level comes from the record's
bonus data, not from a constant in the code. Data 1 is the one that the cost
formula reads as the creature type. Shot 60's process ([0x004AFE50](functions/004AFE50.md))
levels the creature up until it reaches data 2, so data 2 is the level; shot 2's process
makes data 2 creatures and never levels them.

**Free imps are upgraded too.** The per-turn free imp ([imps-and-mana.md](imps-and-mana.md)) calls
the same `0x004BBD30` with spell 4 and a free argument, which skips the mana
charge and the cast check. The upgrade branch comes after both, so once Create
Imp is upgraded, free imps arrive at level 4. This consequence is not observed.

Other upgrade effects live in code, spell by spell. Mana upkeep for Possession
(2) and Call To Arms (3) is scaled by `UpgradedPossessionCostPercentage` and
`UpgradedCallToArmsCostPercentage` (70) when upgraded (`0x004C10E0`,
`0x004C17A0`). The interface shows an upgraded icon (`0x00412FC0`, +0x1B) and a
grade in the tooltip (`0x0042EA70`). The flag's reader `0x004BB0D0` has no other callers than these and research
(xrefs, 2026-10-04); the casts read the byte inline. Each spell's upgraded form is listed in
[keeper-spell-casting.md](keeper-spell-casting.md) §5.

## 6. What the cast check does not check

The paid-cast check `0x004BB8A0` tests mana, the recharge window (`TimeLastCast`
against the record's recharge at `+0x3E`), and two special cases:

- **Summon Horny (5) is refused while the keeper owns a creature with flag
  `0x4000`**, that is, while a Horny is already out.
- **OneShotReaper (14)** is refused once `player+0x76` bit `0x1000` is set, which
  its cast sets.

It then asks two position validators (`0x005176B0`, `0x00517730`), which were
not read. **It does not test availability.** Casting an unresearched spell is
prevented by the interface, which shows only available spells, and by the
computer keeper, which checks for state 3 itself. How many times Horny may be
summoned per campaign is **Q447**.

## 7. Where availability comes from: rows accumulate (2026-09-29)

The Variables availability handler (`0x0051CA60`) writes each record into the
player tables as it is read, into every player's for a player-0 record, and
nothing clears the tables between the global file and the level's. So a level's
rows follow `GlobalVariables.kwd`'s rather than replacing them, the last write to
a kind and type winning. Level 2 lists neither Create Imp nor Thunderbolt, keeps
the global RESEARCHABLE for both, and its Warlocks research them in list order,
Create Imp first (owner, 2026-09-29; our replay completes them at 1426 and 2026).
Ours: `GlobalVariables.AvailabilitiesOf`, ADR-0281.
