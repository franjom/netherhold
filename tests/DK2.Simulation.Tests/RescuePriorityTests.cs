// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class RescuePriorityTests
{
    [Fact]
    public void RepeatedCommandsAllocateNothingAfterRoomCacheWarmup()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)1, (byte)3]);
        world.Tile(new TilePos(2, 2)).TerrainId = Dk2TerrainFixture.PrisonTerrain;
        world.Tile(new TilePos(2, 2)).OwnerPlayerId = 3;
        CreatureState body = world.SpawnCreature(db, 7, 1, new TilePos(3, 3));
        var probe = new RepeatedCommandsProbe();
        var sim = new GameSimulation(db, world, 42, [probe]);
        sim.Tick(InputFrame.Of(new SetRescuePriorityCommand(3, body.Id, true),
            new SetRescuePriorityCommand(3, body.Id, false)));
        Assert.Equal(0, probe.AllocatedBytes);
        Assert.Equal((ushort)0, body.RescuePriorityMask);
    }

    [Theory]
    [InlineData(1, false, 0)]
    [InlineData(3, false, 4)]
    [InlineData(3, true, 4)]
    public void OneTilePrisonCountsEvenWithoutUsableInteriorButMustBelongToIssuer(
        byte owner, bool ruined, ushort expected)
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)1, (byte)3]);
        world.Tile(new TilePos(2, 2)).TerrainId = Dk2TerrainFixture.PrisonTerrain;
        world.Tile(new TilePos(2, 2)).OwnerPlayerId = owner;
        world.Tile(new TilePos(2, 2)).RoomRuined = ruined;
        RoomInstance prison = Assert.Single(RoomIndex.Build(world, db), r => r.Definition.TypeId == RoomTypeId.Prison);
        Assert.Equal(0, PrisonRules.Capacity(prison));
        CreatureState body = world.SpawnCreature(db, 7, 1, new TilePos(3, 3));
        var sim = new GameSimulation(db, world, 42, [new RescuePrioritySystem()]);
        sim.Tick(InputFrame.Of(new SetRescuePriorityCommand(3, body.Id, true)));
        Assert.Equal(expected, body.RescuePriorityMask);
    }

    [Fact]
    public void ReleasedCreatureCannotBeMarkedAndMixedPathsKeepInputOrder()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)1, (byte)3]);
        world.Tile(new TilePos(2, 2)).TerrainId = Dk2TerrainFixture.PrisonTerrain;
        world.Tile(new TilePos(2, 2)).OwnerPlayerId = 3;
        CreatureState body = world.SpawnCreature(db, 7, 1, new TilePos(3, 3));
        var sim = new GameSimulation(db, world, 42, [new RescuePrioritySystem()]);
        var aiSet = new SetKeeperRescuePriorityCommand(3, new CreatureId(body.Id), true);
        var actionClear = new SetRescuePriorityCommand(3, body.Id, false);
        sim.Tick(InputFrame.Of(aiSet, actionClear));
        Assert.Equal((ushort)0, body.RescuePriorityMask);
        sim.Tick(InputFrame.Of(actionClear, aiSet));
        Assert.Equal((ushort)4, body.RescuePriorityMask);
        Assert.True(world.RemoveCreature(body.Id));
        sim.Tick(InputFrame.Of(actionClear));
        Assert.Equal((ushort)4, body.RescuePriorityMask);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 4)]
    public void NoPrisonIgnoresBothSetAndClear(bool initiallyMarked, ushort expected)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)1, (byte)3]);
        CreatureState body = world.SpawnCreature(db, 7, 1, new TilePos(3, 3));
        body.RescuePriorityMask = expected;
        var sim = new GameSimulation(db, world, 42, [new RescuePrioritySystem()]);
        sim.Tick(InputFrame.Of(new SetRescuePriorityCommand(3, body.Id, !initiallyMarked)));
        Assert.Equal(expected, body.RescuePriorityMask);
    }

    [Theory]
    [InlineData(CreatureActivity.Idle, false, 4)]
    [InlineData(CreatureActivity.Idle, true, 4)]
    [InlineData(CreatureActivity.Dying, false, 4)]
    [InlineData(CreatureActivity.Dead, false, 0)]
    public void PrisonCommandChecksCreatureClassRatherThanHealthOrHand(
        CreatureActivity activity, bool inHand, ushort expected)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)1, (byte)3]);
        world.Tile(new TilePos(2, 2)).TerrainId = Dk2TerrainFixture.PrisonTerrain;
        world.Tile(new TilePos(2, 2)).OwnerPlayerId = 3;
        CreatureState body = world.SpawnCreature(db, 7, 1, new TilePos(3, 3));
        body.Dk2StateId = activity switch
        {
            CreatureActivity.Dying => CreatureDeathRules.DyingState,
            CreatureActivity.Dead => CreatureStateMachine.NoState,
            _ => 1,
        };
        body.Health = 0;
        body.InHand = inHand;
        var sim = new GameSimulation(db, world, 42, [new RescuePrioritySystem()]);
        sim.Tick(InputFrame.Of(new SetRescuePriorityCommand(3, body.Id, true)));
        Assert.Equal(expected, body.RescuePriorityMask);
    }

    [Fact]
    public void CommandHashDistinguishesPlayerTargetAndOperation()
    {
        static ulong Hash(SetRescuePriorityCommand command)
        {
            var hash = Hash64.Start();
            command.HashInto(ref hash);
            return hash.Value;
        }
        ulong original = Hash(new SetRescuePriorityCommand(3, 12, true));
        Assert.NotEqual(original, Hash(new SetRescuePriorityCommand(1, 12, true)));
        Assert.NotEqual(original, Hash(new SetRescuePriorityCommand(3, 13, true)));
        Assert.NotEqual(original, Hash(new SetRescuePriorityCommand(3, 12, false)));
    }

    [Fact]
    public void CommandsPreserveOtherPlayersAndDoNotCaptureTheLivingTarget()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)1, (byte)3]);
        world.Tile(new TilePos(2, 2)).TerrainId = Dk2TerrainFixture.PrisonTerrain;
        world.Tile(new TilePos(2, 2)).OwnerPlayerId = 3;
        world.Tile(new TilePos(5, 5)).TerrainId = Dk2TerrainFixture.PrisonTerrain;
        world.Tile(new TilePos(5, 5)).OwnerPlayerId = 1;
        CreatureState body = world.SpawnCreature(db, 7, 1, new TilePos(3, 3));
        body.RescuePriorityMask = 0x8001;
        int health = body.Health;
        var sim = new GameSimulation(db, world, 42, [new RescuePrioritySystem()]);
        sim.Tick(InputFrame.Of(new SetRescuePriorityCommand(3, body.Id, true)));
        Assert.Equal((ushort)0x8005, body.RescuePriorityMask);
        Assert.Equal((byte)1, body.OwnerPlayerId);
        Assert.Equal(health, body.Health);
        Assert.False(PrisonRules.IsImprisoned(body));
        sim.Tick(InputFrame.Of(new SetRescuePriorityCommand(3, body.Id, false),
            new SetRescuePriorityCommand(3, body.Id, true),
            new SetRescuePriorityCommand(1, body.Id, false)));
        Assert.Equal((ushort)0x8004, body.RescuePriorityMask);
        sim.Tick(InputFrame.Of(new SetRescuePriorityCommand(7, body.Id, true),
            new SetRescuePriorityCommand(3, -1, true)));
        Assert.Equal((ushort)0x8004, body.RescuePriorityMask);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 4)]
    [InlineData(7, 64)]
    [InlineData(0, 0)]
    [InlineData(8, 128)]
    [InlineData(16, 32768)]
    [InlineData(17, 0)]
    [InlineData(32, 0)]
    [InlineData(33, 1)]
    public void MarksUseCompactPlayerIds(byte player, ushort bit)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)1]);
        CreatureState body = world.SpawnCreature(db, 7, 1, new TilePos(3, 3));
        RescuePriorityRules.Set(body, player, true);
        Assert.Equal(bit, body.RescuePriorityMask);
        RescuePriorityRules.Set(body, player, false);
        Assert.Equal((ushort)0, body.RescuePriorityMask);
    }

    [Fact]
    public void NonzeroMarksAreHashedAndSurviveSaveAndContinuation()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)1, (byte)3]);
        world.Tile(new TilePos(2, 2)).TerrainId = Dk2TerrainFixture.PrisonTerrain;
        world.Tile(new TilePos(2, 2)).OwnerPlayerId = 3;
        world.Tile(new TilePos(5, 5)).TerrainId = Dk2TerrainFixture.PrisonTerrain;
        world.Tile(new TilePos(5, 5)).OwnerPlayerId = 1;
        CreatureState body = world.SpawnCreature(db, 7, 1, new TilePos(3, 3));
        var sim = new GameSimulation(db, world, 42, [new RescuePrioritySystem()]);
        ulong before = sim.StateHash();
        body.RescuePriorityMask = 0x8045;
        Assert.NotEqual(before, sim.StateHash());
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db,
            [new RescuePrioritySystem()]);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        var input = InputFrame.Of(new SetRescuePriorityCommand(3, body.Id, false));
        sim.Tick(input);
        restored.Tick(input);
        Assert.Equal((ushort)0x8041, body.RescuePriorityMask);
        Assert.Equal(sim.StateHash(), restored.StateHash());
    }
    private sealed class RepeatedCommandsProbe : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "rescue_priority_allocation_probe";
            }
        }
        public long AllocatedBytes { get; private set; }

        public void Execute(SimulationContext context)
        {
            var system = new RescuePrioritySystem();
            for (int i = 0; i < 32; i++)
            {
                system.Execute(context);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                system.Execute(context);
            }
            AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
