// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Tests;

/// <summary>A Treasury's slot +0x09 (<c>0x004F3B60</c>, run by <c>Room_OnTilesChanged</c>, ADR-0669).</summary>
public class TreasuryTileChangeTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;

    private static (GameDatabase, WorldState) World()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        return (db, WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]));
    }

    private static void Build(GameDatabase db, WorldState world, int x, int y, SimRandom? rng = null)
    {
        int index = (y * world.Width) + x;
        ref TileState tile = ref world.TileAtIndex(index);
        byte terrain = tile.TerrainId, owner = tile.OwnerPlayerId;
        RoomRules.Place(db, ref tile, db.Room(RoomTypeId.Treasury), Keeper);
        SlabChain.Changed(world, db, index, terrain, owner, rng);
    }

    [Fact]
    public void ATreasuryBuiltOverLooseGoldBanksItAtOnce()
    {
        (GameDatabase db, WorldState world) = World();
        FloorGold.Drop(world, db, (3 * world.Width) + 3, 120);

        Build(db, world, 3, 3);

        Assert.Equal(120, world.Tile(3, 3).GoldHeld);
        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == FloorGold.FloorGoldObjectId);
    }

    /// <summary>Q1357's loose-pile clause (0x004F3B60) through the public route: the tested
    /// action is a <c>BuildRoomCommand</c> in a real tick — <c>RoomBuildSystem</c>'s paid
    /// tile, <c>SlabChain.Changed</c>, the Treasury's slot +0x09 — never a direct
    /// <c>GoldStore.BankFloorGold</c> or <c>SlabChain</c> call. The tile is laid, and its
    /// pile banked (<c>0x004ED2D8</c>), before the 200 is taken (<c>0x004C5CFD</c>), so the new tile gives its share:
    /// 66, 22, 8, 2 and 1 from each store, then the last 2 from the newest.
    /// The direct-call tests keep their role for the angle and merge arms.</summary>
    [Fact]
    public void ACommandedTreasuryBuiltOverLooseGoldBanksThePile()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        var sim = new GameSimulation(db, world, 11, Dk2TerrainFixture.DefaultSystems());

        // Setup only: the keeper's funded store, and the loose pile the command's tile banks.
        ref TileState store = ref world.Tile(1, 1);
        RoomRules.Place(db, ref store, db.Room(RoomTypeId.Treasury), Keeper);
        Assert.Equal(500, GoldStore.Deposit(world, db, Keeper, 500));
        FloorGold.Drop(world, db, world.TileIndex(new TilePos(3, 3)), 120);

        sim.Tick(InputFrame.Of(BuildRoomCommand.At(Keeper, RoomTypeId.Treasury, new TilePos(3, 3))));

        Assert.Equal(Dk2TerrainFixture.TreasuryTerrain, world.Tile(3, 3).TerrainId);
        Assert.Equal(120 - 99 - 2, world.Tile(3, 3).GoldHeld);
        Assert.Equal(500 - 99, world.Tile(1, 1).GoldHeld);
        Assert.Equal(420, GoldStore.Total(world, Keeper));
        Assert.Equal(0, FloorGold.Total(world, db));     // the pile is gone
        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == FloorGold.FloorGoldObjectId);
    }

    [Fact]
    public void SellingATileReBanksThePiecesWithAFreshAngleEach()
    {
        // Room_RemoveTile frees the old room, whose slot +0x05 empties the store (0x004D9670); each
        // piece's slot +0x09 banks it back, one rand(0x800) per store pile it creates (line 0x14F).
        (GameDatabase db, WorldState world) = World();
        for (int x = 2; x < 5; x++)
        {
            Build(db, world, x, 3);
        }

        world.Tile(2, 3).GoldHeld = 100;
        world.Tile(4, 3).GoldHeld = 200;
        var rng = new SimRandom(11);
        var mirror = new SimRandom(11);

        int index = (3 * world.Width) + 3;
        ref TileState middle = ref world.TileAtIndex(index);
        byte terrain = middle.TerrainId, owner = middle.OwnerPlayerId;
        RoomRules.Unmake(db, ref middle);
        SlabChain.Changed(world, db, index, terrain, owner, rng);

        Assert.Equal(100, world.Tile(2, 3).GoldHeld);
        Assert.Equal(200, world.Tile(4, 3).GoldHeld);
        ushort first = (ushort)mirror.NextInt(0x800), second = (ushort)mirror.NextInt(0x800);
        Assert.Equal(new ushort?[] { first, second }.Order(), new[] { world.Tile(2, 3).StoreGoldHeading, world.Tile(4, 3).StoreGoldHeading }.Order());
    }

    [Fact]
    public void AFirstTileOverLooseGoldDrawsItsPileAngle()
    {
        (GameDatabase db, WorldState world) = World();
        FloorGold.Drop(world, db, (3 * world.Width) + 3, 120);
        var mirror = new SimRandom(5);

        Build(db, world, 3, 3, new SimRandom(5));

        Assert.Equal((ushort)mirror.NextInt(0x800), world.Tile(3, 3).StoreGoldHeading);
    }

    [Fact]
    public void AJoinReBanksOnlyTheAbsorbedRoomsStore()
    {
        // Room_Absorb frees the absorbed room (slot +0x05 empties it); the kept room's piles stay.
        (GameDatabase db, WorldState world) = World();
        Build(db, world, 2, 3);
        Build(db, world, 4, 3);
        world.Tile(2, 3).GoldHeld = 100;
        world.Tile(4, 3).GoldHeld = 200;
        world.Tile(2, 3).StoreGoldHeading = 5;
        world.Tile(4, 3).StoreGoldHeading = 5;
        var mirror = new SimRandom(9);

        Build(db, world, 3, 3, new SimRandom(9));

        Assert.Equal(100, world.Tile(2, 3).GoldHeld);
        Assert.Equal(200, world.Tile(4, 3).GoldHeld);
        ushort?[] headings = [world.Tile(2, 3).StoreGoldHeading, world.Tile(4, 3).StoreGoldHeading];
        Assert.Single(headings, h => h == 5);
        Assert.Single(headings, h => h == (ushort)mirror.NextInt(0x800));
    }

    [Fact]
    public void AnotherRoomsTilesAreLeftAlone()
    {
        (GameDatabase db, WorldState world) = World();
        FloorGold.Drop(world, db, (3 * world.Width) + 3, 120);
        int index = (3 * world.Width) + 3;
        ref TileState tile = ref world.TileAtIndex(index);
        byte terrain = tile.TerrainId, owner = tile.OwnerPlayerId;
        RoomRules.Place(db, ref tile, db.Room(RoomTypeId.Lair), Keeper);
        SlabChain.Changed(world, db, index, terrain, owner);

        Assert.Single(world.Objects, o => o.ObjectTypeId == FloorGold.FloorGoldObjectId);
    }
}
