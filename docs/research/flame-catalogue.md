---
systems: [tooling-process, combat, creatures, rooms, computer-keeper, campaign-triggers]
---
# What the Flame project changed in Dungeon Keeper 2

A catalogue of every change the Flame project made to DK2 v1.70, for the owner and for whoever later fixes a bug of
ours. It describes; it recommends nothing, and nothing here is built.

- [flame-catalogue-bugs.md](flame-catalogue-bugs.md): the 20 DK2 bugs and gameplay changes, one block each.
- [flame-catalogue-improvements.md](flame-catalogue-improvements.md): the other 59 changes, one table row each.
- [flame-catalogue-open-issues.md](flame-catalogue-open-issues.md): DK2 bugs reported to Flame that it has not fixed.

## Source and limits

Flame was read at commit `033726e` (2026-11-08): all 98 commits, the patch switches, the settings, the ten releases with
their notes, and the issues as of 2027-01-01. Flame is unlicensed: behaviour is told in our own words, its names are
cited as Flame's, and none may enter `src/`, `tests/` or the Godot project (ADR-0080). Neither Flame nor DK2 was run.

## How to read an entry

- **State in Flame:** whether a player gets the change without touching a setting. "Release only, no source" means the
  release notes of v261102-test2 name it but the public source does not hold it.
- **Our defect:** the number in our DK2 defect list. "Exact" is the same fault; "related" is a neighbour.
- **Our remake:** same as DK2, without the bug, differs in another way, not built, does not apply, or not checked.
- **Evidence:** "read in DKII.EXE" means the instructions show the cause; "in part" means that the cause or first step was
  read, but a consequence Flame names was not. "Read in shipped data" compares Flame with the v1.70 level files. Both
  are STRONGLY INFERRED. "Flame says" is unchecked. Nothing is CONFIRMED, as nothing was seen in a running game.

## Counts

79 entries, 9 of them release only (FL-013, FL-014, FL-015, FL-020, FL-021, FL-047, FL-063, FL-064, FL-071).

| Type | Count |
|---|---|
| DK2 bug | 15 |
| gameplay change | 5 |
| stability/compatibility | 18 |
| multiplayer/network | 8 |
| improvement | 17 |
| new feature | 8 |
| developer tool | 8 |

| Evidence | Count |
|---|---|
| read in DKII.EXE | 8 |
| read in DKII.EXE in part | 5 |
| read in shipped data | 4 |
| Flame says | 62 |

| Our remake | Count |
|---|---|
| same as DK2 | 12 |
| without the bug | 3 |
| differs in another way | 5 |
| not built | 11 |
| does not apply | 21 |
| not checked | 27 |

Same fault as one of ours: FL-001, FL-002, FL-003, FL-005, FL-007. Related to one of ours: FL-004, FL-006, FL-008, FL-013, FL-022.

## Where Flame looks wrong

- **Value 0 not saved.** Commit `0ea2e24` and the v250901 notes call this a DK2 bug. DK2's own routine at `0x00562670` tests
  the address of the value, not the value (`0x00562670`-`0x00562676`), so it does save 0. The fault was Flame's.
- **Create Portal Gem.** The v261102-test2 notes say the object and player numbers were restored from v1.3 maps, on levels
  15a, 18, 19 and 20. The shipped v1.70 maps already hold those numbers in all five actions (object 28, player 1). The
  repair is to Flame's `Quuz_LevelFixes` pack, not to DK2.
- **Lord of the Land.** The same notes change "when dying" to "when killed" on levels 1, 2, 3, 4, 6b and 16. The shipped maps
  1, 6b and 16 have no "when dying" condition at all, so there the fault came with the same pack (issue 122). Maps 2, 3
  and 4 do have some; whether one belongs to the Lord was not settled.
- **Backstab.** One direction still counts wrongly after the fix (FL-001).
- **Computer keeper's defence.** Issue 104 reports weak creatures thrown into lost fights after the fix (FL-003).

## Left out: Flame repairing itself

26 commits, whole or in part, only repair Flame's own faults. The two level repairs above are left out for the same
reason. The remaining commits without an entry are rewrites of DK2 code, tidying, or readme changes.

| Commits | What was repaired |
|---|---|
| `001d630`, `9dd7c13`, `5ead07c`, `def5720` | faults from rebuilding the program file |
| `f00dd4e`, `913643b` (part), `b863b5f` (part), `4db43ae`, `37c20a2` | mistakes in rewritten DK2 functions, one of them silent buttons |
| `7cacd7f`, `c1ce22c` | second and third repair of its own drop change (FL-011) |
| `9f791f0` (part) | freeze when a Dungeon Heart is destroyed |
| `7fd391d`, `01daeac`, `fca6af9`, `685f418` (part), `0ae6d61`, `0ea2e24` | its settings file, among them the value 0 not being saved |
| `7a6e690` | freeze on exit from its one-core option |
| `c3d4ed1` | every skirmish limited to one minute |
| `9a2f3a4` | a build switch read wrongly in its own extra creature data |
| `b90a380` (part) | black button text |
| `fe06d32` | crash after skipping the scene at a level's end |
| `052d4d2`, `b97eb48`, `e8241b4` | builds that failed |

## Not covered

- The entries marked "Flame says" were not looked for in DKII.EXE, which includes every stability and network entry.
- The release packs were not downloaded. `LevelFixes` was compared through the older copy in Flame's history; the
  numbers for `Quuz_LevelFixes` are from the notes, and the sound and texture packs were not compared.
- v261102-test2 is a test build whose source is not public, so its changes are known only from the notes.
- Flame says v1.5.1 behaves differently in FL-003; only v1.70 was looked at.
- Discord links in the commits and issues were not opened.
