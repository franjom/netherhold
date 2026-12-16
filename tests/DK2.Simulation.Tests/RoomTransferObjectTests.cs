// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary><c>Room_TransferOwnership</c> (<c>0x004E5650</c>) hands every object on the room's auto-placed list to the
/// new owner through <c>Object_SetOwner</c> (<c>0x0049C850</c>), whatever its type; objects the room did not place
/// stay with their owner (record 004E5650). Driven through world action 49, which calls the transfer directly.</summary>
public sealed class RoomTransferObjectTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 4;
    private const byte Lever = AutoFurnitureRules.CasinoLeverObjectId;
    private const byte Chicken = HatcheryRules.ChickenObjectId;
    private static readonly (int X, int Y)[] RoomTiles = [(3, 2), (4, 2), (3, 3), (4, 3)];

    [Fact]
    public void EveryAutoPlacedObjectOnTheRoomChangesHands()
    {
        (WorldState world, GameDatabase db) = Start();
        ObjectState coop = Place(db, world, HatcheryRules.CoopObjectId, 3, 2, autoPlaced: true);
        // Not only coops: the list holds whatever the room placed (machines, levers, pillars, crypts).
        ObjectState other = Place(db, world, Lever, 4, 3, autoPlaced: true);

        Transfer(world, db);

        Assert.Equal((Rival, Rival), (coop.OwnerPlayerId, other.OwnerPlayerId));
        Assert.True(other.AutoPlaced);
    }

    [Fact]
    public void AnObjectTheRoomDidNotPlaceKeepsItsOwner()
    {
        (WorldState world, GameDatabase db) = Start();
        // A stored or loose object is not on the auto-placed list (a Chicken, a Lair's bed).
        ObjectState loose = Place(db, world, Chicken, 3, 3, autoPlaced: false);

        Transfer(world, db);

        Assert.Equal(Rival, world.Tile(3, 3).OwnerPlayerId);
        Assert.Equal(Keeper, loose.OwnerPlayerId);
    }

    [Fact]
    public void AnAutoPlacedObjectOffTheRoomKeepsItsOwner()
    {
        (WorldState world, GameDatabase db) = Start();
        ObjectState outside = Place(db, world, HatcheryRules.CoopObjectId, 6, 2, autoPlaced: true);

        Transfer(world, db);

        Assert.Equal(Rival, world.Tile(3, 3).OwnerPlayerId);
        Assert.Equal(Keeper, outside.OwnerPlayerId);
    }

    [Fact]
    public void AnAutoPlacedObjectTheNewOwnerAlreadyHoldsIsLeftAlone()
    {
        // Object_SetOwner returns at once for equal owners (0x0049C858); DK2's loop would not end here (record
        // 004E5650's suspected defect), ours just leaves the object as it is.
        (WorldState world, GameDatabase db) = Start();
        ObjectState held = Place(db, world, Lever, 4, 2, autoPlaced: true);
        held.OwnerPlayerId = Rival;

        Transfer(world, db);

        Assert.Equal(Rival, world.Tile(4, 2).OwnerPlayerId);
        Assert.Equal(Rival, held.OwnerPlayerId);
    }

    /// <summary>A Hatchery's slot <c>+0x0D</c> (<c>0x004DE5D0</c>): it lets go of every bird it held and takes in the ones
    /// on its tiles for the new owner; a bird of its own that is out stays its old keeper's, in no room.</summary>
    [Fact]
    public void ACapturedHatcheryHandsOverTheBirdsOnItsTiles()
    {
        (WorldState world, GameDatabase db) = Start(RoomTypeId.Hatchery);
        ObjectState inside = Place(db, world, Chicken, 3, 3, autoPlaced: false);
        ObjectState wandering = Place(db, world, Chicken, 4, 2, autoPlaced: false);
        ObjectState outside = Place(db, world, Chicken, 6, 2, autoPlaced: false);
        RoomInstance hatchery = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(3, 2)))!;
        RoomStoredObjects.Link(inside, hatchery);
        RoomStoredObjects.Link(outside, hatchery);

        Transfer(world, db);

        Assert.Equal((Rival, Rival, Keeper), (inside.OwnerPlayerId, wandering.OwnerPlayerId, outside.OwnerPlayerId));
        Assert.True(hatchery.Contains(inside.HatcheryRoomAnchorTileIndex));
        Assert.True(hatchery.Contains(wandering.HatcheryRoomAnchorTileIndex));
        Assert.Equal(-1, outside.HatcheryRoomAnchorTileIndex);
    }

    private static (WorldState, GameDatabase) Start(RoomTypeId type = RoomTypeId.Library)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
        foreach ((int x, int y) in RoomTiles)
        {
            ref TileState tile = ref world.Tile(x, y);
            tile.TerrainId = db.Room(type).TerrainId;
            tile.OwnerPlayerId = Keeper;
        }

        (world.Tile(6, 2).TerrainId, world.Tile(6, 2).OwnerPlayerId) = (Dk2TerrainFixture.ClaimedPath, Keeper);
        return (world, db);
    }

    private static ObjectState Place(GameDatabase db, WorldState world, byte type, int x, int y, bool autoPlaced)
    {
        ObjectState thing = world.SpawnObject(db, type, Keeper, (y * world.Width) + x);
        thing.AutoPlaced = autoPlaced;
        return thing;
    }

    /// <summary>World action 49 with the one-based tile (4, 3) inside the room.</summary>
    private static void Transfer(WorldState world, GameDatabase db)
    {
        TriggerRecord[] records =
        [
            new GenericTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 5, Type = 34, RepeatCount = 1, ChildTriggerId = 0xFFFF, NextTriggerId = 0,
                Parameters = new Dictionary<string, long> { ["Comparison"] = 5, ["Value"] = 0 },
            },
            new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = unchecked((ushort)-1), Type = 49,
                Parameters = new Dictionary<string, long>
                {
                    ["Unreached_0000"] = 0, ["PlayerId"] = Rival, ["Unreached_0002"] = 0, ["PosX"] = 5, ["PosY"] = 4,
                },
            },
        ];
        TriggerRunResult result = new TriggerExecutor(new TriggerTree(records, 5, playerRoots: []), world.Triggers, world, db).Run(1);
        Assert.Empty(result.Unhandled);
    }
}
