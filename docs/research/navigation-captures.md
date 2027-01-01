---
systems: [navigation, tooling-process]
---
# Measuring the router against DK2's own route log

DK2 logs every routing decision it makes, behind a global nothing writes
(`[0x006EC9E8]`, `navigation-mesh-and-search.md` §5). Set to 1 in a running
game it writes `nav.log` beside the exe, and every request the original made can
then be replayed through our router. This note is the log of those captures and
what each one settled; the algorithms they test are
`navigation-mesh-and-search.md`, and `navigation-and-steering.md` owns the
funnel and the mover.

Original version: DK2 v1.70 (GOG)

## The instrument

Two levels were captured with nobody at the controls.
`reverse-engineering/dk2live.py positions` holds the recipe: it pokes the gate, reads the
entity table and the navigation cache, and dumps DK2's own triangle and point
tables. Both its outputs and `nav.log` are game-derived and stay out of the
repository. The log's line grammar — ` Path`, ` retC`, ` route=`, ` way=`,
` DOUBLE PATH`, ` Area` — is `navigation-mesh-and-search.md` §1.

**Level 7, 2026-09-17, seven minutes.** Its keeper Gormagon is scripted to fall
within seconds (owner), so this watched the player's imps and the heroes.
Replayed on DK2's own dumped cache — each byte change applied when the log's
single-tile ` Area` line for that tile passes, the probe's tick and the log's
frame counter drifting by up to fifteen ticks — **21,288 of 21,298 agree,
99.95 %** (with the endpoint rule of `navigation-mesh-and-search.md` §2.3; 93 corner targets disagreed without it);
waypoint counts match in 4,923 of 4,941 probes. The ten left are one portal-hole
target, three lava targets and six lava crossings the requesting creature's own
flags allowed; the cache also answered Q352 (structure-blocks.md §5.4). Steps per
tick match the loader rule: the imps' 1888 against 1884–1887.

**Level 10, 2026-09-18, a keeper playing.** Twelve minutes, 87,619 requests
logged, 86,140 with a tick, 1,883 byte changes, 107 creatures. **Most of them are
heroes.** The probe's owner offset was wrong here and read past the end of its
header, so this capture recorded owner 0 for everything; a later one with the
offset fixed to `word[thing+0x28]` counted **74 creatures of player 1 against 15
of Asmodeus's, 14 of the owner's and 4 neutral**. Replayed with nine movers
(owners 1, 3 and 4, respecting doors, with and without lava, or attacking),
**every request but three is explained by one of them**, and the hero profile
explains the most of any single one — 53,479 agreements against 52,934 for
Asmodeus and 52,553 for the owner, which is the ownership showing up
independently in the routing; the three enter a portal hole, the
leaving word's bit 2. The probe also dumped DK2's triangle and point tables
(§2.1): at tick 7 its point set is **exactly ours** once the base rectangle and
the byte-0 skip are built, 1,417 for 1,417, and 2,765 triangles inside the map
against our 2,765, **2,612 identical**. Of the 153 that differ 124 are in rock,
which neither coarsening walks; the rest are quads whose two diagonals tie,
settled by insertion order. Measured against
the hero profile, corridor lengths are **exact in 18,273 of 20,926** and the
waypoint count differs in **one** (Q357). Nor does our
whole-map build drift where DK2 patches the mesh a tile at a time: across the
probe's 353 dumps its triangles stay 92-94 % ours, 88 % at the worst. No creature
stepped between two solid tiles in 216,882 steps (Q28).

**What was left was never a door's state — it was the mover's option word
(Q357).** The replay scored every request against a profile that respects doors,
and `0x004D0F60`'s option table says most of this traffic does not: imps en
route, attacking and patrol offsets push `MoveOptions.Plain`, no door rule at
all (steering-behaviours.md §7.6), and **65,583 of the session's 98,313
navigation calls are the imp pass**. Clearing that one bit takes the waypoint
disagreements from **24 to 2**; the respecting profile explains one of those, so
**1 request of 20,926** is left that no profile reproduces. The corridor
outliers where we walked the long way round a door — route differences of 16 to
34 triangles — disappear outright, and corridor agreement is 87.3 %.

The earlier reading of the same residual — that **one door tile** was in the
wrong state, which reproduced DK2's `route=` and `way=` 23 times in 23 — does
not reproduce and is **withdrawn**. Re-run under the change placement it was
measured with, a single door toggle reproduces both numbers in **1 of 22**
requests; under the current placement, 3 of 24. The test discriminates: of
**3,254** control perturbations — the same block applied to a floor tile beside
the route instead of to a door — **none** reproduced both numbers, and the 51
door toggles reach only 2 to 4 distinct outcomes per request. That paragraph
also miscounted: the 1,980 single-tile rebuilds fall on **51** tiles that ever
carried a door byte, not 23. 23 was the number of requests.

It is **not** that the 8 Hz probe missed flips, which is what the 126-change gap
between rebuilds and recorded changes looked like. Sampling the cache from its
own thread instead, about 25 times faster, moved that gap by nothing: on one
replayed session, tile for tile, 8 Hz recorded 109, 96, 92 and 93 changes on the
four busiest doors where the thread recorded 109, 96, 92 and 93. **About a third
of DK2's single-tile rebuilds therefore write the byte the tile already
carried**, and the probe was seeing every change all along (CONFIRMED by
capture; which writers do it is unread). Nor is it **when** we apply a change. Placing each one at
the last rebuild of its own tile at or before the sample that saw it, rather
than at the first rebuild left unmatched, moved **corridor agreement from 84.3 %
to 87.2 %** — worth keeping on its own — and left the waypoint residual at 22.
Nor is it the capture's resolution: the same replay against a capture whose
changes are timestamped to **15 ms instead of 125** leaves 22 as well. All three
were eliminated before the cause turned out to be on our side of the comparison
and not in the capture at all (Q351, Q357).

## DK2 records and replays a session itself (Q356)

The shipped exe carries a **packet recorder**, parsed at `0x005A65D5`-`0x005A668F`:
`-PSAVE <name>` writes `PacketRecord\<name>.sav`, `-PLOAD <name> <n>` plays one
back, and `-PNUMBER`, `-PQUIT` and `-PMESH` sit beside them. **`-LEVEL` must be
given on both**: the record's header names its level but the loader does not act
on it, and without it the game feeds the packets to the front end — itself a
7x14 level — and desyncs on turn 1. The second `-PLOAD` argument is **0**, which
is what the game's own config path passes (`0x004016E8`).

A record is a level name, twelve header dwords, then one record per game turn.
Playback compares the stored seed and checksum against the live ones every turn
(`0x005268FD`) and logs `Gone Out Of Sync (Seed|Checksum) GT %d [%08X:%08X]` on a
mismatch. A turn is:

| field | bytes | what it is |
|---|---|---|
| counter | 4 | the game turn, from 1 |
| seed | 4 | the turn's RNG seed, compared on playback |
| checksum | 4 | its state checksum, likewise |
| header | 4 | `01 01 00 00` on every turn of this session |
| commands | 18 each | **none on 2,588 of 2,925 turns** |
| camera | 13 | x, y in 1/4096 tile, then `0x0FFF` and a flag |

The camera trailer is what makes most turns identical: it pans around the
player's own heart, starting exactly on its centre at (28.5, 85.5). A command is
`startTile`, `endTile` (each a dword of x in the low word and y in the high),
a dword that is usually zero, an **action id**, and a word that was 3 throughout.

**Action 40 is tag-for-digging and 41 is untag** — 118 and 11 of the session's
~360 commands, single tiles while the player drags and a rectangle like
(24,82)-(24,85) when they release, which is `TagTilesCommand`'s shape exactly.
(That command's shape was guessed from the `GameAction` / `GameActionArray` pair
in **Flame's** disassembly, not DK2's — neither name is anywhere in either exe,
so treat them as Flame's and not as evidence, ADR-0080. The recorded stream is
the evidence.) The other ids seen — 47, 49, 50, 54, 55, 57, 59, 61, 62, 88, 92
and 114 — do not read as tile rectangles. DKII.EXE names none of them: its 161
RTTI class names hold no `GameAction`, and the only switch wide enough to be the
dispatcher (240 arms at `0x0051D740`) turns out to set a global per id, three
instructions an arm — a variable table, not an action one.

**Two recordings of known actions in a known order name the rest.** The owner
performed a numbered list on Level 10 (2026-09-18: 321 turns, then a 16-minute
run of 3,757 turns and 479 commands). Tag and untag went first as a calibration
and came back as 40 and 41 on the same tile, so the stream is aligned and the
rest reads off in order.

| id | what it is | its arguments |
|---|---|---|
| 40 / 41 | tag / untag for digging | a tile rectangle |
| 47 | build a room | room type, then the drag rectangle |
| 49 | sell | a tile rectangle |
| 50 | place a door | tile, then the door type |
| 52 | place a trap | tile, then the trap type |
| 54 | cast a spell at a place | spell id, then a world position |
| 55 | cast a spell on a creature | spell id, then a thing id |
| 25 | the per-turn stream while possessing | the possessed position |
| 21 | leave possession | - |
| 57 | take a creature into the hand | thing id |
| 59 | take gold into the hand | thing id |
| 61 | drop what the hand holds | a world position |
| 62 | slap | thing id |
| 114 | GUI button pressed (trigger event 53, ADR-0670) | the (category, id) pair |
| 92 | the window lost or regained focus | 1 leaving, 0 returning |

**`114` is the key that checks all the others.** Every placement is preceded by
a `114`, the panel click that selected it (`0x00422600`, ADR-0670), whose two
arguments are the GUI categories: **1 rooms, 3 doors, 4 traps, 5 keeper spells**
(0 is a HUD widget); not the `Availability` enum, which numbers traps 3 and doors 4.
The pairing is total - all 11 doors follow a `(3, ...)`, all 7 traps follow a
`(4, ...)` (corrected 2026-11-05: 50 places a door, 52 a trap), and the item id repeats
inside the placement itself. That makes four independent confirmations, none of
them from reading commands off in order:

- **Rooms.** The eight room types `47` carried are 1, 2, 4, 7, 8, 10, 11 and 12,
  which `portals-room-handler-table.md` numbers Treasury, Lair, Hatchery,
  Training Room, Wooden Bridge, Workshop, Prison and Torture Chamber. The owner,
  asked afterwards, listed exactly those seven rooms and the bridge.
- **Doors and traps.** The only types ever selected or placed were door **3**
  and trap **3**, and `Doors.kwd` record 3 is **Braced Door** while `Traps.kwd`
  record 3 is **Sentry Trap**. Asked afterwards, the owner confirmed they placed
  braced doors and sentry traps and nothing else.
- **Spells.** `54` carried spell 4 ten times, and `KeeperSpells.kwd` record 4 is
  **Create Imp**, which the owner reported using. `55` carried 10 (Heal) and 6
  (Thunderbolt) on thing ids, and 2 (**Possession**) in the first recording,
  followed by the `25` stream and `21`. So possession is not its own command: it
  is spell 2 cast on a creature.
- **Focus.** The `92`s bracket the two moments the owner alt-tabbed, which they
  reported without being asked.

**The stream looks like intent, not outcome.** Only one trap type and one door
type were ever selected, both id 3 - `Sentry Trap` and `Braced Door` - yet there
are **11 door placements and 7 trap placements on 18 distinct tiles**, while the
owner reports building 4-5 doors. So a placement the game goes on to refuse, or
a door blueprint never filled, appears to be recorded anyway (the owner's account
of traps left unbuilt for want of a manufactured one predates the 50/52 swap). Not settled: a 30-second recording that
places a trap with nothing manufactured would say outright whether a refused
placement still writes a command. It matters for anything that reads these
commands as state changes.

**STRONGLY INFERRED.** Action **88** is resolved in `specials.md`. Still UNKNOWN:
**93** and **106**, which appeared here (a large id
and a 1) against no action the owner named.

## Level 1 winning packet (2026-09-27)

The owner won Level 1 at tick 1872 (player 3 status 2). The local packet and
probe output are in ignored `reverse-engineering/dk2runs/level1-win-20260927-142547/`;
the packet is `l1win927b.sav`. The probe saw flag 20 at tick 1847, timer 12
start at 1848 and the win at 1872. The shipped trigger tree writes flag 20 from
creature event 4 (killed), then starts timer 12 and wins when it expires.

The packet through turn 1899 has 82 commands: 31 tags, 2 untags, 2 room builds,
20 creature pickups, 20 drops, 1 slap, 1 Special activation and 5 UI selections.
`dk2tools replay --packet ... --packet-offset 69` reads all 82 actions directly.
The first turn comes from the record; the verified record offset must be supplied.
Packet mode requires `-` for tags and rejects `--rooms`, preventing ignored inputs. Its entity map uses
`original,from_turn,ours,kind` (Creature, Object, GoldTile, DoorTile, Trap or RoomTile; this recording uses the first two), because DK2 reuses entity slots: IDs 450 and 451 begin
as hero Dwarves and later hold keeper Goblins. The read-only playback probe
(`creature-map.csv` beside the packet) supplies the original slot lifetimes:

| Original slot(s) | From turn(s) | Ours | Basis |
|---|---|---|---|
| 455, 454, 453, 452 | 2 | 1, 2, 3, 4 | starting Imp positions, **CONFIRMED** |
| 450, 451 | 2 | 6, 5 | starting Dwarves, first movement, **STRONGLY INFERRED** |
| 448, 447, 446, 445, 444 | 753, 933, 1021, 1129, 1265 | 8, 9, 10, 11, 12 | keeper Goblin type and recruitment order, **STRONGLY INFERRED** |
| 450, 451 | 1437, 1653 | 13, 14 | reused for the next two keeper Goblins, **STRONGLY INFERRED** |

Our first Goblin arrives at turn 672 against DK2's 753. All 20 pickups and
20 drops execute; 12 drops stun the creature. The recorded mass drop lands
seven Goblins at turns 1775–1802. With the Special action at turn 1708
(`specials.md`), our Lord dies at turn 1846, flag 20 and timer 12 fire, and
player 3 reaches status 2 (Won) at reported tick 1872 (Q444).
The matching final label is not a timing-equivalence result: surrounding event
turns differ, and the probe and simulation label their observation boundaries
differently. The first recruitment is 81 turns early. A turn-aligned event trace,
not the isolated win label, is needed to claim a matching trajectory.
Tile ownership's repaired gap is in `tile-work.md`.

## Level 2 winning packet (2026-09-28)

The owner won Level 2 (`l2win928.sav`, 3,537 turns). Two `-PLOAD` playbacks were
probed (ignored `reverse-engineering/dk2runs/level2-win-20260928/`). One logged creature
slots 400–469 and the trigger banks, the other object slots 1150–1719. DK2's win
chain: flag 10 at tick 2888 (condition 64, ADR-0248), the leader killed at 3242,
Won at 3263. The two playbacks differ only in timer 14's start, which is condition
72's interface state (`VERIFICATION_SWEEP_PLAN.md` §5). The packet's action kinds
are all decoded or deliberately ignored (40, 41, 47, 54, 55, 57, 59, 61, 114;
75, 92, 134 ignored, `game-actions.md` §3.1).

Slots map to ours by rule, not by hand: placed creatures in THINGS order (DK2 455
down, ours 1 up; positions confirm all twelve), party members by position with
DK2 taking the highest free slot, keeper arrivals by type and order, and gold by
the tile its pile lay on (`GoldTile`).

**First divergence: our heart started empty.** Level 2's keeper starts with
16,000, a full heart. DK2's miners therefore found no store with room, put their
overflow down from turn 155 and carried nothing home until the Lair was paid for
at 503. Ours ignored the starting gold, so its imps walked every load to an empty
heart. The Library came out 3 tiles of 16, and 26 of the owner's 27 gold pickups
found no pile of ours. With the gold paid in (Q75, ADR-0270), our first floor pile
is at 154, deliveries start at 503, the Library is 15 tiles and 8 pickups miss.
Up to turn 635 DK2's four imps walked (state 6) 976 ticks and mined (26) 373.
Ours now walk 1,185 and mine 181, and a seam takes three of ours four ticks
against DK2's ten to twelve (Q480). DK2's imp strikes two ticks after entering
state 26, again four ticks later, then every tick (`mining-cadence.md`, from
a full-state playback that matches the creature pass row for row from tick 2).

**Next divergence: the portal's type choice.** Action 28 is built (ADR-0265): our
scripted Warlock arrives at 885. DK2's five Warlocks arrive 987–1471 (which one
is scripted is not known) before its first Goblin at 1651. Our uniform picker sends Goblins at 927,
1023 and 1139, so the replay stopped at 1359. Our portal arrivals also never
left the portal's hole (no route from it). With state 193's wait and step built
(ADR-0271) they leave on the recording's tick and walk DK2's path. With the
portal's weighted pick (ADR-0272) the whole recording replays and our keeper wins
at 3508, against DK2's 3263. The gap is not yet read.

## The probe's own limits

The creature pass walks 4,096 entity slots and takes **~128 ms**, so asking it
for 8 Hz leaves no idle time at all — a first attempt to sample the navigation
cache in that idle time never executed a single iteration. Sampling now runs on
its own thread, which `ReadProcessMemory` allows because it releases the GIL,
and resolves changes about 15 ms apart rather than 125. It does **not** record
more of them: see above.
