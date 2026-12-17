---
name: verify-function
description: Deep-check one DKII.EXE function record against our code and stamp it verified - re-read the whole function from disassembly, map every branch to our code, trace who writes each input, prove a real input reaches our code, then write the verdict and gaps into the record. Use when a record is to get or renew its `verified:` stamp, when `kb check` reports a stale stamp, and when the owner finds a bug in an area whose records say BUILT.
---

# Deep check of one function record

A record says what a function does and that we built it. This check asks two
things nobody asked before 2026-12-16: was **all** of it built, and can a real
game **reach** what was built. The decision is ADR-0833; the stamp's syntax is
at the end.

## Who runs it

- **The verifier is not the builder.** The session that wrote or last changed
  the mirroring code does not check it. Use the `reviewer` subagent, or the
  other agent (Codex for Claude's code, Claude for Codex's).
- **Brief it with the address and our files, not the conclusion.** Give the
  function address, the record's `implements:` paths and the checkout to read.
  Do not say what the function is believed to do, what bug is suspected, or
  what a fix branch changed.
- **The verifier is read-only.** It writes its report outside the clone; the
  caller writes the stamp. At most two verifiers at once, each with a whole
  unit of related records (owner rule, 2026-09-30).

## The five steps

Do them in order. Do not open the record, the research notes it links or the
open questions before step 5: a verifier who reads the conclusion first
confirms it.

### 1. Read the whole function

Decompile it (pyghidra-mcp, binary `/DKII.EXE`), then disassemble the body from
its entry to its last `RET`, in windows if it is long, until every instruction
has been seen. The decompiler is a draft; the disassembly decides.

List **every branch**: each conditional jump, each switch arm (read the jump
table itself, and the byte table in front of it if there is one), each early
return, each loop exit, each call whose result is tested. Number them. A
function with a 40-arm switch has at least 40 rows.

Note the argument count (`RET n`, the callers' pushes) and what `ECX` holds at
the narrowest caller. The traps list in `.claude/agents/reviewer.md` applies.

### 2. Map every branch to our code

For each row of step 1 write one of:

- **ours** `path:line`: the C# that does what the branch does. Read it, do not
  grep for a name. Check the comparison (`JL` against `JLE`, signed against
  unsigned), the order of side effects, the units and the rounding.
- **deviation**: we differ on purpose, and a comment, ADR or record line says
  so. Name where.
- **gap**: nothing of ours does it, or ours does something else, and nothing
  declares it.

Search beyond the `implements:` files before calling a gap: the code may live
somewhere the record does not name (that is a finding about the record, not a
gap).

### 3. Trace the inputs

For every argument, field and global the function **reads**, find who
**writes** it in DKII.EXE (the loader, a caller, another system) and in what
unit, then find who writes ours. `list_xrefs` on the field's accessor or the
`ghidra-queries` skill's field scans give the writers.

A value is right only if both ends agree. On Level 6b the time limit ran four
times too fast: the dispatcher used the value as it found it, which is what the
binary does, and nobody had checked that DK2's loader (`0x0050B5B0`) converts
seconds to turns for trigger types 16 and 23 before the dispatcher sees it.
Each record was right; the pair was wrong.

### 4. Prove a real input reaches it

Walk **up** from our mirroring code through its callers until you reach an
origin a real session produces: a pointer or key event in the presentation
layer, a player command, a level file read from the install, or the turn
itself. Name each link as `path:line`. Then check the links against the
binary's own route: what calls the function in DK2, and from which input.

Then name **one test or replay that enters at that origin**: a behaviour test
driven by commands or a journal, a scenario, a campaign level load, a recorded
owner session. A unit test that calls the rule directly does not count: the
Prison Door Bar click (`0x004075E0`, action `0x7C`) was built and unit-tested
while the hover picker excluded the bar, so no click could post the command.

The origin is where DK2's own route to the function starts: a game-action
handler is reached by its action, so a test that posts our command enters at
its origin; the hand's click handler is reached by a click, so only a test
that goes through the pointer **and the real pick** does. In the pilot a
static read of the click path counted the bar's arm as ours, because every
link existed: the picker simply never offered the bar. So for anything a
player points at, find the picker's own list of what it offers and check the
thing is on it, and prefer evidence that ran: the line coverage of a recorded
owner session shows which of our lines real play reached.

If no input can reach our code, or no test enters at the origin, that is a gap.
A gap that lies in a caller or a callee goes on that function's record, not
this one's.

### 5. Verdict, and only now the record

Read the record, its History and the notes it links. Compare:

- **A claim the binary contradicts** is a finding against the record.
- **A hole the record already admits** ("not modelled", "ours skips", "not
  built", "unperformed") is a gap like any other. It needs an open-question
  number or a "won't build" reason: a gap written into a record and tracked
  nowhere is how the step back through the Prison bars stayed broken
  (`0x004B2030`).
- **Two records that disagree** about the same value: name both.

Then the verdict:

| verdict | when |
|---|---|
| `ok` | every branch is ours or a declared deviation, every input agrees at both ends, and a real input reaches it |
| `not-ok` | at least one gap |
| `not-needed` | there is nothing of ours to hold against it (the record is READ and nothing depends on it, or the function is a plain accessor); say why |

Rate each gap by what a player would notice, in one sentence that names the
scene: "a fighter knocked back beside a Prison lands inside the cell". A check
of functions sees rules, timing and state. It does not see how the game
**looks**: the wrong model on the torture chair passed a test that compared the
animation name. Say so when a function draws, animates or plays sound, and name
the gap as presentation, to be settled by a side-by-side capture.

Confidence does not move on a reading alone: CONFIRMED needs the running game.

## The verifier's report

One file per record, outside the clone, in this shape:

```
address, name, checked commit, started and ended (clock time)
verdict
branches: listed / ours / deviation / gap
branch table: # | binary (address, condition) | ours path:line, deviation or GAP
inputs:       input | DK2 writer (address, unit) | our writer path:line | agree?
reach:        origin -> ... -> our code, each link path:line; the test or replay that enters at the origin
gaps:         what a player sees | binary evidence | our path:line | already written in the record? | tracked by Q?
record:       claims the binary contradicts; disagreements with other records
suspected DK2 defects (AGENTS.md, Fidelity)
```

## Writing the stamp (the caller)

Edit the record file; do not use `kb_upsert` for the stamp.

```
verified: 2026-12-16 6d2fca767 not-ok
gap: Q947 high: the step back moves outside the pass, past the step tests
gap: won't build: the debug arm writes MESSAGE.LOG
```

- `verified: <day> <commit checked> <ok|not-ok|not-needed [reason]>`, after
  the `implements:` lines. The commit is the one whose code the verifier read,
  nine hex digits or more, and it must already hold that code: a stamp written
  in the same commit as a change to the mirroring files is stale at once. So a
  fix and its stamp are two commits. A commit that changes both a stamped
  record and the code it names removes the `verified:` and `gap:` lines; the
  next check puts a stamp back. After a rebase or squash, stamp again at the
  rewritten commit.
- One `gap:` line per gap: `Q<number> <what is missing>`, with a row for that
  number in `docs/research/open-questions.md` (take the next free number,
  checked against every worktree), or `won't build: <reason>`. By convention
  the text starts with `high:`, `medium:` or `low:` (the gate does not check it). A gap a player would notice gets its own
  row; a record's lesser gaps may share one. A row already open for the same
  hole is cited, not copied. Only the owner decides a "won't build".
- Say in the record's body, per gap, which addresses show it and whether it
  was read once (the verifier) or twice (the caller read the cited
  instructions again). The verifier's report is not kept.
- A record with a `not-ok` stamp is not BUILT: set PARTIAL, or build the gap
  and check again. `ok` takes no open gap.
- Add a History line dated that day: who checked, the commit, the verdict, the
  test or replay that reaches it, and each gap in a few words.
- Run `dotnet run --project src/DK2.Tools -c Release -- kb check`. It rejects a
  malformed stamp, a BUILT record with a `not-ok` verdict, a stamped PARTIAL
  record with no gap or with `not-needed`, and a gap that names no question row. It reports stamps
  gone **stale** (a file on the `implements:` lines changed after the stamped
  commit) and fails on a stale stamp only when the change touches that record:
  check it again, or remove the `verified:` and `gap:` lines. `kb verified`
  lists every not-ok and stale record.

Do not fix a gap in the change that stamps it. The stamp records what the check
found; the fix is its own task, with its own review, and a new check after it.
