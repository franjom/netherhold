---
systems: [heroes, campaign-triggers, keeper-spells]
---
# Level 2: the middle Dwarves dig into the dungeon when Thunderbolt is researched

2026-12-07. Shipped data (`kwd triggers level2Triggers.kld`, `kwd things level2`, `Creatures.kwd`, `KeeperSpells.kwd`),
`DKII.EXE` (Ghidra 12.1.4), two DK2 runs and ours' replay of the first at hash 574:

- run A, the `l2live2` packet run: `F:/DK2Evidence/captures/native/native-dk2runs--unknown-date--001/payload/level2-live2/seed01/level2.dk2cap`
  (turns 1-3657, with `creature-map.csv` and `tiles.csv`);
- run B, the owner's live play of 2026-12-07: `F:/DK2Evidence/studies/l2-owner-20261207-2040-live--2026-12-07--001/level.dk2cap`;
- ours: `F:/DK2Evidence/studies/packet-replay-hash574--2026-12-04--001/payload/level2` (`replay.csv`, `ours-creatures.csv`).

Party 1's own release is [level2-party-release.md](level2-party-release.md).

## 1. The script

- **Who.** Four Dwarves are placed in the middle at (14,22), (9,19), (13,20) and (10,16) with objective 23
  (SendToActionPoint) to action points 13-16, each a one-tile point whose `next` is itself (wait 5): they pace in place.
  Their creature roots are triggers 55, 26, 52 and 28. Each root is `flag 1 == 1` → action 15 (objective 19, KillPlayer,
  player 3). Their sibling chains (55 → 139 → 141 → 101, and alike) also hold `attacked` (type 6) → flag 20 = 1, and
  `flag 20 == 1` → objective 18 (KillCreatures). STRONGLY INFERRED (shipped data).
- **What sets flag 1.** Its only setter is action 65403 under trigger 138 (`timer 12 >= 0`), a child of trigger 2 in
  player 3's tree: condition type 29 with `TargetId` 6, whose first child is action 8 on timer 12. Timer 12 has no other
  writer. Keeper spell 6 is Thunderbolt (`KeeperSpells.kwd`, id byte at `+0xEE`). So **flag 1 is set in the turn
  Thunderbolt becomes available to the keeper**: action 8 stamps timer 12 with the turn and 138 then reads elapsed turns
  `>= 0`. No script action grants spell 6, so research is the only route found. STRONGLY INFERRED.
- **Other readers.** Triggers 134 and 135 (type 29, `TargetId` 6) each gate a camera-idle child. Trigger 225 reads flag 1
  for a type-34 action, a no-op in a player tree ([trigger-walkers.md](trigger-walkers.md)). Triggers 18-21 read flag 1
  for objective 19 but no thing or record links to them.
- **Type 29** is the player arm `0x004C83C8` of `0x004C7B20`: a named id is looked up by `0x004BAFA0` and must be
  exactly 3 (available); 0 asks whether any spell is at 3. A researchable spell (2) does not count. STRONGLY INFERRED
  ([004BAFA0](functions/004BAFA0.md)).
- **Party 0.** Trigger 86 (`flag 10 == 4`) → camera idle (type 72) → speech 20 and action 14, party 0 at action point 2
  (the Hero Gate, (12..14,7)). Flag 10's only setter is trigger 182, party 1's root: type 64, party 1, `>= 4`, that is
  all four of party 1 no longer active ([trigger-dispatch-tables.md](trigger-dispatch-tables.md), "Type 64"). Party 0 is a
  Lord of the Land (creature 29, objective 19, trigger 16) and five Dwarves (three objective 22 Wait, two 19). It is the
  reinforcement after party 1 is beaten, not the dig-in. STRONGLY INFERRED.
- **Flags no record reads.** Triggers 73, 78 and 80 (type 41: the point's rectangle's tile count, literal `==`, against
  `0x004B07E0`'s count of player 3's tiles, [trigger-semantics.md](trigger-semantics.md), "The area context") set flags
  6, 7 and 8; trigger 82 (type 42) sets flag 9. Nothing in the script reads flags 6-9.

## 2. How they dig

- **Outcome, CONFIRMED (runs A and B).** After flag 1 the four go through state 1 and 90 (the job re-pick) into state
  186, the hero worker's tunnel ([tunnelling.md](tunnelling.md)).
- **Mechanism, HYPOTHESIS.** Objective 19 is `0x00462490`: it routes to a random point of the Heart room with option 1
  ([00462490](functions/00462490.md)). Run A's turn-1 `tiles.csv` shows the middle pocket closed by Rock and
  Impenetrable rock, so the route should fail, and `0x00471890`'s failure path sends a hero worker into 186. The route
  failure itself is not read here (Q762). The Dwarf is a worker: its first flag dword (`+0xEFC` of its `Creatures.kwd`
  record, loaded to runtime `+0x686`) is `0xE2098917`, bit 0 set; Knight, Wizard, Giant and Lord of the Land have it
  clear. Each placed Dwarf tunnels for itself (none is in a party).

## 3. DK2's runs (captures, CONFIRMED)

Capture frame ticks, as in [level2-party-release.md](level2-party-release.md). A timer stamp is the game turn that ran,
one less than the frame that shows it: run A's frame 1776 holds timer 12 = 1775 and flag 1 together, so the stamp and the
flag are one turn.

| run A | run B | what |
|---|---|---|
| 1776 (stamp 1775) | 1831 (stamp 1830) | timer 12 stamped and flag 1 set (Thunderbolt available) |
| 1777-1778 | — | Dwarves 444-447 leave their pacing (states 1, then 90) |
| 1779 | 1834 | state 186; run A from (10,16), (16,20), (8,19), (14,22) |
| 1791-1822 | — | each re-enters 186 at a new face while digging south |
| 1825 | 1894 | flag 20 = 1 (one attacked) |
| 1827-1888 | — | on the dug tiles (14,24..26) and at the keeper's claimed tiles (13..15,27..28): 447 from 1827, 445 1838, 444 1857, 446 1888 |
| 1876-1949 | — | dying (216, then 217): 447 at 1876, 445 1902, 444 1914, 446 1944 |

Neither owner breached first: run A's party 1 patrols until flag 2 at 3111, run B's until 2509. Party 0 spawns with flag
10 = 4 at 3200 (A) and 2637 (B). The placed Dwarves at (25..28,17..19) wait (176) until flag 2.

## 4. Ours

- **Built.** Type 29 (`TriggerExecutor.SpellAvailable`), action 8, the timer test, action 15, job 19's heart walk with
  the tunnel option (`HeroJobRules.ToTheHeart`) and state 186 (`TunnelRules`). Ours' replay of run A's packet stamps
  timer 12 and sets flag 1 at 1750 (iteration 00: 1700) and has all four in 186 at 1753 (1703): the same three turns
  from stamp to 186 as DK2's stamp 1775 to frame 1779 (same base: 1775 to 1778); only the research turn differs (Q915).
- **The campaign bot run** (scratch, not kept): `scenarios/campaign-player/level2/level2-seed1.yaml`,
  `--campaign-player 3`, no playbook, hash 584, won at 3696. The four were attacked first (KillCreatures at 1865) and
  Thunderbolt completed at 3686, in the finale. Party 1's leader tunnelled at 3006 after the 2920 breach. In ours,
  without Thunderbolt and before the keeper reaches them, the middle Dwarves do not dig; both DK2 runs seen show the dig
  only after Thunderbolt.

## 5. What a recording would settle

Q915 needs DK2's Thunderbolt research turn beside a known research input. A `play-record` run of Level 2
(`tools/oracle/play-record.md`) that builds the Library, researches only toward Thunderbolt, never breaches (12,15) or
(13,15), and never enters the middle area, run to Thunderbolt plus 300 turns, with the research progress and the four
Dwarves' states logged, gives the turn and the dig to compare with ours' replay of the same packet.
