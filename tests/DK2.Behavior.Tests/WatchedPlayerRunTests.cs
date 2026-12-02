// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Players;
using DK2.Simulation.Systems;
using DK2.TestSupport;
using Xunit.Abstractions;

namespace DK2.Behavior.Tests;

/// <summary>The Godot adapter's watched campaign player (<see cref="WatchedPlayerRun"/>) against the harness's loop: the
/// same decisions on the same ticks, each one's commands as the whole input of the tick after, the same state after
/// every tick.</summary>
public class WatchedPlayerRunTests
{
    private static readonly PlayerId Keeper = new PlayerId(3);
    private static readonly TilePos Rock = new TilePos(6, 4);
    private static readonly TilePos OtherRock = new TilePos(7, 4);
    private readonly ITestOutputHelper _output;

    public WatchedPlayerRunTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>Tags a rock on the first decision and another on the third, every three ticks.</summary>
    private sealed class Tagger : IPlayerController
    {
        public Tagger()
        {
        }

        public PlayerDecision Decide(PlayerObservation observation)
        {
            IEnumerable<PlayerAction> actions = observation.Stamp.Revision.Value switch
            {
                1 => [new PlayerAction.TagArea(Rock, Rock)],
                3 => [new PlayerAction.TagArea(OtherRock, OtherRock)],
                _ => [],
            };
            return new PlayerDecision(actions, 3, "tagging")
            {
                Thoughts = [new PlayerThought("dig", observation.Stamp.Revision.Value is 1 or 3, $"revision {observation.Stamp.Revision.Value}")],
            };
        }
    }

    private const string Yaml = """
        id: watched-run-probe
        map: chamber_9x9
        seed: 7
        duration_ticks: 14
        setup:
          players:
            - { id: 3, gold: 0, mana: 0 }
        """;

    private static GameDatabase Database()
    {
        GameDatabase database = ScenarioTests.SyntheticDatabase();
        database.Variables.Misc[VariableTypeId.MaxNumberOfThingsInHand] = new MiscVariable(VariableTypeId.MaxNumberOfThingsInHand, 8, 0, 0);
        database.Variables.Misc[VariableTypeId.RubberBandAreaLimit] = new MiscVariable(VariableTypeId.RubberBandAreaLimit, 5, 0, 0);
        return database;
    }

    private static Scenario Load()
    {
        string path = Path.Combine(Path.GetTempPath(), $"dk2-watched-run-{Guid.NewGuid():N}.yaml");
        File.WriteAllText(path, Yaml);
        try { return Scenario.Load(path); }
        finally { File.Delete(path); }
    }

    /// <summary>The scenario's start as the harness builds it for a map with no level records.</summary>
    private static GameSimulation HarnessStart(GameDatabase database, Scenario scenario)
    {
        var builder = new ScenarioWorldBuilder(database, null);
        var unsupported = new List<string>();
        var world = WorldState.FromMap(database, builder.ResolveMap(scenario.Map), scenario.Setup.Players.Select(p => p.Id),
            fogOfWarEnabled: scenario.FogOfWar);
        HashSet<byte> paid = builder.PlaceShippedThings(scenario, world, unsupported);
        builder.PlaceRooms(scenario, world, unsupported);
        builder.PlaceResources(scenario, world, unsupported, paid);
        builder.SpawnCreatures(scenario, world, unsupported);
        return new GameSimulation(database, world, scenario.CreateRandom(), SimulationSystems.Default());
    }

    /// <summary>The Godot adapter's tick loop without Godot: the opening tick, then one tick at a time.</summary>
    private static (List<InputFrame> Inputs, WatchedPlayerRun Run) Watch(GameSimulation simulation, PlayerRunOptions options, int ticks)
    {
        var run = new WatchedPlayerRun(simulation.Database, options, recordHashes: true);
        run.Open(simulation);
        var inputs = new List<InputFrame>();
        for (int t = 0; t < ticks; t++)
        {
            InputFrame input = run.TakeInput();
            inputs.Add(input);
            simulation.Tick(input);
            run.Completed(simulation);
        }

        return (inputs, run);
    }

    /// <summary>A command's content as the state hash takes it (a record holding a list compares the list by reference).</summary>
    private static ulong Hashed(PlayerCommand command)
    {
        var hash = Hash64.Start();
        command.HashInto(ref hash);
        return hash.Value;
    }

    [Fact]
    public void EachDecisionsCommandsAreTheWholeInputOfTheNextTickAsInTheHarness()
    {
        GameDatabase database = Database();
        Scenario scenario = Load();
        using var journal = new MemoryStream();
        ScenarioResult harness = new ScenarioRunner(database, null).Run(scenario, new RunOptions
        {
            Journal = journal,
            PlayerRun = new PlayerRunOptions(new Tagger(), Keeper, new PlayerRunId("harness")),
        });
        var recorded = InputJournal.Read(new MemoryStream(journal.ToArray()));
        (List<InputFrame> inputs, WatchedPlayerRun watched) = Watch(HarnessStart(database, scenario),
            new PlayerRunOptions(new Tagger(), Keeper, new PlayerRunId("watched")) { MaxTicks = scenario.DurationTicks },
            scenario.DurationTicks);

        Assert.Equal(harness.HashPerTick, watched.Hashes);
        for (int t = 0; t < inputs.Count; t++)
        {
            Assert.Equal(recorded.FrameAt(t).All.Select(Hashed), inputs[t].All.Select(Hashed));
        }
        // Decisions after ticks 0, 3, 6 and 9; the tags ride ticks 1 and 7.
        Assert.Equal(harness.PlayerRun!.Decisions.Select(d => d.Tick), watched.Coordinator.Decisions.Select(d => d.Tick));
        Assert.Equal([1, 7], inputs.Select((input, tick) => (input, tick)).Where(i => i.input.All.Count > 0).Select(i => i.tick));
        Assert.IsType<TagTilesCommand>(Assert.Single(inputs[1].All));
        Assert.False(watched.Playing);
        Assert.Equal($"tick limit of {scenario.DurationTicks} reached", watched.Ended);
    }

    [Fact]
    public void TheRunOpensAtTheLevelStartAndFollowsTheWorldTickByTick()
    {
        GameDatabase database = Database();
        Scenario scenario = Load();
        var run = new WatchedPlayerRun(database, new PlayerRunOptions(new Tagger(), Keeper, new PlayerRunId("order")), recordHashes: false);
        Assert.Throws<InvalidOperationException>(() => run.TakeInput());
        GameSimulation simulation = HarnessStart(database, scenario);
        simulation.Tick();
        Assert.Throws<InvalidOperationException>(() => run.Open(simulation));

        simulation = HarnessStart(database, scenario);
        run.Open(simulation);
        Assert.Throws<InvalidOperationException>(() => run.Open(simulation));
        simulation.Tick(run.TakeInput());
        simulation.Tick();
        Assert.Throws<InvalidOperationException>(() => run.Completed(simulation));
        Assert.Empty(run.Hashes);
    }

    [Fact]
    public void TheThinkingBoardKeepsEachRoutinesLatestNote()
    {
        GameDatabase database = Database();
        (_, WatchedPlayerRun watched) = Watch(HarnessStart(database, Load()),
            new PlayerRunOptions(new Tagger(), Keeper, new PlayerRunId("board")) { MaxTicks = 8 }, 8);
        var board = new PlayerThinkingBoard(watched.Coordinator, []);
        Assert.True(board.Update());
        Assert.False(board.Update());
        PlayerRoutineNote note = Assert.Single(board.Notes);
        Assert.Equal(new PlayerRoutineNote("dig", true, "revision 3", new GameTick(7)), note);
        string text = board.Describe(new GameTick(8), watched.Ended);
        Assert.Contains("tick 8", text, StringComparison.Ordinal);
        Assert.Contains("stopped: tick limit of 8 reached", text, StringComparison.Ordinal);
        Assert.Contains("dig: revision 3", text, StringComparison.Ordinal);
    }

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "dk2-watched-launch");

    [Fact]
    public void TheLaunchReadsTheHarnesssFlags()
    {
        Assert.Null(WatchedPlayerLaunch.Parse(["--level", "Level6b", "--seed", "5"], Root));
        WatchedPlayerLaunch launch = WatchedPlayerLaunch.Parse(
            ["--level", "Level6b", "--campaign-player", "3", "--playbook", "pb.yaml", "--player-max-ticks", "600", "--player-out", "out"], Root)!;
        Assert.Equal(Keeper, launch.Spec.Player);
        Assert.Equal(600, launch.Spec.MaxTicks);
        Assert.Equal(PlayerLimitFlags.MaxTicks, launch.Spec.GivenLimits);
        Assert.Equal(Path.Combine(Root, "pb.yaml"), launch.Spec.Playbook);
        Assert.Equal(Path.Combine(Root, "out"), launch.OutputDirectory);
        Assert.Null(launch.Spec.Knowledge);
        Assert.Equal(new CampaignPlayerSpec(Keeper).IntervalTicks, launch.Spec.IntervalTicks);
        Assert.Equal(KeeperKnowledgeFile.None, WatchedPlayerLaunch.Parse(["--campaign-player", "3", "--player-knowledge", "none"], Root)!.Spec.Knowledge);

        Assert.Throws<ArgumentException>(() => WatchedPlayerLaunch.Parse(["--playbook", "pb.yaml"], Root));
        Assert.Throws<ArgumentException>(() => WatchedPlayerLaunch.Parse(["--campaign-player", "1"], Root));
        Assert.Throws<ArgumentException>(() => WatchedPlayerLaunch.Parse(["--campaign-player"], Root));
        Assert.Throws<ArgumentException>(() => WatchedPlayerLaunch.Parse(["--campaign-player", "3", "--playbook", "--seed"], Root));
        Assert.Throws<ArgumentException>(() => WatchedPlayerLaunch.Parse(["--campaign-player", "3", "--player-interval-ticks", "41"], Root));
        Assert.Throws<ArgumentException>(() => WatchedPlayerLaunch.Parse(["--campaign-player", "3", "--player-max-ticks", "0"], Root));
        Assert.Throws<ArgumentException>(() => WatchedPlayerLaunch.Parse(["--campaign-player", "3", "--player-wall-seconds", "60"], Root));
        Assert.Equal(PlayerLimitFlags.MaxActions,
            WatchedPlayerLaunch.Parse(["--campaign-player", "3", "--player-max-actions", "50"], Root)!.Spec.GivenLimits);
        string scenario = ScenarioCorpus.PathOf("campaign-player/level1.yaml");
        Assert.Equal(Path.GetDirectoryName(KeeperKnowledgeFile.DefaultDirectory(scenario)), WatchedPlayerLaunch.RepositoryRoot(scenario));
    }

    [Fact]
    public void TheHandMarksAreWhereTheHandWorked()
    {
        GameSimulation simulation = HarnessStart(Database(), Load());
        var marks = new List<PlayerHandMark>();
        PlayerHandMarks.Describe(
            [new DropCommand(Keeper, new TilePos(3, 4)), new PickUpStoreGoldCommand(Keeper, new TilePos(2, 2)),
                new CastSpellAtPlaceCommand(Keeper, 3, 5 * 4096 + 100, 6 * 4096), new PickUpCreatureCommand(Keeper, 12345),
                new TagTilesCommand(Keeper, [Rock], true)],
            simulation.World, marks);
        GameTick now = simulation.World.CurrentTick;
        Assert.Equal(
            [new PlayerHandMark(PlayerHandMarkKind.Drop, new TilePos(3, 4), now), new PlayerHandMark(PlayerHandMarkKind.Lift, new TilePos(2, 2), now),
                new PlayerHandMark(PlayerHandMarkKind.Cast, new TilePos(5, 6), now)],
            marks);
    }

    /// <summary>A shipped level as the Godot adapter starts a watched run (its level records, the harness's random stream,
    /// the viewer set) against the harness's run of the same level and seed: the same controller, built the same way
    /// with the level's playbook, makes the same decisions and the game stays in the same state, tick by tick.</summary>
    [InstallFact]
    public void AWatchedLevelIsTheHarnesssGame()
    {
        const int ticks = 1200;
        string scenarioFile = ScenarioCorpus.PathOf("campaign-player/level1.yaml");
        string playbook = Path.Combine(KeeperKnowledgeFile.DefaultDirectory(scenarioFile)!, PlaybookFile.DirectoryName, "level1.yaml");
        CampaignPlayerSpec Spec(string mapSpec, string knowledgeFrom)
        {
            var given = new CampaignPlayerSpec(Keeper, MaxTicks: ticks) { Playbook = playbook, GivenLimits = PlayerLimitFlags.MaxTicks };
            return CampaignPlayerSetup.Prepare(given, mapSpec, knowledgeFrom, Dk2InstallGate.Path, durationTicks: null, _ => { });
        }

        Scenario scenario = ScenarioCorpus.Load("campaign-player/level1.yaml");
        CampaignPlayerSpec harnessSpec = Spec(scenario.Map, scenarioFile);
        Assert.NotNull(harnessSpec.LoadedPlaybook);
        ScenarioResult harness = new ScenarioRunner(ScenarioCorpus.Database, Dk2InstallGate.Path).Run(scenario, new RunOptions
        {
            PlayerRun = CampaignPlayerSetup.PlayerRunFor(ScenarioCorpus.Database, harnessSpec, new PlayerRunId("harness"), null),
        });

        var level = CampaignLevelData.Load(Dk2InstallGate.Path, "Level1");
        GameSimulation simulation = level.CreateSimulation(CampaignPlayerSetup.LevelRandom(scenario.Seed), fogOfWarEnabled: true);
        simulation.World.LocalPlayerId = Keeper;
        CampaignPlayerSpec watchedSpec = Spec(CampaignPlayerSetup.CampaignPrefix + "Level1", scenarioFile);
        (_, WatchedPlayerRun watched) = Watch(simulation,
            CampaignPlayerSetup.PlayerRunFor(ScenarioCorpus.Database, watchedSpec, new PlayerRunId("watched"), null), ticks);

        Assert.Equal(ticks + 1, watched.Hashes.Count);
        int firstDifference = Enumerable.Range(0, ticks + 1).FirstOrDefault(t => harness.HashPerTick[t] != watched.Hashes[t], -1);
        _output.WriteLine($"{harness.PlayerRun!.Decisions.Count} decisions; first differing tick {firstDifference}");
        Assert.Equal(-1, firstDifference);
        Assert.Equal(harness.PlayerRun!.Decisions.Select(d => (d.Tick, d.Reason, string.Join(";", d.Requests.Select(r => r.Action)))),
            watched.Coordinator.Decisions.Select(d => (d.Tick, d.Reason, string.Join(";", d.Requests.Select(r => r.Action)))));
        Assert.Contains(watched.Coordinator.Decisions, d => d.Commands > 0);
    }
}
