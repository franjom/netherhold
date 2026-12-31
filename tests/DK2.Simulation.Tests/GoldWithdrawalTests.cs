// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>What a payment takes from which store (<c>0x004BA420</c>, <c>0x004F4510</c>).</summary>
public sealed class GoldWithdrawalTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    private static WorldState World()
    {
        return WorldState.FromMap(Db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
    }

    private static void Store(WorldState world, RoomTypeId type, int x, int y, int gold, long listPosition = 0)
    {
        ref TileState tile = ref world.Tile(x, y);
        RoomRules.Place(Db, ref tile, Db.Room(type), Keeper);
        tile.GoldHeld = gold;
        tile.RoomListPosition = new RoomListPosition(listPosition);
    }

    [Fact]
    public void APaymentTakesAnEqualShareFromEachTreasuryAndTheHeart()
    {
        WorldState world = World();
        Store(world, RoomTypeId.Treasury, 2, 2, 1000);
        Store(world, RoomTypeId.Treasury, 2, 5, 1000);
        Store(world, RoomTypeId.DungeonHeart, 6, 6, 1000);

        Assert.True(GoldStore.TryWithdraw(world, Db, Keeper, 300));

        Assert.Equal((900, 900, 900), (world.Tile(2, 2).GoldHeld, world.Tile(2, 5).GoldHeld, world.Tile(6, 6).GoldHeld));
    }

    /// <summary>The walk is over the player's room list, newest first (<c>0x004BA68C</c>), so a coin that is less than a share
    /// comes from the newest store wherever it stands on the map.</summary>
    [Theory]
    [InlineData(5, 3, 9, 10)]
    [InlineData(3, 5, 10, 9)]
    public void AnOddCoinComesFromTheNewestStore(long upper, long lower, int upperLeft, int lowerLeft)
    {
        WorldState world = World();
        Store(world, RoomTypeId.Treasury, 2, 2, 10, upper);
        Store(world, RoomTypeId.Treasury, 2, 5, 10, lower);

        Assert.True(GoldStore.TryWithdraw(world, Db, Keeper, 1));

        Assert.Equal((upperLeft, lowerLeft), (world.Tile(2, 2).GoldHeld, world.Tile(2, 5).GoldHeld));
    }

    /// <summary>A room tile is laid before it is paid for (<c>0x004C5CC5</c>, <c>0x004C5CFD</c>): one that joins two Treasuries
    /// leaves one Treasury and the Heart to share its price.</summary>
    [Fact]
    public void ATreasuryTileThatJoinsTwoIsPaidForByTheJoinedRoomAndTheHeart()
    {
        WorldState world = World();
        world.Tile(2, 1).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(2, 1).OwnerPlayerId = Keeper;
        Store(world, RoomTypeId.Treasury, 1, 1, 1000);
        Store(world, RoomTypeId.Treasury, 3, 1, 1000);
        Store(world, RoomTypeId.DungeonHeart, 6, 6, 1000);
        int cost = RoomRules.CostPerTile(Db.Room(RoomTypeId.Treasury));
        Assert.Equal(0, cost % 2);
        var sim = new GameSimulation(Db, world, 1, [new RoomBuildSystem(), new RoomBuildWaveSystem()]);

        sim.Tick(InputFrame.Of(BuildRoomCommand.Rect(Keeper, RoomTypeId.Treasury, 2, 1, 2, 1)));

        Assert.Equal(3, RoomIndex.RoomAt(world, Db, world.Width + 2)!.TileCount);
        Assert.Equal((3000 - cost, 1000 - (cost / 2)), (GoldStore.Total(world, Keeper), world.Tile(6, 6).GoldHeld));
    }

    /// <summary>Gold equal to the price is enough (<c>0x004C5C60</c> leaves only when the price is above it), for a
    /// player's drag and for the computer keeper's single tile; one coin less builds and takes nothing.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    public void ARoomTileIsBuiltWithExactlyItsPriceAndNotWithOneCoinLess(bool drag, int missing)
    {
        WorldState world = World();
        world.Tile(2, 1).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(2, 1).OwnerPlayerId = Keeper;
        int cost = RoomRules.CostPerTile(Db.Room(RoomTypeId.Treasury));
        Store(world, RoomTypeId.DungeonHeart, 6, 6, cost - missing);
        var sim = new GameSimulation(Db, world, 1, [new RoomBuildSystem(), new RoomBuildWaveSystem()]);

        sim.Tick(InputFrame.Of(drag
            ? BuildRoomCommand.Rect(Keeper, RoomTypeId.Treasury, 2, 1, 2, 1)
            : BuildRoomCommand.At(Keeper, RoomTypeId.Treasury, new TilePos(2, 1))));

        Assert.Equal((missing == 0, missing == 0 ? 0 : cost - 1),
            (RoomIndex.RoomAt(world, Db, world.Width + 2) is not null, GoldStore.Total(world, Keeper)));
    }

    /// <summary>A Heart whose ruin bit is set gives nothing (<c>0x004BA6A6</c>): the Treasury pays alone.</summary>
    [Fact]
    public void ARuinedHeartPaysNothing()
    {
        WorldState world = World();
        Store(world, RoomTypeId.Treasury, 2, 2, 100);
        Store(world, RoomTypeId.DungeonHeart, 6, 6, 100);
        RoomInstance heart = RoomIndex.RoomAt(world, Db, (6 * world.Width) + 6)!;
        RoomRules.Ruin(world, heart);

        Assert.Equal(100, GoldStore.Spend(world, Db, Keeper, 150));

        Assert.Equal((0, 100), (world.Tile(2, 2).GoldHeld, world.Tile(6, 6).GoldHeld));
    }

    /// <summary>The computer keeper's wrapper (<c>0x004C5B40</c>) lays a tile priced above its money without the money
    /// test, the debit or the spent-gold count; a tile it can pay for costs what anyone pays (Q2615).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AComputerKeepersTileIsFreeWhenItCannotPayForIt(int missing)
    {
        WorldState world = World();
        world.Tile(2, 1).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(2, 1).OwnerPlayerId = Keeper;
        int cost = RoomRules.CostPerTile(Db.Room(RoomTypeId.Treasury));
        Store(world, RoomTypeId.DungeonHeart, 6, 6, cost - missing);
        var sim = new GameSimulation(Db, world, 1, [new RoomBuildSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Tick(InputFrame.Of(BuildRoomCommand.ByComputerKeeper(Keeper, RoomTypeId.Treasury, new TilePos(2, 1))));

        Assert.NotNull(RoomIndex.RoomAt(world, Db, world.Width + 2));
        Assert.Equal((missing == 0 ? 0 : cost - 1, missing == 0 ? cost : 0),
            (GoldStore.Total(world, Keeper), (int)world.Player(Keeper).Statistics.MoneySpent));
        Assert.Contains($" tiles=1 cost={(missing == 0 ? cost : 0)} ", Assert.Single(sink.Events, e => e.Kind == "built").Detail);
    }

    /// <summary>The number of shares is a byte (<c>0x004BA65F</c>): 255 Treasuries wrap it to 0 and the spend takes nothing.</summary>
    [Theory]
    [InlineData(254, 100)]
    [InlineData(255, 0)]
    public void TwoHundredAndFiftyFiveTreasuriesGiveNothing(int treasuries, int taken)
    {
        const int size = 34;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(Dk2TerrainFixture.ClaimedPath, Keeper, 0, 0));
        var world = WorldState.FromMap(Db, new LevelMap(size, size, tiles), [(byte)0, PlayerIds.Neutral, Keeper]);
        for (int i = 0; i < treasuries; i++)
        {
            Store(world, RoomTypeId.Treasury, 1 + (i % 16 * 2), 1 + (i / 16 * 2), 10);
        }

        Assert.Equal(taken, GoldStore.Spend(world, Db, Keeper, 100));
    }

    /// <summary>A wage goes on along the room's own tile links from the tile underfoot and wraps to the first slab
    /// (<c>0x004F464D</c>-<c>0x004F4673</c>), whatever the tiles' places on the map.</summary>
    [Fact]
    public void AWageEmptiesTheRoomsPilesAlongItsChainFromTheTileUnderfoot()
    {
        WorldState world = World();
        int[] built = [4, 3, 2];
        for (int i = 0; i < built.Length; i++)
        {
            Store(world, RoomTypeId.Treasury, built[i], 2, 100);
            world.Tile(built[i], 2).SlabOrder = i + 1;
        }

        int row = 2 * world.Width;
        RoomInstance room = RoomIndex.RoomAt(world, Db, row + 2)!;
        Assert.Equal([row + 4, row + 3, row + 2], SlabChain.Order(world, room));

        Assert.Equal(150, PaydayRules.TakeFromRoom(world, room, start: row + 4, wanted: 150));
        Assert.Equal((100, 50, 0), (world.Tile(2, 2).GoldHeld, world.Tile(3, 2).GoldHeld, world.Tile(4, 2).GoldHeld));

        Assert.Equal(130, PaydayRules.TakeFromRoom(world, room, start: row + 2, wanted: 130));
        Assert.Equal((0, 20, 0), (world.Tile(2, 2).GoldHeld, world.Tile(3, 2).GoldHeld, world.Tile(4, 2).GoldHeld));
    }
}
