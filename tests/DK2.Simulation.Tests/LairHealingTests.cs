// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The healing half of the lair effect (<c>0x004DFF00</c>), from the update hooks of categories 6 and
/// 9. Sulking's is in <see cref="SulkTests"/>.</summary>
public class LairHealingTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Enemy = 4;
    private const int TravelToPoint = 6;

    private static (GameSimulation Sim, CreatureState Goblin) Start(params ICreatureUpdateStep[] steps)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Enemy]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = Keeper;
            }
        }

        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 5));
        goblin.Health = 500;
        goblin.HealthSourcePlayerId = Enemy;
        // The experience step alone brings the hook, and no handler moves the creature on.
        return (new GameSimulation(db, world, 1, [new CreatureUpdateSystem(steps.Length == 0 ? [new CreatureExperienceSystem()] : steps)]), goblin);
    }

    [Theory]
    [InlineData(LairRules.SelectingBedState)]
    [InlineData(LairRules.MakingAHomeState)]
    [InlineData(81)]
    [InlineData(82)]
    [InlineData(LairRules.SleepingState)]
    [InlineData(84)]
    public void EveryLairStateHealsOnceASecondAsTheOwnersWork(int state)
    {
        (GameSimulation sim, CreatureState goblin) = Start();
        StatePlacement.Place(goblin, state);
        sim.Run(3);
        Assert.Equal((500, Enemy), (goblin.Health, goblin.HealthSourcePlayerId));
        sim.Tick();
        Assert.Equal((600, Keeper), (goblin.Health, goblin.HealthSourcePlayerId));
        sim.Run(4);
        Assert.Equal(700, goblin.Health);
    }

    // 0x0047705A: a walk runs the hook only when the state it goes to has the category of the one it left.
    [Theory]
    [InlineData(81, 82, 500)]
    [InlineData(LairRules.MakingAHomeState, LairRules.MakingAHomeState, 600)]
    [InlineData(CreatureStateMachine.Idle, LairRules.MakingAHomeState, 500)]
    public void OnlyAWalkWithinOneCategoryHeals(int from, int to, int health)
    {
        (GameSimulation sim, CreatureState goblin) = Start();
        StatePlacement.Place(goblin, from);
        CreatureStateMachine.BeginTravel(new StateHookContext(sim.World, sim.Database), goblin, TravelToPoint, to);
        sim.Run(4);
        Assert.Equal(health, goblin.Health);
    }

    [Theory]
    [InlineData(1450, 1500)]
    [InlineData(1500, 1500)]
    [InlineData(1700, 1500)]   // a weak creature rescued early has more than its maximum
    [InlineData(1, 101)]
    public void TheHealStopsAtTheMaximum(int before, int after)
    {
        (GameSimulation sim, CreatureState goblin) = Start();
        StatePlacement.Place(goblin, LairRules.SleepingState);
        goblin.Health = before;
        sim.Run(4);
        Assert.Equal(after, goblin.Health);
    }

    [Fact]
    public void NoHealthIsNotHealed()
    {
        (GameSimulation sim, CreatureState goblin) = Start();
        StatePlacement.Place(goblin, LairRules.SleepingState);
        goblin.Health = 0;
        sim.Run(4);
        Assert.Equal((0, Enemy), (goblin.Health, goblin.HealthSourcePlayerId));
    }

    // The hook (0x004770E0) comes before the handler's wake test (0x004772AA).
    [Fact]
    public void ASleeperMadeWholeWakesInTheSameTurn()
    {
        (GameSimulation sim, CreatureState goblin) = Start(new CreatureSleepSystem());
        LairRules.PlaceBed(sim.World, sim.Database, goblin, sim.World.TileIndex(goblin.Tile));
        ref TileState tile = ref sim.World.Tile(goblin.Tile);
        RoomRules.Place(sim.Database, ref tile, sim.Database.Room(RoomTypeId.Lair), Keeper);
        StatePlacement.Place(goblin, LairRules.SleepingState);
        goblin.Health = 1400;
        sim.Run(3);
        Assert.Equal(LairRules.SleepingState, goblin.Dk2StateId);
        sim.Tick();
        Assert.Equal(1500, goblin.Health);
        Assert.NotEqual(LairRules.SleepingState, goblin.Dk2StateId);
    }

    [Fact]
    public void ACasualtyCarriedToALairWithoutItsBedKeepsItsRemainingTurnsAsHealth()
    {
        (GameSimulation sim, CreatureState goblin) = Start();
        RoomRules.Place(sim.Database, ref sim.World.Tile(goblin.Tile), sim.Database.Room(RoomTypeId.Lair), Keeper);
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(sim.World, sim.Database), goblin));
        goblin.DyingTicks = 60;
        bool rescued = false;
        new GameSimulation(sim.Database, sim.World, 1, [new Probe(c => rescued = CreatureDeathRules.Rescue(c.Hooks, goblin))]).Tick();
        Assert.True(rescued);
        Assert.Equal((CreatureDeathRules.DyingWindowTicks(sim.Database) - 60, 0), (goblin.Health, goblin.DyingTicks));
        Assert.Equal(LairRules.SelectingBedState, goblin.Dk2StateId);
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _body;

        public Probe(Action<SimulationContext> body)
        {
            _body = body;
        }

        public string Name
        {
            get
            {
                return "Probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            _body(context);
        }
    }
}
