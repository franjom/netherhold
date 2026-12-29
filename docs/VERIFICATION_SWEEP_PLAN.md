# Verification sweep of everything built

- **Status:** underway, with no progress on the rule ledger since the 2026-10-05 audit (checked 2026-10-15).
  The ledger exists and checks A, B and a D pilot have run as audits (§2); no rule has passed
  all four, and the ledger's A-D cells are still blank except one C entry. A second check, on function
  records and not on rules, had a pilot on 2026-12-16 (§8, ADR-0833).
- **Why:** the ADR-0232 audit found a built rule resting on a misread "only writer" claim: a
  heartless player's heart was taken to be the origin, and DK2 uses (1, 1). The earlier checks
  had been done one feature at a time. This sweep checks every built rule once, in a fixed order,
  with a record of what was checked.

## 1. Setup

1. **Ghidra needs no per-worker setup.** Every runner call and every pyghidra-mcp session works
   on its own clone of the one project `D:\Ghidra\DK2_RE`, deleted at exit, so workers never
   collide (`ghidra-queries` skill; `tools/ghidra/ghidra.py --agent <name>`,
   `tools/ghidra/mcp-serve.py`).
   - Use the MCP server for single-function reads and the runner for scripted bulk scans.
   - A positive control first in each run: `ScanAll.py 006F2590` must report 226 hits.
2. **The ledger**, the generated CSV `docs/verification-ledger.csv`. It has one row per built rule:
   - the class and its `[Dk2Behavior]` confidence;
   - its research doc and ADR;
   - its tests;
   - every binary address cited in its comments;
   - one status column per check in §2, and the date.

   A `dk2tools` command generates the rows from the attributes, so nothing is typed by hand. The
   ledger is also the resume file.

`dk2tools verification-ledger` writes `docs/verification-ledger.csv` and preserves A-D
and date cells on regeneration; `--check` detects a stale ledger. It holds 281 attributes
on 2026-10-15 (1 Hypothesis, 194 StronglyInferred, 86 Confirmed). `CandidateTests`
means a lexical source reference, not proof that a test pins the rule. ADRs are
collected from the source comments and the linked research note; absent citations
remain blank for review.

## 2. The four checks, per rule

| # | Check | How | Catches |
|---|---|---|---|
| A | **Constants against the binary** | A script pairs each constant in a rule with the address cited beside it, disassembles there and looks for the immediate | misread or mistyped numbers |
| B | **Negative claims** | The ADR-0232 procedure over every doc: `CallScanAll.py`, `ScanAll.py`, and `InsGrep.py` with padded addresses (`0x%08x]`) and the one to three bytes below. Each query includes a known hit | "only", "never", "no reader" that are false |
| C | **Test strength** | Stryker.NET, scoped to one rule file at a time, over `DK2.Simulation.Tests` | behaviour no test pins; guesses a test hides |
| D | **Fresh reading** | A reviewer rereads the rule's routines in Ghidra against the doc and the code, without the earlier conclusions. Codex may do a share for a second opinion | reading errors like the (1, 1) one |

A and B are scripted and run first, over everything. C and D are per rule, in the order of §3.

**Scripts** (`tools/verification/`): `constants.py` inventories literal constants in
attributed source files, `match_constants.py` pairs them with the disassembly window at
their cited addresses, `negative_claims.py` inventories "only / never / no reader" wording
across `docs/`, and `ScanBatch.py` and `InsBatch.py` run the raw and instruction scans over each claim's
nearby addresses (with the three preceding bytes), alongside `CallScanAll.py` in `tools/ghidra/scripts/`. No negative claim is cleared solely by
an address count: indexed accesses such as the ADR-0232 counterexample can use a
different base address.

**Audit of 2026-10-05** (commits `f2010e0b`, `1f1f13cb`; queues and findings in
`build/verification/2026-10-05/`, local): 32 cited constants (A), 81 "only / never"
claims behind built rules (B) and 19 suspect built function records (D), each finding
re-read in Ghidra by a reviewer. None changed built behaviour; the false or overstated
claims were corrected in the docs, and a few code items were listed for a follow-up
branch. Two imp function records were also read blind (`blind/imp-compare.md`).

**C so far:** Stryker.NET 5.0.0, Basic mutations in `ImpTaskSystem.cs` against
`DK2.Simulation.Tests`, scored 76.21% on 2026-09-27 (49 survived, 25 no coverage, 30
timeout). The vertical three-tile drop boundary survived; `HandTests` now covers both
axes. C stays Partial until the other survivors and timeouts are reviewed. Run Stryker
from `tests/DK2.Simulation.Tests/` with `--project DK2.Simulation.csproj` and
`--mutate Systems/ImpTaskSystem.cs`; launching from the solution root also analyzes
unrelated test projects.

## 3. Order

1. Rules marked `Hypothesis`, then `StronglyInferred`; the ledger holds the current counts.
2. Rules whose doc rests on an "only", "never" or "no reader" claim.
3. Work from before 2026-09-07, when `cseg` was not scanned and scans were `.text` only.
4. The rest, by subsystem.

## 4. Rules for the sweep

- **At most two subagents at once** (owner rule, 2026-09-30; waves of four hit the session limit), each given whole units, each writing its findings to a file as it goes.
- **Every finding is verified before anything is fixed.** A fix gets a negative control that fails
  its test, as in ADR-0232.
- **Behaviour the owner can observe** is batched into one list of questions, not asked piecemeal.
- **Commits** stage named paths only; never `.claude/` or `CLAUDE.md`. Question numbers and `HashVersion` are
  checked against every worktree (`git worktree list`) before one is taken.

## 5. After the per-rule checks

**Compare against the game end to end.** The world-log dump (`0x0050EA70`) and DK2's own
`-PSAVE`/`-PLOAD` replay compare our simulation with DK2 over a whole session. That catches
wiring errors between rules that no per-rule check sees.

**Check what the replay's checksum warning means.** On 2026-09-26 both level 2 recordings
(`q428.sav`, `q428_1.sav`, made with `-LEVEL level2 -PSAVE`) logged
`Gone Out Of Sync (Checksum) GT 6`. The seed matched, the checksum was off by 2, and turns 1–6
carry no player command. Even so, the replay followed the session: the owner watched it play to
the same win, and the log shows the Lord of the Land's party arriving as it did. So the checksum
may cover something local, like the camera or the interface, that does not steer the game.
The recordings of 2026-09-18 raised no warning.

**Answered 2026-09-28: the interface, through condition 72.** Two probed playbacks of one
recording (`l2win928`) went out of sync at GT 81 and GT 9. Their trigger timelines differ in one
entry only, timer 14's start, at 81 and 9. Root 194 starts timer 14 behind a type 72 test, which
reads modal interface state (Q242). The packet does not record that state, so a playback decides
it again. Every flag and the win matched. A replay is sound wherever a 72-gated branch only speaks
or waits; a branch that 72 gates into game state would need the interface modelled.

## 6. Next steps

Steps 1-4 of the original order are done: the positive control, the ledger generator, the
check A and B scripts and one audit batch (§2). What remains:

1. Finish A and B over the rules the 2026-10-05 audit did not reach, and record the result in
   the ledger's A and B cells.
2. Run C and D in the order of §3. If this runs as a multi-agent workflow, it goes in waves of
   at most two workers.

## 7. Function records: blind re-reading

Checks A–D cover built rules. The records in `docs/research/functions/` need their own pass: a
pilot on 2026-10-01 (26 records) found 3 wrong, 12 correct but incomplete, 9 matching, and 2 wrong
blind readings; the omissions were early returns, flags and mode parameters, not wording.

1. **Mechanical pass.** `python tools/ghidra/ghidra.py FuncFacts.py reverse-engineering/fn-facts.json
   reverse-engineering/fn-addrs.txt` dumps each function's operands, callees, `RET n` and callers
   (one Ghidra start, about 30 s); `python tools/verification/check_function_records.py` checks
   every address and offset a record cites against that dump and writes
   `build/verification/function-record-check.csv`. It triages: a cited sibling or caller address
   shows as `absent`, so SUSPECT means "read this first", not "wrong". "Ghidra has no function
   here" means the entry is undefined in the project.
2. **Blind reading.** A verifier gets only the addresses and the pyghidra-mcp tools; it may not
   read `docs/`, `src/`, `tests/` or the kb tools, and writes its own role, arguments, fields,
   callees and constants to `build/verification/<run>/<ADDRESS>.blind.md`, with SURE / PROBABLE /
   GUESS on each claim. The project's Ghidra names came from the records, so a meaning that
   rests on a name is not independent.
3. **Comparison.** A second agent classifies each pair AGREE, PARTIAL, CONTRADICT or UNDECIDED
   and settles every CONTRADICT, and every PARTIAL that could change behaviour, in Ghidra. The
   blind reader is often the one at fault (argument counts from the decompiler, a pass-through
   that is not one), so a contradiction is not a verdict until adjudicated.
4. **Record.** A confirmed error or omission goes into the function's record with a dated
   History line (AGENTS.md hard rule).
5. **Impact.** For every finding on a record with `status: BUILT` or an `implements:` line, and for
   every record whose address `src/` cites, read the implementing code and decide whether it
   relies on the wrong or missing fact. If it does, file **one row in
   `docs/research/open-questions.md`** naming the record, the code, what the code assumes and
   what the binary does, and say what test would pin the fix. A finding that changes a
   shipped rule that was built on the old reading also bumps the rule's `[Dk2Behavior]`
   confidence until fixed. If the code is unaffected, say so in the record's History line, so
   the check is not repeated.
6. **Order.** Records with `status: READ` and nothing downstream first, because no test or replay
   covers them; then records with no function in Ghidra; then HYPOTHESIS; BUILT records
   last, since their outcomes are already judged against captures. A record marked CONFIRMED
   that cites only a binary read is STRONGLY INFERRED by `RESEARCH_STATUS.md`; list those for
   relabelling as the pass reaches them.
7. **Limits.** At most two agents at once, each given a whole unit (about 13 records); the
   comparison runs after both blind readings of a unit are written.

## 8. The deep check and the verified stamp: pilot of 2026-12-16

Section 7 asks whether a record reads the binary right. The deep check asks what the four Level 6b bugs
showed nobody asked: was all of the function built, and can a real input reach it (ADR-0833; the steps
are the `verify-function` skill). A verifier that did not build the code re-reads the whole function
before its record, maps every branch to our code, traces who writes each input, and names a test or
replay that enters where DK2's own route does. In the pilot the caller re-read what a player would
notice, wrote the `verified:` stamp and gave every gap a question row; from the order below on, the
verifier writes a stamp sheet and `kb stamp` applies it (ADR-0840).

**Pilot.** 50 records around the Prison, the torture devices, the hand and trigger loading; 33 checked
at `6d2fca767` and 17 at `8f2050bf7`, 13 of those re-checked after master changed their code.

| | records |
|---|---|
| ok | 9, all BUILT |
| not-ok | 41: 19 that said BUILT are now PARTIAL, 19 were PARTIAL, 3 were READ |
| not-ok on lesser gaps only | 20 |
| gap lines | 77 (30 medium, 47 low) on 60 question rows, 57 of them new (Q941 to Q997) |

**The known bugs, on the code before their fix.** The time limit running four times too fast: found, with
the action-point highlight (the Q919 symptom) and timer 16 beside it. The step back through Prison bars:
the mechanism found (the slide skips the pass's tests), rated medium, the Prison not named. The Prison
Door Bar click: not found. Every link from the click to the command existed, so a static read counted
the arm as ours; the picker never offered the bar. The check listed "no test enters through the real
pick" (Q965) and no more. The prompts of the first two units pointed at the step that finds the bug;
only the third was a blind test. Line coverage of the owner's recorded Level 6b session, replayed
headless, showed the lock toggle unreached at once: 0 of its 18 lines.

**What a finding is worth.** The caller re-read 16 medium or high findings, the cited instructions for 14
and our side alone for 2, and all held. A second reviewer then re-derived some twenty gaps from the
binary: all held in substance, one was misfiled (a "landing push" that is the Heart push) and three
sentences were imprecise. One further medium finding was overstated, shown by another unit's reading of
the sender. A
verifier's count of branches and its line numbers are approximate. Findings read once are marked so in
the records.

**Cost, measured.** 43 records in ten metered units: 2.94 million tokens and 179 agent-minutes, so about
68,000 tokens and 4.2 minutes a record (median function 2.8 minutes, from 20 seconds to 14 minutes). A
unit costs 240,000 to 360,000 tokens whether it holds two functions or six. The caller's triage and
writing took about as long again and was not metered. Re-checking 13 records after their code changed:
211,000 tokens and 11 minutes for all of them.

**Extrapolation.** The pilot's records are about twice the usual size, so for the 1,821 BUILT and PARTIAL
records: 60 to 125 million tokens and 30 to 65 hours with two verifiers. The 2,300 READ records name no
code and need only steps 1 and 5; the whole knowledge base is 110 to 205 million tokens. The pilot wrote
57 new question rows for 50 records; at that rate the BUILT and PARTIAL records give about 2,000, fewer
if smaller functions hold fewer gaps.

**What it does not catch.** How the game looks, sounds and feels: the wrong model on the torture chair is
in the function the pilot checked last, and the check cannot see it. That needs a side-by-side capture.
A click that never arrives needs a replay through the adapter's own pick, or the coverage of a recorded
session.

**Cheaper checks to run first.**
- A text scan: 76 BUILT records say "not built", "not modelled" or the like in their own body, 71 of them
  in a sentence that cites no question. No binary is needed to list them.
- Coverage of the owner's recordings. A journal replays headless under the test projects' collector in
  about a minute and gives, per file and method, the lines real play reached.

**Order for a full run (owner, 2026-12-17).** Not by recordings: the aim is a knowledge base whose
statuses can be trusted. `kb slice` gives the order (unstamped BUILT and PARTIAL records, file by file,
simulation files first), in slices of 50, by the lighter process of ADR-0840. How a slice is run and
accepted is [plans/2026-12-17-kb-deep-check-slices.md](plans/2026-12-17-kb-deep-check-slices.md). The
READ records follow the BUILT and PARTIAL ones. Input-driven functions (the hand, possession, the picker) are reached through
`PointerHarness` (`tests/DK2.Presentation.Tests`), which enters at the pointer through the real input path
and the shared pick; the adapter's camera ray and mesh measures stay outside it (Q965).

| slice | records | units | verifier tokens | minutes | tokens a record | ok / not-ok / not-needed | rows opened |
|---|---|---|---|---|---|---|---|
| 01 (pilot, full process) | 50 (43 metered) | 12 | 2.94 million | 179 | 68,000 | 9 / 41 / 0 | 57 |
| 02 (tiered) | 45 checked; 5 without a Ghidra function | 19 | unavailable | ~254 agent-min | unavailable | 12 / 33 / 0 | 28 |
| 03 (TrapRules only) | 26 | 7 | unavailable | ~55.05 agent-min | unavailable | 10 / 16 / 0 | 10 |
| 04 (standard, no eligible A/B pairs) | 50 | 19 | unavailable | ~200.27 agent-min | unavailable | 24 / 25 / 1 | 59 |
| 05 (tiered; blind repairs) | 50 | 19 parts + 2 rechecks | unavailable | ~80.60 reported agent-min + unmeasured | unavailable | 18 / 32 / 0 | 32 |
| 06 (tiered; 1 blind replacement) | 50 selected / 45 checked (5 excluded) | 20 units + 1 discarded/replaced check + 1 correction | unavailable | ~105.83 measured agent-min + unmeasured | unavailable | 14 / 31 / 0 | 29 opened; 28 retained (1 withdrawn) |
| 07 (original rejected attempt) | 50 | 16 + 1 focused followup | unavailable | 102.49 measured verifier agent-min + unmeasured | unavailable | 6 / 43 / 1 (rejected) | 62 (Q1173–Q1234) |
| 07 (first repair; rejected) | 50 | 2 full units + targeted audits of 42 records | unavailable | 33.32 additional reported agent-min + unmeasured | unavailable | 7 / 42 / 1 (rejected) | 2 more (Q1235–Q1236); 64 total |
| 07 (second repair; no exclusions) | 50 | 2 full units (9 records) | unavailable | 27.27 additional reported agent-min + unmeasured | unavailable | 7 / 42 / 1 | 3 more (Q1237–Q1239); 67 total |
| 07 (returned u03 redo; accepted slice retained) | 12 | 1 full unit (664 instructions) + targeted support reviews | unavailable | 14.82 reported agent-min + unmeasured | unavailable | 3 / 9 / 0 | Q1240–Q1241; existing Q399 narrowed |
| 08 (paired tiered) | 50 | 13 paired units / 26 verifier runs + targeted followups | unavailable | ~200.84 reported/approx agent-min + unmeasured | unavailable | 15 / 34 / 1 | 29 (Q1242–Q1270) |
| 08 (returned u04 redo; original row retained) | 7 full + 3 narrow | 1 full unit (368 instructions) / 2 fresh verifier runs + narrow checks | unavailable | 29.598 reported agent-min + unmeasured | unavailable | 4 / 3 / 0 (full unit) | 6 (Q1271–Q1276) |
| 09 (paired tiered; returned) | 50 | 9 paired units / 18 verifier runs | 5.39 million | 300.4 measured verifier agent-min | 108,000 (two readings a record) | 9 / 41 / 0 | 21 (Q1280–Q1297, Q1302–Q1304; Q1287 answered and its gap withdrawn) |
| 09 (units 08 and 09 redone; low gaps audited) | 11 full + 7 narrow | 2 paired units / 4 fresh verifier runs | 1.45 million | 51.8 measured verifier agent-min | 132,000 (two readings a record) | 1 / 10 / 0 (full units); slice then 7 / 43 / 0 | 4 (Q1298–Q1301) |
| 09 (units 04 and 07 redone; KB search on the rest) | 15 full + 35 searched | 2 paired units / 4 fresh verifier runs | 1.49 million | 48.4 measured verifier agent-min | 99,000 (two readings a record) | 0 / 15 / 0 (full units); slice now 4 / 46 / 0 | 4 (Q1305–Q1308) |
| 10 (paired tiered) | 50 | 9 paired units / 18 verifier runs | 4.04 million (unit 08's two counters read 80,000 for 296 tool calls, so an undercount) | 123.2 measured verifier agent-min | 81,000 (two readings a record) | 17 / 33 / 0 | 29 (Q1311–Q1339) |
| 11 (paired tiered) | 50 selected / 49 checked (1 without a Ghidra function) | 12 paired units / 24 verifier runs | 5.76 million | 139.9 measured verifier agent-min | 118,000 (two readings a record) | 16 / 33 / 0 | 33 (Q1342–Q1374) |
| 11 redo (units 07 and 12 in full; turn order and declared deviations over the other 41, by the caller) | 8 read again | 2 paired units / 4 verifier runs | 1.25 million (verifiers only) | 37.0 measured verifier agent-min | 156,000 (two readings a record) | 15 / 34 / 0 for the whole slice | 11 (Q1375–Q1385) |
| 12 (paired tiered) | 50 | 12 paired units / 24 verifier runs | 5.76 million (four of the counters, units 02 and 12, read 43,000 to 103,000 for 130 to 182 tool calls each, so an undercount) | 228.1 measured verifier agent-min | 115,000 (two readings a record) | 7 / 43 / 0 | 60 (Q1386–Q1445) |
| 13 (paired tiered) | 50 | 5 paired units / 10 verifier runs | 2.47 million (three of the counters, 01 A, 02 A and 04 A, read 51,000 to 64,000 for 202 to 275 tool calls each, so an undercount) | 150.6 measured verifier agent-min | 49,000 (two readings a record) | 21 / 29 / 0 | 30 (Q1446–Q1475) |
| 14 (paired tiered) | 50 | 14 paired units / 28 verifier runs | 6.35 million (one of the counters, 13 B, read 48,000 for 215 tool calls, so an undercount) | 322.5 measured verifier agent-min | 127,000 (two readings a record) | 15 / 35 / 0 | 40 (Q1476–Q1515) |
| 15 (paired tiered) | 50 | 8 paired units / 16 verifier runs | 4.01 million | 196.9 measured verifier agent-min | 80,000 (two readings a record) | 33 / 17 / 0 | 25 (Q1520–Q1544) |
| 16 (paired tiered) | 50 | 7 paired units / 14 verifier runs | 3.68 million | 175.1 measured verifier agent-min | 74,000 (two readings a record) | 15 / 35 / 0 | 19 (Q1545–Q1563) |
| 17 (paired tiered) | 50 | 14 paired units / 28 verifier runs | 6.08 million (three runs under-report) | 316.2 measured verifier agent-min | 122,000 (two readings a record) | 9 / 41 / 0 | 35 (Q1570–Q1604) |
| 18 (paired tiered) | 50 | 14 paired units / 28 verifier runs | 6.25 million (five runs under-report) | 394.3 measured verifier agent-min | 125,000 (two readings a record) | 8 / 42 / 0 | 51 (Q1610–Q1660) |
| 19 (paired tiered) | 50 | 17 paired units and 2 read again / 38 verifier runs | 9.44 million | 444.6 measured verifier agent-min | 189,000 (two readings a record, four for 15) | 13 / 37 / 0 | 55 (Q1670–Q1721, Q1716 unused; Q1754–Q1757) |
| 20 (paired tiered) | 49 checked; 1 without a Ghidra function | 12 paired units / 24 verifier runs | 6.10 million (one run under-reports) | 325.5 measured verifier agent-min | 125,000 (two readings a record) | 10 / 39 / 0 | 49 (Q1780–Q1828) |
| 21 (paired tiered) | 50 | 13 paired units / 26 verifier runs | 5.83 million | 296.1 measured verifier agent-min | 117,000 (two readings a record) | 9 / 41 / 0 | 50 (Q1830–Q1879) |
| 22 (paired tiered) | 50 | 12 paired units / 24 verifier runs | 5.55 million | 271.4 measured verifier agent-min | 111,000 (two readings a record) | 15 / 35 / 0 | 32 (Q1880–Q1911) |
| 23 (paired tiered) | 50 | 14 paired units / 28 verifier runs | 6.60 million (one run under-reports) | 353.5 measured verifier agent-min | 132,000 (two readings a record) | 9 / 41 / 0 | 56 (Q1920–Q1975) |
| 24 (paired tiered) | 51 | 18 paired units / 36 verifier runs | 7.03 million | 357.3 measured verifier agent-min | 138,000 (two readings a record) | 19 / 32 / 0 | 33 (Q1980–Q2012) |
| 25 (paired tiered) | 52 | 21 paired units / 42 verifier runs | 8.32 million | 434 measured verifier agent-min | 160,000 (two readings a record) | 7 / 45 / 0 | 42 (Q2013–Q2054) |
| 26 (paired tiered) | 50 | 16 paired units / 32 verifier runs | 7.02 million | 332 measured verifier agent-min | 140,000 (two readings a record) | 7 / 43 / 0 | 25 (Q2060–Q2084) |
| 27 (paired tiered) | 50 | 18 paired units / 36 verifier runs | 8.12 million | 392 measured verifier agent-min | 162,000 (two readings a record) | 10 / 40 / 0 | 37 (Q2085–Q2121) |
| 28 (paired tiered) | 51 | 13 paired units / 26 verifier runs | 5.08 million | 269 measured verifier agent-min | 100,000 (two readings a record) | 8 / 43 / 0 | 22 (Q2122–Q2143) |
| 29 (paired tiered) | 50 | 11 paired units / 22 verifier runs | 5.03 million | 262 measured verifier agent-min | 101,000 (two readings a record) | 1 / 49 / 0 | 29 (Q2144–Q2172) |
| 30 (paired tiered) | 50 | 11 paired units / 22 verifier runs | 5.34 million | 306 measured verifier agent-min | 107,000 (two readings a record) | 1 / 49 / 0 | 41 (Q2174–Q2199, Q2202–Q2216) |
| 31 (paired tiered) | 50 | 8 paired units / 16 verifier runs | 4.09 million | 225 measured verifier agent-min | 82,000 (two readings a record) | 0 / 50 / 0 | 20 (Q2220–Q2239) |
| 32 (paired tiered) | 50 | 12 paired units / 24 verifier runs | 6.22 million | 292 measured verifier agent-min | 124,000 (two readings a record) | 1 / 49 / 0 | 33 (Q2240–Q2272) |
| 33 (paired tiered) | 50 | 8 paired units / 16 verifier runs | 4.24 million | 234 measured verifier agent-min | 85,000 (two readings a record) | 0 / 50 / 0 | 25 (Q2280–Q2304) |
| 34 (paired tiered) | 50 | 10 paired units / 20 verifier runs | 5.35 million | 261 measured verifier agent-min | 107,000 (two readings a record) | 1 / 49 / 0 | 22 (Q2310–Q2331) |
| 35 (paired tiered) | 50 | 7 paired units / 14 verifier runs | 4.26 million (one run reported only 58,140) | 243 measured verifier agent-min | 85,000 (two readings a record) | 2 / 48 / 0 | 27 (Q2332–Q2358) |
| 36 (paired tiered) | 54 | 7 paired units / 14 verifier runs | 3.67 million (three runs reported only 33,705, 54,758 and 61,369) | 240 measured verifier agent-min | 68,000 (two readings a record; about 83,000 with usual figures for those three) | 5 / 49 / 0 | 15 (Q2359–Q2373) |
| 37 (paired tiered) | 54 | 12 paired units / 24 verifier runs | 6.65 million (three runs reported only 48,142, 88,059 and 94,859) | 407 measured verifier agent-min | 123,000 (two readings a record; about 136,000 with usual figures for those three) | 1 / 53 / 0 | 43 (Q2380–Q2422) |
| skipped entries (raw; slices02/06) | 10 | 2 | unavailable | 9.20 measured verifier agent-min | unavailable | 7 / 2 / 1 | 1 |

The rejected slice 07 attempt read 6,054 instructions in 16 independent units; its 102.49 measured
verifier agent-minutes include the 2.13-minute u03 followup. The first repair, also rejected,
reread u02 (7 records, 789 instructions) and u05 (1 record, 368 instructions) native-first,
then audited the other 42 records against their records and History without whole-body rereads.

The second repair reread u01 (8 records, 716 instructions) and u08 (1 record, 389 instructions)
native-first: 9 records and 1,105 instructions. The u01 total corrects its reported 816 by summing
the existing per-record counts; it is not a recount. Both primary sheets completed Step 5 before
targeted rejection feedback; snapshots and followups are retained in
`build/verification/slice-07/repair-02/`. The Casino setting discrepancy was independently found;
the finale occupancy discrepancy was resolved after targeted followup. Two section-3 checks
were repeated on the nine changed records, mapping all 29 flagged historical IDs (20 + 9).
The other 41 records were not redone, at the explicit owner/Claude request; the prior 42-record
audit remains part of the evidence. See the [handback](../build/verification/slice-07/HANDBACK.md).

The first repair cost 33.32 reported agent-minutes (`repair-01/cost.tsv`). Second repair costs
(`repair-02/cost.tsv`) are u01 10.03 + 2.31 targeted followup and u08 10.29 + 4.64 targeted
followup: 27.27 additional reported agent-minutes, 163.08 combined reported/measured across
all attempts. Parent work, gates, documentation and unreported effort remain unmetered;
tokens are unavailable. These costs are not benchmark throughput or a new projection.
At the accepted second-repair handoff, all 50 selected stamps were fresh: 44 named base `45f98fbf5`; six retained `257e89955` because their
implementation source is byte-identical. Nine records were restamped in this repair; selected
record `004E7FE0` received a body-only correction without a unit redo or stamp change.
Q1174 and Q1209 are answered; the accepted selected result is in the second-repair row above.

The returned u03 redo is separate from that accepted slice: a fresh native-first verifier
reread the locked 12 records and 664 instructions. Its 35 gap lines are 31 medium and four
low; all 53 historical items and 12 writer audits (111 omission/comment candidates) were
adjudicated. Q1240 is conditional custom Crypt Wizard registration; Q1241 is the authored
nonzero level-up increment. See their function records for evidence and limits.
The Casino Q1237 and finale Q1201 corrections were targeted audits, without a unit redo.
No executable behavior changed and no new native runtime scene was run.
The returned-unit and targeted support reviews were clear. Cost is 8.42 + 5.73 + 0.67 =
14.82 reported agent-minutes; tokens are unavailable, and parent work, documentation and
gates are unmetered. Evidence and pending handback are in
[the redo handback](../build/verification/slice-07-u03-redo/HANDBACK.md).
