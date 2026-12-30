// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Diagnostics;
using System.Reflection;
using DK2.Core;
using DK2.Data.Campaign;
using DK2.Data.Model;
using DK2.Data.Save;
using DK2.Harness;
using DK2.PlayerRuns;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;
using Xunit.Abstractions;

namespace DK2.Behavior.Tests;

/// <summary>The computer keepers of the played game (<see cref="ComputerKeepers"/>, Q1913), driven as the Godot adapter's
/// tick loop drives them.</summary>
public class ComputerKeepersTests
{
    private const ulong Seed = 12345;
    private static readonly PlayerId Viewer = new PlayerId(3);
    private readonly ITestOutputHelper _output;

    public ComputerKeepersTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>The adapter's loop with nobody at the controls. Returns the hash after each turn and the commands issued.</summary>
    private static (List<ulong> Hashes, int Commands, List<double> ThinkMs) Play(GameSimulation simulation, ComputerKeepers computers, int ticks, bool hash = true,
        BinaryWriter? log = null)
    {
        var hashes = new List<ulong>(ticks);
        var think = new List<double>(ticks);
        int commands = 0;
        for (int t = 0; t < ticks; t++)
        {
            InputFrame input = computers.TakeInput(InputFrame.Empty);
            commands += input.All.Count();
            log?.Write(simulation.World.CurrentTick.Value);
            foreach (PlayerCommand command in input.All)
            {
                if (log is not null)
                {
                    CommandCodec.Write(log, command);
                }
            }

            simulation.Tick(input);
            long started = Stopwatch.GetTimestamp();
            computers.Completed(simulation);
            think.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            if (hash)
            {
                hashes.Add(simulation.StateHash());
            }
        }

        return (hashes, commands, think);
    }

    private static (GameSimulation Simulation, ComputerKeepers Computers, CampaignLevelData Level) Start(string name)
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, name);
        GameSimulation simulation = level.CreateSimulation(Seed, fogOfWarEnabled: true);
        simulation.World.LocalPlayerId = Viewer;
        return (simulation, ComputerKeepers.ForLevel(level.Players, simulation.World, Viewer, Seed), level);
    }

    /// <summary>The scenario names every player of the level: the harness takes tile owners otherwise, and one on 11A owns none.</summary>
    private static Scenario HarnessScenario(string level, IEnumerable<byte> players, string keepers, int ticks)
    {
        string path = Path.Combine(Path.GetTempPath(), $"dk2-computer-keepers-{Guid.NewGuid():N}.yaml");
        File.WriteAllText(path, $"""
            id: played-computer-keepers
            map: campaign:{level}
            seed: {Seed}
            duration_ticks: {ticks}
            viewing_player: 3
            fog_of_war: true
            computer_keepers: [{keepers}]
            setup:
              placed_things: true
              players: [{string.Join(", ", players.Select(id => $"{{ id: {id}, gold: 0, mana: 0 }}"))}]
            """);
        try { return Scenario.Load(path); }
        finally { File.Delete(path); }
    }

    [InstallTheory]
    [InlineData("Level10", "4", 3000)]
    [InlineData("level11A", "4, 5, 6, 7", 1200)]
    public void APlayedLevelsKeepersPlayTheHarnesssGame(string name, string keepers, int ticks)
    {
        (GameSimulation simulation, ComputerKeepers computers, CampaignLevelData level) = Start(name);
        ScenarioResult harness = new ScenarioRunner(ScenarioCorpus.Database, Dk2InstallGate.Path)
            .Run(HarnessScenario(name, level.Players.Select(p => p.PlayerId), keepers, ticks));

        (List<ulong> hashes, int commands, List<double> think) = Play(simulation, computers, ticks);

        int firstDifference = Enumerable.Range(0, ticks).FirstOrDefault(t => harness.HashPerTick[t + 1] != hashes[t], -1);
        think.Sort();
        _output.WriteLine($"{name}: {commands} commands, first differing turn {firstDifference}; thinking ms: median "
            + $"{think[ticks / 2]:F2}, 99% {think[ticks * 99 / 100]:F2}, worst {think[^1]:F2}");
        Assert.True(commands > 0);
        Assert.Equal(-1, firstDifference);
    }

    [InstallTheory]
    [InlineData("level11A", new byte[] { 4, 5, 6, 7 })]
    [InlineData("Level4", new byte[0])]
    [InlineData("level8", new byte[0])]
    [InlineData("mpd1", new byte[0])]
    public void OnlyKeepersTheLevelGivesToTheComputerAreRun(string name, byte[] expected)
    {
        Assert.Equal(expected, Start(name).Computers.Players.Select(p => p.Value));
    }

    /// <summary>No shipped level gives the viewer's keeper to the computer, so another keeper is made the viewer.</summary>
    [InstallFact]
    public void ThePersonsOwnKeeperIsNotRun()
    {
        (GameSimulation simulation, _, CampaignLevelData level) = Start("level11A");
        var computers = ComputerKeepers.ForLevel(level.Players, simulation.World, new PlayerId(5), 1);
        Assert.Equal(new byte[] { 4, 6, 7 }, computers.Players.Select(p => p.Value));
    }

    /// <summary>The person's commands of a turn come first, a controller's after the keepers', as in the harness.</summary>
    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheKeepersCommandsRideTheNextInputOnce(bool controlled)
    {
        (GameSimulation simulation, ComputerKeepers computers, _) = Start("Level10");
        var own = new InputFrame([new TagTilesCommand(Viewer, [new TilePos(1, 1)], true)]);
        InputFrame? asked = null;
        for (int turn = 0; turn < 3_000 && asked is null; turn++)
        {
            simulation.Tick(InputFrame.Empty);
            computers.Completed(simulation);
            InputFrame joined = computers.TakeInput(own, controlled);
            asked = joined.All.Count() > 1 ? joined : null;
        }

        Assert.NotNull(asked);
        Assert.Equal(controlled ? asked.Value.All.Count() - 1 : 0, asked.Value.All.ToList().FindIndex(c => c.PlayerId == Viewer));
        Assert.Equal(own.All, computers.TakeInput(own).All);
    }

    /// <summary>A game loaded from its file and the same loaded world played on by the keepers that never stopped. Both sides are
    /// loaded, since a load reorders the room chains (ADR-0241). Without the saved part the games part, as they did before. The
    /// save is made at the first turn from <paramref name="from"/> on with commands of a keeper's own waiting for
    /// the next, a <paramref name="moved"/> locate cache with them on 11A (none falls on such a turn of Level 10).</summary>
    [InstallTheory]
    [InlineData("Level10", 1501, 1500, false)]
    [InlineData("level11A", 700, 800, true)]
    public void ALoadedGamesKeepersGoOnAsIfNeverSaved(string name, int from, int after, bool moved)
    {
        (GameSimulation simulation, ComputerKeepers computers, CampaignLevelData level) = Start(name);
        Play(simulation, computers, from, hash: false);
        for (int more = 0; more < 1000 && !(Waiting(computers).Any(Decided) && (!moved || !Waiting(computers).All(Decided))); more++)
        {
            Play(simulation, computers, 1, hash: false);
        }

        _output.WriteLine($"{name}: saved after turn {simulation.World.CurrentTick.Value} with {Waiting(computers).Count} commands waiting");
        Assert.Contains(Waiting(computers), Decided);
        Assert.Equal(moved, !Waiting(computers).All(Decided));
        string path = Path.Combine(Path.GetTempPath(), $"dk2-keepers-{Guid.NewGuid():N}.dk2g");
        SavedSession session;
        try
        {
            SavedSessionFile.Save(path, new SavedSession(new SavedSessionHeader(name, 1, 26, DateTime.UtcNow, "keepers"),
                WorldSnapshot.ToBytes(simulation), new CampaignProfile(), computers.Save()));
            session = SavedSessionFile.Load(path);
        }
        finally { File.Delete(path); }

        GameSimulation Load()
        {
            GameSimulation loaded = WorldSnapshot.LoadGame(session.Snapshot, level.Database, SimulationSystems.Default(),
                CampaignSimulationFactory.Triggers(level.Level, level.Players, level.Things, level.Triggers));
            loaded.World.LocalPlayerId = Viewer;
            return loaded;
        }

        GameSimulation forgetful = Load(), resumed = Load(), unbroken = Load();
        (List<ulong> fresh, _, _) = Play(forgetful, ComputerKeepers.ForLevel(level.Players, forgetful.World, Viewer, Seed), after, hash: true);
        var restored = ComputerKeepers.ForLevel(level.Players, resumed.World, Viewer, Seed, session.Keepers);
        using MemoryStream given = new MemoryStream(), asked = new MemoryStream();
        (List<ulong> back, _, _) = Play(resumed, restored, after, hash: true, new BinaryWriter(given));
        (List<ulong> expected, int commands, _) = Play(unbroken, computers, after, hash: true, new BinaryWriter(asked));

        Assert.True(commands > 0);
        Assert.Equal(asked.ToArray(), given.ToArray());
        Assert.Equal(expected, back);
        Assert.Equal(computers.Save(), restored.Save());
        Assert.NotEqual(expected, fresh);
    }

    /// <summary>A keeper's drop waiting for the next turn comes back from the game's file still marked as its own, so it
    /// meets no drop gate after the load either.</summary>
    [InstallFact]
    public void AKeepersWaitingDropSurvivesTheSavedGame()
    {
        (GameSimulation simulation, ComputerKeepers computers, CampaignLevelData level) = Start("Level10");
        var drop = DropCommand.ByComputerKeeper(computers.Players.First(), new TilePos(1, 1));
        Waiting(computers).Add(drop);
        string path = Path.Combine(Path.GetTempPath(), $"dk2-keepers-{Guid.NewGuid():N}.dk2g");
        SavedSession session;
        try
        {
            SavedSessionFile.Save(path, new SavedSession(new SavedSessionHeader("Level10", 1, 26, DateTime.UtcNow, "keepers"),
                WorldSnapshot.ToBytes(simulation), new CampaignProfile(), computers.Save()));
            session = SavedSessionFile.Load(path);
        }
        finally { File.Delete(path); }

        var restored = ComputerKeepers.ForLevel(level.Players, simulation.World, Viewer, Seed, session.Keepers);

        Assert.True(Assert.IsType<DropCommand>(Assert.Single(Waiting(restored))).ByComputer);
        Assert.Equal(drop, Waiting(restored)[0]);
    }

    /// <summary>A command of a keeper's own, not the locate cache their questions moved.</summary>
    private static bool Decided(PlayerCommand command)
    {
        return command is not MoveLocateCacheCommand;
    }

    /// <summary>What the keepers decided for the next turn.</summary>
    private static List<PlayerCommand> Waiting(ComputerKeepers computers)
    {
        return (List<PlayerCommand>)typeof(ComputerKeepers).GetField("_next", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(computers)!;
    }

    /// <summary>The recorded frames alone, through the journal's codec, play the same game: what the keepers' route questions did
    /// to the mesh is all in them (Q1994). A person's command stands before the cache in the frame or after it.
    /// On Level 10 the turn's own questions cover each move again, so there the frames without the cache play alike.</summary>
    [InstallTheory]
    [InlineData("Level10", 2500, false)]
    [InlineData("level11A", 900, true)]
    public void TheFramesAloneReplayTheKeepersGame(string name, int ticks, bool partsWithoutIt)
    {
        (GameSimulation played, ComputerKeepers computers, _) = Start(name);
        GameSimulation replayed = Start(name).Simulation, reordered = Start(name).Simulation, without = Start(name).Simulation;
        int moves = 0;
        bool parted = false;
        for (int t = 0; t < ticks; t++)
        {
            var own = new InputFrame([new TagTilesCommand(Viewer, [new TilePos(20 + (t % 30), 20 + (t / 30 % 30))], t % 60 < 30)]);
            InputFrame frame = computers.TakeInput(own);
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            foreach (PlayerCommand command in frame.All)
            {
                CommandCodec.Write(writer, command);
            }

            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            var copied = frame.All.Select(_ => CommandCodec.Read(reader)).ToList();
            var cache = copied.OfType<MoveLocateCacheCommand>().ToList();
            moves += cache.Count;
            Assert.True(cache.Count <= 1);

            played.Tick(frame);
            computers.Completed(played);
            replayed.Tick(new InputFrame(copied));
            reordered.Tick(new InputFrame([.. cache, .. copied.Where(c => c is not MoveLocateCacheCommand)]));
            without.Tick(new InputFrame([.. copied.Where(c => c is not MoveLocateCacheCommand)]));
            Assert.Equal(played.StateHash(), replayed.StateHash());
            Assert.Equal(played.StateHash(), reordered.StateHash());
            parted |= played.StateHash() != without.StateHash();
        }

        _output.WriteLine($"{name}: {moves} turns moved the cache");
        Assert.True(moves > 0);
        Assert.Equal(partsWithoutIt, parted);
    }

    /// <summary>Keepers that do not fit the level are refused while the running game still stands.</summary>
    [InstallFact]
    public void ASavesKeepersAreCheckedAgainstItsLevel()
    {
        (GameSimulation simulation, ComputerKeepers computers, CampaignLevelData level) = Start("Level10");
        byte[] saved = computers.Save();
        ComputerKeepers.CheckSaved(level, simulation.World, saved);

        Assert.Throws<InvalidDataException>(() => ComputerKeepers.CheckSaved(level, simulation.World, [.. saved, 0]));
        Assert.Throws<InvalidDataException>(() => ComputerKeepers.CheckSaved(level, simulation.World, [0xFF, 0xFF, 0xFF, 0xFF, .. saved[4..]]));
        Assert.ThrowsAny<IOException>(() => ComputerKeepers.CheckSaved(level, simulation.World, saved[..100]));
        Assert.Throws<InvalidDataException>(() => ComputerKeepers.CheckSaved(level, simulation.World, Start("level11A").Computers.Save()));
    }

    /// <summary>Without their saved state the keepers start afresh; they go on in the world as it stands.</summary>
    [InstallFact]
    public void ALoadedGamesKeepersStartAfreshAndPlayOn()
    {
        (GameSimulation simulation, ComputerKeepers computers, CampaignLevelData level) = Start("Level10");
        Play(simulation, computers, 1000, hash: false);
        GameSimulation loaded = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(simulation), level.Database, SimulationSystems.Default(),
            CampaignSimulationFactory.Triggers(level.Level, level.Players, level.Things, level.Triggers));

        (_, int commands, _) = Play(loaded, ComputerKeepers.ForLevel(level.Players, loaded.World, Viewer, Seed), 1000, hash: false);

        Assert.True(commands > 0);
        Assert.Equal(2000, loaded.World.CurrentTick.Value);
    }
}
