// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Runtime.ExceptionServices;
using DK2.AI;
using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Campaign;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Players;
using DK2.Simulation.Systems;

namespace DK2.Harness;

public sealed record KeeperCommandEmission(int InputTick, PlayerCommand Command);

/// <summary>What a scenario run produced, and what it could not do.</summary>
public sealed record ScenarioResult(
    Scenario Scenario,
    int TicksRun,
    ulong FinalStateHash,
    IReadOnlyList<ulong> HashPerTick,
    IReadOnlyList<SimEvent> Events,
    IReadOnlyList<string> Unsupported)
{
    /// <summary>Every expectation the run did not meet, one line each. Empty is the
    /// only passing value; a scenario with no expectations produces an empty list too,
    /// which is why the count of scenarios carrying any is tracked separately.</summary>
    public IReadOnlyList<string> ExpectationFailures { get; init; } = [];

    /// <summary>
    /// The world at the end of the run, drawn as text through the same
    /// presentation boundary the Godot view uses.
    ///
    /// <para>Worth having in a scenario report for a reason the hash series
    /// cannot cover: a hash tells you two runs differed, and a picture tells you
    /// <i>where</i>. When the imp-corridor scenario's hash moved after the work
    /// stance changed (ADR-0028), the question was always "moved how" — and
    /// answering it meant reading the event log line by line.</para>
    ///
    /// <para>Empty when the run rendered nothing, which is not an error.</para>
    /// </summary>
    public string Picture { get; init; } = "";

    /// <summary>
    /// Where the run's art came from — normally "all placeholders", and saying
    /// so is the point (plan §7.2).
    /// </summary>
    public string AssetSummary { get; init; } = "";

    /// <summary>
    /// Which balance table produced these numbers.
    ///
    /// <para>Not in <see cref="Unsupported"/>, because it is not a shortfall —
    /// it is provenance. A campaign level ships its own VARIABLES and 26 ids are
    /// overridden by at least one shipped level, so "which table" is a real
    /// question about any run on a campaign map, and a reader of the report
    /// should not have to guess.</para>
    /// </summary>
    public string BalanceTable { get; init; } = "GlobalVariables.kwd";

    /// <summary>Commands emitted by computer keepers, before the next-tick input delay.</summary>
    public IReadOnlyList<PlayerCommand> EmittedKeeperCommands { get; init; } = [];
    public IReadOnlyList<KeeperCommandEmission> KeeperCommandLog { get; init; } = [];

    /// <summary>Each computer keeper's own state at the end of the run, by player id: what it
    /// decided, which no command shows (the attack target, the flags, the stored tunnels).</summary>
    public IReadOnlyDictionary<PlayerId, KeeperAIState> KeeperStates { get; init; } = new Dictionary<PlayerId, KeeperAIState>();

    /// <summary>Commands emitted by test controllers (<see cref="ScenarioController"/>), in emission order.</summary>
    public IReadOnlyList<ControllerCommandEmission> ControllerCommandLog { get; init; } = [];

    /// <summary>A replay's verdict against its journal; null for an ordinary run.</summary>
    public ReplayReport? Replay { get; init; }

    /// <summary>The controlled player's run (decisions, stop, finale); null when none was asked for.</summary>
    public PlayerRunCoordinator? PlayerRun { get; init; }

    /// <summary>What the run touched, when <see cref="RunOptions.Coverage"/> asked for it.</summary>
    public RunCoverage? Coverage { get; init; }

    public IReadOnlyList<ProgressSample> Progress { get; init; } = [];

    /// <summary>Controlled players whose progress stood still: candidates for a look, not bugs.</summary>
    public IReadOnlyList<string> StallCandidates { get; init; } = [];

    /// <summary>Broken engine contracts (the snapshot continuation check). Each fails the run.</summary>
    public IReadOnlyList<string> InvariantFailures { get; init; } = [];

    public int SnapshotChecks { get; init; }

    /// <summary>Where the run's wall-clock time went. Not part of the report: see <see cref="RunTimings"/>.</summary>
    public RunTimings? Timings { get; init; }
}

/// <summary>
/// Runs a scenario headlessly against the simulation and writes an evidence
/// trail: a per-tick state-hash series, the event log, and a report naming
/// every part of the scenario this build could not honour.
/// </summary>
public sealed class ScenarioRunner
{
    /// <summary>How a scenario names one of the original campaign maps.</summary>
    internal const string CampaignPrefix = "campaign:";

    private readonly GameDatabase _database;
    private readonly string? _installDir;

    public ScenarioRunner(GameDatabase database, string? installDir)
    {
        _database = database;
        _installDir = installDir;
    }

    /// <summary>
    /// Runs a scenario, on the balance table the level it names actually uses.
    ///
    /// <para>A campaign level ships its own VARIABLES, and 26 ids are overridden
    /// by at least one shipped level — so a run on <c>campaign:level1</c> must
    /// use level 1's numbers, not the global defaults. Rather than thread a
    /// second database through every helper, the level's database is resolved
    /// first and a runner built around it does the work; every rule below then
    /// reads the one <c>_database</c> that is correct for this run.</para>
    /// </summary>
    /// <param name="journal">When given, the run's input journal is written to it as the run goes
    /// (<see cref="InputJournalWriter"/>), ending with "completed" or the exception that stopped it.</param>
    public ScenarioResult Run(
        Scenario scenario, IReadOnlyList<ScenarioController>? controllers = null, Stream? journal = null)
    {
        return Run(scenario, new RunOptions { Controllers = controllers ?? [], Journal = journal });
    }

    /// <summary>Runs a scenario with controllers, a journal and the observers in <paramref name="options"/>.</summary>
    public ScenarioResult Run(Scenario scenario, RunOptions options)
    {
        return RunOnLevel(scenario, new RunMode(options, null));
    }

    /// <summary>
    /// Replays a journal against its scenario: the scenario's world, setup and <c>work</c> as
    /// written, its YAML <c>commands</c> skipped and no computer keeper or controller, because the
    /// journal's frames already hold all of them. Each recorded hash is compared;
    /// <see cref="ScenarioResult.Replay"/> names the first tick that differs. A run that failed
    /// fails again here, which is the reproduction. Refuses a journal from another
    /// <c>HashVersion</c> or another version of the scenario file.
    /// </summary>
    public ScenarioResult Replay(Scenario scenario, InputJournal journal)
    {
        return Replay(scenario, journal, new RunOptions());
    }

    /// <summary>A replay with observers; <paramref name="options"/>' controllers and journal are ignored.
    /// <paramref name="acceptOtherHashVersion"/> replays a journal from another <c>HashVersion</c> anyway, for
    /// a test that studies where a changed rule diverges: its hashes are then evidence, not a verdict.</summary>
    public ScenarioResult Replay(Scenario scenario, InputJournal journal, RunOptions options, bool acceptOtherHashVersion = false)
    {
        JournalHeader.CheckReplayable(scenario, journal, acceptOtherHashVersion);
        return RunOnLevel(scenario, new RunMode(options with { Controllers = [], Journal = null }, journal));
    }

    private ScenarioResult RunOnLevel(Scenario scenario, RunMode mode)
    {
        GlobalVariables? levelVariables = ResolveLevelVariables(scenario.Map);
        string? levelName = LevelNameOf(scenario.Map);
        LevelDef? level = levelName is null || _installDir is null
            ? null
            : GameDatabaseLoader.LoadCampaignLevel(_installDir, levelName);
        return levelVariables is null && level is null
            ? RunAgainstThisDatabase(scenario, null, mode)
            : new ScenarioRunner(_database.ForLevel(levelVariables, level), _installDir)
                .RunAgainstThisDatabase(scenario, levelVariables is null ? null : levelName, mode);
    }

    /// <summary>A campaign level's briefing (the start screen's title, land and objectives) and the level string table its
    /// Mentor lines are read from, for the controlled player's observation (schema 11); a scenario map or a missing table
    /// gives none.</summary>
    private void Brief(PlayerRunCoordinator player, Scenario scenario)
    {
        if (_installDir is null || LevelNameOf(scenario.Map) is not string name)
        {
            return;
        }

        PlayerBriefing? briefing = null;
        try
        {
            CampaignBriefing loaded = CampaignBriefingLoader.Load(_installDir, CampaignSlot.ForLevel(name));
            briefing = new PlayerBriefing(loaded.Name, loaded.Tagline, loaded.MainObjective,
                [.. loaded.SubObjectives.Where(o => !string.IsNullOrWhiteSpace(o))]);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentOutOfRangeException) { }
        var lines = LevelSubtitles.Open(_installDir, _database.Level?.TextTableId ?? 0);
        player.Brief(briefing, lines.Line);
    }

    /// <summary>Where a run's input comes from besides the scenario, and where it is journalled.</summary>
    private sealed record RunMode(RunOptions Options, InputJournal? Replay)
    {
        public IReadOnlyList<ScenarioController> Controllers
        {
            get
            {
                return Options.Controllers;
            }
        }

        public Stream? Record
        {
            get
            {
                return Options.Journal;
            }
        }
    }

    /// <summary>The level's own VARIABLES, for a scenario that names a campaign map.</summary>
    private GlobalVariables? ResolveLevelVariables(string mapSpec)
    {
        string? level = LevelNameOf(mapSpec);
        return level is null || _installDir is null
            ? null
            : GameDatabaseLoader.LoadCampaignVariables(_installDir, level);
    }

    private static string? LevelNameOf(string mapSpec)
    {
        return mapSpec.StartsWith(CampaignPrefix, StringComparison.OrdinalIgnoreCase)
            ? mapSpec[CampaignPrefix.Length..].Trim()
            : null;
    }

    private ScenarioResult RunAgainstThisDatabase(
        Scenario scenario, string? campaignLevel, RunMode mode)
    {
        IReadOnlyList<ScenarioController> controllers = mode.Controllers;
        var clock = new RunClock();
        var unsupported = new List<string>();

        // Which balance table this run used, recorded as provenance rather than
        // as a shortfall. A run that silently used the global defaults on a
        // level that overrides them would be evidence about a game nobody plays.
        string balanceTable = campaignLevel is null
            ? "GlobalVariables.kwd"
            : $"GlobalVariables.kwd + {campaignLevel}Variables.kld " +
              $"({_database.Variables.Misc.Count} values, " +
              $"{Count(_database.Variables.Availabilities.Count, "availability entry", "availability entries")}, " +
              $"{Count(_database.Variables.CreaturePool.Count, "creature-pool entry", "creature-pool entries")})";

        static string Count(int n, string one, string many)
        {
            return $"{n} {(n == 1 ? one : many)}";
        }

        foreach (string key in scenario.UnknownKeys)
        {
            unsupported.Add($"unknown key '{key}' in the scenario file");
        }

        foreach (string observation in scenario.Observe)
        {
            if (observation is not ("state_hash" or "events"))
            {
                unsupported.Add($"observe.{observation} - nothing produces this yet");
            }
        }

        if (scenario.Work.Count > 0)
        {
            unsupported.Add(
                $"work ({scenario.Work.Count} entries) is injected by the harness, bypassing the " +
                "worker that would produce it. Nothing has decided that a creature wanted this job, " +
                "could reach the tile or was standing beside it, so this run says nothing about " +
                "who would do the work or how long it would take. Use setup.creatures and a tag " +
                "command instead to watch a worker do it");
            unsupported.Add(
                "how many swings a tile takes and how long they take are both known now (Q47, " +
                "Q1): an application is a fifth of the tabled delta - the worker's Efficiency of " +
                "80% over the four ticks of a game second, a stat DK2 prints on its status bar " +
                "and one a slap or a well-aimed drop raises to 90% - and one lands every tick, " +
                "four a second, a second being a real second. So a tick count here IS a wall-clock " +
                "timing at 250 ms a tick");
        }

        // A run that used a number the game's own files do not contain has to
        // say which, every time. There is exactly one (ADR-0023), and this
        // enumerates rather than naming it so a second would report itself.
        var corrected = Enum.GetValues<TileWorkKind>()
            .Select(TileWorkRules.Variable)
            .Where(v => ObservedCorrections.IsCorrected(_database, v))
            .Select(v => $"{v} (shipped {_database[v]}, " +
                         $"used {ObservedCorrections.TileWorkPerSecond(_database, v)})")
            .ToList();

        if (corrected.Count > 0)
        {
            unsupported.Add(
                $"this run used {corrected.Count} corrected balance value(s) rather than what the " +
                $"game ships: {string.Join(", ", corrected)}. Each is a case where the shipped " +
                "number demonstrably cannot produce behaviour measured in the original, the " +
                "balance table was searched for an alternative and came back empty, and the " +
                "correction is guarded on the exact shipped value. See ObservedCorrections and " +
                "ADR-0023");
        }

        var builder = new ScenarioWorldBuilder(_database, _installDir);
        var inputs = new ScenarioInputBuilder(_database, _installDir);
        LevelMap map = builder.ResolveMap(scenario.Map);

        IEnumerable<byte> playerIds = scenario.Setup.Players.Count > 0
            ? scenario.Setup.Players.Select(p => p.Id)
            : map.Tiles.Select(t => t.PlayerId).Distinct();
        if (campaignLevel is not null && _installDir is not null)
        {
            playerIds = ActivationOrder(playerIds, GameDatabaseLoader.LoadCampaignPlayers(_installDir, campaignLevel));
        }

        SkirmishSettings? skirmish = inputs.ResolveSkirmish(scenario, campaignLevel);
        var world = WorldState.FromMap(
            _database, map, playerIds, fogOfWarEnabled: skirmish is not null || scenario.FogOfWar,
            gameMode: skirmish is null ? GameMode.Campaign : GameMode.Skirmish);

        // The level's own contents before the scenario's, so a scenario that
        // asks for both is adding to the shipped level rather than racing it.
        HashSet<byte> goldPaidByLevel = builder.PlaceShippedThings(scenario, world, unsupported);

        // Rooms first, gold second: gold has to be stored somewhere, and a
        // treasury is the only somewhere there is.
        builder.PlaceRooms(scenario, world, unsupported);
        builder.PlaceResources(scenario, world, unsupported, goldPaidByLevel);
        builder.SpawnCreatures(scenario, world, unsupported);

        TriggerTree? triggers = builder.ResolveShippedTriggers(scenario, campaignLevel);
        if (skirmish is not null)
        {
            SkirmishStartupRules.Apply(world, _database, skirmish, inputs.ComputersOf(skirmish, campaignLevel!));
        }

        // Registration order is part of the simulation's definition, and there
        // is exactly one of it — see SimulationSystems. A harness that ran the
        // systems in a different order from the test suite would be producing
        // evidence about neither.
        var simulation = new GameSimulation(
            _database, world, scenario.CreateRandom(), SimulationSystems.Default(), triggers);

        var sink = new ListEventSink();
        simulation.ObserveWith(sink);
        simulation.ProfileWith(clock);

        // A replay's frames already hold the scripted, keeper and controller commands it recorded;
        // the scenario's work is not a command, so it is injected either way.
        InputJournal? replay = mode.Replay;
        Dictionary<int, InputFrame> input = replay is null ? inputs.BuildInput(scenario, unsupported) : [];
        if (replay is null && mode.Options.PlayerRun is { } controlled)
        {
            foreach (InputFrame scriptedFrame in input.Values)
            {
                foreach (PlayerCommand command in scriptedFrame.All)
                {
                    if (command.PlayerId == controlled.Player)
                    {
                        throw new PlayerRunRefusedException(
                            $"Player run: the scenario scripts commands for player {controlled.Player.Value}; a controlled player has one command source.",
                            nameof(scenario));
                    }
                }
            }
        }

        List<ScenarioWork> work = ScenarioInputBuilder.ResolveWork(scenario, world, unsupported);
        List<KeeperAI> keepers = replay is null
            ? inputs.CreateComputerKeepers(scenario, skirmish, campaignLevel, world, unsupported)
            : [];
        var emitted = new List<PlayerCommand>();
        var staging = new KeeperStaging();
        var commandLog = new List<KeeperCommandEmission>();
        var controllerLog = new List<ControllerCommandEmission>();
        PlayerRunOptions? playerRun = replay is null ? mode.Options.PlayerRun : null;
        CheckControllers(controllers, world, keepers, playerRun);
        PlayerRunCoordinator? player = playerRun is null ? null : new PlayerRunCoordinator(_database, playerRun);
        if (player is not null)
        {
            Brief(player, scenario);
        }

        string playerName = player is null ? "" : $"player:{player.Options.ControllerName}";
        IReadOnlyList<PlayerCommand> pending = [];
        int ticks = replay is not null ? JournalHeader.ReplayTicks(scenario, replay)
            : playerRun is not null ? Math.Min(scenario.DurationTicks, playerRun.MaxTicks)
            : scenario.DurationTicks;

        using InputJournalWriter? journal = mode.Record is null
            ? null
            : new InputJournalWriter(mode.Record, JournalHeader.For(scenario, controllers, player?.JournalKeys()));
        var hashes = new List<ulong>(ticks + 1) { simulation.StateHash() };
        journal?.WriteHash(0, hashes[0]);
        var divergence = new ReplayComparison(replay);
        divergence.Compare(0, hashes[0]);
        var monitor = new RunMonitor(mode.Options, _database,
            () => builder.ResolveShippedTriggers(scenario, campaignLevel), work, ticks);
        monitor.Start(simulation);
        int completed = 0;
        List<PlayerCommand> Think()
        {
            var next = new List<PlayerCommand>();
            clock.Begin(RunClock.KeeperAi);
            try
            {
                foreach (KeeperAI keeper in keepers)
                {
                    next.AddRange(keeper.Think(simulation.Database, world, staging));
                }

                return next;
            }
            finally { clock.End(RunClock.KeeperAi); }
        }
        try
        {
            for (int t = 0; t < ticks; t++)
            {
                ScenarioInputBuilder.InjectWork(world, work, t);
                InputFrame scripted = input.TryGetValue(t, out InputFrame frame) ? frame : InputFrame.Empty;
                InputFrame given = replay is not null ? replay.FrameAt(t)
                    : pending.Count == 0 ? scripted
                    : new InputFrame([.. scripted.All, .. pending]);
                journal?.WriteFrame(t, given);
                clock.BeginTick(t);
                simulation.Tick(given);
                bool last = t + 1 == ticks;
                ulong hash;
                List<PlayerCommand>? thought = null;
                ExceptionDispatchInfo? keeperFailure = null;
                if (mode.Options.OverlapStateHash && !last && keepers.Count > 0)
                {
                    // Hashing reads no derived world caches; view construction writes them,
                    // so keepers and staging stay serial on this thread (ADR-0578).
                    Task<ulong> hashing = Task.Run(simulation.StateHash);
                    try { thought = Think(); }
                    catch (Exception ex) { keeperFailure = ExceptionDispatchInfo.Capture(ex); }
                    clock.Begin(RunClock.StateHashWait);
                    try { hash = hashing.GetAwaiter().GetResult(); }
                    finally { clock.End(RunClock.StateHashWait); }
                }
                else
                {
                    clock.Begin(RunClock.StateHash);
                    hash = simulation.StateHash();
                    clock.End(RunClock.StateHash);
                }
                hashes.Add(hash);
                completed = t + 1;
                journal?.WriteHash(t + 1, hash);
                divergence.Compare(t + 1, hash);
                monitor.AfterTick(simulation, t, given, hash);
                keeperFailure?.Throw();
                if (last)
                {
                    player?.Hear(sink.Events);
                    player?.AfterTick(world, new GameTick(t), anotherTick: false);
                    clock.EndTick();
                    break;
                }
                List<PlayerCommand> next = thought ?? Think();
                int keeperLogged = commandLog.Count, emittedBefore = emitted.Count, controllerLogged = controllerLog.Count;
                emitted.AddRange(next);
                foreach (PlayerCommand command in next)
                {
                    commandLog.Add(new KeeperCommandEmission(t + 1, command));
                }
                // Test controllers after the computer keepers, in the order given; their commands
                // ride the same next-tick frame (KEEPER_AI.md §12.1).
                clock.Begin(RunClock.Controllers);
                foreach (ScenarioController controller in controllers)
                {
                    if (t % controller.IntervalTicks != 0)
                    {
                        continue;
                    }

                    IReadOnlyList<PlayerCommand> decided = controller.Decide(new KeeperView(simulation.Database, world, controller.PlayerId, staging: staging))
                        ?? throw new InvalidOperationException($"Controller '{controller.Name}' returned null; return an empty list.");
                    foreach (PlayerCommand command in decided)
                    {
                        if (command.PlayerId != controller.PlayerId)
                        {
                            throw new InvalidOperationException(
                                $"Controller '{controller.Name}' commands player {controller.PlayerId.Value} " +
                                $"but emitted {command.GetType().Name} for player {command.PlayerId.Value}.");
                        }

                        next.Add(command);
                        controllerLog.Add(new ControllerCommandEmission(t + 1, controller.Name, command));
                        monitor.ControllerIssued(controller.PlayerId, t + 1);
                    }
                }
                // The controlled player last, through its own observation; its commands ride the same frame.
                if (player is not null)
                {
                    player.Hear(sink.Events);
                    foreach (PlayerCommand command in player.AfterTick(world, new GameTick(t)))
                    {
                        next.Add(command);
                        controllerLog.Add(new ControllerCommandEmission(t + 1, playerName, command));
                        monitor.ControllerIssued(player.Options.Player, t + 1);
                    }
                }
                clock.End(RunClock.Controllers);
                clock.EndTick();
                pending = next;
                if (player?.Stopped == true)
                {
                    // No frame follows, so this tick's decisions were never applied: unlog them.
                    commandLog.RemoveRange(keeperLogged, commandLog.Count - keeperLogged);
                    emitted.RemoveRange(emittedBefore, emitted.Count - emittedBefore);
                    controllerLog.RemoveRange(controllerLogged, controllerLog.Count - controllerLogged);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            // The journal's frames reproduce a simulation failure; a controller's is its own.
            journal?.WriteEnd(completed, $"exception after {completed} ticks: {ex.GetType().FullName}: {ex.Message}");
            throw;
        }
        player?.Finish();
        journal?.WriteEnd(completed, player?.EndReason(completed) ?? "completed");

        if (simulation.Systems.Count == 0)
        {
            unsupported.Add("no simulation systems are registered - the world cannot change");
        }

        AddManaCaveats(world, unsupported);

        // Draw the finished world through the presentation boundary. Runs with
        // no assets installed, which is every run: see the summary line.
        var assets = AssetProviderChain.Standard(
            replacementRoot: null, convertedRoot: ConvertedAssetRoot);
        var renderer = new TextRenderer(new WorldView(_database, scenario.ViewingPlayer), assets);
        string picture = renderer.Render(world);

        return new ScenarioResult(
            scenario, completed, simulation.StateHash(), hashes, sink.Events, unsupported)
        {
            ExpectationFailures = CheckExpectations(scenario, sink.Events),
            Picture = picture,
            AssetSummary = assets.Summarise(),
            BalanceTable = balanceTable,
            EmittedKeeperCommands = emitted,
            KeeperCommandLog = commandLog,
            KeeperStates = keepers.ToDictionary(k => k.PlayerId, k => k.State),
            ControllerCommandLog = controllerLog,
            Replay = divergence.Report(),
            PlayerRun = player,
            Coverage = monitor.Coverage(sink.Events),
            Progress = monitor.Progress,
            StallCandidates = monitor.StallCandidates,
            InvariantFailures = monitor.InvariantFailures,
            SnapshotChecks = monitor.SnapshotChecks,
            Timings = clock.Stop(),
        };
    }

    /// <summary>
    /// Where the converter puts its output (plan §7.1). Named here rather than
    /// inline because it is the one path the harness knows, and it is a
    /// directory that normally does not exist — which is exactly the "no assets"
    /// case the placeholder covers.
    /// </summary>
    public const string ConvertedAssetRoot = "build/converted";

    /// <summary>Refuses a controller this run cannot honour before any tick runs: one for a player the
    /// world does not have, one sharing a player with a computer keeper or another controller (two
    /// inputs for one keeper would make neither's evidence its own), or one with no decision interval.</summary>
    private static void CheckControllers(
        IReadOnlyList<ScenarioController> controllers, WorldState world, List<KeeperAI> keepers, PlayerRunOptions? playerRun)
    {
        var taken = new HashSet<PlayerId>(keepers.Select(k => k.PlayerId));
        if (playerRun is not null)
        {
            if (!world.PlayerIds.Contains(playerRun.Player))
            {
                throw new PlayerRunRefusedException($"Player run: player {playerRun.Player.Value} is not in this world.", nameof(playerRun));
            }

            if (!taken.Add(playerRun.Player))
            {
                throw new PlayerRunRefusedException($"Player run: player {playerRun.Player.Value} already has a computer keeper.", nameof(playerRun));
            }
        }
        foreach (ScenarioController controller in controllers)
        {
            if (controller.IntervalTicks < 1)
            {
                throw new ArgumentException(
                    $"Controller '{controller.Name}': IntervalTicks must be at least 1.", nameof(controllers));
            }

            if (!world.PlayerIds.Contains(controller.PlayerId))
            {
                throw new ArgumentException(
                    $"Controller '{controller.Name}': player {controller.PlayerId.Value} is not in this world.", nameof(controllers));
            }

            if (!taken.Add(controller.PlayerId))
            {
                throw new ArgumentException(
                    $"Controller '{controller.Name}': player {controller.PlayerId.Value} already has a computer keeper or controller.", nameof(controllers));
            }
        }
    }

    /// <summary>Tests every <see cref="ScenarioExpectation"/> against the events the run
    /// produced, and returns one line per unmet claim. Reports the count it did see, because
    /// "expected 531, saw 530" is a different problem from "expected 531, saw none".</summary>
    private static IReadOnlyList<string> CheckExpectations(
        Scenario scenario, IReadOnlyList<SimEvent> events)
    {
        var failures = new List<string>();
        foreach (ScenarioExpectation expectation in scenario.Expect)
        {
            int seen = 0;
            foreach (SimEvent observed in events)
            {
                if (observed.Kind != expectation.Event)
                {
                    continue;
                }

                if (expectation.Detail.Length > 0
                    && !observed.Detail.Contains(expectation.Detail, StringComparison.Ordinal))
                {
                    continue;
                }

                if (expectation.AtTick is int tick && observed.Tick.Value != tick)
                {
                    continue;
                }

                seen++;
            }

            bool met = expectation.Absent
                ? seen == 0
                : expectation.Count is int want ? seen == want : seen > 0;

            if (!met)
            {
                failures.Add($"expected {expectation}, saw {seen}");
            }
        }

        return failures;
    }

    /// <summary>The order the world activates its players in: DK2 activates one player per PLAYERS
    /// record, in file order (<c>0x0056DAD0</c> calls <c>0x0051EF80</c> per record), which sets the
    /// active list the verdict walks. Ids with no record keep their given order, in front: a
    /// harness convention (DK2 never activates a player without a record), so they end the list.</summary>
    public static IReadOnlyList<byte> ActivationOrder(IEnumerable<byte> playerIds, IReadOnlyList<PlayerDef>? records)
    {
        if (records is null)
        {
            return playerIds.ToList();
        }

        var recordOrder = records.Select(p => p.PlayerId).ToList();
        return playerIds.OrderBy(id => recordOrder.IndexOf(id)).ToList();
    }

    /// <summary>
    /// Mana accrues in every run now, so every run has to say what that number
    /// is not. Only said when somebody actually earned some — a run with no
    /// claimed land has nothing to disclaim.
    /// </summary>
    private void AddManaCaveats(WorldState world, List<string> unsupported)
    {
        int[] gain = ManaRules.GainPerSecondByPlayerIndex(world, _database);
        if (gain.All(g => g == 0))
        {
            return;
        }

        unsupported.Add(
            "mana here has both halves of the economy. Income is land and " +
            "a dungeon heart; outgoings are the keeper spells' cast costs and upkeep (every " +
            "spell is built, ADR-0350 and ADR-0352 (Sight of Evil pays and makes no region): a summoned Horned Reaper costs 2000 a " +
            "second, Possession its creature's charge), the 7 a second every imp charges its " +
            "keeper (Q53) and a keeper's trap upkeep (Q59). A scenario pays only for what it " +
            "casts, so a mana total in this run is what a keeper would have only if it casts " +
            "what that keeper would");
        unsupported.Add(
            "mana is paid once a game second, and a game second is four ticks of 250 ms - read " +
            "from the binary and stopwatched by the owner, so Q1 is settled and the wall-clock " +
            "rate these totals imply is now a claim this project stands behind");

    }

    /// <summary>Writes the run's evidence trail under the given directory.</summary>
    public static void WriteReport(ScenarioResult result, string outputDir)
    {
        ScenarioReportWriter.Write(result, outputDir);
    }
}
