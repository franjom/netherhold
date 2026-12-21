---
systems: [imps-tile-work]
---
# The player task pool: where DK2 keeps what the player asked for

| | |
|---|---|
| Source(s) | `DKII.EXE` v1.70 — the area condition 62 counter `0x004B0960`, the per-coordinate lookup `0x00508290`, the total at `0x00508300`, and `FUN_00512D20` |
| Observed behaviour | Sampled live, runs 9 and 10 (level 1, 2026-09-10); kinds 1 and 2 CONFIRMED by owner |
| Confidence | **CONFIRMED** for the layout and for kinds 1 and 2; the other kinds are read live but unnamed |
| Implementation | `TileState.IsTaggedBy` / `TileTagSystem` model the tagged set; `InputLog` replays a captured log |
| Tests | `TriggerAreaConditions` type 62 (`Tagged`), `InputLogTests` |
| Open questions | Q286 — what the kinds name; Q287 — whether entry coordinates are tile coordinates; Q288 — what kind 11 is |

## Why this matters more than a tile flag

**A tagged tile is not a bit on the tile.** DK2 keeps a per-player pool of task
entries, one per marked tile, and area condition 62 answers by asking that pool
about each coordinate in its rectangle. So the set of tiles a player has marked
is a *list in memory*, and diffing it between two turns yields the player's
own dig and claim commands at turn resolution — the semantic level a replay
needs, with no camera or hit-testing to reconstruct.

That makes it the recording side of the input channel M5 needs (ADR-0127).

## Finding the pool

The counter behind condition 62 computes the address in the open:

```
playerId * 4389, then  pool = *(u32*)(world[+0x84] + playerId*4389 - 0x20)
```

`world+0x84` is the player array and **4389** (`0x1125`) is its stride, both
already established. The `-0x20` is the same field the writer names directly as
**`player+0x1105`** — `0x1125 - 0x20` — so the two sides agree and the array
base sits one record early.

## The layout

The pool holds **fifteen kind lists**, walked as `kind = 1 … 15`:

| | |
|---|---|
| `pool + 0x4678 + kind*2` | `u16`, zero when that kind's list is empty |
| `pool + 0x4656 + kind*2` | `u16`, the head entry index for that kind |
| `pool + index*36` | an entry, **36 bytes**; there are **500** |

An entry, from DK2's own dumper at `0x005083C5` (`debug-dumpers.md`), whose
printed offsets are four low because its loop pairs them against a cursor at
`record + 4`. The adder confirms the corrected layout independently: it
compares the kind against `[entry + 0x04]`, follows `Next` at `+0x1F` and
returns the id from `+0x21` (`0x00507BFB`, `0x00507C16`, `0x00507C2E`).

| | |
|---|---|
| `+0x00`, `+0x02` | `x:u16`, `y:u16` — `Position` |
| `+0x04` | `Type:u8` |
| `+0x05` | `Worker[12]`, twelve `u16` |
| `+0x1D` | `Data:u16` |
| `+0x1F` | `Next:u16`; **0 ends the list** |
| `+0x21` | `Id:u16` |
| `+0x23` | `Allocated:u8` |

Entry index 0 therefore never holds a live entry. `Next` is *unaligned*, which
is unusual enough to be worth restating: `0x00508290` reads it as `MOV DX, word
ptr [EDX + 0x1F]`. The corrected offset is what makes the dumper and that
walker agree — before the correction they named different fields.

**Kind 1 is rock and kind 2 is gold — CONFIRMED** (owner, 2026-09-10). Four
marks placed as two rock and two gold arrived as exactly two of each, so the
"split by gold" reading is now an observation rather than an inference.

The routine at `0x00512D20` has a **third** arm pushing **11**, taken when a
tile flag byte `+0x0B` bit 0 is set; nothing filed under it in either capture,
so what it is remains unread (Q288).

The **adder** is [0x00507BB0](functions/00507BB0.md), taking `(kind, tile-position pointer, output-id pointer)`, and the **remover** is
[0x00507EF0](functions/00507EF0.md); their records hold allocation, duplicate,
removal and slot-reuse ordering. Between them they own the head and live-count arrays. Their 27
call sites push kinds 1, 2, 3, 6, 7, 8, 9, 10, 11, 12, 13, 14 and **16** —
which the coordinate lookup, walking only 1…15, never checks. Q286 is now
about which activity each names rather than whether they exist.
The [gold-vein fill record](functions/00512F10.md) holds its exact task-call
order; the [action-42 decision](functions/00512EE0.md) explains why it remains
unbuilt. The tagged-set model does not reproduce the native slot allocator.

A kind-16 entry (a wall repair) outlives its holders: only a kind-1 dig tag on the tile or an
unreachable free side removes it, and a finished repair does not
([imp-task-stealing.md §4](imp-task-stealing.md#4-reinforce-gold-and-tier-b-q2), ADR-0811).

> A caution on method: a window of instructions before a `CALL` mis-reads the
> kind wherever several branches `JMP` to one shared call site, as these three
> tag arms do. Read the branches, not the call.

A second accessor at `0x00508300` sums `+0x469A` (a byte) with the words at
`+0x4650`, `+0x4652` and `+0x4654` — `NumberOfFreeTasks`, `NextUniqueId` and
`FreeListHead` by the dumper's names (the raise bumps `+0x4652` but never stores it: an entry's id is its slot's preset `+0x21`, `0x00507BB0`). `FUN_00512D20` compares `+0x4650` against
**20** and marks through the pool only when it is above that.

### The pool is a pipeline, not a set of marks

**A row is not an event.** A tile sits in several kind lists at once and moves
between them as an imp takes it up: run 10's `(14,23)` went 1, then +3, then
+14, then −1, then −3 and −14 as it was dug out. Reading rows as tag and untag
events invents untags the player never issued. What is an event is a tile
**entering the pool** or **leaving it altogether**.

Kinds **3**, **6** and **14** were seen live and are work rather than marks.
**Kind 3 is claiming**: every kind-3 task follows that same tile's dig
completing, and none follows a cancelled one. It is created with a worker
already assigned — the imp that just dug the tile — and runs **10 ticks in run
10 and 11 in run 11** (Q292).

**Kind 6 is reinforcing a wall — CONFIRMED** (owner, 2026-09-10): *"imps
automatically reinforce walls, as soon as the floor tile is claimed walls are
eligible to be reinforced"*. Four strands had already agreed, none of them a
pattern in the arrival rate:

- **Position.** Every kind-6 task in run 11 sits on a wall adjacent to a tile
  that had just been claimed, and two were queued the very tick the claim
  finished. The rest wait for a free imp.
- **The adder consults it.** Adding a **kind-1 dig** checks kind 6's live count
  at `+0x4684` and walks its list for a task on the same coordinates before
  proceeding (`0x00507C7B`) — which is what marking a wall someone is already
  reinforcing would have to resolve.
- **Duration.** 61, 61, 70 and 76 ticks, each starting with its worker already
  assigned. Our reinforce model, derived independently from the shipped table,
  is 50 applications for Rock's 495 deficit (Q294).
- **It is not a mark.** It arrives without the player acting.

**And the owner supplied the scheduling with it**: reinforcing is the *lowest*
priority — digging first, then gold, and walls only when everything more
important is done and an imp is free. That is why the gaps above run from one
tick to seventy-eight. The exception is a worker dropped beside a wall, which
reinforces it there and then; `ImpTaskSystem.TryTakeDroppedJob` already models
both, and `JobPriority.Reinforce` is already last.

**The eligibility is now modelled** (Q295, ADR-0132), though it changes
nothing today: a wall is only ever reached from an adjacent tile a worker
stands on, so either that tile is the keeper's floor — and the rule passes —
or it is not, and claiming outranks reinforcing. It is kept as a guard because
the rule is the original's.

Kind 14 is the freshly-dug tile awaiting a claim: it appears the sample a dig
completes and clears when the claim does, which is what `ImpTaskSystem` already
calls `JobPriority.ClaimFreshlyDug` from Q154.

**A finished dig and a dropped mark both leave the pool**, and the kind
transition between them is often not sampled at all — gold dug in run 10 was
never seen in a work kind.

The task's `Worker` count does **not** separate them. Run 11 tested it against
labelled play: a mark cancelled with **three imps already digging** left the
pool with the same worker count as a finished dig (Q293).

**What separates them is the claim.** A dug tile is claimed and a cancelled one
stays rock, so a dig's removal is a completion exactly when a kind-3 task
follows it on that tile before the tile is marked again. On run 11 that keeps
both labelled cancellations and rejects all nine completions.

**Cadence says nothing.** An earlier reading here treated a one-tile-per-sample
trickle as DK2's own work and a batch as the player. That is wrong: a player
clicking tiles 1.5 seconds apart produces exactly that trickle (owner,
2026-09-10). The kind is the discriminator; the arrival rate is not.

## Reading it live

`reverse-engineering/dk2live.py watch --tags <out.csv>` walks **all fifteen** kinds
for players 1–7 each sample and writes one row per change. It records every
kind because that is how the unread ones get read; `InputLog` then replays only
the mark kinds, and counts the rest:

```
wall,tick,player,event,kind,x,y,type,data,id,workers
```

`event` is `tag` or `untag`. That is a command log, not a state dump, so it
lines up with `GameSimulation.Tick(in InputFrame)` on our side.

A full-state capture holds each keeper's pool as region `REGION_POOL` + player index;
`tools/oracle/capture_export.py state` walks the kind-1 and kind-2 lists from their heads at a tick, and
the resync replay sets them as our marks (`resync-replay.md`, ADR-0556).

**The coordinates are tile coordinates** (Q287, answered): replaying run 9's
marks applied 30 tags and had none rejected, so every one landed on terrain our
independently-loaded map agrees is diggable. The tick column is one late, as
every sampled column is (ADR-0119).

One trap in the protocol rather than the code: the probe counts down eight
seconds before sampling, and run 10's deliberate tag-then-untag happened inside
that window and is simply absent from the log.

## Replaying it

`InputLog` reads the log back as `InputFrame`s and `dk2tools replay <level>
<tags.csv> <out.csv>` drives a level with them, writing the probe's CSV shape
so `capture-diff` compares a played capture the way it already compares an idle
one (ADR-0128). Three readings are arguments rather than inferences, because
the file does not carry them:

| `--lag` | how many turns late the stamp is; one, as every sampled column is |
|---|---|
| `--origin` | which DK2 turn our turn 1 is, for a capture that attached late |
| cancellation | a tag and an untag of one tile in one sample are a list migration |

The last is the one that would corrupt a replay silently. A tile crossing
between kinds 1 and 2 is untagged and tagged in the same sample, and replaying
that pair unmarks a tile the player still wants dug. It cancels safely because
a *real* untag and retag inside one sample nets to no change in the pool and
emits no rows at all.

A replay registers `SimulationSystems.Default()`, unlike `trigger-run`, which
registers none — without `TileTagSystem` there is nothing to honour the input.
On level1 and Level20 that costs nothing: with an empty log the trigger output
is identical to the triggers-only run across all 600 turns, so both matched
baselines survive.

**The `applied`/`rejected` line is the first-capture check.** If these
coordinates are not tile coordinates, every tag lands off the map or on floor
and the count says so, instead of a divergence report blaming a rule (Q287).
