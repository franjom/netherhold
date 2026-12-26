// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class HeartPortalGemTests
{
    private static readonly PlayerId Winner = new PlayerId(3);

    [InstallFact]
    public void LevelTenLastHeartLeavesTheGemBeforeTheVerdictAndTheReaperTakesIt()
    {
        byte? statusAtCreation = null;
        GameSimulation simulation = Create("Level10", afterDestruction: context =>
        {
            if (Gems(context.World).Any())
            {
                statusAtCreation ??= context.World.Player(4).Status;
            }
        });
        var sink = new ListEventSink();
        simulation.ObserveWith(sink);
        TilePos expected = GemTile(simulation, new PlayerId(4));

        simulation.Tick();

        ObjectState gem = Assert.Single(Gems(simulation.World));
        Assert.Equal(PlayerIds.Good, gem.OwnerPlayerId);
        Assert.Equal(CreatureState.CentreOf(expected.X), gem.PosX);
        Assert.Equal(CreatureState.CentreOf(expected.Y), gem.PosY);
        Assert.Equal(0, gem.PosZ);
        Assert.Equal(PlayerStatus.Playing, statusAtCreation);
        Assert.Equal(PlayerStatus.Conquered, simulation.World.Player(4).Status);
        Assert.Contains(sink.Events, e => e.EffectRequest?.EffectId.Value == 0x15A
            && e.EffectRequest.Value.Owner.Value == PlayerIds.Good);

        ReachPickup(simulation);

        Assert.Equal(PlayerStatus.Won, simulation.World.Player(Winner).Status);
        Assert.Contains(sink.Events, e => e.Kind == "gem_taken");
        Assert.DoesNotContain(sink.Events, e => e.Kind == "no_gem");
    }

    [InstallFact]
    public void LevelSeventeenFirstEnemyHeartLeavesNothingAndTheLastLeavesOneGem()
    {
        GameSimulation simulation = Create("Level17", targets: [new PlayerId(5), new PlayerId(4)]);
        Assert.Equal(3, simulation.World.ActivePlayerOrder.Count(id => PlayerIds.IsKeeper(id.Value)));

        simulation.Tick();
        Assert.Empty(Gems(simulation.World));
        Assert.Equal(PlayerStatus.Conquered, simulation.World.Player(5).Status);
        Assert.Equal(PlayerStatus.Playing, simulation.World.Player(4).Status);

        simulation.Tick();
        Assert.Single(Gems(simulation.World));
        ReachPickup(simulation);
        Assert.Equal(PlayerStatus.Won, simulation.World.Player(Winner).Status);
    }

    [InstallFact]
    public void AnAlreadyWinningKeeperStillCountsAgainstTheLastHeartGem()
    {
        var target = new PlayerId(4);
        GameSimulation simulation = Create("Level17", targets: [target]);
        simulation.World.EndGame(simulation.Database, new PlayerId(5), PlayerStatus.Won);
        Assert.True(simulation.World.Player(target).HeartHealth > 0);
        GameTick deathTick = simulation.CurrentTick;
        simulation.Tick();
        Assert.Equal(0, simulation.World.Player(target).HeartHealth);
        Assert.Equal(deathTick, simulation.World.Player(target).HeartDiedTick);
        Assert.Equal(PlayerStatus.Won, simulation.World.Player(5).Status);
        Assert.Empty(Gems(simulation.World));
    }

    [InstallTheory]
    [InlineData(GameMode.Skirmish, false)]
    [InlineData(GameMode.Multiplayer, false)]
    [InlineData(GameMode.Campaign, true)]
    public void OtherModesAndTheLocalHeartLeaveNoGem(GameMode mode, bool ownHeart)
    {
        PlayerId target = ownHeart ? Winner : new PlayerId(4);
        GameSimulation simulation = Create("Level10", mode, [target]);
        Assert.True(simulation.World.Player(target).HeartHealth > 0);
        GameTick deathTick = simulation.CurrentTick;
        simulation.Tick();
        Assert.Equal(0, simulation.World.Player(target).HeartHealth);
        Assert.Equal(deathTick, simulation.World.Player(target).HeartDiedTick);
        Assert.Empty(Gems(simulation.World));
    }

    [InstallFact]
    public void AnUnflaggedCampaignLastEnemyHeartCreatesNoAdditionalGem()
    {
        var target = new PlayerId(4);
        GameSimulation simulation = Create("Level7", targets: [target]);
        Assert.Equal(GameMode.Campaign, simulation.World.GameMode);
        Assert.NotEqual(simulation.World.LocalPlayerId, target);
        Assert.Equal(0, simulation.Database.Level!.Flags & 0x200);
        Assert.Equal(new PlayerId[] { Winner, target },
            simulation.World.ActivePlayerOrder.Where(id => PlayerIds.IsKeeper(id.Value)).OrderBy(id => id.Value));
        int[] existingGems = [.. Gems(simulation.World).Select(gem => gem.Id)];
        Assert.True(simulation.World.Player(target).HeartHealth > 0);
        GameTick deathTick = simulation.CurrentTick;

        simulation.Tick();

        Assert.Equal(0, simulation.World.Player(target).HeartHealth);
        Assert.Equal(deathTick, simulation.World.Player(target).HeartDiedTick);
        Assert.Equal(PlayerStatus.Conquered, simulation.World.Player(target).Status);
        Assert.Equal(existingGems, Gems(simulation.World).Select(gem => gem.Id));
    }

    [InstallFact]
    public void LevelFourStartsWithItsLordCarriedGem()
    {
        GameSimulation simulation = Create("Level4");
        Assert.Equal(0, simulation.Database.Level!.Flags & 0x200);
        ObjectState gem = Assert.Single(Gems(simulation.World));
        Assert.True(gem.CarriedByCreatureId > 0);
        Assert.True(simulation.World.CreatureById(gem.CarriedByCreatureId)!.GemCarrier);
    }

    [InstallFact]
    public void SavingAfterTheGemAppearsPreservesTheExistingFinaleThroughPickup()
    {
        GameSimulation original = Create("Level10");
        original.Run(2);
        Assert.Single(Gems(original.World));
        Assert.Equal(0, original.World.Player(Winner).Finale.PickupTick);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), original.Database,
            SimulationSystems.Default(), Triggers("Level10"));
        Assert.Equal(original.StateHash(), restored.StateHash());

        for (int tick = 0; tick < 600 && original.World.Player(Winner).Finale.PickupTick == 0; tick++)
        {
            original.Tick();
            restored.Tick();
            Assert.Equal(original.StateHash(), restored.StateHash());
        }

        Assert.True(original.World.Player(Winner).Finale.PickupTick > 0);
        Assert.Equal(original.World.Player(Winner).Finale.PickupTick, restored.World.Player(Winner).Finale.PickupTick);
        Assert.Equal(PlayerStatus.Won, restored.World.Player(Winner).Status);
    }

    private static IEnumerable<ObjectState> Gems(WorldState world)
    {
        return world.Objects.Where(o => o.ObjectTypeId == TriggerExecutor.PortalGemObjectId);
    }

    private static TilePos GemTile(GameSimulation simulation, PlayerId owner)
    {
        RoomInstance room = RoomIndex.Build(simulation.World, simulation.Database)
            .Single(r => r.Definition.TypeId == RoomTypeId.DungeonHeart && r.OwnerPlayerId == owner.Value);
        return simulation.World.TilePosition(SlabChain.FirstSlab(simulation.World, room)) + new TilePos(1, 1);
    }

    private static void ReachPickup(GameSimulation simulation)
    {
        for (int tick = 0; tick < 600 && simulation.World.Player(Winner).Finale.PickupTick == 0; tick++)
        {
            simulation.Tick();
        }
        Assert.True(simulation.World.Player(Winner).Finale.PickupTick > 0);
    }

    private static GameSimulation Create(string name, GameMode mode = GameMode.Campaign,
        PlayerId[]? targets = null, Action<SimulationContext>? afterDestruction = null)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, name);
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, name)!;
        List<ThingRecord> things = GameDatabaseLoader.LoadCampaignThings(install, name)!;
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(install, name)!,
            players.Select(p => p.PlayerId), gameMode: mode);
        ThingProjection.Place(world, database, things, players.ToDictionary(p => p.PlayerId, p => p.StartingGold));
        targets ??= [.. world.ActivePlayerOrder.Where(id => PlayerIds.IsKeeper(id.Value) && id != Winner)];
        var systems = new List<ISimulationSystem> { new LastBlows(targets) };
        foreach (ISimulationSystem system in SimulationSystems.Default())
        {
            systems.Add(system);
            if (system is HeartDestructionSystem && afterDestruction is not null)
            {
                systems.Add(new AfterDestruction(afterDestruction));
            }
        }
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
        private readonly Queue<PlayerId> _targets;

        public LastBlows(IEnumerable<PlayerId> targets)
        {
            _targets = new Queue<PlayerId>(targets);
        }

        public string Name
        {
            get { return "controlled final Heart blows"; }
        }

        public void Execute(SimulationContext context)
        {
            if (_targets.Count == 0) { return; }
            PlayerId victim = _targets.Dequeue();
            context.World.Player(victim).HeartInvulnerable = false;
            context.World.DamageHeart(victim, context.World.Player(victim).HeartHealth, Winner);
        }
    }

    private sealed class AfterDestruction : ISimulationSystem
    {
        private readonly Action<SimulationContext> _observe;

        public AfterDestruction(Action<SimulationContext> observe)
        {
            _observe = observe;
        }

        public string Name
        {
            get { return "observe Heart destruction before verdict"; }
        }

        public void Execute(SimulationContext context)
        {
            _observe(context);
        }
    }
}
