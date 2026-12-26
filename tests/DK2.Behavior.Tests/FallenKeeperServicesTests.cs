// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class FallenKeeperServicesTests
{
    private static readonly PlayerId Fallen = new PlayerId(4);
    private static readonly PlayerId Rival = new PlayerId(3);

    [InstallTheory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.Skirmish)]
    public void FallenManaAndOneShotLossStayBookedAcrossPayment(GameMode mode)
    {
        GameSimulation simulation = Create(mode);
        simulation.World.Player(Fallen).Mana = 5000;
        simulation.Tick();
        AssertHeartFell(simulation, Rival);
        Assert.Equal(0, simulation.World.Player(Fallen).Mana);
        Assert.Equal(5000, simulation.World.Player(Fallen).OneShotManaSpent);
        int rivalMana = simulation.World.Player(Rival).Mana;

        simulation.Run(SimulationTiming.TicksPerSecond - 1);

        Assert.Equal(0, simulation.World.Player(Fallen).Mana);
        Assert.Equal(5000, simulation.World.Player(Fallen).OneShotManaSpent);
        Assert.NotEqual(rivalMana, simulation.World.Player(Rival).Mana);
        Assert.Equal(0, simulation.World.Player(Rival).OneShotManaGained);
    }

    [InstallTheory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.Skirmish)]
    public void FallenResearchChooserDoesNotSelectANewTarget(GameMode mode)
    {
        GameSimulation simulation = Create(mode);
        simulation.Tick();
        AssertHeartFell(simulation, Rival);
        ArmResearch(simulation, Fallen);
        ArmResearch(simulation, Rival);

        simulation.Tick();

        Assert.Equal(0, simulation.World.Player(Fallen).ResearchTarget);
        Assert.NotEqual(0, simulation.World.Player(Rival).ResearchTarget);
    }

    [InstallTheory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.Skirmish)]
    public void FallenWavesAndFreeImpDeadlineStayPending(GameMode mode)
    {
        GameSimulation simulation = Create(mode);
        simulation.Tick();
        AssertHeartFell(simulation, Rival);
        (TilePos build, TilePos sell) = ArmRooms(simulation);
        ArmFreeImps(simulation);
        KeeperRefreshClock clock = simulation.World.Player(Fallen).KeeperRefresh;

        simulation.Tick(RoomOrders(build, sell));

        Assert.Equal(GameTick.Zero, simulation.World.Player(Fallen).NextFreeImpTick);
        Assert.Equal(clock, simulation.World.Player(Fallen).KeeperRefresh);
        Assert.NotEqual(simulation.Database.Room(RoomTypeId.Lair).TerrainId, simulation.World.Tile(build).TerrainId);
        Assert.Equal(simulation.Database.Room(RoomTypeId.Lair).TerrainId, simulation.World.Tile(sell).TerrainId);
        Assert.Contains(simulation.World.RoomBuildWaves, wave => wave.HasValue);
        Assert.Contains(simulation.World.RoomSellWaves, wave => wave.HasValue);
    }

    [InstallTheory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.Skirmish)]
    public void ContinuingConquestResumesServicesButNotFreeImps(GameMode mode)
    {
        GameSimulation simulation = Create(mode);
        simulation.Tick();
        AssertHeartFell(simulation, Rival);
        Assert.Equal(PlayerStatus.Conquered, simulation.World.Player(Fallen).Status);
        simulation.Tick(InputFrame.Of(new ContinueAfterResultCommand(Fallen)));
        Assert.True(simulation.World.Player(Fallen).KeeperFrameAfterDefeat);
        Assert.NotEqual(0u, simulation.World.Player(Fallen).Finale.Flags & FinaleRules.ContinuedFromConquered);
        AssertServicesResume(simulation, freeImps: false);
    }

    [InstallTheory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.Skirmish)]
    public void ContinuingAWinThenLosingTheHeartKeepsServicesAndPlaying(GameMode mode)
    {
        GameSimulation simulation = Create(mode, deathTick: 2);
        Assert.True(simulation.World.EndGame(simulation.Database, Fallen, PlayerStatus.Won));
        simulation.Tick(InputFrame.Of(new ContinueAfterResultCommand(Fallen)));
        Assert.True(simulation.World.Player(Fallen).KeeperFrameAfterDefeat);
        Assert.Equal(0u, simulation.World.Player(Fallen).Finale.Flags & FinaleRules.ContinuedFromConquered);
        simulation.Run(2);
        AssertHeartFell(simulation, Rival);
        Assert.Equal(PlayerStatus.Playing, simulation.World.Player(Fallen).Status);
        AssertServicesResume(simulation, freeImps: true);
    }

    [InstallTheory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.Skirmish)]
    public void ContinuingALossToHeroesResumesFreeImpsToo(GameMode mode)
    {
        var heroes = new PlayerId(PlayerIds.Good);
        GameSimulation simulation = Create(mode, killer: heroes);
        simulation.Tick();
        AssertHeartFell(simulation, heroes);
        Assert.Equal(PlayerStatus.Lost, simulation.World.Player(Fallen).Status);
        simulation.Tick(InputFrame.Of(new ContinueAfterResultCommand(Fallen)));
        Assert.True(simulation.World.Player(Fallen).KeeperFrameAfterDefeat);
        Assert.Equal(0u, simulation.World.Player(Fallen).Finale.Flags & FinaleRules.ContinuedFromConquered);
        AssertServicesResume(simulation, freeImps: true);
    }

    [InstallTheory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.Skirmish)]
    public void AHeartLostWithoutAKillerKeepsOrdinaryServices(GameMode mode)
    {
        GameSimulation simulation = Create(mode, killer: new PlayerId(PlayerIds.Unowned));
        simulation.Tick();
        AssertHeartFell(simulation, new PlayerId(PlayerIds.Unowned));
        Assert.Equal(PlayerStatus.Playing, simulation.World.Player(Fallen).Status);
        AssertServicesResume(simulation, freeImps: true);
    }

    [InstallFact]
    public void SavingAContinuedConquestKeepsTheServiceAndFreeImpGates()
    {
        GameSimulation original = Create(GameMode.Campaign);
        original.Tick();
        AssertHeartFell(original, Rival);
        original.Tick(InputFrame.Of(new ContinueAfterResultCommand(Fallen)));
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), original.Database,
            SimulationSystems.Default());
        Assert.Equal(original.StateHash(), restored.StateHash());
        AssertServicesResume(original, freeImps: false);
        AssertServicesResume(restored, freeImps: false);
        Assert.Equal(original.StateHash(), restored.StateHash());
        for (int tick = 0; tick < 8; tick++)
        {
            original.Tick();
            restored.Tick();
            Assert.Equal(original.StateHash(), restored.StateHash());
        }
    }

    [InstallFact]
    public void AFallenKeepersPreparedPickupWaitsUntilPlayContinues()
    {
        GameSimulation simulation = Create(GameMode.Campaign);
        simulation.Tick();
        AssertHeartFell(simulation, Rival);
        (TilePos at, _) = ArmRooms(simulation);
        CreatureState creature = simulation.World.SpawnCreature(simulation.Database,
            simulation.Database.CreatureByName("Goblin")!.CreatureId, Fallen, at);
        simulation.Tick(InputFrame.Of(new PickUpCreatureCommand(Fallen, creature.Id)));
        Assert.Equal(creature.Id, simulation.World.Player(Fallen).PendingLiftCreatureId);

        simulation.Tick();

        Assert.False(creature.InHand);
        Assert.Equal(creature.Id, simulation.World.Player(Fallen).PendingLiftCreatureId);
        simulation.Tick(InputFrame.Of(new ContinueAfterResultCommand(Fallen)));
        Assert.True(creature.InHand);
        Assert.Equal(0, simulation.World.Player(Fallen).PendingLiftCreatureId);
    }

    [InstallFact]
    public void TheComputerKeeperIssuesNoOrdersAfterItsDefeatVerdict()
    {
        GameSimulation simulation = Create(GameMode.Campaign);
        simulation.Tick();
        AssertHeartFell(simulation, Rival);
        Assert.Equal(PlayerStatus.Conquered, simulation.World.Player(Fallen).Status);
        KeeperAIParameters parameters = GameDatabaseLoader.LoadCampaignPlayers(Dk2InstallGate.Path, "Level10")!
            .Single(player => player.PlayerId == Fallen.Value).Ai;
        var keeper = new KeeperAI(Fallen, parameters, new SimRandom(1));
        Assert.NotNull(new KeeperView(simulation.Database, simulation.World, Fallen).Heart);
        Assert.Empty(keeper.Think(simulation.Database, simulation.World));
        Assert.Equal(0, keeper.State.TaskTimeCounter);

        simulation.World.Player(Fallen).Status = PlayerStatus.Playing;
        Assert.Contains(keeper.Think(simulation.Database, simulation.World),
            command => command is AcknowledgePlayerMessageCommand);
    }

    private static void AssertServicesResume(GameSimulation simulation, bool freeImps)
    {
        ArmResearch(simulation, Fallen);
        ArmFreeImps(simulation);
        (TilePos build, TilePos sell) = ArmRooms(simulation);
        simulation.World.Player(Fallen).Mana = 10000;
        simulation.World.Player(Fallen).OneShotManaSpent = 123;
        simulation.World.Player(Fallen).KeeperRefresh = new KeeperRefreshClock(GameTick.Zero, GameTick.Zero);
        simulation.Tick(RoomOrders(build, sell));
        Assert.Equal(PlayerStatus.Playing, simulation.World.Player(Fallen).Status);
        Assert.NotEqual(0, simulation.World.Player(Fallen).ResearchTarget);
        Assert.Equal(simulation.Database.Room(RoomTypeId.Lair).TerrainId, simulation.World.Tile(build).TerrainId);
        Assert.NotEqual(simulation.Database.Room(RoomTypeId.Lair).TerrainId, simulation.World.Tile(sell).TerrainId);
        Assert.Equal(freeImps, simulation.World.Player(Fallen).NextFreeImpTick > GameTick.Zero);
        Assert.True(simulation.World.Player(Fallen).KeeperRefresh.NextRefreshTick > GameTick.Zero);
        while (simulation.World.CurrentTick.Value % SimulationTiming.TicksPerSecond != 0)
        {
            simulation.Tick();
        }
        Assert.Equal(0, simulation.World.Player(Fallen).OneShotManaSpent);
    }

    private static void ArmResearch(GameSimulation simulation, PlayerId player)
    {
        simulation.World.Player(player).ResearchTarget = 0;
        simulation.World.SetAvailability(player, AvailabilityKind.Spell, 4, 2);
    }

    private static void ArmFreeImps(GameSimulation simulation)
    {
        foreach (CreatureState creature in simulation.World.Creatures.Where(c => c.OwnerPlayerId == Fallen).ToArray())
        {
            simulation.World.RemoveCreature(creature.Id);
        }
        Assert.True(ImpSupplyRules.ImpCount(simulation.World, Fallen) < ImpSupplyRules.MinimumImps(simulation.Database));
        simulation.World.Player(Fallen).NextFreeImpTick = GameTick.Zero;
    }

    private static (TilePos Build, TilePos Sell) ArmRooms(GameSimulation simulation)
    {
        RoomDef lair = simulation.Database.Room(RoomTypeId.Lair);
        TilePos[] tiles = [.. Enumerable.Range(0, simulation.World.TileCount)
            .Select(i => new TilePos(i % simulation.World.Width, i / simulation.World.Width))
            .Where(at => simulation.Database.TerrainById(simulation.World.Tile(at).TerrainId).IsOwnable
                && !RoomRules.RefusesByTerrainId(simulation.World.Tile(at).TerrainId)
                && RoomRules.IsSuitableGround(simulation.Database, simulation.World.Tile(at), lair)
                && !simulation.Database.TerrainById(simulation.World.Tile(at).TerrainId).IsWater
                && !simulation.Database.TerrainById(simulation.World.Tile(at).TerrainId).IsLava
                && !RoomRules.IsObstructed(simulation.World, at, Fallen))
            .Take(3)];
        Assert.Equal(3, tiles.Length);
        // Defeat removes the old land and rooms. Supply fresh legal inputs without changing the verdict or killer.
        foreach (TilePos at in tiles)
        {
            ManaRules.SetOwner(simulation.World, simulation.Database, ref simulation.World.Tile(at), Fallen);
        }
        simulation.World.SetAvailability(Fallen, AvailabilityKind.Room, (int)RoomTypeId.Lair, 3);
        RoomRules.Place(simulation.Database, ref simulation.World.Tile(tiles[1]), lair, Fallen);
        RoomRules.Place(simulation.Database, ref simulation.World.Tile(tiles[2]), simulation.Database.Room(RoomTypeId.Treasury), Fallen);
        GoldStore.Deposit(simulation.World, simulation.Database, Fallen, 10000);
        Assert.True(GoldStore.Total(simulation.World, Fallen) >= RoomRules.CostPerTile(lair));
        return (tiles[0], tiles[1]);
    }

    private static InputFrame RoomOrders(TilePos build, TilePos sell)
    {
        return InputFrame.Of(BuildRoomCommand.Rect(Fallen, RoomTypeId.Lair, build.X, build.Y, build.X, build.Y),
            SellRoomCommand.Rect(Fallen, sell.X, sell.Y, sell.X, sell.Y));
    }

    private static void AssertHeartFell(GameSimulation simulation, PlayerId killer)
    {
        Assert.Equal(0, simulation.World.Player(Fallen).HeartHealth);
        Assert.Equal(killer.Value, simulation.World.Player(Fallen).KilledByPlayerId);
        Assert.Contains(simulation.World.Messages.Entries,
            message => message.PlayerId == Fallen && message.Kind == PlayerMessageKind.HeartDestroyed);
    }

    private static GameSimulation Create(GameMode mode, long deathTick = 0, PlayerId? killer = null)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "Level10");
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, "Level10")!;
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(install, "Level10")!,
            players.Select(player => player.PlayerId), gameMode: mode);
        ThingProjection.Place(world, database, GameDatabaseLoader.LoadCampaignThings(install, "Level10")!,
            players.ToDictionary(player => player.PlayerId, player => player.StartingGold));
        ISimulationSystem[] systems = [new LastBlow(deathTick, killer ?? Rival), .. SimulationSystems.Default()];
        return new GameSimulation(database, world, 1, systems);
    }

    private sealed class LastBlow : ISimulationSystem
    {
        private readonly long _tick;
        private readonly PlayerId _killer;

        public LastBlow(long tick, PlayerId killer)
        {
            _tick = tick;
            _killer = killer;
        }

        public string Name
        {
            get { return "controlled Heart final blow"; }
        }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value != _tick) { return; }
            context.World.Player(Fallen).HeartInvulnerable = false;
            Assert.True(context.World.Player(Fallen).HeartHealth > 0);
            Assert.True(context.World.DamageHeart(Fallen, context.World.Player(Fallen).HeartHealth, _killer));
        }
    }
}
