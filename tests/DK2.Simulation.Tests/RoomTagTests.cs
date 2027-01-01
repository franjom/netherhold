// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.TestSupport;

namespace DK2.Simulation.Tests;

/// <summary>A room's id (<c>room+0x04</c>) through builds, merges, sales, conversions, changes of owner
/// and loads (Q1342, Q1344, Q1974).</summary>
public sealed class RoomTagTests
{
    private const byte Keeper = PlayerIds.FirstKeeper, Rival = PlayerIds.FirstKeeper + 1;
    private const int First = RoomTagPool.FirstTag + RoomTagPool.Capacity - 1;
    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    private static WorldState World()
    {
        var world = WorldState.FromMap(Db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
        for (int i = 0; i < world.TileCount; i++)
        {
            world.TileAtIndex(i).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.TileAtIndex(i).OwnerPlayerId = Keeper;
        }

        return world;
    }

    private static void Build(WorldState world, int x, int y, byte owner = Keeper, RoomTypeId type = RoomTypeId.Treasury)
    {
        ref TileState tile = ref world.Tile(x, y);
        byte terrain = tile.TerrainId, before = tile.OwnerPlayerId;
        RoomRules.Place(Db, ref tile, Db.Room(type), owner);
        SlabChain.Changed(world, Db, Index(world, x, y), terrain, before);
    }

    private static void Sell(WorldState world, int x, int y)
    {
        ref TileState tile = ref world.Tile(x, y);
        byte terrain = tile.TerrainId, before = tile.OwnerPlayerId;
        RoomRules.Unmake(world, Db, ref tile);
        SlabChain.Changed(world, Db, Index(world, x, y), terrain, before);
    }

    /// <summary>Room terrain as a map holds it, before <see cref="RoomLists.Initialize"/>.</summary>
    private static void Lay(WorldState world, byte owner, params (int X, int Y)[] tiles)
    {
        foreach ((int x, int y) in tiles)
        {
            world.Tile(x, y).TerrainId = Dk2TerrainFixture.TreasuryTerrain;
            world.Tile(x, y).OwnerPlayerId = owner;
        }
    }

    private static int Index(WorldState world, int x, int y)
    {
        return (y * world.Width) + x;
    }

    private static int Tag(WorldState world, int x, int y)
    {
        return world.Tile(x, y).RoomTag.Value;
    }

    private static RoomInstance Room(WorldState world, int x, int y)
    {
        return RoomIndex.RoomAt(world, Db, Index(world, x, y))!;
    }

    private static int[] Chain(WorldState world, int x, int y)
    {
        return SlabChain.Order(world, Room(world, x, y));
    }

    /// <summary>Every id is a room's or free, and only once.</summary>
    private static void AssertNoIdIsLost(WorldState world)
    {
        ushort[] held = [.. RoomIndex.Build(world, Db).Select(r => r.Tag.Value)];
        Assert.Equal(RoomTagPool.Capacity, held.Length + world.RoomTags.Free.Length);
        Assert.Equal(RoomTagPool.Capacity, held.Concat(world.RoomTags.Free.ToArray()).Distinct().Count());
    }

    private static RoomHealthOutcome Attack(WorldState world, int x, int y, byte by)
    {
        return RoomHealthRules.Apply(world, Db, Room(world, x, y), -1_000_000, by);
    }

    [Fact]
    public void ARoomTakesTheLastIdFreed()
    {
        WorldState world = World();
        Build(world, 1, 1);
        Build(world, 3, 1);
        Build(world, 5, 1);
        Assert.Equal([First, First - 1, First - 2], [Tag(world, 1, 1), Tag(world, 3, 1), Tag(world, 5, 1)]);

        Sell(world, 1, 1);
        Sell(world, 3, 1);
        Assert.Equal(0, Tag(world, 1, 1));

        Build(world, 7, 1);
        Build(world, 9, 1);
        Assert.Equal([First - 1, First], [Tag(world, 7, 1), Tag(world, 9, 1)]);
    }

    /// <summary>The first neighbour in the order N, E, S, W names the room a tile joins; the other's id is
    /// freed (<c>0x004ECCE2</c>).</summary>
    [Fact]
    public void AMergeFreesTheAbsorbedRoomsId()
    {
        WorldState world = World();
        Build(world, 1, 1);
        Build(world, 3, 1);
        Build(world, 2, 1);

        Assert.Equal([First - 1, First - 1, First - 1], [Tag(world, 1, 1), Tag(world, 2, 1), Tag(world, 3, 1)]);
        Build(world, 8, 8);
        Assert.Equal(First, Tag(world, 8, 8));
    }

    /// <summary>The old id is freed before the rest is added back (<c>0x004ED9FA</c>).</summary>
    [Fact]
    public void AfterASaleTheFirstPieceTakesTheOldIdAgain()
    {
        WorldState world = World();
        Build(world, 1, 1);
        Build(world, 2, 1);
        Build(world, 3, 1);
        Build(world, 10, 10);

        Sell(world, 2, 1);

        Assert.Equal([First, 0, First - 2], [Tag(world, 1, 1), Tag(world, 2, 1), Tag(world, 3, 1)]);
        Assert.Equal(First - 1, Tag(world, 10, 10));
    }

    /// <summary>A map's U, laid row by row: its two arms are two rooms until the bottom row's last tile,
    /// which joins the east arm north of it and takes the rest in behind.</summary>
    [Fact]
    public void ALevelsRoomIsInsertedTileByTileWithTheLoadsMerges()
    {
        WorldState world = World();
        Lay(world, Keeper, (4, 4), (6, 4), (4, 5), (5, 5), (6, 5), (10, 10));

        RoomLists.Initialize(world, Db);

        Assert.Equal(
            [Index(world, 6, 4), Index(world, 6, 5), Index(world, 4, 4), Index(world, 4, 5), Index(world, 5, 5)],
            Chain(world, 4, 4));
        Assert.Equal(First - 1, Tag(world, 4, 4));
        Assert.Equal(First, Tag(world, 10, 10));   // the west arm's, freed by the merge
    }

    [Fact]
    public void ALevelsRectangleKeepsTheMapsOwnOrder()
    {
        WorldState world = World();
        Lay(world, Keeper, (4, 4), (5, 4), (4, 5), (5, 5));

        RoomLists.Initialize(world, Db);

        Assert.All(Chain(world, 4, 4), t => Assert.Equal(0, world.TileAtIndex(t).SlabOrder));
        Assert.Equal(4, Room(world, 5, 5).TileCount);
    }

    /// <summary>Only an Imp's conversion merges (<c>0x00497D8C</c>): a room taken by attack stays beside
    /// the new owner's own, each with its health.</summary>
    [Fact]
    public void ARoomTakenByAttackStaysApartFromItsNewOwnersOwn()
    {
        WorldState world = World();
        Build(world, 4, 4);
        Build(world, 5, 4);
        Build(world, 6, 4, Rival);
        RoomHealthRules.Set(world, Db, Room(world, 4, 4), 100);

        Assert.Equal(RoomHealthOutcome.TookOver, Attack(world, 6, 4, Keeper));

        Assert.Equal(Keeper, world.Tile(6, 4).OwnerPlayerId);
        Assert.Equal([2, 1], [Room(world, 4, 4).TileCount, Room(world, 6, 4).TileCount]);
        Assert.Equal(100, RoomHealthRules.Health(world, Db, Room(world, 4, 4)));
        Assert.NotEqual(Tag(world, 5, 4), Tag(world, 6, 4));
    }

    [Fact]
    public void TouchingRoomsSurviveASaveAndBecomeOneWithANewTileBetweenThem()
    {
        WorldState world = World();
        Build(world, 4, 4);
        Build(world, 5, 4, Rival);
        Attack(world, 5, 4, Keeper);
        int west = Tag(world, 4, 4), east = Tag(world, 5, 4);

        WorldState loaded = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(new GameSimulation(Db, world, 1, [])), Db).World;
        Assert.Equal([west, east], [Tag(loaded, 4, 4), Tag(loaded, 5, 4)]);
        Assert.Equal(1, Room(loaded, 4, 4).TileCount);

        Build(loaded, 4, 5);   // touches only the west room
        Assert.Equal([2, 1], [Room(loaded, 4, 4).TileCount, Room(loaded, 5, 4).TileCount]);
        Build(loaded, 5, 5);   // north the east room, west the other
        Assert.Equal(4, Room(loaded, 4, 4).TileCount);
        Assert.Equal(east, Tag(loaded, 4, 4));
    }

    /// <summary>A sale adds the rest back through the join test, which asks only for type and owner
    /// (<c>0x00450840</c>): a tile beside the room that stood apart joins it, and that room keeps its id.</summary>
    [Fact]
    public void ASalesRemainderJoinsARoomThatStoodApart()
    {
        WorldState world = World();
        Build(world, 4, 4);
        Build(world, 5, 4);
        Build(world, 6, 4, Rival);
        Build(world, 7, 4, Rival);
        Attack(world, 6, 4, Keeper);
        int apart = Tag(world, 6, 4);

        Sell(world, 4, 4);

        Assert.Equal([Index(world, 6, 4), Index(world, 7, 4), Index(world, 5, 4)], Chain(world, 5, 4));
        Assert.Equal(apart, Tag(world, 5, 4));
        Assert.Equal(3, Room(world, 5, 4).TileCount);
    }

    /// <summary>A ring's corner sold: the rest starts as two pieces and its last tile makes them one.</summary>
    [Fact]
    public void PiecesThatMeetAgainInASaleGiveTheirIdBack()
    {
        WorldState world = World();
        foreach ((int x, int y) in new[] { (1, 1), (3, 1), (2, 1), (1, 2), (2, 2), (3, 2) })
        {
            Build(world, x, y);
        }

        Sell(world, 2, 1);

        Assert.Equal(5, Room(world, 1, 1).TileCount);
        AssertNoIdIsLost(world);
    }

    /// <summary>A remainder's tile with a piece to its north and the room that stood apart to its east joins
    /// the piece; the other room is freed and lets go of its corpses (<c>0x004E39C0</c>).</summary>
    [Fact]
    public void ARoomThatStoodApartIsFreedWhenAPieceTakesItIn()
    {
        WorldState world = World();
        Build(world, 4, 3, type: RoomTypeId.Graveyard);
        Build(world, 4, 4, type: RoomTypeId.Graveyard);
        Build(world, 3, 4, type: RoomTypeId.Graveyard);
        Build(world, 5, 4, Rival, RoomTypeId.Graveyard);
        Attack(world, 5, 4, Keeper);
        CreatureState corpse = world.SpawnCreature(Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 4));
        corpse.GraveyardSlot = Index(world, 5, 4);

        Sell(world, 3, 4);

        Assert.Equal(3, Room(world, 4, 3).TileCount);
        Assert.Equal(-1, corpse.GraveyardSlot);
        AssertNoIdIsLost(world);
    }

    /// <summary>A freed Treasury is emptied and the room that took it in banks its gold again
    /// (<c>0x004D9670</c>, <c>0x004F3B60</c>), so the gold is the room's newest.</summary>
    [Fact]
    public void ATreasuryThatStoodApartBanksItsGoldAgainWhenAPieceTakesItIn()
    {
        WorldState world = World();
        Build(world, 4, 3);
        Build(world, 4, 4);
        Build(world, 3, 4);
        Build(world, 5, 4, Rival);
        Attack(world, 5, 4, Keeper);
        world.Tile(5, 4).GoldHeld = 100;
        world.Tile(5, 4).StoreGoldLinkOrder = 1_000_000;

        Sell(world, 3, 4);

        Assert.Equal(3, Room(world, 4, 3).TileCount);
        Assert.Equal(100, Room(world, 4, 3).TileIndices.Sum(i => world.TileAtIndex(i).GoldHeld));
        Assert.DoesNotContain(Room(world, 4, 3).TileIndices, i => world.TileAtIndex(i).StoreGoldLinkOrder == 1_000_000);
    }

    /// <summary>The old room is freed whole, the sold tile with it: none of its corpses stays in a place.</summary>
    [Fact]
    public void ASaleTakesEveryCorpseOutOfTheOldRoomTheSoldTilesToo()
    {
        WorldState world = World();
        Build(world, 4, 4, type: RoomTypeId.Graveyard);
        Build(world, 5, 4, type: RoomTypeId.Graveyard);
        CreatureState sold = world.SpawnCreature(Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(4, 4));
        CreatureState kept = world.SpawnCreature(Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 4));
        (sold.GraveyardSlot, kept.GraveyardSlot) = (Index(world, 4, 4), Index(world, 5, 4));

        Sell(world, 4, 4);

        Assert.Equal((-1, -1), (sold.GraveyardSlot, kept.GraveyardSlot));
    }

    /// <summary>The sale writes the old Prison's words to every room it leaves (<c>0x004ED68B</c>), one that
    /// stood apart included.</summary>
    [Fact]
    public void APrisonThatStoodApartGetsTheSoldPrisonsDoor()
    {
        WorldState world = World();
        Build(world, 4, 4, type: RoomTypeId.Prison);
        Build(world, 5, 4, type: RoomTypeId.Prison);
        Build(world, 6, 4, Rival, RoomTypeId.Prison);
        Build(world, 7, 4, Rival, RoomTypeId.Prison);
        Attack(world, 6, 4, Keeper);
        byte old = JailBreakRules.Activated | 0x40;
        world.Tile(4, 4).PrisonDoor = old;
        world.Tile(6, 4).PrisonDoor = JailBreakRules.Activated;

        Sell(world, 4, 4);

        Assert.Equal(3, Room(world, 5, 4).TileCount);
        Assert.Equal(old, world.Tile(5, 4).PrisonDoor);
    }

    /// <summary>The rest of what it holds is its own: here a Casino's setting, and its place in the list.</summary>
    [Fact]
    public void ARoomThatStoodApartKeepsItsFieldsWhenASalesRemainderJoinsIt()
    {
        WorldState world = World();
        Build(world, 4, 4);
        Build(world, 5, 4);
        Build(world, 6, 4, Rival);
        Attack(world, 6, 4, Keeper);
        world.Tile(6, 4).CasinoSetting = 3;
        RoomListPosition position = world.Tile(6, 4).RoomListPosition;

        Sell(world, 4, 4);

        Assert.Equal(2, Room(world, 5, 4).TileCount);
        Assert.Equal(3, world.Tile(5, 4).CasinoSetting);
        Assert.Equal(position, world.Tile(5, 4).RoomListPosition);
    }

    /// <summary>A merged room stands in its keeper's list where the joined one stood, though its lowest
    /// tile came with the older, absorbed room.</summary>
    [Fact]
    public void AMergedRoomHasTheJoinedRoomsPlaceInTheList()
    {
        WorldState world = World();
        Build(world, 1, 1);
        Build(world, 8, 8);
        Build(world, 3, 1);
        Build(world, 2, 1);   // joins the east room, then takes in the west one

        Assert.Equal([3, 1], RoomLists.Of(world, Db, Keeper).Select(r => r.TileCount));
    }

    [Fact]
    public void ACopiedWorldGivesTheSameNextId()
    {
        WorldState world = World();
        Build(world, 1, 1);
        Build(world, 3, 1);
        Sell(world, 1, 1);
        var copy = WorldState.CopyOf(world);

        Build(copy, 9, 9);

        Assert.Equal(First, Tag(copy, 9, 9));
        AssertNoIdIsLost(copy);
        Assert.Equal(0, Tag(world, 9, 9));
    }

    [Fact]
    public void ASaleLeavesARoomItsRemainderDoesNotTouchAlone()
    {
        WorldState world = World();
        Build(world, 4, 4);
        Build(world, 5, 4);
        Build(world, 6, 4, Rival);
        Attack(world, 6, 4, Keeper);
        RoomHealthRules.Set(world, Db, Room(world, 6, 4), 50);
        int apart = Tag(world, 6, 4);

        Sell(world, 5, 4);

        Assert.Equal(50, RoomHealthRules.Health(world, Db, Room(world, 6, 4)));
        Assert.Equal(apart, Tag(world, 6, 4));
        Assert.Equal(First, Tag(world, 4, 4));
    }

    /// <summary>The conversion's walk reads a tile's next link before it looks around it
    /// (<c>0x004EC970</c>), so a room absorbed from the last tile is not walked: one that touches only
    /// that room stays apart.</summary>
    [Fact]
    public void AConversionTakesInTheRoomsThatTouchTheTakenOneAndNotThoseBeyond()
    {
        WorldState world = World();
        Build(world, 4, 4, Rival);
        Build(world, 5, 4);
        Build(world, 6, 4, Rival);
        Attack(world, 6, 4, Keeper);
        int taken = Tag(world, 4, 4), beyond = Tag(world, 6, 4);
        RoomHealthRules.Set(world, Db, Room(world, 4, 4), 1);

        Assert.Equal(TileWorkOutcome.Transformed, RoomHealthRules.Convert(world, Db, new TilePos(4, 4), Keeper).Outcome);

        Assert.Equal([Index(world, 4, 4), Index(world, 5, 4)], Chain(world, 4, 4));
        Assert.Equal([taken, taken, beyond], [Tag(world, 4, 4), Tag(world, 5, 4), Tag(world, 6, 4)]);
        AssertNoIdIsLost(world);
    }

    /// <summary>A load resets the pool and each saved room takes its own id out of it
    /// (<c>0x00452CDE</c>), so the next room gets the highest free id, not the last one freed.</summary>
    [Fact]
    public void ALoadPutsTheFreeIdsBackInOrder()
    {
        WorldState world = World();
        Build(world, 1, 1);
        Build(world, 3, 1);
        Build(world, 5, 1);
        Sell(world, 1, 1);
        Sell(world, 3, 1);
        byte[] save = WorldSnapshot.ToBytes(new GameSimulation(Db, world, 1, []));

        WorldState exact = WorldSnapshot.FromBytes(save, Db).World, loaded = WorldSnapshot.LoadGame(save, Db).World;
        Build(exact, 9, 9);
        Build(loaded, 9, 9);

        Assert.Equal(First - 1, Tag(exact, 9, 9));
        Assert.Equal(First, Tag(loaded, 9, 9));
        Assert.Equal(First - 2, Tag(loaded, 5, 1));
    }

    /// <summary>The taken room keeps its own record (<c>0x004ECB70</c>) though the captor's holds the lower
    /// tiles, and is rebuilt as of this turn (<c>0x004ECB1D</c>, Q1343).</summary>
    [Fact]
    public void AConversionKeepsTheTakenRoomsFieldsAndStampsTheChange()
    {
        WorldState world = World();
        Build(world, 4, 4);
        Build(world, 5, 4, Rival);
        world.Tile(4, 4).CasinoSetting = 1;
        world.Tile(5, 4).CasinoSetting = 3;
        new GameSimulation(Db, world, 1, []).Run(7);
        RoomHealthRules.Set(world, Db, Room(world, 5, 4), 1);

        RoomHealthRules.Convert(world, Db, new TilePos(5, 4), Keeper);

        Assert.Equal(3, world.Tile(4, 4).CasinoSetting);
        Assert.Equal(7, SlabChain.SizeChangedTick(world, Room(world, 4, 4)));
    }

    /// <summary>The pieces of a sale are constructed rooms (<c>0x004E3800</c> zeroes <c>+0x51</c>), so a
    /// Hatchery that has laid starts its count of birds again, whichever tile goes (Q1346).</summary>
    [Fact]
    public void AHatcheryThatLosesATileForgetsTheBirdsItLaid()
    {
        WorldState world = World();
        for (int x = 4; x <= 6; x++)
        {
            Build(world, x, 4, type: RoomTypeId.Hatchery);
        }

        world.Tile(4, 4).ChickensGenerated = 5;

        Sell(world, 6, 4);

        Assert.Equal(0, HatcheryRules.ChickensGenerated(world, Room(world, 4, 4)));
    }

    /// <summary>An Imp's conversion banks the taken Treasury's gold in it, then takes in the captor's own
    /// beside it, whose store is emptied to the floor and banked again (<c>0x004D9670</c>, <c>0x004F3B60</c>);
    /// an attack merges nothing and leaves the captor's gold alone (Q1383).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyAConversionBanksTheCaptorsOwnGoldAgain(bool converted)
    {
        WorldState world = World();
        Build(world, 4, 4);
        Build(world, 5, 4, Rival);
        (world.Tile(4, 4).GoldHeld, world.Tile(4, 4).StoreGoldLinkOrder) = (100, 1_000_000);
        (world.Tile(5, 4).GoldHeld, world.Tile(5, 4).StoreGoldLinkOrder) = (50, 1_000_001);

        if (converted)
        {
            RoomHealthRules.Set(world, Db, Room(world, 5, 4), 1);
            RoomHealthRules.Convert(world, Db, new TilePos(5, 4), Keeper);
        }
        else
        {
            Attack(world, 5, 4, Keeper);
        }

        Assert.Equal((100, 50), (world.Tile(4, 4).GoldHeld, world.Tile(5, 4).GoldHeld));
        Assert.NotEqual(1_000_001, world.Tile(5, 4).StoreGoldLinkOrder);
        Assert.Equal(converted, world.Tile(4, 4).StoreGoldLinkOrder != 1_000_000);
    }
}
