// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Text.RegularExpressions;
using DK2.AI;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;
using Xunit.Abstractions;

namespace DK2.Behavior.Tests;

// The computer keepers' scenarios, one class per level. Each runs a whole campaign level under
// the keeper AI and costs tens of seconds, and xUnit runs the tests of one class in sequence, so
// a class per level lets them run side by side. Every scenario here that carries expectations
// is listed in ScenarioCorpus.RunByTheirOwnTest, and its test asserts there are no failures.

public class Level10KeeperScenarioTests
{
    private readonly ITestOutputHelper _output;

    public Level10KeeperScenarioTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [InstallFact]
    public void Level10ComputerKeeperRespectsLockedRoomAvailability()
    {
        Scenario scenario = ScenarioCorpus.Load("keepers/level10_asmodeus_idle.yaml");
        ScenarioResult run = ScenarioCorpus.Run(scenario, _output);

        Assert.DoesNotContain(run.EmittedKeeperCommands, c => c is BuildRoomCommand);
        Assert.Contains(run.EmittedKeeperCommands, c => c is CreateImpCommand);
        Assert.DoesNotContain(run.Unsupported, s => s.StartsWith("computer_keepers", StringComparison.Ordinal));
    }

    [InstallFact]
    public void Level10AsmodeusDropsItsCreaturesOnItsTrainingRoomsInteriorsUnaided()
    {
        string install = Dk2InstallGate.Path;
        Scenario scenario = ScenarioCorpus.Load("keepers/level10_asmodeus_idle.yaml");
        scenario.DurationTicks = 200;
        ScenarioResult run = ScenarioCorpus.Run(scenario, _output);

        // Skill level 10 and a minimum of 30: never ready, so step 9 moves its creatures (ADR-0317).
        var moves = run.KeeperCommandLog.Where(e => e.Command is TakeCreatureCommand or DropCommand).ToList();
        Assert.NotEmpty(moves);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, "level10")!;
        byte training = ScenarioCorpus.Database.RoomById((byte)RoomTypeId.TrainingRoom).TerrainId;
        foreach (DropCommand put in moves.Select(e => e.Command).OfType<DropCommand>())
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    MapTile around = map[put.Tile.X + dx, put.Tile.Y + dy];
                    Assert.Equal((training, (byte)4), (around.TerrainId, around.PlayerId));
                }
            }
        }
    }

    [InstallFact]
    public void KeeperCommandsAreCountedOnlyWhenThereIsATickToApplyThem()
    {
        Scenario scenario = ScenarioCorpus.Load("keepers/level10_asmodeus_idle.yaml");
        // Mana for the first tick's imp cast: the keeper predicts the cost test as DK2's cast does (ADR-0298).
        scenario.Setup.Players.Single(p => p.Id == 4).Mana = 25000;
        scenario.DurationTicks = 1;
        ScenarioResult one = ScenarioCorpus.Run(scenario, _output);
        Assert.Empty(one.EmittedKeeperCommands);
        Assert.Empty(one.KeeperCommandLog);
        scenario.DurationTicks = 2;
        ScenarioResult two = ScenarioCorpus.Run(scenario, _output);
        Assert.NotEmpty(two.KeeperCommandLog);
        Assert.All(two.KeeperCommandLog, e => Assert.InRange(e.InputTick, 1, scenario.DurationTicks - 1));
    }
}

public class Level11AKeeperScenarioTests
{
    private readonly ITestOutputHelper _output;

    public Level11AKeeperScenarioTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [InstallFact]
    public void Level11ADrakoBridgesTheLavaWithStoneThenCallsItsArmyAtAnAttackedEnemyHeart_WithAmbientRats()
    {
        Scenario scenario = ScenarioCorpus.Load("keepers/level11a_drako_attack.yaml");
        ScenarioResult run = ScenarioCorpus.Run(scenario, _output);

        // The planner picks Morgana (player 6) among four enemies and tags the corridor's first rock
        // north of the Lair; the lava two tiles on takes two Stone Bridge tiles, each
        // touching Drako's own floor (0x004FDC50, 0x0044F630, ADR-0304); the tunnel goes on, and the
        // later draws may redirect the army to another enemy. Lava never takes the Wooden Bridge.
        Assert.Empty(run.ExpectationFailures);
        KeeperAIState state = run.KeeperStates[5];
        // Morgana first; never Raksha (bit 7), whom the level's first turn allies with Drako (ADR-0377).
        Assert.Equal((1 << 6, 1 << 6, 0), (state.PlayersAttackedFlags & (1 << 6), state.FirstAttackFlag & (1 << 6), state.PlayersAttackedFlags & (1 << 7)));
        Assert.DoesNotContain(run.Events, e => e.Kind == "engaged" && e.Detail.Contains("player=5 heart=7"));
        KeeperCommandEmission tag = Assert.Single(run.KeeperCommandLog, e => e.Command is TagTilesCommand t && t.PlayerId.Value == 5 && t.Tiles.Contains(new TilePos(64, 41)));
        Assert.Equal((byte)5, tag.Command.PlayerId);

        List<(int Tick, BuildRoomCommand Build)> spans = [.. run.KeeperCommandLog
            .Where(e => e.Command is BuildRoomCommand b && b.PlayerId.Value == 5 && BridgeRules.IsBridge(ScenarioCorpus.Database.Room(b.RoomId)))
            .Select(e => (e.InputTick, (BuildRoomCommand)e.Command))];
        Assert.Equal([new TilePos(64, 40), new TilePos(64, 39)], spans.Take(2).Select(s => s.Build.Tiles[0]));
        Assert.True(tag.InputTick < spans[0].Tick);
        Assert.True(spans[0].Tick < spans[1].Tick);
        Assert.All(spans, s => Assert.Equal(RoomTypeId.StoneBridge, s.Build.RoomId));
        Assert.Contains(run.KeeperCommandLog, e => e.InputTick > spans[1].Tick
            && e.Command is TagTilesCommand t && t.PlayerId.Value == 5 && t.Tiles.Contains(new TilePos(64, 38)));

        KeeperCommandEmission[] calls = [.. run.KeeperCommandLog.Where(e => e.Command is CastSpellAtPlaceCommand c && c.PlayerId.Value == 5)];
        Assert.NotEmpty(calls);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "level11A")!;
        var stock = WorldState.FromMap(ScenarioCorpus.Database, map, map.Tiles.Select(t => t.PlayerId).Distinct());
        for (int i = 0; i < calls.Length; i++)
        {
            KeeperCommandEmission callEmission = calls[i];
            long nextCall = i + 1 < calls.Length ? calls[i + 1].InputTick : long.MaxValue;
            var call = (CastSpellAtPlaceCommand)callEmission.Command;
            Assert.Equal((byte)CallToArmsRules.SpellId, call.SpellId);
            Assert.True(callEmission.InputTick > spans[1].Tick);
            int callX = call.X >> 12, callY = call.Y >> 12;
            RoomInstance enemyHeart = Assert.Single(RoomIndex.Build(stock, ScenarioCorpus.Database), room =>
                room.Definition.TypeId == RoomTypeId.DungeonHeart && room.OwnerPlayerId is not (5 or 7)
                && (state.PlayersAttackedFlags & (1 << room.OwnerPlayerId)) != 0
                && callX >= room.MinX - 2 && callX <= room.MaxX + 2
                && callY >= room.MinY - 2 && callY <= room.MaxY + 2);
            Assert.NotNull(enemyHeart);
            // Every call is at an attacked enemy's Heart, and is heeded before the next; or all who heeded the earlier calls
            // attack that Heart, by a blow or a spell, both before the call and after it, and nobody is left to heed it. The
            // army may meet other enemies and traps on the way to a far one, so the fight at a Heart is asked of the whole
            // run, below.
            if (!run.Events.Any(e => e.Kind == "call_to_arms_heeded" && e.Tick.Value >= callEmission.InputTick
                && e.Tick.Value < nextCall && e.Detail.Contains("player=5")))
            {
                string[] army = [.. run.Events.Where(e => e.Kind == "call_to_arms_heeded" && e.Tick.Value < callEmission.InputTick
                    && e.Detail.Contains("player=5")).Select(Creature).Distinct()];
                Assert.NotEmpty(army);
                long window = 15 * SimulationTiming.TicksPerSecond;
                string[] Fighters(long from, long to)
                {
                    return [.. run.Events.Where(e => e.Kind is "heart_hit" or "cast" && e.Tick.Value >= from && e.Tick.Value < to
                        && (e.Detail + " ").Contains($" heart={enemyHeart.OwnerPlayerId} ")).Select(Creature)];
                }

                Assert.Subset(new HashSet<string>(Fighters(callEmission.InputTick - window, callEmission.InputTick)), new HashSet<string>(army));
                Assert.Subset(new HashSet<string>(Fighters(callEmission.InputTick, callEmission.InputTick + window)), new HashSet<string>(army));
            }

            _output.WriteLine($"call t{callEmission.InputTick} at ({callX},{callY}) heart {enemyHeart.OwnerPlayerId}: heeded "
                + string.Join(",", run.Events.Where(e => e.Kind == "call_to_arms_heeded" && e.Detail.Contains("player=5")
                    && e.Tick.Value >= callEmission.InputTick && e.Tick.Value < nextCall).Select(e => e.Tick.Value)));
        }

        Assert.Contains(run.Events, e => e.Kind == "call_to_arms_heeded" && e.Detail.Contains("player=5"));
        Assert.Contains(run.Events, e => e.Kind == "engaged" && e.Detail.Contains("type=Mistress player=5 heart=6"));
        Assert.DoesNotContain(run.Unsupported, s => s.StartsWith("computer_keepers", StringComparison.Ordinal));

        static string Creature(SimEvent e)
        {
            return e.Detail.Split(' ').Single(part => part.StartsWith("creature=", StringComparison.Ordinal));
        }
    }
}

public class Level17KeeperScenarioTests
{
    private readonly ITestOutputHelper _output;

    public Level17KeeperScenarioTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>Whether a duel lasts to the fortieth turn with Harkan's hand free depends on the
    /// run's draws (seed 12345 since ADR-0639 spends turns 37-39 lifting Black Knights), so eight
    /// seeds are run. On each, every call the battle step makes is the whole sequence; across them,
    /// the call is made at the first gate on most.</summary>
    [InstallFact]
    public void Level17HarkanCastsTheCallAtItsFighterAndTakesItDownUnaided()
    {
        int called = 0;
        foreach (ulong seed in KeeperScenarioSeeds.Sweep)
        {
            Scenario scenario = ScenarioCorpus.Load("keepers/level17_harkan_call_to_arms.yaml");
            scenario.Seed = seed;
            ScenarioResult run = ScenarioCorpus.Run(scenario, _output);
            Assert.DoesNotContain(run.Unsupported, s => s.StartsWith("computer_keepers", StringComparison.Ordinal));

            // The battle step's own commands, not a scripted cast: action 54 on a turn divisible by
            // 40 at the Black Knight's tile, and action 63 once the call is seen and Harkan's
            // removal gates fail (ADR-0283). A later fight on a later such turn draws another call.
            var casts = run.KeeperCommandLog
                .Where(e => e.Command is CastSpellAtPlaceCommand { SpellId: CallToArmsRules.SpellId }).ToList();
            var removals = run.KeeperCommandLog.Where(e => e.Command is RemoveCallToArmsCommand).ToList();
            if (casts.Count == 0)
            {
                Assert.DoesNotContain(run.Events, e => e.Kind == "call_to_arms_raised");
            }

            Assert.Equal(casts.Count, removals.Count);
            for (int i = 0; i < casts.Count; i++)
            {
                Assert.Equal(39, casts[i].InputTick % 40);
                Assert.InRange(removals[i].InputTick, casts[i].InputTick + 1, casts[i].InputTick + 1 + KeeperBattleStep.CastGraceTurns);
            }
            if (casts.Count == 0 || casts[0].InputTick != 39)
            {
                continue;
            }
            // A call at the first gate is the scenario's whole sequence: raised, heeded, the removal
            // refused, at the duel it places at (3,7)-(4,7), whose tile contact motion picks.
            Assert.True(run.ExpectationFailures.Count == 0, $"seed {seed}: {string.Join("; ", run.ExpectationFailures)}");
            var call = (CastSpellAtPlaceCommand)casts[0].Command;
            Assert.Equal((byte)4, call.PlayerId);
            Assert.InRange(call.X >> 12, 3, 5);
            Assert.InRange(call.Y >> 12, 6, 8);
            called++;
        }
        Assert.True(called >= KeeperScenarioSeeds.Sweep.Length - 2, $"the call was made under {called} of {KeeperScenarioSeeds.Sweep.Length} seeds");
    }

    [InstallFact]
    public void Level17PlayerFiveLiftsItsWoundedBlackKnightToALairUnaided()
    {
        string install = Dk2InstallGate.Path;
        Scenario scenario = ScenarioCorpus.Load("keepers/level17_player5_retreat.yaml");
        GameDatabase database = ScenarioCorpus.Database;
        ScenarioResult run = ScenarioCorpus.Run(scenario, _output);

        // The retreat's own commands, not a scripted move: lifted on the turn after its first, which its pay try spent
        // (0x00477F87) before the wound could send it to bed, each pick-up followed at once by a drop on one of player 5's
        // Lair tiles (ADR-0284, the scenario's comment for the turn). It makes its bed there, turns to it in state 82 and has
        // healed over the retreat's tenth of its health before it sleeps, so nothing lifts it again.
        Assert.Empty(run.ExpectationFailures);
        var moves = run.KeeperCommandLog.Where(e => e.Command is TakeCreatureCommand or DropCommand).ToList();
        Assert.NotEmpty(moves);
        Assert.All(moves, e => Assert.Equal((byte)5, e.Command.PlayerId));
        Assert.All(moves.Chunk(2), pair => Assert.True(pair[0].Command is TakeCreatureCommand && pair[1].Command is DropCommand
            && pair[0].InputTick == pair[1].InputTick));
        Assert.Equal(1, moves[0].InputTick);
        Assert.Equal(2, moves.Count);
        Assert.Contains(run.Events, e => e.Kind == "fell_asleep" && e.Detail.StartsWith(
            $"creature={((TakeCreatureCommand)moves[0].Command).CreatureId} ", StringComparison.Ordinal));
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, "level17")!;
        byte lair = database.RoomById((byte)RoomTypeId.Lair).TerrainId;
        foreach (DropCommand put in moves.Select(e => e.Command).OfType<DropCommand>())
        {
            MapTile landing = map[put.Tile.X, put.Tile.Y];
            Assert.Equal((lair, (byte)5), (landing.TerrainId, landing.PlayerId));
        }
        Assert.DoesNotContain(run.Unsupported, s => s.StartsWith("computer_keepers", StringComparison.Ordinal));
    }

    [InstallFact]
    public void Level17HarkanPutsItsOwnBlackKnightsInItsTrainingRoomUnaided()
    {
        string install = Dk2InstallGate.Path;
        Scenario scenario = ScenarioCorpus.Load("keepers/level17_harkan_training.yaml");
        GameDatabase database = ScenarioCorpus.Database;
        ScenarioResult run = ScenarioCorpus.Run(scenario, _output);

        // The keeper's own commands on the stock map, nothing added. A training move (ADR-0317) is a
        // pick-up and a drop on the same tick, on an interior cell of Harkan's Training Room. Job
        // placement (ADR-0735) lifts alone, and a later tick drops the held Black Knight at the
        // Training Room's position.
        Assert.Empty(run.ExpectationFailures);
        var moves = run.KeeperCommandLog.Where(e => e.Command is TakeCreatureCommand or DropCommand).ToList();
        Assert.NotEmpty(moves);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, "level17")!;
        byte training = database.RoomById((byte)RoomTypeId.TrainingRoom).TerrainId;
        bool IsHarkansTraining(TilePos at)
        {
            return (map[at.X, at.Y].TerrainId, map[at.X, at.Y].PlayerId) == (training, (byte)4);
        }

        for (int i = 0; i < moves.Count; i++)
        {
            Assert.IsType<TakeCreatureCommand>(moves[i].Command);
            if (i + 1 < moves.Count && moves[i + 1].Command is DropCommand put && moves[i + 1].InputTick == moves[i].InputTick)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        Assert.True(IsHarkansTraining(new TilePos(put.Tile.X + dx, put.Tile.Y + dy)), $"training move to {put.Tile}");
                    }
                }

                i++;
                continue;
            }
            // A lone lift is job placement's; its drop comes on a later tick, the next command.
            KeeperCommandEmission later = Assert.Single(moves.Skip(i + 1).Take(1));
            DropCommand placed = Assert.IsType<DropCommand>(later.Command);
            Assert.True(later.InputTick > moves[i].InputTick);
            Assert.True(IsHarkansTraining(placed.Tile), $"job placement to {placed.Tile}");
            i++;
        }
        Assert.DoesNotContain(run.Unsupported, s => s.StartsWith("computer_keepers", StringComparison.Ordinal));
    }
}

/// <summary>Its own class rather than <see cref="Level17KeeperScenarioTests"/>'s: it runs the
/// longest of Harkan's scenarios twice.</summary>
public class Level17UnassistedKeeperScenarioTests
{
    private readonly ITestOutputHelper _output;

    public Level17UnassistedKeeperScenarioTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [InstallFact]
    public void UnaidedKeeperHasARepeatableCommandStream()
    {
        Scenario scenario = ScenarioCorpus.Load("keepers/level17_harkan_unassisted.yaml");
        ScenarioResult first = ScenarioCorpus.Run(scenario, _output);
        ScenarioResult second = ScenarioCorpus.Run(scenario, _output);

        // The corpus theory leaves this scenario to this test (ScenarioCorpus.RunByTheirOwnTest).
        Assert.Empty(first.ExpectationFailures);
        Assert.Empty(second.ExpectationFailures);
        Assert.Equal(first.HashPerTick, second.HashPerTick);
        Assert.NotEmpty(first.KeeperCommandLog);
        Assert.Equal(first.KeeperCommandLog.Select(Fingerprint),
            second.KeeperCommandLog.Select(Fingerprint));

        // Q546: Harkan's record gives MaxBuildArea (1,1)-(40,64), which refuses the neutral Portals at
        // (53,6) and (16,70) that ours tunnelled to while it planned over the whole map. The original
        // capture shows no Harkan tile east of x = 23 in the top rows (computer-keeper-observations.md).
        Assert.All(first.KeeperCommandLog.Select(e => e.Command).OfType<TagTilesCommand>()
                .Where(t => t.PlayerId == 4 && t.Tagged).SelectMany(t => t.Tiles),
            p => Assert.True(p.X is >= 1 and <= 40 && p.Y is >= 1 and <= 64, $"tagged {p} outside (1,1)-(40,64)"));

        static (int Tick, ulong Hash) Fingerprint(KeeperCommandEmission emission)
        {
            var hash = Hash64.Start();
            emission.Command.HashInto(ref hash);
            return (emission.InputTick, hash.Value);
        }
    }
}

public class Level17PrisonConstructionTests
{
    [InstallFact]
    public void HarkanMinesAndBuildsPrisonWhenTempleRequestsCannotPreemptIt()
    {
        string install = Dk2InstallGate.Path;
        Scenario scenario = ScenarioCorpus.Load("keepers/level17_harkan_unassisted.yaml");
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "level17");
        var builder = new ScenarioWorldBuilder(database, install);
        var inputs = new ScenarioInputBuilder(database, install);
        var unsupported = new List<string>();
        var world = WorldState.FromMap(database, builder.ResolveMap(scenario.Map),
            ScenarioRunner.ActivationOrder(scenario.Setup.Players.Select(p => p.Id),
                GameDatabaseLoader.LoadCampaignPlayers(install, "level17")),
            fogOfWarEnabled: scenario.FogOfWar);
        HashSet<byte> paid = builder.PlaceShippedThings(scenario, world, unsupported);
        builder.PlaceRooms(scenario, world, unsupported);
        builder.PlaceResources(scenario, world, unsupported, paid);
        builder.SpawnCreatures(scenario, world, unsupported);
        // Keep the stock map and seed, but exclude the request that diverts this run from Prison.
        // See hand-drop-landing.md, Level 17 diversion controls; this is a controlled remake run.
        Assert.True(world.Availability(4, AvailabilityKind.Room, (int)RoomTypeId.Temple) > 0);
        world.SetAvailability(4, AvailabilityKind.Room, (int)RoomTypeId.Temple, 0);
        Assert.Equal(0, world.Availability(4, AvailabilityKind.Room, (int)RoomTypeId.Temple));
        var simulation = new GameSimulation(database, world, scenario.CreateRandom(),
            SimulationSystems.Default(), builder.ResolveShippedTriggers(scenario, "level17"));
        var events = new ListEventSink();
        simulation.ObserveWith(events);
        KeeperAI keeper = Assert.Single(inputs.CreateComputerKeepers(scenario, skirmish: null, "level17", world, unsupported));
        var staging = new KeeperStaging();
        IReadOnlyList<PlayerCommand> pending = [];
        var commands = new List<PlayerCommand>();
        for (int tick = 0; tick < scenario.DurationTicks; tick++)
        {
            simulation.Tick(new InputFrame(pending));
            if (tick + 1 == scenario.DurationTicks)
            {
                break;
            }

            pending = keeper.Think(database, world, staging);
            commands.AddRange(pending);
        }

        Assert.Contains(events.Events, e => e.Kind == "destroyed" && e.Detail.Contains("player=4 MineGold"));
        Assert.Contains(events.Events, e => e.Kind == "built" && e.Detail.Contains("player=4 room=Prison"));
        Assert.Contains(commands, c => c is BuildRoomCommand { PlayerId.Value: 4, RoomId: RoomTypeId.Prison });
    }
}

/// <summary>Harkan's stores filled exactly and a floor pile for its imps (ADR-0327): a modern-run
/// result; no original capture of this setup exists (Q518).</summary>
public class Level17TreasuryNeedScenarioTests
{
    private readonly ITestOutputHelper _output;

    public Level17TreasuryNeedScenarioTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [InstallFact]
    public void HarkanGrowsItsTreasuryNorthwardWhenItsImpsFindNoStore_ModernRunOriginalUnseenQ518()
    {
        Scenario scenario = ScenarioCorpus.Load("keepers/level17_harkan_treasury_full.yaml");
        ScenarioResult run = ScenarioCorpus.Run(scenario, _output);
        Assert.Empty(run.ExpectationFailures);

        // The carrier's store chooser posts 42 once, and the walk acknowledges it on the next input tick.
        SimEvent full = Assert.Single(run.Events, e => e.Kind == "room_message"
            && e.Detail.StartsWith("player=4 kind=42 room=Treasury", StringComparison.Ordinal));
        Assert.Contains(run.KeeperCommandLog, e => e.Command is AcknowledgePlayerMessageCommand { PlayerId.Value: 4 }
            && e.InputTick == full.Tick.Value + 1);

        // 0x004FBE00 on the stock Treasury (rows 5 to 9): north is the only side whose strip and gap
        // line pass, west and east being owned wall twice over. Policy 0 builds just that row.
        var built = run.KeeperCommandLog.Select(e => e.Command).OfType<BuildRoomCommand>()
            .Where(b => b.RoomId == RoomTypeId.Treasury).SelectMany(b => b.Tiles).Distinct().OrderBy(t => t.X).ToList();
        Assert.Equal([new TilePos(12, 4), new TilePos(13, 4), new TilePos(14, 4), new TilePos(15, 4)], built);

        // Whether a later load lands in the new row is left open: it depends on what Harkan spends
        // meanwhile. Since ADR-0355 a Heart rim tile takes a carrier whatever it holds, and in this
        // run the Heart absorbs every later load; before it, the loads reached the new row only
        // through a loop of Heart overflow piles fetched and carried back.
    }
}

public class Level18KeeperScenarioTests
{
    private readonly ITestOutputHelper _output;

    public Level18KeeperScenarioTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [InstallFact]
    public void Level18NemesisHealsItsSleepingBlackKnightUnaidedAndTheSimulationAppliesTheHeal()
    {
        string install = Dk2InstallGate.Path;
        Scenario scenario = ScenarioCorpus.Load("keepers/level18_nemesis_heal.yaml");
        ScenarioResult run = ScenarioCorpus.Run(scenario, _output);

        // The battle step's own cast, not a scripted one, and the level's own availability, not
        // the scenario's: no player lists a spell, and the VARIABLES rows give Nemesis Heal at 3.
        Assert.Empty(run.ExpectationFailures);
        Assert.All(scenario.Setup.Players, p => Assert.Empty(p.Spells));
        GlobalVariables variables = GameDatabaseLoader.LoadCampaignVariables(install, "level18")!;
        Assert.Equal(3, Assert.Single(variables.Availabilities, a => a.Kind == 5 && a.PlayerId == 4 && a.TypeId == 10).Value);
        KeeperCommandEmission emission = Assert.Single(run.KeeperCommandLog, e => e.Command is CastSpellOnCreatureCommand { SpellId: 10 });
        var cast = (CastSpellOnCreatureCommand)emission.Command;
        Assert.Equal((byte)4, cast.PlayerId);
        // The heal lands on the creature the keeper named, for the whole deficit (ADR-0287).
        SimEvent healed = Assert.Single(run.Events, e => e.Kind == "healed");
        Match heal = Regex.Match(healed.Detail, @"target=(\d+) amount=(\d+) landed=(\d+) health=4000");
        Assert.True(heal.Success, healed.Detail);
        Assert.Equal(cast.CreatureId.ToString(), heal.Groups[1].Value);
        Assert.Equal(heal.Groups[2].Value, heal.Groups[3].Value);
        Assert.Equal(healed.Tick.Value, emission.InputTick);
        Assert.DoesNotContain(run.Unsupported, s => s.StartsWith("computer_keepers", StringComparison.Ordinal));
    }

    /// <summary>Which offensive spells Nemesis reaches within the minute is its own rolls' (Thunderbolt
    /// first, then Inferno, then Chicken, each on its own roll), so thirty-two seeds are run. On each, a
    /// Chicken that lands takes its target into 96 unless the target is already down (216-218 refuse
    /// it, creature-status-effects.md) or frozen (another group-3 state, ChickenRules); across them, each spell is cast, the Inferno burns Nemesis's
    /// own Black Knight, and the whole scenario is met, on at least an eighth. Of 64 seeds 13 meet
    /// all of it, and 13 without the Graveyard bats' draws (Q1884).</summary>
    [InstallFact]
    public void Level18NemesisCastsInfernoAndChickenUnaided_AndTheInfernoBurnsItsOwn()
    {
        int seeds = 0, inferno = 0, ownBurn = 0, chicken = 0, chickened = 0, whole = 0;
        for (ulong seed = 1; seed <= 32; seed++, seeds++)
        {
            Scenario scenario = ScenarioCorpus.Load("keepers/level18_nemesis_inferno_chicken.yaml");
            scenario.Seed = seed;
            ScenarioResult run = ScenarioCorpus.Run(scenario, _output);
            Assert.DoesNotContain(run.Unsupported, s => s.StartsWith("computer_keepers", StringComparison.Ordinal));
            var down = new HashSet<string>();
            var frozenUntil = new Dictionary<string, long>();
            foreach (SimEvent e in run.Events)
            {
                if (e.Kind == "creature_collapsed")
                {
                    down.Add(Field(e.Detail, "creature"));
                }

                if (e.Kind == "frozen")
                {
                    frozenUntil[Field(e.Detail, "creature")] = e.Tick.Value + long.Parse(Field(e.Detail, "ticks"));
                }

                if (e.Kind != "chickened")
                {
                    continue;
                }

                string target = Field(e.Detail, "target");
                bool frozen = frozenUntil.TryGetValue(target, out long until) && e.Tick.Value < until;
                string state = Field(e.Detail, "state");
                Assert.True(state == "96" || (state == "refused" && (down.Contains(target) || frozen)),
                    $"seed {seed} t{e.Tick.Value}: {e.Detail}");
            }
            if (run.Events.Any(e => e.Kind == "cast" && e.Detail.Contains("player=4 spell=9 ")))
            {
                inferno++;
            }

            if (run.Events.Any(e => e.Kind == "inferno_hit" && e.Detail.Contains("owner=4")))
            {
                ownBurn++;
            }

            if (run.Events.Any(e => e.Kind == "cast" && e.Detail.Contains("player=4 spell=11 ")))
            {
                chicken++;
            }

            if (run.Events.Any(e => e.Kind == "chickened" && e.Detail.Contains("state=96")))
            {
                chickened++;
            }

            if (run.ExpectationFailures.Count == 0)
            {
                whole++;
            }
        }
        int least = seeds / 8;
        Assert.True(new[] { inferno, ownBurn, chicken, chickened, whole }.All(n => n >= least),
            $"of {seeds} seeds: Inferno {inferno}, own burned {ownBurn}, Chicken {chicken}, chickened {chickened}, whole {whole}");
    }

    private static string Field(string detail, string name)
    {
        string key = name + "=";
        foreach (string part in detail.Split(' '))
        {
            if (part.StartsWith(key, StringComparison.Ordinal))
            {
                return part[key.Length..];
            }
        }

        return "";
    }
}

/// <summary>Its own class rather than <see cref="Level18KeeperScenarioTests"/>'s: the attack
/// planner's run is the slowest scenario in the corpus.</summary>
public class Level18AttackKeeperScenarioTests
{
    private readonly ITestOutputHelper _output;

    public Level18AttackKeeperScenarioTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [InstallFact]
    public void Level18NemesisGrantsLevelsAndNeverChoosesItsAllies()
    {
        Scenario scenario = ScenarioCorpus.Load("keepers/level18_nemesis_allies.yaml");
        ScenarioResult run = ScenarioCorpus.Run(scenario, _output);

        // The planner's own decisions (ADR-0298), not scripted ones: the readiness grants as
        // commands, and no attack on Fabian (5) or Faust (6), whom the level allies with Nemesis
        // (ADR-0546). These zeros alone would also pass if the planner chose nobody: the positive
        // control, that it skips an ally it would otherwise take, is KeeperAttackPlannerTests'
        // TheNearestEnemyHeartWinsAndAlliesAndFinishedPlayersAreSkipped, as is the call's creep.
        Assert.Empty(run.ExpectationFailures);
        Assert.All(scenario.Setup.Players, p => Assert.Empty(p.Spells));
        var grants = run.KeeperCommandLog.Select(e => e.Command).OfType<GrantCreatureLevelCommand>().ToList();
        // The 27 placed knights do not count against the portal cap (0x004DBF90 counts portal-made
        // creatures only), so the portal adds level-1 arrivals the test grants to as well. A
        // regression count, not DK2 evidence: 39/13 until ADR-0614 refused arrivals without lair space.
        Assert.Equal((36, 12), (grants.Count, grants.Select(g => g.CreatureId).Distinct().Count()));
        Assert.Equal(36, run.Events.Count(e => e.Kind == "level_granted"));
        KeeperAIState state = run.KeeperStates[4];
        Assert.Equal(0, state.PlayersAttackedFlags & ((1 << 5) | (1 << 6)));
        Assert.Equal(0, state.FirstAttackFlag & ((1 << 5) | (1 << 6)));
        Assert.DoesNotContain(run.Unsupported, s => s.StartsWith("computer_keepers", StringComparison.Ordinal));
    }
}

/// <summary>The seeds a sweep runs a seed-sensitive keeper scenario under: the outcome asserted is
/// the rule, on every seed, and the behaviour, on enough of them, not one run's draws.</summary>
internal static class KeeperScenarioSeeds
{
    public static readonly ulong[] Sweep = [1, 2, 3, 4, 5, 6, 7, 8];
}
