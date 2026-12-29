// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Combat;
using DK2.Simulation.Navigation;

namespace DK2.Simulation.Tests;

public sealed class WorldSightTests
{
    [Fact]
    public void CurrentTerrainSightSeesWallEditsWithoutChangingTheRoutingCache()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [PlayerIds.FirstKeeper]);
        var tile = new TilePos(5, 5);
        world.Tile(tile).TerrainId = Dk2TerrainFixture.Rock;
        var navigation = new WorldSteering(db, world);
        navigation.Refresh();
        int rebuilds = navigation.Rebuilds;
        var cached = new WorldSight(navigation, world, db);
        var current = WorldSight.ForCurrentTerrain(world, db);

        world.Tile(tile).TerrainId = Dk2TerrainFixture.DirtPath;

        Assert.False(current.Blocks(tile.X, tile.Y));
        Assert.True(cached.Blocks(tile.X, tile.Y));
        Assert.True(NavBytes.IsSolid(navigation.NavByte(tile.X, tile.Y)));
        Assert.Equal(rebuilds, navigation.Rebuilds);
        world.Tile(tile).TerrainId = Dk2TerrainFixture.Rock;
        Assert.True(current.Blocks(tile.X, tile.Y));
        Assert.True(current.Blocks(-1, tile.Y));
        Assert.True(current.SolidOnly.Blocks(world.Width, tile.Y));
    }

    [Theory]
    [InlineData(RoomTypeId.Library)]
    [InlineData(RoomTypeId.Portal)]
    public void CurrentSolidSightPreservesDoubleQuadOverridesEvenOnAuthoredSolidTerrain(RoomTypeId roomType)
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        RoomDef definition = source.Room(roomType);
        var db = new GameDatabase(source.Terrain.Values.Select(t => t.TerrainId == definition.TerrainId
            ? t with { Flags = t.Flags | TerrainFlags.Solid } : t),
            source.Rooms.Values.Select(r => r.TypeId == roomType ? r with { Construction = TileConstruction.DoubleQuad } : r),
            source.Creatures.Values, source.Variables, objects: source.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [PlayerIds.FirstKeeper]);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 3; x <= 7; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(roomType), PlayerIds.FirstKeeper);
            }
        }
        RoomInstance room = Assert.Single(RoomIndex.Build(world, db));
        Assert.NotEmpty(AutoFurnitureRules.FloorSlotSet(world, room));
        AssertCurrentSolidityMatchesDetachedNavigation(db, world);
    }

    [Fact]
    public void CurrentSolidSightPreservesDoorOverridesWhileTheDoorArmStillStopsSight()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [PlayerIds.FirstKeeper]);
        var tile = new TilePos(5, 5);
        ThingProjection.Place(world, db, [new DoorThing(new byte[20])
        {
            X = tile.X, Y = tile.Y, PlayerId = PlayerIds.FirstKeeper, DoorId = 1, Unknown_0011 = new byte[3],
        }]);
        world.Tile(tile).TerrainId = Dk2TerrainFixture.Rock;
        var sight = WorldSight.ForCurrentTerrain(world, db);
        AssertCurrentSolidityMatchesDetachedNavigation(db, world);
        Assert.False(sight.SolidOnly.Blocks(tile.X, tile.Y));
        Assert.True(sight.Blocks(tile.X, tile.Y));
        world.Doors[0].Open = true;
        AssertCurrentSolidityMatchesDetachedNavigation(db, world);
        Assert.True(sight.SolidOnly.Blocks(tile.X, tile.Y));
        world.Doors[0].Open = false;
        world.Doors[0].UnderConstruction = true;
        AssertCurrentSolidityMatchesDetachedNavigation(db, world);
    }

    [Fact]
    public void CurrentSolidSightHonoursTheRealHeartBuildersStampUntilItsTerrainChanges()
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        var db = new GameDatabase(source.Terrain.Values.Select(t => t.TerrainId == Dk2TerrainFixture.DungeonHeartTerrain
            ? t with { Flags = t.Flags | TerrainFlags.Solid } : t),
            source.Rooms.Values, source.Creatures.Values, source.Variables, objects: source.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [PlayerIds.FirstKeeper]);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 3; x <= 7; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.DungeonHeart), PlayerIds.FirstKeeper);
            }
        }
        ThingProjection.Place(world, db, [new RoomThing(new byte[20])
        {
            X = 5, Y = 5, RoomType = Dk2TerrainFixture.DungeonHeartTerrain,
            PlayerId = PlayerIds.FirstKeeper, InitialHealth = 100,
        }]);
        NavStamp stamp = Assert.Single(world.NavStamps);
        TilePos stampedTile = world.TilePosition(stamp.Tile);
        var sight = WorldSight.ForCurrentTerrain(world, db);
        Assert.Equal(NavBytes.Lava, stamp.Byte);
        Assert.True(db.TerrainById(world.Tile(stampedTile).TerrainId).IsSolid);
        Assert.False(sight.SolidOnly.Blocks(stampedTile.X, stampedTile.Y));
        AssertCurrentSolidityMatchesDetachedNavigation(db, world);

        world.Tile(stampedTile).TerrainId = Dk2TerrainFixture.Rock;

        Assert.True(sight.SolidOnly.Blocks(stampedTile.X, stampedTile.Y));
        AssertCurrentSolidityMatchesDetachedNavigation(db, world);
    }

    private static void AssertCurrentSolidityMatchesDetachedNavigation(GameDatabase db, WorldState world)
    {
        byte[] expected = WorldSteering.CaptureNavigationBytes(db, world);
        ISightBlocker sight = WorldSight.ForCurrentTerrain(world, db).SolidOnly;
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                Assert.Equal(NavBytes.IsSolid(expected[(y * world.Width) + x]), sight.Blocks(x, y));
            }
        }
    }
}
