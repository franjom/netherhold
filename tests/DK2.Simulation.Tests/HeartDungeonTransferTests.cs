// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class HeartDungeonTransferTests
{
    private static readonly PlayerId Keeper = new PlayerId(PlayerIds.FirstKeeper);
    private static readonly PlayerId Rival = new PlayerId(PlayerIds.FirstKeeper + 1);

    [Theory]
    [InlineData(GameMode.Skirmish, false)]
    [InlineData(GameMode.Skirmish, true)]
    [InlineData(GameMode.Multiplayer, false)]
    [InlineData(GameMode.Multiplayer, true)]
    public void HandoverChangesTheFloorOwnerWithoutReowningDoorsOrTraps(GameMode mode, bool blueprint)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = Setup(database, mode);
        var position = new TilePos(3, 3);
        world.Tile(position).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(position).OwnerPlayerId = Keeper.Value;
        ThingProjection.Place(world, database,
        [
            new DoorThing(new byte[20])
            {
                X = position.X, Y = position.Y, DoorId = 1,
                PlayerId = Keeper.Value, Unknown_0011 = new byte[3],
            },
            new TrapThing(new byte[16])
            {
                X = position.X, Y = position.Y, TrapId = 1,
                PlayerId = Keeper.Value, NumberOfShots = 1,
            },
        ]);
        DoorState door = world.Doors[0];
        TrapState trap = world.Traps[0];
        door.UnderConstruction = blueprint;
        trap.UnderConstruction = blueprint;
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);

        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        simulation.Tick();

        Assert.Equal(Rival, world.Tile(position).OwnerPlayerId);
        Assert.Equal(Keeper.Value, door.PlayerId);
        Assert.Equal(Keeper.Value, trap.PlayerId);
        Assert.Equal(blueprint, door.UnderConstruction);
        Assert.Equal(blueprint, trap.UnderConstruction);
    }

    [Theory]
    [InlineData(GameMode.Skirmish)]
    [InlineData(GameMode.Multiplayer)]
    public void HandoverKeepsTerrainAndTransfersRoomsBeforeTheLaterDefeat(GameMode mode)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = Setup(database, mode);
        world.LocalPlayerId = Rival;
        var inside = new TilePos(3, 3);
        var outside = new TilePos(7, 7);
        world.Tile(inside).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(inside).OwnerPlayerId = Keeper.Value;
        world.Tile(inside).Health = 1;
        world.Tile(inside).ClearExploredBy(Rival);
        world.Tile(outside).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(outside).OwnerPlayerId = Keeper.Value;
        world.Tile(4, 3).OwnerPlayerId = Rival.Value;
        byte foreignTerrain = world.Tile(4, 3).TerrainId;
        RoomRules.Place(database, ref world.Tile(4, 4), database.Room(RoomTypeId.Treasury), Keeper.Value);
        world.Player(Keeper).OwnedArea = new OwnedAreaBounds(new TilePos(2, 2), new TilePos(5, 5));
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        simulation.Tick();
        Assert.Equal(Rival, world.Tile(inside).OwnerPlayerId);
        Assert.True(world.Tile(inside).IsExploredBy(Rival));
        Assert.Equal(Dk2TerrainFixture.ClaimedPath, world.Tile(inside).TerrainId);
        Assert.Equal(database.TerrainById(Dk2TerrainFixture.ClaimedPath).StartingHealth, world.Tile(inside).Health);
        Assert.Equal(Keeper, world.Tile(outside).OwnerPlayerId);
        Assert.Equal(foreignTerrain, world.Tile(4, 3).TerrainId);
        Assert.Equal(Rival, world.Tile(4, 3).OwnerPlayerId);
        Assert.Equal(Rival, world.Tile(4, 4).OwnerPlayerId);
        Assert.Equal(Keeper, world.Tile(5, 5).OwnerPlayerId);
    }

    [Theory]
    [InlineData(GameMode.Campaign, HeartDefeatDisposition.TransferDungeon)]
    [InlineData(GameMode.MyPetDungeon, HeartDefeatDisposition.TransferDungeon)]
    [InlineData(GameMode.Skirmish, HeartDefeatDisposition.None)]
    [InlineData(GameMode.Skirmish, HeartDefeatDisposition.RandomSpecials)]
    public void OtherModesAndSettingsDoNotTransfer(GameMode mode, HeartDefeatDisposition disposition)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = Setup(database, mode);
        world.HeartDefeatDisposition = disposition;
        world.Tile(3, 3).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(3, 3).OwnerPlayerId = Keeper.Value;
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        simulation.Tick();
        Assert.Equal(Keeper, world.Tile(3, 3).OwnerPlayerId);
    }

    [Fact]
    public void DisabledHandoverLeavesRoomTilesAndOtherOwnersAlone()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = Setup(database, GameMode.Skirmish);
        RoomRules.Place(database, ref world.Tile(4, 4), database.Room(RoomTypeId.Treasury), Keeper.Value);
        world.Tile(3, 3).OwnerPlayerId = Rival.Value;
        world.HeartDefeatDisposition = HeartDefeatDisposition.None;
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        simulation.Tick();
        Assert.Equal(Keeper, world.Tile(4, 4).OwnerPlayerId);
        Assert.Equal(Rival, world.Tile(3, 3).OwnerPlayerId);
    }

    [Fact]
    public void NonDefaultBoundsAndSettingSurviveSnapshotsAndAffectTheHash()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = Setup(database, GameMode.Skirmish);
        var simulation = new GameSimulation(database, world, 1, []);
        ulong before = simulation.StateHash();
        world.Player(Keeper).OwnedArea = new OwnedAreaBounds(new TilePos(1, 2), new TilePos(6, 7));
        Assert.NotEqual(before, simulation.StateHash());
        before = simulation.StateHash();
        world.HeartDefeatDisposition = HeartDefeatDisposition.None;
        Assert.NotEqual(before, simulation.StateHash());
        world.HeartDefeatDisposition = HeartDefeatDisposition.TransferDungeon;
        var copied = WorldState.CopyOf(world);
        Assert.Equal(world.HeartDefeatDisposition, copied.HeartDefeatDisposition);
        Assert.Equal(world.Player(Keeper).OwnedArea, copied.Player(Keeper).OwnedArea);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database);
        Assert.Equal(world.Player(Keeper).OwnedArea, restored.World.Player(Keeper).OwnedArea);
        Assert.Equal(world.HeartDefeatDisposition, restored.World.HeartDefeatDisposition);
        Assert.Equal(simulation.StateHash(), restored.StateHash());
    }

    [Fact]
    public void BoundsExpandWithoutShrinkingAndClampTheMargin()
    {
        var bounds = new OwnedAreaBounds(new TilePos(3, 3), new TilePos(5, 5));
        Assert.Equal(bounds, bounds.Expand(new TilePos(4, 4), 10, 10));
        bounds = bounds.Expand(new TilePos(1, 8), 10, 10);
        Assert.Equal(new TilePos(1, 3), bounds.Minimum);
        Assert.Equal(new TilePos(5, 8), bounds.Maximum);
    }

    [Fact]
    public void TerrainOnlyWorldCanLoadAHeartWithoutPlayerRecords()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        LevelMap source = Dk2TerrainFixture.Map();
        var tiles = new MapTile[source.Width * source.Height];
        for (int y = 0; y < source.Height; y++)
        {
            for (int x = 0; x < source.Width; x++)
            {
                tiles[y * source.Width + x] = source[x, y];
            }
        }
        byte heartTerrain = database.Room(RoomTypeId.DungeonHeart).TerrainId;
        tiles[5 * source.Width + 5] = new MapTile(heartTerrain, Keeper.Value, 0, 0);
        var map = new LevelMap(source.Width, source.Height, tiles);
        var world = WorldState.FromMap(database, map, []);
        Assert.Equal(0, world.PlayerCount);
        Assert.Equal(heartTerrain, world.Tile(5, 5).TerrainId);
    }

    private static WorldState Setup(GameDatabase database, GameMode mode)
    {
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Good, PlayerIds.Neutral, Keeper.Value, Rival.Value], gameMode: mode);
        RoomRules.Place(database, ref world.Tile(5, 5), database.Room(RoomTypeId.DungeonHeart), Keeper.Value);
        world.HeartDefeatDisposition = HeartDefeatDisposition.TransferDungeon;
        world.Player(Keeper).OwnedArea = new OwnedAreaBounds(new TilePos(2, 2), new TilePos(5, 5));
        return world;
    }
}
