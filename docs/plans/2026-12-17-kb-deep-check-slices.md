---
systems: [tooling-process]
---
# Deep-checking the function records, one slice of 50 at a time

**For:** the agent that runs a slice (Codex for slice 2). **Reviewed by:** the other agent (Claude), then the owner.

**Goal.** Every BUILT and PARTIAL function record carries a `verified:` stamp, so a record's status can be
trusted: BUILT means mirrored whole and reached by a real input, PARTIAL lists what is missing, and every
missing piece is tracked. This plan runs **one slice of 50 records** and stops. The owner starts each
further slice.

**The method is not in this file.** How one function is checked, the stamp sheet's form and what a stamp
commit needs are in `.agents/skills/verify-function/SKILL.md`; the decisions are ADR-0833, ADR-0840 and ADR-0848.
Read the skill before step 1. This file is the order of work.

## What you must not do

- **Do not fix anything.** No change under `src/`, `godot/` or `tests/`. A slice changes function
  records, `docs/research/open-questions.md`, and at the end one table row in
  `docs/VERIFICATION_SWEEP_PLAN.md`.
- **Do not decide a "won't build".** Propose it in the gap's text; the owner decides.
- **Do not raise a confidence level.** A reading is never CONFIRMED.
- **Do not check a record yourself if this session built or changed its code.** Verifiers are fresh
  `reviewer` subagents (`.codex/agents/reviewer.toml`), at most two at once.
- **Do not let a verifier read the record first.** Its brief holds addresses and file paths only.
- No decompiler text or listing in the repository or in a sheet (ADR-0046). Do not push. Do not merge to
  master: the reviewer of the slice does.

## 0. Set up (once a slice)

1. From master, make a worktree and branch: `.claude/worktrees/kb-slice-NN`, branch `kb/slice-NN`
   (`NN` is the slice number; the pilot was 01). Make the run folder `build/verification/slice-NN/`
   in it (git ignores `build/`). Sheets, briefs and the cost log go there and nowhere else.
2. **Pin the base:** run `git rev-parse --short=9 HEAD` in the new worktree before any commit and
   write the answer to `build/verification/slice-NN/BASE`. Every brief and every sheet of the slice
   uses this one commit. Never a later HEAD: after unit 01 commits, HEAD is a slice commit that a
   rebase would remove, and every stamp naming it would go stale. A stamp needs 9 or more hex digits.
3. `dotnet build DK2.slnx -c Release`. Then, with `K` standing for
   `dotnet run --project src/DK2.Tools -c Release --no-build -- kb`: `K slice --count 1` must print
   a slice, not a usage line (otherwise master lacks ADR-0840's tools: stop), and `K check` must say
   "no findings". Note the line it prints with the `verified` counts.
4. Read the shared memory graph entry `kb-verified-stamp-pilot` for owner decisions made since this
   file. If you cannot reach the memory server, say so in the hand-back and go on.

## 1. Pick and size the slice (no agent reads anything yet)

```
K slice --count 50 --addresses build/verification/slice-NN/addrs.txt
python tools/ghidra/ghidra.py --agent codex FuncFacts.py <absolute path>/build/verification/slice-NN/facts.json <absolute path>/build/verification/slice-NN/addrs.txt
K slice --count 50 --facts build/verification/slice-NN/facts.json > build/verification/slice-NN/units.txt
```

`units.txt` is the slice: units in order, each record with its tier (S, M, L), instruction count, status,
name and the file it is checked with. Do not reorder it, drop records from it or add to it. If a record
shows tier `?`, Ghidra has no function at that address: leave it out of its unit and list it in the
hand-back note.

## 2. Check each unit (two independent verifiers a unit, ADR-0848)

For each unit, write `build/verification/slice-NN/uNN.brief.md` from this template and start two
fresh `reviewer` subagents with it at the same time, A and B, one unit at a time (they are the two
subagents AGENTS.md allows). Neither sees the other's sheet. Change only the bracketed parts; the
sheet path is `uNN.a.sheet` for A and `uNN.b.sheet` for B.

```
Deep-check these function records. Follow .agents/skills/verify-function/SKILL.md exactly:
the tier beside each address says which check it gets (ADR-0840).
Checkout to read: [absolute path of the worktree], at commit [the commit in BASE].
Read the code as it is at that commit; the slice's own commits change no code.
Do not open docs/research/functions/, the notes or the open questions before step 5 of each function.

[one line per record from units.txt:  ADDRESS  tier  our file(s)]

Write one stamp sheet for the whole unit to [absolute path]/build/verification/slice-NN/uNN.[a|b].sheet,
in the skill's form, with commit: [the commit in BASE] on every record, and nothing else anywhere. Lesser gaps of this unit share one row, label @lesser.
End your reply with: records checked, verdict counts, minutes spent, and any function you could not read.
```

Record in `build/verification/slice-NN/cost.tsv`, one line a verifier: unit and A or B, records, instructions, tokens
the verifier used, minutes. If your harness does not report tokens, write `-` and keep the minutes.

If a verifier cannot reach the binary, stop the slice and say so. Do not let it check from the record.

## 3. Adjudicate and apply (the caller, per unit)

0. **Join the two sheets** into `uNN.sheet`, record by record, without reading the binary yet:
   - the verdict is `not-ok` if either says so; `not-needed` only if both do;
   - every gap of either sheet is kept; a difference both name is one line, at the higher severity,
     with the clearer text;
   - where one sheet names a `medium` or `high` gap and the other's note says that branch matches,
     step 2 below settles it in the binary; a `low` gap of one sheet is kept without a read;
   - both `note`s are kept, joined.
1. `K stamp build/verification/slice-NN/uNN.sheet --agent codex --dry-run`. Fix what it refuses in the
   sheet (a row over 800 characters, a label with no row), not by hand in the record.
2. **Read again only `medium` and `high` gaps**: for each, disassemble the addresses its text cites and
   read our lines it names. If it holds, leave it. If it does not, delete or correct that gap line in
   the sheet and say so in the `note`. Do not re-read `low` gaps, `ok` verdicts or the branch counts.
3. If two units' sheets disagree about the same value or the same function, settle it in the binary
   before applying either.
   Then three checks on every record, `low` gaps included (slices 05-07 and 09 failed on these):
   - each item the record's History or body lists as unchecked, untested or open becomes its own gap
     line, or the `note` says which binary address and our line close it;
   - a gap worded as presentation, audit-only or cosmetic is read once more for a simulation effect
     (a random draw, a timer, a field another function reads). If it has one, the gap says so and is
     at least `medium`; "presentation" is only for what changes no game state;
   - the `note` ends with the skill's `KB search:` line (step 5). Without it, or where the note or a gap
     says "unread" or "nothing reaches it", run that search yourself before applying: a hit that shows
     a difference becomes a gap, and an `ok` record is not stamped until its search is done.
4. `K stamp build/verification/slice-NN/uNN.sheet --agent codex`, then `K check`.
5. If the verifier's `note` says the record's body states something the binary contradicts, correct
   that sentence in the record by hand and add nothing else.
6. Commit the unit: only the record files and `docs/research/open-questions.md`, named one by one.
   Do not run `K index` and do not touch `INDEX.md`. `K check` prints notes naming files that cite
   a stamped address and are not in the change: a stamp-only commit may leave them (ADR-0840). Message:
   `stamp unit NN of deep-check slice NN`, ending with your `Assisted-by:` line. The hook runs the gates; no suite run, no documenter, no separate reviewer (ADR-0840).

## 4. Close the slice

1. `K verified` and `K check`: no findings; the `verified` counts moved by the slice's records.
2. Add one row to the cost table in `docs/VERIFICATION_SWEEP_PLAN.md` section 8: slice, records, units,
   verifier tokens, minutes, tokens a record, verdict counts, rows opened. Commit it.
3. Write `build/verification/slice-NN/HANDBACK.md`: the commit range; the counts; every `medium` and
   `high` gap in one line each with its row; records left out and why; anything a verifier marked as a
   suspected DK2 defect (do not file it: AGENTS.md, Fidelity); what cost most and what you would change
   in the tier limits or the unit budget.
4. Add an observation to the memory graph entry `kb-verified-stamp-pilot`: slice NN done, branch, range.
5. Stop. Do not start slice NN+1.

## Stop and ask the owner when

- `K slice` prints fewer than 50 records, or a record whose file is outside `src/`.
- More than one unit in three ends with a verifier that could not finish.
- A verifier reports a `high` gap that looks like a crash, a lost save or a broken level: report it at
  once; do not wait for the end of the slice.
- Master moved under you and `K check` now fails for stamps you wrote: follow "A stale stamp" in the
  skill for those records, once; if it happens twice, stop.

## How the slice is accepted (the reviewing agent)

1. `K check --since <base>` and `K verified` on the branch.
2. Read `HANDBACK.md` and `cost.tsv`; compare tokens a record with the pilot's 68,000.
3. Pick five records of the 50 without looking at their sheets (one L or the largest M, two M, two S)
   and check them blind with a fresh verifier. A record whose blind verdict differs, or that misses a
   `medium` gap, sends its whole unit back. Two such units reject the slice: nothing merges; the
   caller redoes the sent-back units in full and runs the three checks of section 3 step 3 again over
   every other record of the slice, then hands back, and the reviewer samples five fresh records.
4. Merge the branch to master with `--ff-only`, rebasing first if master moved. The stamps name
   the base commit, which is on master, so a rebase leaves them valid; any stamp `K check` then
   calls stale had its code changed on master since the base and is renewed as the skill says.
5. Tell the owner, in plain language: what the slice found, what it cost, what should change.

## After the last slice: sort the READ records

The owner added this step on 2026-12-28. It starts when the last slice is merged.

**Why.** The slices cover BUILT and PARTIAL records only. On 2026-12-28 another 2,310 of the 4,145
records were READ: read, with no code of ours linked. Most are probably helpers, but some hide
missing behaviour (the camera in a saved game, Q1919, was found by chance) or code of ours that was never
linked. The slice numbers say nothing about them.

**What.** Each READ record gets one label and one line of reason. This sorts; it does not verify.

| Label | When | Then |
|---|---|---|
| not needed | allocation, teardown, a plain accessor, or an inner part of DK2's graphics, sound, network or library code whose effect ours gets another way | the reason names that other way, or says why no player can tell |
| already covered | code of ours does it | name the file and method; the record becomes PARTIAL and joins a later slice |
| missing behaviour | a player could notice the difference, or the simulation state could differ | a question row, and a full check by the skill |
| unsure | the record is too thin to tell | read the function again, then label it |

- "Not needed" is never the label for want of evidence: that is "unsure".
- An intended omission of something a player can notice is "missing behaviour"; only the owner decides a "won't build".
- Sort by subsystem, callers and callees together, from the record, its callers and our code. Open the
  binary only when those do not settle it.

**First a trial of 100 records**, drawn at random over all subsystems. A second reader labels 20 of them
blind. Report to the owner the count of each label, how often the two readers agreed, every record that one
of them called missing and the other did not, and the tokens a record. The owner then decides whether
to sort the rest, and how the labels are stored: `kb check` refuses a `gap:` line on a record without a stamp, and a
`not-needed` stamp must not claim a deep check that was not made. Until then the labels stay in
`build/verification/read-sort/`.

**Not covered:** functions of DKII.EXE without any record. The trial's report counts them.

## Done when (a slice)

All 50 records of `units.txt` carry a fresh stamp or are listed as left out with a reason, `K check` has
no findings, the cost row and `HANDBACK.md` exist, and the branch is unmerged and unpushed.
