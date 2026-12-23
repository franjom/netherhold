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
- **The verifier is read-only.** It writes only its stamp sheet (below), in
  the worktree's git-ignored `build/` folder or outside the clone; the caller
  applies it with `kb stamp`. At most two verifiers at
  once, each with a whole unit of records (owner rule, 2026-09-30).

## How much check a function gets (ADR-0840)

`kb slice` names the next records and packs them into units; `FuncFacts.py`
gives each function's instruction count, which sets its tier.

| tier | instructions | check |
|---|---|---|
| S | up to 40 | **light**: one pass. Read the disassembly whole, compare it with ours line by line, and do step 3 only for a value whose unit could differ. For step 4 name one caller of ours and the test that reaches that caller; `ok` needs it, as for any tier. |
| M | 41 to 250 | the five steps |
| L | over 250, or any dispatcher | the five steps, the jump tables read entry by entry, in a unit of its own (`kb slice` isolates by size only: treat a small dispatcher as L yourself) |

What is not done twice:

- **Our file is read once a unit.** A unit's records name the same file, or
  two at a file boundary.
- **A callee stamped `ok` and not stale is not read again.** Cite its record.
- **A route already walked is cited.** Step 4 walks up only until it meets an
  origin or a function whose stamp names a reaching test.
- **Two readings, then the builder's.** In a deep-check slice two fresh
  verifiers read each unit independently and the caller joins their sheets
  (ADR-0848). The caller reads again only the cited instructions of a
  `medium` or `high` gap, or one the two readings disagree on. The next
  reading belongs to whoever builds the gap, who must read the binary before
  writing code.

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
- **What the KB already knows about what the function touches.** Search
  `docs/research/` (`kb_search`, then grep) for the lists it walks or sits on
  and the pass that calls it, the object, room and creature types it tests,
  and each field it reads or writes. Do this before you write `ok`, "unread"
  or "nothing reaches it". Ask two things of each hit: does it answer what
  you left open, and does it say ours keeps that thing differently (a virtual
  object, a live count, another order)? A hit that shows a difference is a
  gap; settle a doubtful one in the binary. The `note` ends with
  `KB search:`, the terms and the records or documents that mattered, or
  `nothing`. In slice 09 a boulder's list order was called unread though
  `004B7830` gives it, and a tile test was stamped `ok` though
  `room-pillar-obstacles.md` says ours does not store room pillars.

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

## The stamp sheet (the verifier)

One file a unit, at the path the caller gives (`build/verification/<run>/uNN.sheet`
in the worktree, which git ignores), in
the form `kb stamp` reads: one block a record, blocks parted by a blank line.

```
record: 004B2030
commit: 4b44cc7d7
verdict: not-ok
reach: StepBackTests.AFighterSlidesBack (melee through the turn)
gap: Q947 medium: the step back is not summed into the pass
gap: @egg medium: a slapped object that is not an egg keeps its impulse
gap: @lesser low: the debug arm at 0x004B2A10 is not built (proposed won't build: it writes MESSAGE.LOG)
implements: src/DK2.Simulation/CreaturePhysicsRules.cs
note: 41 branches: 36 ours, 2 deviations (ADR-0594), 3 gaps. Inputs agree. The gaps show at 0x004B2411 and 0x004B2A10.

row: @egg **Does a slapped object that is not an egg move?** | Yes: `0x004B2411` spends the impulse on any object; ours moves eggs only. | A test that slaps a gold pile.
row: @lesser **Which lesser arms do the physics records leave out?** | They are listed on the records' `gap:` lines. | Each built or declared.
```

- `commit`: the commit whose code was read, nine hex digits or more.
- `verdict`: `ok`, `not-ok` or `not-needed <reason>`.
- `reach`: the test or replay that enters at the origin, or the caller it is
  reached through and the test that reaches that caller, or `none` (then it
  is a gap, and `kb stamp` refuses `ok`).
- `gap`: an existing row (`Q947`) or a label (`@egg`) for a row this sheet
  opens. The text starts with `high:`, `medium:` or `low:` and names the
  scene and the addresses; `kb stamp` refuses one without the prefix. **A gap a player would notice gets its own row;
  a unit's lesser gaps share one row** (`@lesser`). A row already open for
  the same hole is cited, not copied.
- `row`: `@label **Question?** | what is known | how to close`, under 800
  characters with its number and prefix. A bar inside a cell is written `\|`.
- `implements`: a file that mirrors the function and the record does not name.
- `note`: what a later reader needs: the branch counts, what the record had
  wrong, where each gap shows. It becomes a body paragraph marked "read once".
- A sheet cannot say "won't build": only the owner decides one. Propose it in
  the gap's text, on the unit's shared row. A `won't build` already on the
  record is kept when the record is stamped again.
- No listing and no decompiler text in a sheet (ADR-0046): addresses, numbers
  and our own words.

A claim in the record that the binary contradicts is not a sheet line: the
verifier names it in `note`, and the caller corrects the body sentence by hand.

## Applying it (the caller)

```
dotnet run --project src/DK2.Tools -c Release --no-build -- kb stamp build/verification/<run>/u03.sheet --agent codex
```

`kb stamp` numbers the new rows after the highest number in any worktree,
writes the `verified:` and `gap:` lines after the `implements:` lines, sets
the status the verdict gives (a record with an open gap is PARTIAL, one with
none is BUILT), adds the note and a History line, and writes nothing unless
every record then passes the record rules and its stamp is fresh.
`--dry-run` shows what it would write. The stamp's own syntax, for a hand
edit (do not use `kb_upsert` for it):

```
verified: 2026-12-16 6d2fca767 not-ok
gap: Q947 high: the step back moves outside the pass, past the step tests
gap: won't build: the debug arm writes MESSAGE.LOG
```

- The stamped commit must already hold the code that was read: a stamp
  written in the same commit as a change to the mirroring files is stale at
  once. So a fix and its stamp are two commits. A commit that changes both a
  stamped record and the code it names removes the `verified:` and `gap:`
  lines; the next check puts a stamp back. After a rebase or squash, stamp
  again at the rewritten commit.
- `kb check` rejects a malformed stamp, a BUILT record with a `not-ok`
  verdict, a stamped PARTIAL record with no gap or with `not-needed`, and a
  gap that names no question row. It reports stamps gone **stale** (a file on
  the `implements:` lines changed after the stamped commit) and fails on one
  only when the change touches that record. `kb verified` lists every not-ok
  and stale record.
- **A stale stamp** is renewed cheaply: read `git diff <stamped commit> HEAD`
  for the record's files. If no hunk touches the code that mirrors the
  function, write a sheet with the same verdict and gaps at the new commit.
  If one does, check the changed branches only.

## What a stamp commit needs, and what it does not (ADR-0840)

A commit that only stamps records (records, question rows, no code) needs the
two gates, which the commit hook runs: `kb check` and `docs`. It does not need
a separate reviewer (the verifier was the independent reader), the documenter
(unless a sentence outside the records was found wrong) or the test suites
(no code changed). Everything else keeps the full order in AGENTS.md.

Do not fix a gap in the change that stamps it. The stamp records what the check
found; the fix is its own task. The fix's reviewer checks the changed branches
again, and that is the new stamp's check: no third reading.
