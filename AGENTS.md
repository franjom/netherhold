# Dungeon Keeper 2 Reimplementation

## Mission

Create a behaviorally faithful reimplementation of Dungeon Keeper 2
using C# and Godot.

## Critical rule

Do not invent original DK2 behavior when it can be researched.

Distinguish, on the one scale that research notes, function records and code share
(ADR-0642):

- CONFIRMED: seen in the running game (owner observation, stopwatch, native capture)
- STRONGLY INFERRED: read in the binary or the shipped data
- HYPOTHESIS: fits the evidence, with a step nobody read
- UNKNOWN: DK2's answer is not known
- DISPUTED (function records only): two readings conflict

## HARD RULE: native evidence lives outside the clone

The native full-state captures in `reverse-engineering/dk2runs/` and their replay rig were
emptied during the 2026-10-18 worktree cleanup and had no backup. They cannot be rebuilt
from the repo.

- **Where it lives:** evidence that cannot be regenerated from the repo goes in
  `F:\DK2Evidence\`, outside every git checkout. That covers native captures, packet logs,
  capture extracts and replay rigs. Never keep the only copy under a gitignored path in a
  clone or worktree.
- **Add only:** agents may add new files to it. They never move, rename, delete, overwrite
  or bulk-clean anything there.
- **No links:** no junction or symlink between a clone or worktree and the evidence folder,
  in either direction. Pass its path explicitly instead.
- **Cleanup needs approval first:** before removing a worktree or folder, or running any
  bulk delete, list every path it will remove, including ignored files. Then wait for the
  owner's approval in that conversation; a cleanup approved earlier does not cover a new one.
- **Copies are verified:** a copy taken out of a worktree is checked by SHA-256 before the
  source is removed, and the original stays until the owner confirms.

## Existing research

**The binary is the primary source. Go to Ghidra when in doubt.**
(Owner, 2026-09-04.) `DKII.EXE` is the actual DK2: every other written source is
somebody's reading of it. So when a question is open, decompile before you
infer, and before you take a community document's word for it.

Before implementing DK2 behavior, check, in this order:

1. **The binary, via Ghidra** — `reverse-engineering/README.md` has the method
   and ADR-0046 has the rule. Facts may cross into `docs/research/`; decompiler
   output may never cross, anywhere, at all. Setup (since 2026-09-25): Ghidra
   **12.1.4** at `D:\Ghidra\ghidra_12.1.4_PUBLIC`, the one project `D:\Ghidra\DK2_RE`, cloned per run,
   scripts run as **PyGhidra (CPython 3)** through `pyghidraRun.bat -H`. 12.1
   ships no Jython. The command and the porting notes are in
   `docs/RESEARCH-QUEUE.md`, *How the binary work is done here*. The
   repeatable queries are the `ghidra-queries` skill
   (`.agents/skills/ghidra-queries/SKILL.md`): the runner
   `tools/ghidra/ghidra.py --agent <you>`, the script catalogue and the traps,
   and (since 2026-09-30) the pyghidra-mcp server, one per agent on its own
   project copy, which the client spawns itself through
   `tools/ghidra/mcp-serve.py --agent <you>`.
2. **The shipped data files** — also the actual DK2, and cheaper to read.
3. **Original game experiments** — the running install is the oracle for
   anything observable, and it outranks a misread disassembly. The owner's
   memory of play is not an experiment: where it disagrees with what the binary
   says, the binary wins (owner, 2026-10-09). Record the recollection beside the
   reading, and do not build on it against the binary. To stage a situation
   no shipped level has, build a test level, play it and record it:
   `tools/levelgen/README.md`.
4. **OpenKeeper** — cloned at `D:\OpenKeeper`. GPLv3: facts only, with
   project acknowledgment in `THIRD-PARTY-NOTICES.md`, detailed provenance in
   `docs/research/`. Its pull requests are reviewed
   against this repo on the owner's say-so; a SessionStart hook asks on
   Wednesdays and Fridays. After a review, write the highest PR number
   reviewed to `tools/openkeeper-review/last-reviewed.txt`.
5. **Flame** — cloned at `D:\Flame` (pinned `f6e2a3d`, 2026-03-01).
   **Unlicensed: no reuse rights at all**, so facts only and *never* one of its
   identifiers in `src/`, `tests/` or the Godot adapter, comments included
   (`FlameIdentifierTests`); documents may *cite* a Flame name as Flame's
   (ADR-0080). Best for **structure** — struct
   layouts, vtable membership, cross-references — and measurably weak on
   creature behaviour: it names only 34% of the symbols in the address range
   where creature state, jobs and needs live. Use it to find and to confirm, not
   to answer. `DK2_REIMPLEMENTATION_PLAN.md` §2.2.1 has the measurements and the
   working recipe.
6. Ember
7. DK2 reverse-engineering documentation, and the DK2 wiki (CC BY-SA: facts in
   our own words with citations, never its prose)

## Library and tool documentation — use Context7

For how a **library, framework, SDK or tool** works, query Context7
(`resolve-library-id`, then `query-docs`) before answering from memory:
training data lags releases. That covers .NET and C# APIs, xUnit, YamlDotNet,
Godot (the adapter, packages, editor scripting), Ghidra's scripting API,
BenchmarkDotNet, and dotnet/git CLI flags.

It is **never a source for DK2 behaviour**: that order is the list above. Skip
it for this repo's own code, for refactoring, and for general programming
questions. If Context7 has nothing for a tool, say so and read the tool's own
docs.

## C# code navigation — use the LSP tool

The `LSP` tool (deferred: load it with `ToolSearch select:LSP`) runs Roslyn on
the solution, and was checked working on 2026-10-02. For "who calls this" or
"who uses this", prefer `findReferences` over grep: grep for `Name(` misses any
use without the bracket (a delegate, a `<see cref>`), and `findReferences` does
not.

**The first cross-file query of a session can be incomplete.** Until Roslyn
has loaded the solution, `findReferences` returns only same-file hits and
gives no warning. Run one `workspaceSymbol` query first, then trust the
results.

## Large output — use context-mode

**This applies to every agent: the main session, every subagent (reviewer, documenter,
godot-developer, Explore, general-purpose and any other) and Codex.** Context-mode is the
default for anything that produces more than about 20 lines: builds, test runs, `kb check`,
docs gates, DK2.Tools dumps (`kwd triggers`, `kwd things`), Ghidra or decompile listings,
capture CSVs, logs, git log or diff over many files, searches across the tree, and web pages.
Run it through `ctx_execute` and print only the answer (the counts, the failing test names,
the matching lines), not the raw output. Plain Bash, PowerShell, Grep and Read are for
small, known-size output and for edits. When you brief a subagent, say so in its prompt, and
when you write or change an agent definition in `.claude/agents/`, list the context-mode tools
in its `tools:` line.

context-mode is the local Claude Code plugin (`context-mode`, tools named
`mcp__plugin_context-mode_context-mode__*`); the Docker copy is gone, so ignore any
`MCP_DOCKER__ctx_*` tools still offered. `ctx_execute` runs code (shell, PowerShell, Python,
JavaScript) on the host in the project directory, so `dotnet`, the built DK2.Tools and the
game install under `E:\` are all reachable, and only what the code prints comes back; it also
takes a file through its `file` argument. `ctx_batch`, `ctx_index`, `ctx_search` and
`ctx_stats` are deferred: load them with `ToolSearch`. Use them when a command or file would put
far more into context than the answer needs: a build or test log, a decompile, a capture CSV, a
sweep across many files, a web page. Process it there and print only the lines that matter.

The plugin's hook redirects large Bash, PowerShell and Grep calls to `ctx_execute`. It needs
Node 24.15 or newer; on an older Node the hook still blocks those tools while `ctx_execute` is
missing, so stop and tell the owner rather than work around it. Run `ctx_doctor` after a
context-mode error; do not call `ctx_purge` or `ctx_upgrade` unless the owner asks. Its index is
a cache, not memory or evidence; the memory graph and `F:\DK2Evidence` keep those roles.

## Blender MCP

The `blender` MCP server (mcp-for-blender, configured for Claude Code and Codex) controls a
running GUI Blender: scene inspection, viewport images, and Blender Python in the live session.
Use it for interactive asset work and for checking a result by eye. Start Blender (the add-on
serves `localhost:9876`), then start the session. **One agent drives Blender at a time**: both
clients connect to the same scene. Inspect and `look` after each change. Put anything repeatable
(generation, validation, export) in a committed script under `tools/blender/`, not in a chat
session. Never edit or save the owner's open file without asking. Setup, versions,
concurrency and troubleshooting: `tools/blender/MCP.md`. Asset work follows
`docs/ART_DIRECTION.md` and `docs/ASSET_PIPELINE.md`.

## Gameplay footage tools

A YouTube Data API key (`YOUTUBE_API_KEY`, user environment), `yt-dlp` and `ffmpeg` are set up
for strategy notes from human play, to build a more capable, more challenging bot, not to
train an AI model on anyone's videos. **The key is a secret: never print, log or commit it.**
**HARD RULE: never name a footage author.** No creator, streamer or channel name or handle in
the repository, commits, KB, notes, reports or summaries; use source numbers (`S1`, ...); only the
owner keeps the mapping, outside the clone.
Footage is not evidence of DK2 behaviour. Video and frames need the creator's permission and
stay outside the clone. Setup, rules and sources: `tools/footage/README.md`.

## Architecture

Keep simulation independent of the engine. Godot is the presentation adapter.

A HUD panel's logic lives in `DK2.Presentation` as a draw list. ADR-0805 defines
where shared code and adapter code belong.
The Godot project and its toolchain are in `godot/` (`godot/README.md`, ADR-0810).

## Original assets

Original DK2 assets may be used for development/reference.

Do not assume they are redistributable.

All asset access must go through an abstraction layer.

## Visual fidelity

**Preserve design. Increase fidelity.** For animation: **preserve motion,
modernize representation.** Original DK2 visual design is the source of truth
for graphics exactly as original DK2 behaviour is for gameplay: modern assets
and Godot rendering re-express it and never redesign it, and photorealism is
out of scope. Before creating, generating or reviewing any modern asset, read
`docs/ART_DIRECTION.md` (the standard) and `docs/ASSET_PIPELINE.md` (how assets
are made and checked). ADR-0242.

## Fidelity

Do not "fix" strange DK2 behavior without documenting the deviation.

**Suspected original defects (issue #2).** If DKII.EXE does something that looks
unintended, record it as a candidate and keep reading. It is not a conclusion, and you
must not fix it on your own.
- **Mark it** in the function's record body with a line starting `Suspected DK2
  defect:`, followed by `DK2-NNN` once it is filed, or `unfiled`. Add one sentence and
  the addresses. One grep for that phrase lists every candidate.
- **Watch for these patterns:**
  - a game turn stored where a countdown is read, or the reverse (DK2-020);
  - a field set on one path and cleared on only some exits;
  - a loop waiting on a callee that can refuse (DK2-017);
  - a remainder dropped by integer division (DK2-019), or signed and unsigned mixed;
  - a check every sibling arm makes but one;
  - a variable loaded from data and never read;
  - the manual contradicting the binary.
- **File it** in issue #2 only after an independent `reviewer` agrees, in the
  DK2-017 to DK2-019 entry format. Its status is binary-read or reproduced, and its
  disposition is *defer*.
- **Build the defect, do not fix it (ADR-0783).** Implement DK2's defect as DK2 does
  it, so runs stay comparable with DK2. You may comment the mirroring code with its DK2
  number. Fixes wait until the owner declares the game complete. Tracking does not wait:
  mark and file a defect when you find it.
- **Check DK2 itself.** When a native capture diverges, also ask whether DK2 is the one
  that is wrong.

## Agent skills

Before starting a task, review the available skill descriptions. Read and follow
each relevant `SKILL.md`; use skills proactively without waiting for the owner to
name them. Shared project skills and their compatibility guidance live in
[.agents/skills/README.md](.agents/skills/README.md), with Claude entry points in
`.claude/skills/`. Explicit owner instructions and this file take precedence
over generic skill guidance.

## AI collaboration — what to record, and how much

The `.claude/agents/general-purpose.md` override, including its Sonnet model selection, is intentional (owner, 2026-10-31).

Do not leave important knowledge only in chat history. **Do not write it five
times either.** Both failures are live in this repo, and the second is now the
bigger one: `docs/` is 4.6 MB of Markdown (roughly a million tokens), one question row was 11,000 characters,
`HANDOFF.md` reached 6,491 lines, and one finding on 2026-09-08 was written into
five files plus its commit message.

### One fact, one home

Every fact has exactly **one** canonical location. Everywhere else links to it.

| what | home |
|---|---|
| a decision, and why | one ADR in `docs/DECISIONS.md` |
| evidence for a DK2 behaviour | one section of one `docs/research/*.md` |
| an open unknown, and how to close it | one row in `open-questions.md` |
| something surprising about *this* code | a comment in the code |
| a tooling, encoding or process trap that cost time | one line in `docs/TRAPS.md` |
| why this change, now | the commit message |
| where the project currently stands | `docs/HANDOFF.md` |
| what a DKII.EXE function is, and how that verdict changed | its record in `docs/research/functions/` |

If you are about to write a paragraph that exists elsewhere, write `see
ADR-0102` instead. A second copy is not emphasis — it is a second thing that
can go stale, and stale claims are this repo's most frequent defect.

### HARD RULE: the function knowledge base is kept current

`docs/research/functions/<ADDRESS>.md` is the one home for what a DKII.EXE
function is, how sure we are, why, and how that changed. **Every new finding
or correction about a function goes into its record in the same change, with
a `History` line dated that day.** A document, ADR or source file that names a
`FUN_` without a record does not pass `dk2tools kb check`, and the commit hook
runs it (`docs/plans/` is exempt: a plan is a process document, not a claim).
Read the record before you decompile: a later session may already have
disputed what you are about to conclude. `implements` names our code that
mirrors the function, not code that consumes its output. Status is READ (not
mirrored, no `implements:`), PARTIAL (our code mirrors part of it) or BUILT
(all of it), and both of those name the code in `implements:`; `kb check`
holds a new or re-headed record to that (ADR-0660).
When a record gains
a reading, `kb check` notes the files that cite its address and are not in the
change: read each one, because code and prose written against the old reading
do not update themselves. `INDEX.md` there is
generated (`dk2tools kb index`); never edit it by hand. The decision is
ADR-0290.

A record may carry a `verified:` stamp from a deep check (ADR-0833): the day, the
commit checked, and `ok`, `not-ok` or `not-needed`, with one `gap:` line per gap, each
naming an open-question row or a "won't build" reason. On a stamped record BUILT means
mirrored whole and reached by a real input, so `kb check` rejects a BUILT record with a
`not-ok` stamp and reports a stamp gone stale when its `implements:` files change. A
record with no stamp has not been checked that way, whatever its status says. The check and the
stamp's syntax are the `verify-function` skill (`.agents/skills/verify-function/SKILL.md`);
whoever built the code does not verify it. A commit that only stamps records needs the
`kb check` and `docs` gates and no separate reviewer, documenter or suite run (ADR-0840).

### Replace, do not append

**The rule that matters most.** It is what produced a 6,491-line handoff and a
question file where 41 rows hold 126 KB. When something supersedes what is
written, **rewrite that place**.

- Do not stack `AMENDED` / `NARROWED` / `HALF ANSWERED` / `CONFIRMED` paragraphs
  onto a question row. Rewrite the row to say what is true now, and what is
  still open.
- Do not leave a wrong claim in place with a correction beneath it. Delete the
  claim; state what is true.
- Do not keep superseded prose "for the record". **Git is the record** — cite
  the commit if an old reading still matters.
- Keep a correction only when the *mistake* has a reusable shape, and keep
  **one sentence** of it, not the narrative.

### Budgets

These are triggers, not style preferences: over budget means the material
belongs somewhere else. They apply to anything you **create or edit** — you are
not required to fix the backlog, but do not add to it.

| | budget | currently |
|---|---|---|
| open-question row | **800 characters** | 548 rows, none over |
| XML doc comment | **12 lines** | worst is 29 |
| inline comment | **6 lines** | worst is 19 |
| comment lines per file | **40%** | worst is 61% |
| commit message body | **15 lines** | the last 25 run 0–10 |
| research doc | **400 lines**, front matter excluded | 2 of 296 over |
| ADR | **50 lines** (amendment **15**) | already met — do not regress |
| `docs/HANDOFF.md` | **500 lines** | 217 |

An ADR carries the decision and the reason. The *evidence* goes in the research
doc. A commit message says why the change was needed, not what the
investigation felt like.

**`dk2tools docs` enforces this.** It checks only what you **changed**, so the
backlog cannot drown the signal, and a whole-file measure (length, comment
ratio) fails only if your change made it worse — a one-line fix to a long
document is not the moment to demand a split. `--all` reports the backlog
(79 items today, mostly oversized comment blocks). `--message <file>` checks
a commit body, for a commit-msg hook. Budgets live in one place,
`DocBudgets` in `src/DK2.Tools/Commands/DocsCommand.cs`; changing one there without changing
this table is a bug.

**Systems (ADR-0643).** `docs/systems.yaml` is the closed list of systems the wiki indexes by. A
research note starts with front matter naming its systems (`---`, `systems: [combat]`, `---`);
an ADR inherits the systems of the notes it cites by file name, or carries `**Systems:** id, ...`
on its status line, which replaces them. `dk2tools docs` fails a note or ADR you add or change
that names no system or an unknown one, an ADR with no status, and any ADR number used twice.
The wiki's index pages, and the simulation read/write matrix (`dk2tools simmatrix`), are generated in CI (`dk2tools wiki`), never committed.

**Install the hook once per clone:** `git config core.hooksPath .githooks`.
CI (`.github/workflows/ci.yml`) builds and tests on Linux and Windows with no DK2 install, and its `docs and kb gate` job reruns the budgets and `kb check` on what each push or pull request adds. The hook catches them before the commit. It **blocks** on a budget
violation and merely **notes** a stale status line — almost every commit changes
one of that line’s numbers, and blocking each one would teach everybody to pass
`--no-verify`, which would switch off the budget check too.

### Traps go where every agent reads them

When a tool, an encoding, a shell quirk or a process step costs you time, add one line to
`docs/TRAPS.md` in the same change, and read that file before long work. Delete the line when
its cause is fixed. TRAPS.md holds only what has burned us.

### Shared memory is the Docker MCP memory graph

Owner rule 2026-10-25: Claude and Codex share one memory, the `memory` server of the Docker
MCP gateway (`MCP_DOCKER`, profile `local`). At the start of a session, read it
(`search_nodes` for the topic, or `read_graph`). Write to it whatever the next session of
either agent needs and the repository does not already record: owner decisions and
preferences, the state of work in progress, where evidence lives. Use `create_entities` for a
new subject and `add_observations` to add a dated fact to an existing one. Delete
observations that turn out to be wrong. Each agent's private memory is not read by the other,
so anything meant for both goes in the graph, and traps go in `docs/TRAPS.md`.

### Every verified task ends with a documentation pass

The order for each implemented task is: implement, run the `reviewer` subagent
(the verifier), fix its objections, then run the `documenter` subagent
(`.claude/agents/documenter.md`), then commit (a commit that only stamps function
records is the one exception, ADR-0840). The documenter rewrites every
document the change made stale and runs the `docs` and `kb check` gates; it
makes no new claim about DKII.EXE. The session that ran the implementation
invokes it (a subagent cannot spawn one, so its caller does), passing the diff
range, a task summary, the ADR/Q/hash numbers, the reviewer's verdicts and the
verification results. Read its edits before staging them by name.

Codex's project definitions are `.codex/agents/reviewer.toml`,
`.codex/agents/documenter.toml` and `.codex/agents/godot-developer.toml`. They use the same canonical role bodies in
`.claude/agents/`; update those bodies rather than copying them into Codex's
files. Use the named roles when the spawn tool supports them. Otherwise read
the matching role file and instruct the spawned agent to read and follow its
complete body before starting. Both passes still require actual subagents; do
not silently replace them with an inline self-review or documentation pass. If
delegation is unavailable, report the limitation before claiming the protocol
is complete.

### What is worth recording

Record: a decision and its reason; a DK2 fact and how it was established; an
unknown and how to close it; a constraint invisible from the code.

Do **not** record: what the code already says; a dead end that taught nothing;
session narrative ("first I looked at…"); reasoning anyone could re-derive in a
minute; how hard or long the work was; the same fact in a second voice.

### Tone

State the fact; do not argue for it at length. Cut:

- rhetorical framing — "the finding worth keeping", "this deserves naming",
  "worth repeating"
- self-narration — "I was wrong", "this cost a day". One sentence, and only
  where the lesson generalises.
- emphasis inflation. If a third of a paragraph is bold, none of it is.
- the same point restated in a second register for effect.

Long-form prose is deliberate in this repo. That is not a licence for length: a
reader must be able to act on a section without reading its history.

## Session handoff

Read docs/HANDOFF.md first: current state, next steps, decisions already made,
environment gotchas, and the research method in use.

It is a **reference, not a log**: state what is true now and let git hold the
history. It reached 6,491 lines of dated session narrative before being cut to
469 on 2026-09-08. Budget 500 lines. Do not append a sitting; edit the section
the fact belongs to.

## Housekeeping

Anything that does not give value goes (owner, 2026-11-28). A finished plan is folded into HANDOFF or an ADR
and deleted in the same change; findings go into the doc they belong to, not a new dated file; run output goes
under the OS temp directory, not the clone. When asked for a cleanup, or when a workstream ends, follow the
`housekeeping` skill (`.agents/skills/housekeeping/SKILL.md`).

## Before changing architecture

Read:

docs/ARCHITECTURE.md
docs/DECISIONS.md

## Before implementing a reverse-engineered mechanic

Read:

docs/RESEARCH_STATUS.md
docs/EXPERIMENTS.md


## Meaningful types over primitives

The simulation is integer-only by decision (ADR-0001) and its records mirror DKII.EXE's byte layout so that Ghidra offsets, the full-state recorder and hash comparisons line up one-to-one. Neither fact is a licence for primitive obsession in the code that *uses* those records. A `byte` that means "player 3" and a `byte` that means "room type 3" must not be interchangeable at a call site.

The rule: **a value that has a domain meaning gets a domain type when it crosses a signature.** Raw bytes and ints may live inside a record that mirrors the binary; they should not travel through rules, systems and commands unwrapped.

Existing types to reuse before inventing anything: `TilePos`, `GameTick`, `Fp32` (DK2.Core), `PlayerId` (a byte converts in, never out by accident; the reserved ids stay in `PlayerIds`), `PlayerMask` (one bit per player), and the enums for kinds and flags (`CreatureFlags`, `RoomTypeId`, `AvailabilityKind`, `MoveOptions`, `ImpTaskKind`, ...). A new `byte kind` parameter beside an existing enum is a defect, not a shortcut.

Where a domain type is warranted:

- **Identity.** Player ids, creature ids, room ids, slot numbers. Two ids of different kinds must not share a type. A sentinel (`-1`, `0xFF`, `0`) belongs on the type as a named member, never inlined at the call site.
- **Position.** One representation per layer. `TilePos` for tile coordinates; a flat tile index only inside grid storage, converted at the boundary rather than by `% world.Width` in callers; sub-tile fixed-point positions as `Fp32` or a named struct, never a bare int pair.
- **Time.** A tick *stamp* and a tick *duration* are different things. Use `GameTick` for stamps. A countdown or an interval gets its own type or, at minimum, a name ending in `Ticks` and never an `int turn` parameter.
- **Quantities.** Gold, mana, health, experience and research points are not interchangeable ints. When a function takes more than one of them, or when arithmetic between two of them would be a bug, wrap them.
- **Flags.** A bitmask is a `[Flags]` enum with the underlying width the binary uses, not a `byte Flags` field with masks in comments.

Where a primitive is the right choice:

- A record field whose offset and width are documented against the binary. Keep the raw type, name it precisely, and convert at the accessor.
- Loop counters, array indices into a local buffer, lengths, and intermediate arithmetic.
- Hot paths where the profiler shows a wrapper costs something. A `readonly record struct` over one field is free in .NET; assert that with a benchmark before choosing the primitive.

Signals that a signature has the problem:

- Three or more adjacent parameters of the same primitive type. Swapping two of them compiles and changes a number silently. Use a struct, named arguments at every call site, or split the function.
- A parameter compared to a magic literal (`owner == 0`, `id != -1`) inside the callee.
- The same conversion (`tileIndex % Width`, `tick - stamp > n`) repeated in more than two callers.

When touching existing code that has the problem, fix the signature you are changing and its callers; do not sweep the codebase. Wrappers go in the assembly that owns the concept (DK2.Core for engine-neutral values, DK2.Data.Model for ids the map format defines, DK2.Simulation for simulation-only state), and stay independent of engine types.

## Write C#, not transliterated disassembly

Owner rule, 2026-11-25. Code that mirrors a DKII.EXE function must read as C# written by someone who understands what the function is for. The binary decides *what* the code does; it never decides how the code looks.

- **No raw shift-and-mask arithmetic at a call site.** `(creature.PosX << 12) + 0x800 - creature.PosX` is a decompiler line. Use the named helper that already exists (`CreatureState.CentreOf`, `Fp32.One`, `Bearing`, `TilePos`), or add one with a name that says what the value means.
- **Name the intent, then cite the address.** A step gets a method or a local whose name states its purpose (`ArrivalFacingPoint`, `IsWithinSeeingRange`, `stillTurning`); the address and the offsets go in the doc comment, not in the expression.
- **No magic numbers.** `0x10000`, `0x30 + 1` and `& 3` become named constants or expressions in domain units (`4 * 4 * Fp32.One`, `SnoreIntervalTicks = 49`).
- **A mirrored defect is still readable.** Say in the doc comment what DK2 meant, what it does instead and that it is built on purpose (ADR-0783), and write the code so the mistake is visible as a mistake (a world position passed where a tile belongs), not as unexplained arithmetic.
- **`unchecked` and wrap-around only where the wrap is the behaviour**, inside the one helper that owns it, with a sentence saying when it is reachable.
- **Reuse before repeating.** If three lines already exist in another system (turn toward a point, force a target), move them to a shared helper and call it from both.

A reviewer rejects a change that breaks these, the same as a wrong claim about the binary.

## C# constructor style and verification

Use explicit constructors for classes and structs, including private test helpers; store captured constructor arguments in private fields. Primary constructors on classes and structs are rejected by `CSharpStyleTests.ClassesAndStructsUseExplicitConstructors`.

Every first-party C# file starts with the three license comments followed by a blank line, including test files and small helper files.

For C# changes, run the Tools suite's `CSharpStyleTests` and the Core suite's `LicenseHeaderTests` before committing or merging, alongside the relevant behavior tests. Both scan source across the repository; a clean build and green gameplay suites do not check these gates.

## Commit messages

- Match the language of recent commits in the repo (`git log --oneline -20`).
- Casing and length after the number: lowercase, one short phrase, no conventional-commit prefix (`feat:`, `fix:`, `chore:`).
- One imperative line. No bullet list unless the change genuinely spans unrelated scopes.
- Describe intent, not mechanics.
- Never include `Co-Authored-By`. For AI-assisted commits add trailer `Assisted-by: <Model>` (e.g. `Assisted-by: Claude:claude-fable-5`).
- Commit as the repository's configured git user. Never set the author or committer to an AI tool (`--author`, `GIT_AUTHOR_*`, `GIT_COMMITTER_*`, `user.name`/`user.email`): GitHub lists that identity as a contributor. `.githooks/commit-msg` and `pre-push` reject it.


# Long-Term Project Goals

The project should be designed with the following long-term goals in mind.

These are **end-state objectives**, not requirements for the initial prototype. Development should proceed incrementally, but architectural decisions should avoid unnecessarily preventing these capabilities later.

---

## Goal 1 — Modern Dungeon Keeper 2 Engine

Create a modern C#/Godot implementation of the Dungeon Keeper 2 game engine.

The engine should reproduce the original game's core simulation, including:

* dungeon construction
* digging
* territory
* rooms
* creatures
* creature AI
* jobs
* needs
* economy
* combat
* spells
* traps
* doors
* heroes
* enemy dungeons
* level scripting
* campaign mechanics
* objectives
* saving/loading

The implementation does not need to reproduce the original source code or internal architecture. The target is **behavioral and gameplay fidelity**.

---

## Goal 2 — Original DK2 Campaign Compatibility

Where technically and legally appropriate, support loading and playing original Dungeon Keeper 2 campaign content.

Ideally, the engine should be capable of consuming original game data such as:

* maps
* terrain
* rooms
* creatures
* objects
* level configuration
* scripts
* objectives
* campaign progression

The long-term objective is to make it possible to take an original DK2 level and run it through the modern engine with minimal manual conversion.

Original DK2 assets may be used during development and testing, subject to applicable rights.

---

## Goal 3 — Modern Rendering of the Original Game

Separate the game simulation from the rendering system so that the original game can eventually be presented using a modern renderer.

The target is a visual presentation that could resemble a hypothetical modern remaster of Dungeon Keeper 2 while retaining the original gameplay.

Potential improvements include:

* modern lighting
* physically based materials
* improved shadows
* ambient occlusion
* modern particle effects
* improved water/lava
* improved visual effects
* high-resolution rendering
* 1440p/4K support
* ultrawide displays
* modern animation techniques
* modern UI

Rendering improvements must not require rewriting the underlying game simulation.

---

## Goal 4 — Replaceable Asset Pipeline

Create an asset abstraction layer that separates game logic from the actual visual and audio assets.

During development, original DK2 assets may be used where appropriate.

However, the engine must not fundamentally depend on proprietary assets.

The long-term architecture should allow:

```text
Game Definition
      ↓
Asset Reference
      ↓
Asset Provider
      ↓
Actual Asset
```

This should make it possible to eventually replace:

* models
* textures
* animations
* sounds
* music
* UI graphics
* effects

with independently created assets without modifying the game simulation.

The project must not assume that original Bullfrog/EA assets can be redistributed.

---

## Goal 5 — High Behavioral Fidelity

Reproduce Dungeon Keeper 2's behavior as accurately as practically possible.

"1:1" should primarily mean **observable behavioral equivalence**, rather than identical source code.

Particular emphasis should be placed on:

* creature decision making
* AI priorities
* job selection
* pathfinding
* combat
* resource calculations
* timers
* cooldowns
* state transitions
* room behavior
* spell behavior
* creature needs
* enemy behavior
* level scripting
* game timing

When the original game exhibits unusual or seemingly incorrect behavior, do not automatically "fix" it.

Instead:

1. investigate it
2. determine whether it is reproducible
3. document it
4. decide whether it should be reproduced

Unknown behavior must be explicitly identified rather than silently invented.

---

## Goal 6 — Automated Original-vs-Modern Compatibility Testing

Build a systematic behavioral testing framework that allows the modern implementation to be compared against the original Dungeon Keeper 2.

The original game should be treated as a **behavioral oracle**.

Create controlled experiments that establish:

* initial game state
* player actions
* simulation conditions
* expected outcomes
* timing
* state transitions
* resource changes
* AI decisions

The modern implementation should be able to run equivalent scenarios.

Over time, build a large regression suite covering the game's major systems.

The long-term objective is to move from:

> "It feels like DK2."

toward:

> "Given the same state and inputs, the modern implementation produces the same observable behavior."

---

## Goal 7 — Modern DK2 Level Editor

Eventually create a modern level/editor environment using the same underlying engine.

The editor should ideally allow creation and modification of:

* terrain
* rooms
* dungeon layouts
* creatures
* heroes
* traps
* doors
* objects
* resources
* scripts
* triggers
* objectives
* AI dungeon configuration
* campaign progression

The editor should be significantly easier to use than relying exclusively on the original 1990s-era tooling.

Where practical, support importing and/or exporting compatible original DK2 data.

---

## Goal 8 — Full Modding Framework

Turn the engine into a data-driven and moddable platform.

Game content should eventually be defined through structured data rather than hard-coded implementation.

The system should ideally support custom:

* creatures
* rooms
* spells
* traps
* doors
* objects
* heroes
* AI parameters
* balance parameters
* maps
* campaigns
* scripted events

A mod should be able to add or modify content without requiring changes to the engine itself wherever practical.

The long-term objective is to make the modern engine useful not only for reproducing DK2 but also for creating new content based on its mechanics.

---

## Goal 9 — Deterministic and High-Speed Simulation

The core game simulation should be deterministic whenever practical.

Given:

* identical initial state
* identical inputs
* identical simulation parameters
* identical random seed

the simulation should produce reproducible results.

Avoid uncontrolled randomness in gameplay logic.

The simulation should also be capable of running without rendering.

This should eventually allow:

* accelerated simulation
* automated testing
* large-scale simulation
* AI training
* balance testing
* replay
* deterministic debugging
* multiplayer experimentation

Ideally, the simulation should be capable of running significantly faster than real time when rendering is disabled.

---

## Goal 10 — AI/Bot Interface

Expose the game simulation through a clean programmatic interface so that an external AI agent can play Dungeon Keeper 2.

The engine should eventually allow an AI to:

1. observe the game state
2. select an action
3. submit the action
4. advance the simulation
5. observe the result
6. repeat

Conceptually:

```text
             Game Simulation
                    ↓
              Game State
                    ↓
                   AI
                    ↓
                 Action
                    ↓
             Game Simulation
```

This should eventually support experimentation with:

* scripted bots
* traditional game AI
* automated dungeon management
* reinforcement learning
* machine-learning agents
* AI-vs-AI games

The simulation architecture should therefore avoid unnecessarily coupling gameplay to human keyboard/mouse input.

---

## Goal 11 — Multiple Presentation Modes

The same underlying simulation should eventually support multiple presentation layers.

For example:

```text
                    DK2 Simulation
                          │
            ┌─────────────┼─────────────┐
            │             │             │
            ▼             ▼             ▼
      Classic Look   Modern Renderer   Headless
            │             │             │
      Original-style   Modern visual   AI/testing
       presentation    presentation    simulation
```

The important principle is that changing the renderer must not change the game rules.

This would make it possible to create:

* a classic DK2-style presentation
* a modern remastered presentation
* a headless simulation environment

using the same underlying game.

---

## Goal 12 — Long-Term Game Preservation

The project should ultimately serve as a modern preservation/reimplementation of Dungeon Keeper 2.

The objective is to make the game's mechanics and content less dependent on:

* 1990s operating systems
* obsolete graphics APIs
* legacy hardware
* original resolution limitations
* old driver behavior
* aging executable/runtime assumptions

A successful result should allow future systems to reproduce the original gameplay using a modern technology stack.

The preservation goal is not merely to preserve screenshots, models, or files.

It is to preserve the **playable behavior and simulation of the game**.

---

# Ultimate Vision

The ultimate vision is to reach a point where the following architecture is possible:

```text
                         DUNGEON KEEPER 2
                         GAME SIMULATION
                               │
          ┌────────────────────┼────────────────────┐
          │                    │                    │
          ▼                    ▼                    ▼
    Original DK2         Modern Renderer        Headless
       Content               + UI              Simulation
          │                    │                    │
          ▼                    ▼                    ▼
    Original-style       Modern/remastered       AI / tests /
      experience            experience          simulation
          │                    │                    │
          └────────────────────┼────────────────────┘
                               │
                         Modding Layer
                               │
              ┌────────────────┼────────────────┐
              │                │                │
              ▼                ▼                ▼
          New Maps        New Creatures      New Rooms
              │                │                │
              └────────────────┼────────────────┘
                               │
                               ▼
                         New Campaigns
```

The project should therefore not be architected as a one-off recreation of individual DK2 levels.

It should be architected as a **general-purpose, behaviorally faithful, modern Dungeon Keeper 2 simulation engine** capable of hosting the original game's content and eventually supporting entirely new content.

These goals should guide architectural decisions, but **they should not dictate premature implementation**. Early development should focus on proving the core simulation and reverse-engineering methodology with a small subset of the game before expanding toward the complete vision.
