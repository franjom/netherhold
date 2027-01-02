// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>DK2 deletes a room's own furniture and makes it again at five places (<c>0x004E6BC0</c>, then
/// <c>0x004EDFC0</c>): the draws count the times, the new ids show whose pieces were made.</summary>
public sealed class RoomFurnitureTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = Keeper + 1;
    private const int Target = 4096, Coop = 4;

    private sealed class Draws : IRandomAlgorithm
    {
        public List<int> Bounds { get; } = [];
        public int NextInt(int exclusiveMax) { Bounds.Add(exclusiveMax); return exclusiveMax - 1; }
        public void HashInto(ref Hash64 hash) { }
    }

    private static GameDatabase Database(RoomFlags clear = 0, RoomTypeId? only = null)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        return new GameDatabase(basis.Terrain.Values.Select(t => t.TerrainId == Dk2TerrainFixture.ReinforcedWall
                ? t with { Flags = t.Flags | TerrainFlags.AllowRoomWalls }
                : t.TerrainId == Dk2TerrainFixture.TrainingRoomTerrain ? t with { Flags = t.Flags | TerrainFlags.Room | TerrainFlags.Attackable } : t),
            basis.Rooms.Values.Select(r => only is null || r.TypeId == only ? r with { Flags = r.Flags & ~clear } : r),
            basis.Creatures.Values, basis.Variables, objects:
            [
                .. basis.Objects.Values,
                basis.ObjectById(CasinoStep.RouletteTableObjectId)! with { Name = "Roulette Wheel", ObjectId = CasinoStep.RouletteWheelObjectId },
            ]);
    }

    private static WorldState World(GameDatabase db)
    {
        return WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, PlayerIds.Neutral, Keeper, Rival]);
    }

    private static void Paint(GameDatabase db, WorldState world, RoomTypeId type, int x, int y, int width = 3, int height = 3, byte owner = Keeper)
    {
        for (int i = 0; i < width * height; i++)
        {
            RoomRules.Place(db, ref world.Tile(x + (i % width), y + (i / width)), db.Room(type), owner);
        }
    }

    private static void WallAbove(WorldState world, int x, int y, int width)
    {
        for (int i = 0; i < width; i++)
        {
            world.Tile(x + i, y - 1).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        }
    }

    private static (Draws Draws, GameSimulation Sim) Start(GameDatabase db, WorldState world)
    {
        RoomLists.Initialize(world, db);
        var draws = new Draws();
        var sim = new GameSimulation(db, world, new SimRandom(draws), [new TileWorkSystem()]);
        return (draws, sim);
    }

    private static void Build(GameDatabase db, WorldState world, RoomTypeId type, int x, int y)
    {
        ref TileState tile = ref world.Tile(x, y);
        (byte terrain, PlayerId owner) = (tile.TerrainId, tile.OwnerPlayerId);
        RoomRules.Place(db, ref tile, db.Room(type), Keeper);
        SlabChain.Changed(world, db, world.TileIndex(new TilePos(x, y)), terrain, owner);
    }

    private static void Sell(GameDatabase db, WorldState world, int x, int y)
    {
        ref TileState tile = ref world.Tile(x, y);
        (byte terrain, PlayerId owner) = (tile.TerrainId, tile.OwnerPlayerId);
        RoomRules.Unmake(db, ref tile);
        SlabChain.Changed(world, db, world.TileIndex(new TilePos(x, y)), terrain, owner);
    }

    private static int[] Ids(WorldState world, int x, int y, int width = 3, int height = 3)
    {
        return [.. world.Objects.Where(o => o.AutoPlaced && world.TilePosition(o.TileIndex) is { } at
            && at.X >= x && at.X < x + width && at.Y >= y && at.Y < y + height).Select(o => o.Id)];
    }

    [Fact]
    public void ATileLaidMakesItsOwnRoomsFurnitureAgainAndNoOthers()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, 4, 4);
        Paint(db, world, RoomTypeId.TrainingRoom, 7, 4, owner: Rival);
        Paint(db, world, RoomTypeId.Library, 4, 9);
        WallAbove(world, 4, 4, 6);
        (Draws draws, GameSimulation sim) = Start(db, world);
        Assert.Equal([Target, Target], draws.Bounds);
        draws.Bounds.Clear();
        int[] own = Ids(world, 4, 4), rivals = Ids(world, 7, 4), library = Ids(world, 4, 9);
        Assert.Equal((2, 2, 1), (own.Length, rivals.Length, library.Length));

        Build(db, world, RoomTypeId.TrainingRoom, 4, 7);

        Assert.Equal([Target], draws.Bounds);
        int[] made = Ids(world, 4, 4);
        Assert.Equal(2, made.Length);
        Assert.Empty(made.Intersect(own));
        Assert.Equal(rivals, Ids(world, 7, 4));
        Assert.Equal(library, Ids(world, 4, 9));
        sim.Tick();
        Assert.Equal(made, Ids(world, 4, 4));
        Assert.Equal([Target], draws.Bounds);
    }

    [Fact]
    public void ASaleThatSplitsARoomMakesEachPiecesFurnitureOnce()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, 4, 4, width: 7);
        WallAbove(world, 4, 4, 7);
        (Draws draws, GameSimulation _) = Start(db, world);
        Sell(db, world, 7, 4);
        Sell(db, world, 7, 6);
        draws.Bounds.Clear();
        int[] before = Ids(world, 4, 4, 7);

        Sell(db, world, 7, 5);

        Assert.Equal([Target, Target], draws.Bounds);
        Assert.Equal((2, 2), (Ids(world, 4, 4).Length, Ids(world, 8, 4).Length));
        Assert.Empty(Ids(world, 4, 4, 7).Intersect(before));
    }

    [Fact]
    public void ATileThatJoinsTwoRoomsMakesTheJoinedRoomsFurnitureOnce()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, 4, 4);
        Paint(db, world, RoomTypeId.TrainingRoom, 8, 4);
        WallAbove(world, 4, 4, 3);
        WallAbove(world, 8, 4, 3);
        (Draws draws, GameSimulation _) = Start(db, world);
        draws.Bounds.Clear();

        Build(db, world, RoomTypeId.TrainingRoom, 7, 5);

        // Both rooms are one before the add's single rebuild (0x004EC650, 0x004ED2CF).
        Assert.Equal([Target, Target], draws.Bounds);
        Assert.Equal((2, 2), (Ids(world, 4, 4).Length, Ids(world, 8, 4).Length));
    }

    /// <summary>A captured room takes in its new owner's rooms one by one and is made again after each
    /// (<c>0x004ECAB0</c>): six tiles of wall hold two Targets and nine tiles four.</summary>
    [Fact]
    public void ACapturedRoomIsMadeAgainAfterEachRoomItTakesIn()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, 4, 4);
        Paint(db, world, RoomTypeId.TrainingRoom, 7, 4, owner: PlayerIds.Neutral);
        Paint(db, world, RoomTypeId.TrainingRoom, 10, 4);
        WallAbove(world, 4, 4, 9);
        (Draws draws, GameSimulation _) = Start(db, world);
        Assert.Equal([Target, Target, Target], draws.Bounds);
        int middle = world.TileIndex(new TilePos(8, 5));
        RoomHealthRules.Set(world, db, RoomIndex.RoomAt(world, db, middle)!, 1);
        int made = world.Objects.Max(o => o.Id);
        var sim = GameSimulation.Resume(db, world, new SimRandom(draws), [new Conversion()]);
        draws.Bounds.Clear();

        sim.Tick();

        Assert.Equal(Keeper, world.TileAtIndex(middle).OwnerPlayerId);
        Assert.Equal(9 * 3, RoomIndex.RoomAt(world, db, middle)!.TileIndices.Count);
        int[] pieces = Ids(world, 4, 4, 9);
        Assert.True(pieces.Min() > made);
        Assert.Equal(4, world.Objects.Count(o => o.ObjectTypeId == 29));
        Assert.Equal([Target, Target, Target, Target, Target, Target], draws.Bounds);
    }

    private sealed class Conversion : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "Conversion";
            }
        }

        public void Execute(SimulationContext context)
        {
            Assert.Equal(TileWorkOutcome.Transformed,
                RoomHealthRules.Convert(context.World, context.Database, new TilePos(8, 5), Keeper, context: context).Outcome);
        }
    }

    [Fact]
    public void TheLevelStartFurnishesPlayerByPlayerDownEachRoomListAndSkipsARoomThatCannotBeBuilt()
    {
        GameDatabase db = Database(RoomFlags.Buildable, RoomTypeId.Library);
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, 4, 4, owner: Rival);
        Paint(db, world, RoomTypeId.Hatchery, 9, 4);
        Paint(db, world, RoomTypeId.TrainingRoom, 4, 9);
        Paint(db, world, RoomTypeId.Library, 9, 9);
        WallAbove(world, 4, 4, 3);
        WallAbove(world, 4, 9, 3);

        (Draws draws, GameSimulation _) = Start(db, world);

        // The player activated last comes first, and the map's last room heads its keeper's list (0x004EC57E).
        Assert.Equal([Target, Target, Coop], draws.Bounds);
        int[] own = Ids(world, 4, 9), coops = Ids(world, 9, 4), rivals = Ids(world, 4, 4);
        Assert.True(rivals.Max() < own.Min() && own.Max() < coops.Min());
        Assert.Empty(Ids(world, 9, 9));
    }

    [Theory]
    [InlineData(RoomTypeId.Hatchery, true)]
    [InlineData(RoomTypeId.TortureChamber, true)]
    [InlineData(RoomTypeId.Graveyard, true)]
    [InlineData(RoomTypeId.Casino, true)]
    [InlineData(RoomTypeId.Library, false)]
    [InlineData(RoomTypeId.TrainingRoom, false)]
    public void WorkBesideARoomWithoutSpecialWallsRefurnishesAPillaredTypeOnly(RoomTypeId type, bool again)
    {
        GameDatabase db = Database(RoomFlags.SpecialWalls);
        WorldState world = World(db);
        Paint(db, world, type, 4, 4, 4, 4);
        (Draws _, GameSimulation sim) = Start(db, world);
        int[] before = Ids(world, 4, 4, 4, 4);
        Assert.NotEmpty(before);
        world.Tile(3, 5).TerrainId = Dk2TerrainFixture.Rock;
        world.Tile(3, 5).OwnerPlayerId = PlayerIds.Neutral;
        world.QueueWork(new TileWorkOrder(world.TileIndex(new TilePos(3, 5)), TileWorkKind.Reinforce, Keeper, Multiplier: 1000));

        sim.Tick();

        Assert.Equal(Dk2TerrainFixture.ReinforcedWall, world.Tile(3, 5).TerrainId);
        Assert.Equal(again, !before.SequenceEqual(Ids(world, 4, 4, 4, 4)));
    }

    /// <summary>The sides of a worked tile are taken north, east, south, west (<c>0x004ECDB0</c>): a Training Room on the
    /// earlier side draws for its wall Target before a Hatchery on the later one draws for its coop.</summary>
    [Theory]
    [InlineData(11, 6, 7, 7)]
    [InlineData(11, 6, 10, 9)]
    [InlineData(10, 9, 7, 7)]
    public void WorkBetweenTwoRoomsMakesThemAgainInTheOrderOfTheSides(int trainingX, int trainingY, int hatcheryX, int hatcheryY)
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        WallAbove(world, trainingX, trainingY, 3);
        Paint(db, world, RoomTypeId.TrainingRoom, trainingX, trainingY);
        Paint(db, world, RoomTypeId.Hatchery, hatcheryX, hatcheryY);
        (Draws draws, GameSimulation sim) = Start(db, world);
        world.Tile(10, 8).TerrainId = Dk2TerrainFixture.Rock;
        world.Tile(10, 8).OwnerPlayerId = PlayerIds.Neutral;
        draws.Bounds.Clear();
        world.QueueWork(new TileWorkOrder(world.TileIndex(new TilePos(10, 8)), TileWorkKind.Reinforce, Keeper, Multiplier: 1000));

        sim.Tick();

        Assert.Equal([Target, Coop], draws.Bounds);
    }

    /// <summary>The floor pass and then the wall pass, each down the slab chain (<c>0x004EE079</c>, <c>0x004EE7E1</c>).</summary>
    [Fact]
    public void ThePiecesAreMadeFloorFirstDownTheChainThenTheWallsPieces()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Library, 4, 4, 4, 4);
        WallAbove(world, 4, 4, 4);
        RoomLists.Initialize(world, db);
        int w = world.Width, last = (6 * w) + 6;
        for (int i = 0; i < 16; i++)
        {
            world.Tile(4 + (i % 4), 4 + (i / 4)).SlabOrder = 2;
        }

        world.TileAtIndex(last).SlabOrder = 1;
        new GameSimulation(db, world, 1, [new TileWorkSystem()]).Tick();

        ObjectState[] pieces = [.. world.Objects.OrderBy(o => o.Id)];
        Assert.Equal([last, (5 * w) + 5, (5 * w) + 6, (6 * w) + 5],
            pieces.TakeWhile(o => o.ObjectTypeId == Dk2TerrainFixture.BookCaseObjectId).Select(o => o.TileIndex));
        Assert.NotEmpty(pieces.Skip(4));
        Assert.All(pieces.Skip(4), o => Assert.Equal(Dk2TerrainFixture.LibraryBookObjectId, o.ObjectTypeId));
    }

    /// <summary>The Temple's Hand and the Casino's lever stand on the first tile down the slab chain that fits
    /// (<c>0x004F13D3</c>, <c>0x004D6EDC</c>), not on the one with the lowest index.</summary>
    [Theory]
    [InlineData(RoomTypeId.Temple, 6, 7)]
    [InlineData(RoomTypeId.Casino, 9, 5)]
    public void TheHandAndTheLeverTakeTheFirstFittingTileDownTheChain(RoomTypeId type, int x, int y)
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Paint(db, world, type, 4, 4, 7, 7);
        RoomLists.Initialize(world, db);
        for (int i = 0; i < 49; i++)
        {
            world.Tile(4 + (i % 7), 4 + (i / 7)).SlabOrder = 3;
        }

        int wanted = world.TileIndex(new TilePos(x, y));
        world.TileAtIndex(wanted).SlabOrder = 2;
        world.Tile(4, 4).SlabOrder = 1;   // the corner fits neither
        new GameSimulation(db, world, 1, [new TileWorkSystem()]).Tick();

        byte piece = type == RoomTypeId.Casino ? AutoFurnitureRules.CasinoLeverObjectId : AutoFurnitureRules.TempleHandObjectId;
        Assert.Equal(wanted, Assert.Single(world.Objects, o => o.ObjectTypeId == piece).TileIndex);
    }

    [Fact]
    public void ASoldTilesPieceGoesWithIt()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Library, 4, 4);
        Start(db, world);
        Assert.Single(Ids(world, 5, 5, 1, 1));

        Sell(db, world, 5, 5);

        Assert.Empty(world.Objects);
    }

    /// <summary>A Roulette Table's two wheels and a Torture device's wheel are made with it, before the next slot's piece
    /// (<c>0x004EE366</c>, <c>0x004EEEC0</c>).</summary>
    [Theory]
    [InlineData(RoomTypeId.Casino, 2)]
    [InlineData(RoomTypeId.TortureChamber, 1)]
    public void AWheelIsMadeStraightAfterItsDevice(RoomTypeId type, int wheels)
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Paint(db, world, type, 4, 4, 7, 7);
        WallAbove(world, 4, 4, 7);
        Start(db, world);
        byte wheel = type == RoomTypeId.Casino ? CasinoStep.RouletteWheelObjectId : TortureRules.WheelObjectId;
        ObjectState[] pieces = [.. world.Objects.OrderBy(o => o.Id)];
        int[] devices = [.. Enumerable.Range(0, pieces.Length).Where(i => pieces[i].ObjectTypeId == CasinoStep.RouletteTableObjectId || pieces[i].ObjectTypeId is 62 or 63)];
        Assert.NotEmpty(devices);
        Assert.Contains(devices, i => i + wheels + 1 < pieces.Length);
        foreach (int i in devices)
        {
            Assert.All(pieces.Skip(i + 1).Take(wheels), o => Assert.Equal((wheel, pieces[i].TileIndex), (o.ObjectTypeId, o.TileIndex)));
        }
    }
}
