// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class AutoFurnitureTests
{
    private const byte Keeper = 2;

    private static GameDatabase Database()
    {
        return Dk2TerrainFixture.Database();
    }

    private static WorldState World(GameDatabase database)
    {
        return WorldState.FromMap(
        database, Dk2TerrainFixture.Map(), [(byte)0, (byte)1, Keeper]);
    }

    private static void PaintRectangle(
        GameDatabase database, WorldState world, RoomTypeId type,
        int x, int y, int width, int height)
    {
        RoomDef room = database.Room(type);
        for (int dy = 0; dy < height; dy++)
        {
            for (int dx = 0; dx < width; dx++)
            {
                RoomRules.Place(database, ref world.Tile(x + dx, y + dy), room, Keeper);
            }
        }
    }

    [Fact]
    public void LibraryFurnitureUsesOnlyTilesSurroundedOnAllEightSides()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Library, 4, 4, 4, 4);

        new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]).Tick();

        Assert.Equal(
            [Index(world, 5, 5), Index(world, 6, 5), Index(world, 5, 6), Index(world, 6, 6)],
            world.Objects.Select(o => o.TileIndex).Order());
        Assert.All(world.Objects, o =>
        {
            Assert.True(o.AutoPlaced);
            Assert.Contains(o.ObjectTypeId, new byte[]
            {
                Dk2TerrainFixture.BookCaseObjectId,
                Dk2TerrainFixture.LibraryBookObjectId,
            });
        });
    }

    /// <summary><c>0x004EF5E0</c> anchors a checkerboard room's phase on the interior cell with the smallest
    /// x, the first on a tie, and stores (x + y) &amp; 1 of that cell: an interior cell takes furniture when
    /// x + y has the anchor's parity. The room is two rectangles, the upper one narrower, so the cell
    /// first in tile order (6, 3) is not the leftmost interior cell, and the leftmost column (x = 4) holds
    /// two cells of opposite parity, (4, 6) first.</summary>
    [Fact]
    public void ACheckerboardRoomAnchorsOnTheInteriorCellWithTheSmallestX_TheFirstInChainOrderOnATie()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.GuardRoom, 5, 2, 5, 3);
        PaintRectangle(database, world, RoomTypeId.GuardRoom, 3, 5, 7, 4);
        RoomInstance room = Assert.Single(RoomIndex.Build(world, database), r => r.Definition.TypeId == RoomTypeId.GuardRoom);

        HashSet<int> slots = AutoFurnitureRules.FloorSlotSet(world, room);

        int[] interior =
        [
            .. new[] { 6, 7, 8 }.SelectMany(x => new[] { 3, 4, 5 }.Select(y => Index(world, x, y))),
            .. new[] { 4, 5, 6, 7, 8 }.SelectMany(x => new[] { 6, 7 }.Select(y => Index(world, x, y))),
        ];
        int[] expected = [.. interior.Where(t => (((t % world.Width) + (t / world.Width)) & 1) == 0)];
        Assert.Equal(expected.Order(), slots.Order());
        Assert.Contains(Index(world, 4, 6), slots);
        Assert.DoesNotContain(Index(world, 4, 7), slots);
    }

    /// <summary>A keeper-built room's chain is build order (<c>SlabOrder</c>), not index order: with (4, 7) built before
    /// (4, 6) the tie on the leftmost column goes to (4, 7) and the checkerboard takes the other parity
    /// (<c>0x004EF5E0</c> walks the chain from room+0x2D).</summary>
    [Fact]
    public void TheLeftmostTieGoesToTheTileBuiltFirst_NotTheLowerIndex()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.GuardRoom, 5, 2, 5, 3);
        PaintRectangle(database, world, RoomTypeId.GuardRoom, 3, 5, 7, 4);
        RoomInstance room = Assert.Single(RoomIndex.Build(world, database), r => r.Definition.TypeId == RoomTypeId.GuardRoom);
        foreach (int tile in room.TileIndices)
        {
            world.TileAtIndex(tile).SlabOrder = 2;
        }

        world.TileAtIndex(Index(world, 4, 7)).SlabOrder = 1;

        HashSet<int> slots = AutoFurnitureRules.FloorSlotSet(world, room);

        Assert.Contains(Index(world, 4, 7), slots);
        Assert.DoesNotContain(Index(world, 4, 6), slots);
    }

    [Fact]
    public void ASaleThatLeavesNoSlotTakesTheRoomsOwnPieceAndLeavesAnother()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Library, 4, 4, 3, 3);
        var simulation = new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]);
        simulation.Tick();

        ObjectState placedByKeeper = world.SpawnObject(
            database, Dk2TerrainFixture.BookCaseObjectId, Keeper, Index(world, 5, 5));
        ref TileState sold = ref world.Tile(4, 4);
        byte terrain = sold.TerrainId;
        PlayerId owner = sold.OwnerPlayerId;
        RoomRules.Unmake(database, ref sold);
        SlabChain.Changed(world, database, Index(world, 4, 4), terrain, owner);

        Assert.Same(placedByKeeper, Assert.Single(world.Objects));
        Assert.False(placedByKeeper.AutoPlaced);
    }

    [Fact]
    public void ARoomPlacesItsPieceWhateverElseStandsOnTheSlot()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Library, 4, 4, 3, 3);
        RoomInstance room = Assert.Single(RoomIndex.Build(world, database));
        var desired = new List<(int TileIndex, byte ObjectTypeId)>();
        AutoFurnitureRules.DesiredFurniture(world, database, room, desired);
        (int tile, byte type) = Assert.Single(desired);
        ObjectState existing = world.SpawnObject(database, type, Keeper, tile);

        new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]).Tick();

        Assert.Contains(existing, world.Objects);   // 0x004EE11A asks only whether the tile is a slot
        Assert.False(existing.AutoPlaced);
        Assert.Single(world.Objects, o => o.AutoPlaced && o.ObjectTypeId == type && o.TileIndex == tile);
    }

    [Fact]
    public void ARebuildLeavesAHeldObjectThoughFurnitureCanNeverBeHeld()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Library, 4, 4, 3, 3);
        var simulation = new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]);
        simulation.Tick();
        ObjectState held = Assert.Single(world.Objects);
        held.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(held));
        ref TileState sold = ref world.Tile(4, 4);
        (byte terrain, PlayerId owner) = (sold.TerrainId, sold.OwnerPlayerId);
        RoomRules.Unmake(database, ref sold);

        SlabChain.Changed(world, database, Index(world, 4, 4), terrain, owner);

        Assert.Same(held, world.ObjectById(held.Id));
        Assert.Equal(held.Id, Assert.Single(world.Player(Keeper).Hand).Id);
    }

    [Fact]
    public void MissingFurnitureDefinitionDoesNotAbortTheTick()
    {
        GameDatabase basis = Database();
        const byte missingObject = 250;
        RoomDef library = basis.Room(RoomTypeId.Library) with { ObjectIds = [missingObject] };
        var database = new GameDatabase(
            basis.Terrain.Values,
            basis.Rooms.Values.Select(r => r.RoomId == library.RoomId ? library : r),
            basis.Creatures.Values,
            basis.Variables,
            objects: basis.Objects.Values);
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Library, 4, 4, 3, 3);

        Exception? exception = Record.Exception(() =>
            new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]).Tick());

        Assert.Null(exception);
        Assert.Empty(world.Objects);
    }

    [Fact]
    public void FurnitureCountIsTheLibraryCapacityPlusOne()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Library, 4, 4, 4, 4);
        new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]).Tick();
        RoomInstance room = Assert.Single(RoomIndex.Build(world, database));

        Assert.True(AutoFurnitureRules.TryTotalCapacity(world, room, out int capacity));
        Assert.Equal(5, capacity);
    }

    [Fact]
    public void TempleHandNeedsTwoCompleteRingsOfTempleTiles()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        var desired = new List<(int TileIndex, byte ObjectTypeId)>();

        PaintRectangle(database, world, RoomTypeId.Temple, 3, 3, 3, 5);
        AutoFurnitureRules.DesiredFurniture(
            world, database, Assert.Single(RoomIndex.Build(world, database)), desired);
        Assert.Empty(desired);

        PaintRectangle(database, world, RoomTypeId.Temple, 8, 3, 5, 5);
        RoomInstance large = RoomIndex.Build(world, database).Single(r => r.TileIndices.Count == 25);
        AutoFurnitureRules.DesiredFurniture(world, database, large, desired);

        Assert.Equal((Index(world, 10, 5), AutoFurnitureRules.TempleHandObjectId),
            Assert.Single(desired));
    }

    [Fact]
    public void AutoPlacedStateSurvivesSnapshotAndHashing()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Library, 4, 4, 3, 3);
        var simulation = new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]);
        simulation.Tick();

        GameSimulation restored = WorldSnapshot.FromBytes(
            WorldSnapshot.ToBytes(simulation), database, [new LevelPlacedCreatureSystem()]);

        Assert.True(Assert.Single(restored.World.Objects).AutoPlaced);
        Assert.Equal(simulation.StateHash(), restored.StateHash());
    }

    [Fact]
    public void WallFurnitureNeedsAThreeTileStraightWallAndUsesTheFourthObjectId()
    {
        GameDatabase database = WallDatabase();
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Casino, 4, 4, 5, 3);
        for (int x = 4; x <= 8; x++)
        {
            world.Tile(x, 3).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        }

        new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]).Tick();

        ObjectState[] wallObjects = [.. world.Objects.Where(o => o.ObjectTypeId == 68)];
        Assert.Equal([Index(world, 5, 4), Index(world, 7, 4)],
            wallObjects.Select(o => o.TileIndex));
        Assert.All(wallObjects, o => Assert.True(o.AutoPlaced));
    }

    [Fact]
    public void AllowRoomWallsWithoutSolidDoesNotSupportWallFurniture()
    {
        GameDatabase basis = Database();
        TerrainFlags flags = basis.TerrainById(Dk2TerrainFixture.ReinforcedWall).Flags
            | TerrainFlags.AllowRoomWalls;
        GameDatabase database = WallDatabase(flags & ~TerrainFlags.Solid);
        WorldState world = World(database);
        PaintRectangle(database, world, RoomTypeId.Casino, 4, 4, 5, 3);
        for (int x = 4; x <= 8; x++)
        {
            world.Tile(x, 3).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        }

        new GameSimulation(database, world, 1, [new LevelPlacedCreatureSystem()]).Tick();

        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == 68);
    }

    private static GameDatabase WallDatabase(TerrainFlags? wallFlags = null)
    {
        GameDatabase basis = Database();
        RoomDef casino = basis.Room(RoomTypeId.Casino) with { ObjectIds = [87, 59, 67, 68] };
        TerrainDef originalWall = basis.TerrainById(Dk2TerrainFixture.ReinforcedWall);
        TerrainDef wall = originalWall with
        {
            Flags = wallFlags ?? originalWall.Flags | TerrainFlags.AllowRoomWalls,
        };
        return new GameDatabase(
            basis.Terrain.Values.Select(t => t.TerrainId == wall.TerrainId ? wall : t),
            basis.Rooms.Values.Select(r => r.RoomId == casino.RoomId ? casino : r),
            basis.Creatures.Values,
            basis.Variables,
            objects: basis.Objects.Values);
    }

    private static int Index(WorldState world, int x, int y)
    {
        return (y * world.Width) + x;
    }
}
