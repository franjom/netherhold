// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class HeroPortalArrivalTests
{
    /// <summary>Turns state 278 takes to lift an arrival from absolute height 0 to the portal floor.</summary>
    private const int RiseTicks = FloorHeightRules.Ordinary / PortalRules.HeroPortalStep;

    [Theory]
    [InlineData(3)]
    [InlineData(1)]
    public void ArrivalRunsOneHandlerPerTurnAndStopsBeforeTheLastStep(byte owner)
    {
        (GameDatabase db, WorldState world, CreatureState creature) = Arrival(owner);
        Assert.Equal(278, creature.Dk2StateId);
        Assert.Equal(-FloorHeightRules.Ordinary, creature.PosZ);
        int startY = creature.PosY;
        DK2.Simulation.Steering.Fixed16Vector bodyStart = creature.Body.Pos;
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Run(RiseTicks - 1);
        Assert.Equal(278, creature.Dk2StateId);
        Assert.Equal(-PortalRules.HeroPortalStep, creature.PosZ);
        sim.Tick();
        Assert.Equal(279, creature.Dk2StateId);
        Assert.Equal(0, creature.PosZ);
        Assert.Equal(startY, creature.PosY);
        sim.Run(7);
        Assert.Equal(279, creature.Dk2StateId);
        Assert.Equal(startY + 7 * Fp32.One / 8, creature.PosY);
        Assert.Equal(bodyStart, creature.Body.Pos);
        Assert.Equal(creature.Tile.Y * world.Width + creature.Tile.X, creature.TileLink.TileIndex);
        Assert.Equal((creature.HeroPortalExitY >> 16) & ushort.MaxValue, creature.StateTargetX & ushort.MaxValue);
        sim.Tick();
        Assert.Equal(280, creature.Dk2StateId);
        Assert.Equal(startY + 7 * Fp32.One / 8, creature.PosY);
        sim.Tick();
        if (owner == PlayerIds.Good)
        {
            Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        }
        else
        {
            Assert.NotEqual(PortalRules.HeroPortalLairState, creature.Dk2StateId);
            Assert.Equal(LairRules.MakingAHomeState, creature.UtilityNewState);
            Assert.Equal(7, creature.Dk2StateId);
        }
    }

    [Theory]
    [InlineData(-1024, -512, 278)]
    [InlineData(-512, 0, 279)]
    [InlineData(-1, 0, 279)]
    public void RiseUsesRawHeightUntilTheNormalSetterThreshold(int before, int after, int state)
    {
        (GameDatabase db, WorldState world, CreatureState creature) = Arrival(3);
        creature.PosZ = before;
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Tick();
        Assert.Equal(after, creature.PosZ);
        Assert.Equal(state, creature.Dk2StateId);
    }

    [Fact]
    public void RawExitSetterDropsAnOverheightPositionBeforeThePhysicalPass()
    {
        (GameDatabase db, WorldState world, CreatureState creature) = Arrival(3);
        var sim = new GameSimulation(db, world, 42, [new CreatureJobSystem()]);
        sim.Run(RiseTicks);
        Assert.Equal(PortalRules.HeroPortalExitingState, creature.Dk2StateId);
        creature.PosZ = 2 * Fp32.One;
        sim.Tick();
        Assert.Equal(2 * Fp32.One, creature.PosZ);
        creature.PosZ++;
        sim.Tick();
        Assert.Equal(Fp32.One, creature.PosZ);
    }

    [Fact]
    public void OffCentreArrivalKeepsXAndDoesNotCommitAnOvershootingExitStep()
    {
        (GameDatabase db, WorldState world, CreatureState creature) = Arrival(3);
        creature.PosX += Fp32.One / 16;
        creature.PosY += Fp32.One / 16;
        int startX = creature.PosX;
        int startY = creature.PosY;
        int goal = creature.Tile.Y * Fp32.One + Fp32.One + Fp32.One / 2;
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Run(RiseTicks);
        Assert.Equal(startX, creature.PosX);
        Assert.Equal(startY, creature.PosY);
        Assert.Equal(goal, creature.HeroPortalExitY);
        sim.Run(8);
        Assert.Equal(PortalRules.HeroPortalLairState, creature.Dk2StateId);
        Assert.Equal(startX, creature.PosX);
        Assert.Equal(startY + 7 * Fp32.One / 8, creature.PosY);
        Assert.True(creature.PosY < goal);
    }

    [Fact]
    public void AboveFloorExitStillRunsGravityAndThePhysicalBodyCommit()
    {
        (GameDatabase db, WorldState world, CreatureState creature) = Arrival(3);
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Run(RiseTicks);
        creature.PosZ = Fp32.One;
        creature.CreationVelocityZ = -Fp32.One;
        int before = creature.PosZ;
        sim.Tick();
        Assert.True(creature.PosZ < before);
        Assert.Equal(creature.PosY, creature.Body.Pos.Y >> 4);
    }

    [Fact]
    public void SaveDuringExitRetainsTheOriginalGoalAndContinuesIdentically()
    {
        (GameDatabase db, WorldState world, CreatureState creature) = Arrival(3);
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Run(RiseTicks + 4);
        Assert.Equal(279, creature.Dk2StateId);
        ulong before = sim.StateHash();
        creature.HeroPortalExitY++;
        Assert.NotEqual(before, sim.StateHash());
        creature.HeroPortalExitY--;
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db, SimulationSystems.Default());
        for (int i = 0; i < 5; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
    }

    private static (GameDatabase, WorldState, CreatureState) Arrival(byte owner)
    {
        GameDatabase fixture = Dk2TerrainFixture.Database();
        var level = new GlobalVariables();
        level.CreaturePool.Add(new CreaturePoolEntry(7, 15, 3));
        level.Availabilities.Add(new AvailabilityEntry(2, 3, 7, 3));
        GameDatabase db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values,
            fixture.Creatures.Values.Select(c => c.CreatureId == 7 ? c with
            {
                Flags2 = c.Flags2 | CreatureFlags2.AvailableViaHeroPortal,
            } : c), fixture.Variables, fixture.KeeperSpells.Values, fixture.Objects.Values,
            fixture.Doors.Values, fixture.Traps.Values, fixture.CreatureSpells.Values,
            fixture.Shots.Values, fixture.Effects.Values, fixture.EffectElements.Values).ForLevel(level);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, 1, 2, 3, 4]);
        for (int y = 5; y < 8; y++)
        {
            for (int x = 5; x < 8; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.HeroPortal), 3);
            }
        }
        RoomRules.Place(db, ref world.Tile(10, 6), db.Room(RoomTypeId.Lair), 3);
        for (int x = 5; x <= 10; x++)
        {
            world.Tile(x, 8).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(x, 8).OwnerPlayerId = 3;
        }
        world.Tile(10, 7).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(10, 7).OwnerPlayerId = 3;
        world.Tile(6, 6).EntranceIdleTicks = PortalRules.SpawnIntervalTicks(db, 0) - 1;
        new GameSimulation(db, world, 42, [new PortalSystem()]).Tick();
        CreatureState creature = Assert.Single(world.Creatures);
        creature.OwnerPlayerId = owner;
        return (db, world, creature);
    }
}
