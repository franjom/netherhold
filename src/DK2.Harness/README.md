# DK2.Harness

Each run writes `timings.txt` beside its deterministic report, with tick percentiles,
marker times, allocations and the worst tick after two warm-up ticks. The harness hashes
while computer keepers think (ADR-0578); `state hash wait` is the remaining join time.
`RunOptions.OverlapStateHash = false` measures hashing serially. Allocations count the run
thread and exclude pool-thread hash allocations when overlap is enabled.

`watch --jobs N` runs at most N child processes, default 1 and at most the processor count.
Summary rows and console outcomes retain job order even when children finish out of order;
Ctrl+C kills every active child. Each child loads its own database. A contended run is slower;
raise `--timeout-seconds` with `--jobs` when needed. Separate simultaneous `watch` commands
can still collide on their millisecond-stamped output-root names; that existing limitation
is unchanged (ADR-0552's parallel-watch amendment).

The headless scenario runner (a headless `net10.0` executable). It loads
YAML scenarios (`Scenario.cs`), builds a world, runs the simulation and any computer
keepers, checks `expect` claims, and writes a report per run.

The controlled-player machinery named below (`PlayerRunCoordinator`, `PlayerSession`, `HumanCommandPolicy`,
`PlayerRunDiagnostics`, `PlaybookFile`, `KeeperKnowledgeFile`, `CampaignPlayerSpec`, `CampaignPlayerSetup`) is the library
`src/DK2.PlayerRuns` (namespace `DK2.PlayerRuns`), which the Godot game also uses to let the campaign player play on screen
([the watched campaign player](../../godot/README.md#the-watched-campaign-player)). The command line, report and journals
stay here.

    dotnet run --project src/DK2.Harness -- list [dir]
    dotnet run --project src/DK2.Harness -- keeper-knowledge [--out <file>]
    dotnet run --project src/DK2.Harness -- playbook-available <scenario.yaml> [--player <id>] [--out <playbook>]
    dotnet run --project src/DK2.Harness -- run <file|dir> [--out <dir>] [--fuzz <player>[:<seed>[:<interval>]]] [--coverage] [--progress <ticks>] [--snapshot-check <ticks>] [--campaign-player <player> [--player-* ...] [--player-receipt <dir>]]
    dotnet run --project src/DK2.Harness -- replay <scenario> <input.journal> [--out <dir>]
    dotnet run --project src/DK2.Harness -- watch <file|dir> [--out <dir>] [--timeout-seconds 600] [--budget-minutes 30] [--max-runs 20] [--jobs 1] [run options] [--fuzz-seeds <n>]

`run` always writes `input.journal`: every tick's merged input frame (scripted, computer
keeper and controller commands), hashes at least every 256 ticks, and an end record. `replay`
rebuilds the scenario's world and setup, skips its YAML `commands`, keepers and controllers,
feeds the journal's frames and compares hashes. It exits 0 on a match, 1 on a divergence, a
run that failed as recorded, or a recorded failure that did not recur, and 2 when it refuses
(another `HashVersion`, another scenario file by SHA-256, or a journal without a scenario
fingerprint). `watch` runs each scenario in a child process, kills its process tree at the
timeout, and writes a new `watch-<utc stamp>/` folder per watch (nothing is deleted) with
`watch-summary.tsv` and, for a run that did not pass, `failure.md` plus the child's stdout and
stderr. Verdicts are passed, failed, setup, crashed, timeout, cancelled and invalid. Exit 1
means a run did not pass, 4 means a limit left scenarios unrun, 2 is a usage error. The
journal format is defined in `DK2.Simulation` (`CommandCodec`, `InputJournal`). `watch` passes the run options through; `--fuzz` goes unchanged unless `--fuzz-seeds n`
runs each scenario with fuzz seeds 1 to n (refused without `--fuzz`); `watch-summary.tsv` has a
label column for the seed.

`--fuzz` makes a legal-action fuzzer play that keeper (player 3 or higher; any other player is a
per-scenario failure, exit 1): only commands `HumanCommandPolicy` allows, drawn from its own
`SimRandom(seed ^ player)`; the seed defaults to the scenario's, the interval to 4 ticks.
`--coverage` writes `coverage.tsv`. `--progress N` writes `progress.tsv` every N ticks (40 with
`--fuzz`) and lists stall candidates in `report.md`; they are diagnostics, not verdicts.
`--snapshot-check N` checks save/restore continuation every N ticks; a throw or divergence fails
the run. Option parsing is `HarnessCommandLine`.

A run can also take test controllers (`ScenarioRunner.Run(scenario, controllers)`): a
`ScenarioController` is a player, a decision interval and a function from `KeeperView` to
commands, and its commands join the next tick's input after the computer keepers'. From code
they are passed as above; on the command line `--fuzz` builds one. Their commands are journaled
like any others, so `replay` needs no controller. See ADR-0552; what is
not built is in `docs/plans/2026-10-18-crash-and-debug-tooling.md`.

`RunOptions.PlayerRun` (null by default; legacy runs are unchanged) adds a detached player
through `PlayerRunCoordinator`. Its journals carry `player.run.schema=1`, `replay` runs exactly
the recorded ticks and verifies the journal's `PlayerRunManifest` (scenario, data, assemblies)
first.

`run <scenario|dir> --campaign-player <player>` plays that keeper with the observation-only
`CampaignPlayer`. The limits are test policy, not DK2 rules: `--player-max-ticks`,
`--player-wall-seconds`, `--player-interval-ticks` (1 to 40), `--player-max-actions`,
`--player-stall-ticks`, `--player-retries`, `--player-finale-ticks` (0 skips the finale) and
`--player-output-mib` (at least 2, 1 MiB kept back); `--player-run-id` names the run. A limit
without a player, a misspelt `--player-*` flag, a non-keeper, `--fuzz` on the same player or a
bad value is refused. `Program.cs` help lists the defaults.

`--player-knowledge <dir|none>` names the directory of `rooms.yaml` and `rules.yaml` the player reads
(default: the repository's `knowledge/`; `none` plays without it, sizing every room by `RoomSide`).
`KeeperKnowledgeFile.Load` validates both files strictly and a bad one refuses the run (exit 2).
`keeper-knowledge` generates `rooms.yaml`: each buildable room painted as a 3x3 to 7x7 square on
Level 1's map, walled and on open ground, run through one furniture tick, and read for floor slots,
attraction, gold, furniture and, per creature, its room needs and portal eligibility. It prints to
stdout unless `--out` names a file; the committed file is `knowledge/rooms.yaml`, and a test
compares it with a fresh run. `rules.yaml` is written by hand.

`--playbook <file>` loads a level's playbook (`knowledge/playbooks/<level>.yaml`; format in the
[stage 3 plan](../../docs/plans/2026-11-14-campaign-bot-stage3.md), Task 3b) through
`PlaybookFile.Load`: its plan and tunables are applied to the starting strategy, and its rules switch on
the `applies: playbook` rules of `rules.yaml` they name. The run is refused (exit 2) for a playbook that
fails review, one for another level, a `max-ticks` cap beyond the scenario's `duration_ticks`, and rules
under `--player-knowledge none`. The playbook's caps stand in only for limits the command line did not
give; under `watch` its wall cap becomes each run's `--player-wall-seconds` and must stay below
`--timeout-seconds`.

`playbook-available` writes the playbook's available section for a scenario's level and keeper (default
3): it runs the scenario with a probe controller to the first playable tick and lists the bottom panel's
visible, selectable choices (rooms, spells, doors, traps), the level's portal creatures (its pool, not
the creature availability table, ADR-0316), and what the player's triggers (`MAKE`) and the research
list may change. It prints to stdout; `--out` replaces that section in an existing playbook for the same
level (other sections, comments and line endings kept, another level's is refused) or starts one.
`knowledge/playbooks/level1.yaml` is generated this way, and a test compares it with a fresh run.
`knowledge/playbooks/level5.yaml`'s available section is generated the same way (no test compares it); its plan
takes the level's hero Prison (`plan.take`, R66), attacks the Lord's hall (`plan.attack: [x, y]`, R20) and names seven gold fields across the water (`plan.gold: [[x, y], ...]`, R105: `PlayerStrategy.GoldAt`, a tile known before it is seen), and Level 5 runs read it with `--playbook`.
`level6b.yaml` adds `plan.then-attack: [[x, y], ...]`: later objectives, each taken up once the player owns the one before (`PlayerStrategy.AttackThen`; it needs a `plan.attack`).

Each run writes a new folder `<out>/<scenario>/<run id>/` (default id: the UTC time; an existing
folder is never reused): the manifest before the first tick, a budgeted `input.journal`, the
standard report files, `player-decisions.tsv`, `player-actions.tsv`, the diagnostics tables below, and
`player-run.json` last, once the whole folder is known to fit the budget. The JSON holds the verdict, every limit, the
finale coverage, any suspected anomaly (a win whose Horned Reaper finale was `NotReached`),
`development` (from the last observation: tick, gold, owned room tiles by type, own creatures by
type id), `diagnostics` (the headline numbers of the tables below), `knowledge` (SHA-256 of both files, the acting rules, the level's research count and
the slot targets; absent with `none`), `playbook` (path, SHA-256, level, rules, tunables, warnings;
only with `--playbook`), `acceptance_claimed` and `receipt`. Without a matching receipt the acceptance line reads
`not claimed: ` followed by every reason (see "Build receipt and acceptance" below).

Diagnostics (`PlayerRunDiagnostics`; read-only, no hash, random stream or command is touched). The controller's
own account, from `PlayerDecision.Thoughts` and `Beliefs`: `player-thinking.tsv` (a routine's verdict, written
when it changes, and every action), `player-beliefs.tsv` (a number the controller decided on, written when
it changes) and `player-map.txt` (the controller's last observation drawn as text: rock, gold, floor by owner, rooms
by letter, visible enemy traps and creatures; the file carries its own key). The host's ground truth, never shown to the controller: `player-metrics.tsv` (the dungeon every 100
ticks: gold, fighters, Imps, hungry, unhappy, beds, chickens, wage bill, enemy creatures and traps, losses,
kills), `player-losses.tsv` (each own creature lost, with the distance to the nearest enemy trap and enemy
creature, and its largest grievance when last seen, `None` when it was calm) and `player-enemy-traps.tsv` (each enemy trap: firings, health, whether hidden or destroyed). The
`diagnostics` block of `player-run.json` sums them up, including `left_by_grievance` (creatures that left, by that grievance). About 1.5 MB for a 57600-tick run.

| Verdict | Meaning | Exit |
|---|---|---|
| Completed | the player won | 0 |
| Defeated | the player lost | 1 |
| ControllerLimited | no result in the ticks, or the controller gave up | 1 |
| IncompleteEvidence | wall-time or output-budget stop, or a write failure | 2 |
| Refused | refused before any tick | 2 |
| TechnicalFailure | engine or host exception | 1 |

Under `watch`, the player flags go to each child; `--player-run-id` is refused, the wall limit
defaults to 30 s below `--timeout-seconds` and must stay below it, and the child's journal is read
from its run folder.

**Seeds.** `run` and `replay` take `--seed <n>` to run a scenario on another seed than its file's;
`watch` passes `--seed` through and `--seeds a-b` runs each scenario once per seed. The journal header
and the player-run manifest (schema 3; schema 2 added the seed, schema-1 evidence ran its file's own
seed; schema 3 adds the playbook's SHA-256, information only; `Verify` reads 1-3) record the seed
run, and `replay` refuses a journal recorded on another seed than the one it would run.

Level 1 (task 7): `watch scenarios/campaign-player --campaign-player 3` plays shipped Level 1 on
seeds 1-3 from its unmodified start; `CampaignPlayerLevel1Tests` (installed data) checks the start,
the native win, the controller-free replay and the Reaper's gem pickup. `watch` reads the folder
recursively, so it now also plays `level2/` (Level 2, seeds 1-3); give `.../level2` alone for those.

### Build receipt and acceptance

`python -I tools/build_receipt.py <new dir>` writes the receipt: `head.txt`, `status.txt`,
`tracked.patch` with `tracked.patch.sha256`, `source.sha256` (every tracked or untracked, not
ignored file under `src/`, `tests/`, `scenarios/` and `knowledge/`, plus the root build files; hashed before the
build and again after it, and the tool refuses if they changed), `build.log` (a
`dotnet build DK2.slnx -c Release --no-incremental`), `output.sha256` (every file in
`src/DK2.Harness/bin/Release/net10.0` but `.pdb`) and `environment.txt`. It runs git before it
creates the directory.

`--player-receipt <dir>` (also under `watch`, which passes the absolute path to each child) is
verified before the run folder is made; any problem refuses the run (exit 2). `BuildReceipt.Verify`
checks that every listed output and source matches, that every non-`.pdb` file beside the harness
is listed, that no unlisted `.cs`, `.csproj`, `.props` or `.targets` lies under `src/` outside
`src/<project>/bin` and `obj`, and that every loaded `DK2.*` assembly comes from the harness folder.

The run claims acceptance only when all of these hold (`PlayerRunCommand.ClaimGaps`):

- a receipt was given and matched;
- the start is unmodified (`PlayerRunReport.ModifiedStart` is empty): a campaign map, `random: dk2`,
  fog on, `placed_things`, no setup players, rooms, creatures or objects, no commands, no work, no
  keeper personalities, no unknown keys;
- no `--fuzz`;
- the scenario's `computer_keepers` equal the level's PLAYERS records' computer keepers, leaving out
  the controlled player;
- the outcome is Completed and the finale is `ReachedPickup` or `NotApplicable`;
- the evidence fit the output budget;
- an in-process replay of the journal without the controller, on the same build and data, matched
  every recorded hash and the tick count (the claim needs that replay's matched-hash count).

The claim line names the map, seed, controller, win tick, finale, receipt directory and head, adds
"plus uncommitted changes (tracked patch sha256 ...)" when `status.txt` is not empty, and ends
"Headless only ... `report.md` lists what this build cannot act on." The claim covers that one
headless run, not rendered play; only Level 1 has been won so far.

Not implemented (design stages 3-8): play beyond Level 1, an external model or agent,
rendering, audio, the real UI, the front end and skirmish maps. A headless run does not certify rendered timing. The receipt procedure is described in `tools/build_receipt.py`'s header.

Exit code 1 means a scenario failed to load or run, or an expectation failed. The
file format, output files and corpus are in `scenarios/README.md`. Campaign maps need
`DK2_DIR`.

Depends on `DK2.Core`, `DK2.Data`, `DK2.Data.Model`, `DK2.Simulation`, `DK2.AI`,
`DK2.Assets`, `DK2.Presentation` and YamlDotNet.

Test: `dotnet test tests/DK2.Behavior.Tests` (references the harness).
