// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class GuardFidelityTests
{
    private static readonly PlayerId Keeper = new PlayerId(PlayerIds.FirstKeeper);

    [Fact]
    public void FullRoomFallbackCountsTheSeekersOwnHeldPlace()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        var tile = new TilePos(3, 3);
        Paint(db, world, RoomTypeId.GuardRoom, tile);
        CreatureState guard = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, tile);
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), guard, 97));
        RoomInstance room = RoomIndex.RoomAt(world, db, world.TileIndex(tile))!;
        Assert.Equal(1, RoomCapacityRules.Occupants(world, room));
        Assert.False(RoomCapacityRules.AnotherHasRoom(world, db, room, guard));
    }

    [Theory]
    [InlineData(RoomTypeId.GuardRoom)]
    [InlineData(RoomTypeId.TrainingRoom)]
    public void NavigationPointSkipsTheCentroidFurnitureSlot(RoomTypeId type)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 2; x <= 4; x++)
            {
                Paint(db, world, type, new TilePos(x, y));
            }
        }
        RoomInstance room = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(3, 3)))!;
        Assert.True(AutoFurnitureRules.IsFloorSlot(world, room, world.TileIndex(new TilePos(3, 3))));
        Assert.Equal(new TilePos(4, 3), RoomNavigationRules.Position(world, room));
    }

    [Fact]
    public void NavigationSearchRestartsFromTheOriginalCentroidAfterTheOwnedCentreSearch()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        for (int i = 1; i <= 5; i++)
        {
            Paint(db, world, RoomTypeId.GuardRoom, new TilePos(i, 1));
            Paint(db, world, RoomTypeId.GuardRoom, new TilePos(1, i));
        }
        RoomInstance room = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(1, 1)))!;
        Assert.Equal((1, 3), (room.CentreFieldX, room.CentreFieldY));
        Assert.Equal(new TilePos(1, 3), RoomNavigationRules.Position(world, room));
    }

    /// <summary>A U whose centroid (4, 3) lies in its open middle: the spiral from (5, 3) runs
    /// seven legs (1, 2, 2, 3, 3, 4, 4 steps: south, west, north, east, south, west, north) through
    /// the gap and finds (2, 1) on the first step of the eighth, east again. The nearest rim tile
    /// to the centroid would be (4, 1).</summary>
    [Fact]
    public void NavigationSpiralWalksItsLaterLegsEastward()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        for (int i = 1; i <= 7; i++)
        {
            Paint(db, world, RoomTypeId.GuardRoom, new TilePos(i, 1));
            Paint(db, world, RoomTypeId.GuardRoom, new TilePos(1, i));
            Paint(db, world, RoomTypeId.GuardRoom, new TilePos(7, i));
        }
        RoomInstance room = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(1, 1)))!;
        Assert.Equal(19, room.TileCount);
        Assert.Equal(new TilePos(2, 1), RoomNavigationRules.Position(world, room));
    }

    /// <summary>0x004E4590's special arms: the Portals take the first slab, the
    /// Heart the first slab plus one on each axis. A 5x5 room, so none of them is its centroid (the
    /// test data has no gate rooms, ids 18 to 24).</summary>
    [Theory]
    [InlineData(RoomTypeId.Portal, 0)]
    [InlineData(RoomTypeId.HeroPortal, 0)]
    [InlineData(RoomTypeId.DungeonHeart, 1)]
    public void NavigationPointOfTheSpecialRoomsIsTheirFirstSlab(RoomTypeId type, int offset)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 3; x <= 7; x++)
            {
                Paint(db, world, type, new TilePos(x, y));
            }
        }
        RoomInstance room = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(5, 5)))!;
        TilePos first = world.TilePosition(SlabChain.FirstSlab(world, room));
        Assert.Equal(first + new TilePos(offset, offset), RoomNavigationRules.Position(world, room));
    }

    [Fact]
    public void EqualDistanceKeepsTheNewestRoomInThePlayersList()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.GuardRoom, new TilePos(3, 3));
        Paint(db, world, RoomTypeId.GuardRoom, new TilePos(7, 3));
        world.Tile(3, 3).RoomListPosition = new RoomListPosition(1);
        world.Tile(7, 3).RoomListPosition = new RoomListPosition(2);
        CreatureState guard = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 3));
        var finder = new Finder(guard);
        new GameSimulation(db, world, 42, [finder]).Tick();
        Assert.True(finder.Chosen!.Contains(world.TileIndex(new TilePos(7, 3))));
    }

    [Fact]
    public void FinderRanksAnIrregularRoomByItsOwnedCentreRatherThanItsBoundingBox()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        for (int i = 1; i <= 5; i++)
        {
            Paint(db, world, RoomTypeId.GuardRoom, new TilePos(i, 1));
            Paint(db, world, RoomTypeId.GuardRoom, new TilePos(1, i));
        }
        Paint(db, world, RoomTypeId.GuardRoom, new TilePos(7, 3));
        CreatureState guard = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 3));
        var finder = new Finder(guard);
        var sim = new GameSimulation(db, world, 42, [finder]);
        sim.Tick();
        RoomInstance? chosen = finder.Chosen;

        Assert.NotNull(chosen);
        Assert.True(chosen.Contains(world.TileIndex(new TilePos(7, 3))));
    }

    [Theory]
    [InlineData(RoomTypeId.GuardRoom, 97)]
    [InlineData(RoomTypeId.TrainingRoom, 108)]
    [InlineData(RoomTypeId.Library, 53)]
    [InlineData(RoomTypeId.Workshop, 63)]
    [InlineData(RoomTypeId.Temple, 101)]
    [InlineData(RoomTypeId.Casino, 145)]
    [InlineData(RoomTypeId.Lair, 79)]
    [InlineData(RoomTypeId.CombatPit, 137)]
    [InlineData(RoomTypeId.Portal, 197)]
    public void RecoveryEntersTheRoomStateWithoutRunningItsHandler(RoomTypeId type, int state)
    {
        CreatureDef def = Dk2TerrainFixture.Goblin() with { CreatureId = 60, HateJobs = [] };
        GameDatabase db = Dk2TerrainFixture.Database(def);
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Treasury, new TilePos(12, 8));
        world.Tile(12, 8).GoldHeld = 10_000;
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 2; x <= 4; x++)
            {
                Paint(db, world, type, new TilePos(x, y));
            }
        }
        Dk2TerrainFixture.FurnishRooms(db, world);
        if (type == RoomTypeId.Casino)
        {
            world.SpawnObject(db, AutoFurnitureRules.CasinoLeverObjectId, Keeper.Value, world.TileIndex(new TilePos(2, 2)));
            world.SpawnObject(db, CasinoStep.RouletteTableObjectId, Keeper.Value, world.TileIndex(new TilePos(3, 3))).AutoPlaced = true;
        }
        CreatureState creature = world.SpawnCreature(db, def.CreatureId, Keeper, new TilePos(3, 3));
        creature.GoldHeld = 1_000;
        StatePlacement.Place(creature, DropLandingRules.GettingUpState);
        creature.StateEnteredTick = -1;
        var status = new CreatureStatusSystem();
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, 42,
            [new CreatureUpdateSystem(status, status.Recovery, new CreatureSleepSystem(), new CombatPitSystem(), new CreatureJobSystem())]);

        sim.Tick();

        Assert.Equal(state, creature.Dk2StateId);
        sim.Tick();
        if (type is RoomTypeId.GuardRoom or RoomTypeId.Lair)
        {
            Assert.NotEqual(state, creature.Dk2StateId);
        }
        if (type == RoomTypeId.Portal)
        {
            Assert.Null(world.CreatureById(creature.Id));
        }
    }

    private static WorldState World(GameDatabase db)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Neutral, Keeper.Value]);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 12; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = Keeper.Value;
            }
        }
        return world;
    }

    private static void Paint(GameDatabase db, WorldState world, RoomTypeId type, TilePos tile)
    {
        RoomRules.Place(db, ref world.Tile(tile), db.Room(type), Keeper.Value);
    }

    private sealed class Finder : ISimulationSystem
    {
        private readonly CreatureState _creature;

        public Finder(CreatureState creature)
        {
            _creature = creature;
        }

        public string Name
        {
            get { return "finder"; }
        }
        public RoomInstance? Chosen { get; private set; }
        public void Execute(SimulationContext context)
        {
            Chosen = RoomCapacityRules.FindRoomWithPlace(context, RoomTypeId.GuardRoom, _creature);
        }
    }
}
