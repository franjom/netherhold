// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class HeartManaTransferTests
{
    private static readonly PlayerId Winner = new PlayerId(3);
    private static readonly PlayerId Fallen = new PlayerId(4);

    [InstallTheory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.Skirmish)]
    public void TheLastBlowTransfersTheFallenKeepersManaInTheOrdinaryTurn(GameMode mode)
    {
        GameSimulation simulation = Create(mode: mode);
        simulation.World.Player(Winner).Mana = 1000;
        simulation.World.Player(Fallen).Mana = 5000;
        Assert.True(simulation.World.Player(Fallen).HeartHealth > 0);

        simulation.Tick();

        AssertHeartFell(simulation, Fallen, Winner);
        Assert.Equal(6000, simulation.World.Player(Winner).Mana);
        Assert.Equal(0, simulation.World.Player(Fallen).Mana);
        Assert.Equal(5000, simulation.World.Player(Winner).OneShotManaGained);
        Assert.Equal(5000, simulation.World.Player(Fallen).OneShotManaSpent);
        Assert.Equal(1, simulation.World.Player(Winner).Statistics.DungeonHeartsDestroyed);
        simulation.Tick();
        Assert.Equal(6000, simulation.World.Player(Winner).Mana);
    }

    [InstallFact]
    public void ALiveHeroPlayerCanReceiveTheTransfer()
    {
        var destroyer = new PlayerId(PlayerIds.Good);
        GameSimulation simulation = Create(blows: [(Fallen, destroyer)]);
        Assert.True(simulation.World.HasPlayer(destroyer));
        Assert.False(PlayerIds.IsKeeper(destroyer.Value));
        simulation.World.Player(destroyer).Mana = 1000;
        simulation.World.Player(Fallen).Mana = 5000;
        Assert.True(simulation.World.Player(Fallen).HeartHealth > 0);

        simulation.Tick();

        AssertHeartFell(simulation, Fallen, destroyer);
        Assert.Equal(0, simulation.World.Player(Fallen).Mana);
        Assert.Equal(5000, simulation.World.Player(Fallen).OneShotManaSpent);
        Assert.Equal(1, simulation.World.Player(destroyer).Statistics.DungeonHeartsDestroyed);
    }

    [InstallFact]
    public void TheDestroyersCeilingDiscardsManaButBothTotalsBookTheWholeAmount()
    {
        GameSimulation simulation = Create();
        int ceiling = ManaRules.Threshold(simulation.Database);
        simulation.World.Player(Winner).Mana = ceiling - 20;
        simulation.World.Player(Fallen).Mana = 5000;
        Assert.True(simulation.World.Player(Fallen).HeartHealth > 0);

        simulation.Tick();

        AssertHeartFell(simulation, Fallen, Winner);
        Assert.Equal(ceiling, simulation.World.Player(Winner).Mana);
        Assert.Equal(0, simulation.World.Player(Fallen).Mana);
        Assert.Equal(5000, simulation.World.Player(Winner).OneShotManaGained);
        Assert.Equal(5000, simulation.World.Player(Fallen).OneShotManaSpent);
    }

    [InstallFact]
    public void AHeartWithNoManaStillFallsAndCreditsTheHeartCount()
    {
        GameSimulation simulation = Create();
        simulation.World.Player(Winner).Mana = 1000;
        simulation.World.Player(Fallen).Mana = 0;
        Assert.True(simulation.World.Player(Fallen).HeartHealth > 0);

        simulation.Tick();

        AssertHeartFell(simulation, Fallen, Winner);
        Assert.Equal(1000, simulation.World.Player(Winner).Mana);
        Assert.Equal(0, simulation.World.Player(Fallen).Mana);
        Assert.Equal(0, simulation.World.Player(Winner).OneShotManaGained);
        Assert.Equal(0, simulation.World.Player(Fallen).OneShotManaSpent);
        Assert.Equal(1, simulation.World.Player(Winner).Statistics.DungeonHeartsDestroyed);
    }

    [InstallTheory]
    [InlineData(4)]
    [InlineData(0)]
    [InlineData(7)]
    public void SelfOrMissingDestroyersLeaveManaUntransferred(byte destroyerNumber)
    {
        var destroyer = new PlayerId(destroyerNumber);
        GameSimulation simulation = Create(blows: [(Fallen, destroyer)]);
        simulation.World.Player(Winner).Mana = 1000;
        simulation.World.Player(Fallen).Mana = 5000;
        Assert.True(simulation.World.Player(Fallen).HeartHealth > 0);
        if (destroyer != Fallen)
        {
            Assert.False(simulation.World.HasPlayer(destroyer));
        }

        simulation.Tick();

        AssertHeartFell(simulation, Fallen, destroyer);
        Assert.Equal(1000, simulation.World.Player(Winner).Mana);
        Assert.Equal(5000, simulation.World.Player(Fallen).Mana);
        Assert.Equal(0, simulation.World.Player(Fallen).OneShotManaGained);
        Assert.Equal(0, simulation.World.Player(Fallen).OneShotManaSpent);
        Assert.Equal(0, simulation.World.Player(Fallen).Statistics.DungeonHeartsDestroyed);
        Assert.Equal(0, simulation.World.Player(Winner).Statistics.DungeonHeartsDestroyed);
    }

    [InstallFact]
    public void TwoHeartsFallingOnTheSameTurnEachTransferExactlyOnce()
    {
        var other = new PlayerId(5);
        GameSimulation simulation = Create("Level17", blows: [(Fallen, Winner), (other, Winner)]);
        simulation.World.Player(Winner).Mana = 1000;
        simulation.World.Player(Fallen).Mana = 5000;
        simulation.World.Player(other).Mana = 7000;
        Assert.True(simulation.World.Player(Fallen).HeartHealth > 0);
        Assert.True(simulation.World.Player(other).HeartHealth > 0);

        simulation.Tick();

        AssertHeartFell(simulation, Fallen, Winner);
        AssertHeartFell(simulation, other, Winner);
        Assert.Equal(13000, simulation.World.Player(Winner).Mana);
        Assert.Equal(12000, simulation.World.Player(Winner).OneShotManaGained);
        Assert.Equal((0, 5000), (simulation.World.Player(Fallen).Mana, simulation.World.Player(Fallen).OneShotManaSpent));
        Assert.Equal((0, 7000), (simulation.World.Player(other).Mana, simulation.World.Player(other).OneShotManaSpent));
        Assert.Equal(2, simulation.World.Player(Winner).Statistics.DungeonHeartsDestroyed);
        simulation.Tick();
        Assert.Equal(13000, simulation.World.Player(Winner).Mana);
    }

    [InstallFact]
    public void SavingBetweenTheTransferAndPaymentPreservesRatesAndEqualHashes()
    {
        GameSimulation original = Create();
        original.World.Player(Winner).Mana = 1000;
        original.World.Player(Fallen).Mana = 5000;
        Assert.True(original.World.Player(Fallen).HeartHealth > 0);
        original.Tick();
        AssertHeartFell(original, Fallen, Winner);
        Assert.Equal(5000, original.World.Player(Fallen).OneShotManaSpent);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), original.Database,
            SimulationSystems.Default(), Triggers("Level10"));
        Assert.Equal(original.StateHash(), restored.StateHash());
        Assert.Equal(5000, restored.World.Player(Winner).OneShotManaGained);

        for (int tick = 0; tick < 8; tick++)
        {
            original.Tick();
            restored.Tick();
            Assert.Equal(original.StateHash(), restored.StateHash());
        }
        Assert.Equal(0, restored.World.Player(Winner).OneShotManaGained);
    }

    [InstallFact]
    public void TheHudShowsTheTransferredGainUntilTheNextPayment()
    {
        GameSimulation simulation = Create(mode: GameMode.Skirmish);
        simulation.World.Player(Winner).Mana = 1000;
        simulation.World.Player(Fallen).Mana = 100;
        simulation.World.Player(Winner).TerrainManaGainPerSecond = 0;
        simulation.World.Player(Winner).TerrainManaGainCapBonus = 0;
        KeeperResourceSnapshot before = new KeeperResourceView(simulation.Database, Winner).Capture(simulation.World);
        Assert.True(before.Income.Value + 100 < ManaRules.GainCapPerSecond(simulation.Database, simulation.World.Player(Winner)));
        Assert.True(simulation.World.Player(Fallen).HeartHealth > 0);

        simulation.Tick();

        AssertHeartFell(simulation, Fallen, Winner);
        KeeperResourceSnapshot after = new KeeperResourceView(simulation.Database, Winner).Capture(simulation.World);
        Assert.Equal(before.Income.Value + 100, after.Income.Value);
        Assert.Equal(before.Upkeep, after.Upkeep);
        simulation.Run(SimulationTiming.TicksPerSecond - 1);
        KeeperResourceSnapshot paid = new KeeperResourceView(simulation.Database, Winner).Capture(simulation.World);
        Assert.Equal(before.Income, paid.Income);
        Assert.Equal(1000 + 100 + before.Income.Value - before.Upkeep.Value, paid.Mana.Value);
    }

    private static void AssertHeartFell(GameSimulation simulation, PlayerId owner, PlayerId destroyer)
    {
        Assert.Equal(0, simulation.World.Player(owner).HeartHealth);
        Assert.Equal(new GameTick(0), simulation.World.Player(owner).HeartDiedTick);
        Assert.Equal(destroyer.Value, simulation.World.Player(owner).KilledByPlayerId);
        Assert.Contains(simulation.World.Messages.Entries,
            message => message.PlayerId == owner && message.Kind == PlayerMessageKind.HeartDestroyed);
    }

    private static GameSimulation Create(string name = "Level10", GameMode mode = GameMode.Campaign,
        (PlayerId Owner, PlayerId Destroyer)[]? blows = null)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, name);
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, name)!;
        List<ThingRecord> things = GameDatabaseLoader.LoadCampaignThings(install, name)!;
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(install, name)!,
            players.Select(p => p.PlayerId), gameMode: mode);
        ThingProjection.Place(world, database, things, players.ToDictionary(p => p.PlayerId, p => p.StartingGold));
        ISimulationSystem[] systems = [new LastBlows(blows ?? [(Fallen, Winner)]), .. SimulationSystems.Default()];
        return new GameSimulation(database, world, 1, systems, Triggers(name));
    }

    private static TriggerTree Triggers(string name)
    {
        string install = Dk2InstallGate.Path;
        return CampaignSimulationFactory.Triggers(GameDatabaseLoader.LoadCampaignLevel(install, name)!,
            GameDatabaseLoader.LoadCampaignPlayers(install, name)!,
            GameDatabaseLoader.LoadCampaignThings(install, name)!,
            GameDatabaseLoader.LoadCampaignTriggers(install, name)!);
    }

    private sealed class LastBlows : ISimulationSystem
    {
        private readonly (PlayerId Owner, PlayerId Destroyer)[] _blows;

        public LastBlows((PlayerId Owner, PlayerId Destroyer)[] blows)
        {
            _blows = blows;
        }

        public string Name
        {
            get { return "controlled Heart final blows"; }
        }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value != 0) { return; }
            foreach ((PlayerId owner, PlayerId destroyer) in _blows)
            {
                context.World.Player(owner).HeartInvulnerable = false;
                Assert.True(context.World.DamageHeart(owner, context.World.Player(owner).HeartHealth, destroyer));
            }
        }
    }
}
