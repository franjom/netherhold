// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class LibraryStorageTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private static readonly TilePos Shelf = new TilePos(2, 2);

    [Fact]
    public void RoomChoiceUsesTheWorkerAndConsumesCapacityDrawsForEveryMatchingRoom()
    {
        (GameDatabase db, WorldState world) = Start();
        Library(db, world, new TilePos(1, 1), new TilePos(3, 3), new RoomListPosition(1));
        Library(db, world, new TilePos(9, 1), new TilePos(11, 3), new RoomListPosition(2));
        CreatureState worker = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(3, 2));
        ObjectState box = Box(db, world, new TilePos(10, 2));
        TilePos? destination = null;
        GameSimulation sim = Simulation(db, world, c => destination = LibraryStorageRules.FindDestination(c, worker, box));
        var expected = new SimRandom(new Dk2Lcg(((Dk2Lcg)sim.Rng.Algorithm).Seed));
        expected.NextInt(9);
        expected.NextInt(9);

        sim.Tick();

        Assert.Equal(Shelf, destination);
        Assert.Equal(((Dk2Lcg)expected.Algorithm).Seed, ((Dk2Lcg)sim.Rng.Algorithm).Seed);
    }

    [Fact]
    public void ShelfChoiceUsesTheObjectsExactPointAfterTheRoomHasBeenChosen()
    {
        (GameDatabase db, WorldState world) = Start();
        Library(db, world, new TilePos(1, 1), new TilePos(5, 3), new RoomListPosition(1));
        CreatureState worker = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(1, 2));
        ObjectState box = Box(db, world, new TilePos(5, 2));
        TilePos? destination = null;

        Simulation(db, world, c => destination = LibraryStorageRules.FindDestination(c, worker, box)).Tick();

        Assert.Equal(new TilePos(4, 2), destination);
    }

    [Fact]
    public void EquidistantRoomsRetainTheEarlierEntryInTheOwnersList()
    {
        (GameDatabase db, WorldState world) = Start();
        Library(db, world, new TilePos(1, 1), new TilePos(3, 3), new RoomListPosition(1));
        Library(db, world, new TilePos(10, 1), new TilePos(12, 3), new RoomListPosition(2));
        CreatureState worker = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(8, 2));
        worker.PosX = 8 * Fp32.One;
        ObjectState box = Box(db, world, new TilePos(7, 4));
        TilePos? destination = null;

        Simulation(db, world, c => destination = LibraryStorageRules.FindDestination(c, worker, box)).Tick();

        Assert.Equal(new TilePos(11, 2), destination);
    }

    [Fact]
    public void RandomCapacityCountsDraggedMembersButDropValidationDoesNot()
    {
        (GameDatabase db, WorldState world) = Start();
        RoomInstance library = Library(db, world, new TilePos(1, 1), new TilePos(3, 3), new RoomListPosition(1));
        ObjectState first = Box(db, world, Shelf), second = Box(db, world, Shelf);
        RoomStoredObjects.Link(first, library);
        RoomStoredObjects.Link(second, library);
        CreatureState worker = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, Shelf);
        ThingTileLink before = first.TileLink;
        ObjectCarryRules.TakeHold(worker, first);
        Assert.Equal(before, first.TileLink);
        int capacityPoint = 0;

        Simulation(db, world, c => capacityPoint = ResearchTreeRules.FindShelf(c, library)).Tick();

        Assert.Equal(-1, capacityPoint);
        Assert.True(LibraryStorageRules.CanStoreAt(world, db, library, Shelf));
        RoomStoredObjects.Unlink(second);
        Simulation(db, world, c => capacityPoint = ResearchTreeRules.FindShelf(c, library)).Tick();
        Assert.Equal(world.TileIndex(Shelf), capacityPoint);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSecondStoredObjectPositionsBothInTileChainOrder(bool firstIsNewer)
    {
        (GameDatabase db, WorldState world) = Start();
        Library(db, world, new TilePos(1, 1), new TilePos(3, 3), new RoomListPosition(1));
        ObjectState first = Box(db, world, Shelf), second = Box(db, world, Shelf);
        first.PosX += 100;
        if (firstIsNewer)
        {
            first.TileIndex = world.TileIndex(new TilePos(3, 3));
            first.TileIndex = world.TileIndex(Shelf);
        }
        int droppedX = first.PosX;
        Simulation(db, world, c =>
        {
            Assert.True(ResearchTreeRules.Shelve(c, Keeper, first));
            Assert.Equal(droppedX, first.PosX);
            Assert.True(ResearchTreeRules.Shelve(c, Keeper, second));
        }).Tick();

        int centre = CreatureState.CentreOf(Shelf.X);
        Assert.Equal(centre + (firstIsNewer ? 682 : -682), first.PosX);
        Assert.Equal(centre + (firstIsNewer ? -682 : 682), second.PosX);
        Assert.Equal(first.PosX, first.PosY);
        Assert.Equal(second.PosX, second.PosY);
        Assert.Equal(FloorHeightRules.Ordinary, first.PosZ);
        Assert.Equal(new Fp32(2400), first.RenderScaleOverride);
        Assert.Equal(new Fp32(4864), first.DrawHeightOffset);
    }

    [Fact]
    public void FurnitureRefusalKeepsNeutralOwnershipAndPostsTheNativeNonNavigableWarningAfterGrace()
    {
        (GameDatabase db, WorldState world) = Start();
        RoomInstance room = Library(db, world, new TilePos(1, 1), new TilePos(3, 3), new RoomListPosition(1), bookcase: false);
        ObjectState box = Box(db, world, Shelf);
        GameSimulation sim = Simulation(db, world, c => Assert.False(ResearchTreeRules.Shelve(c, Keeper, box)));
        uint seed = ((Dk2Lcg)sim.Rng.Algorithm).Seed;
        sim.Run(17);
        Assert.Empty(world.Messages.Entries);

        sim.Tick();

        PlayerMessage message = Assert.Single(world.Messages.Entries);
        Assert.Equal(PlayerMessageKind.LibraryStorageUnavailable, message.Kind);
        Assert.Equal(SlabChain.FirstSlab(world, room), message.Data1);
        Assert.Equal(0, message.Data2);
        Assert.Equal((uint)SimulationTiming.TicksFromSeconds(300), message.Timeout);
        Assert.Equal(PlayerIds.Neutral, box.OwnerPlayerId);
        Assert.Equal(-1, box.StoredRoomAnchorTileIndex);
        Assert.Equal(seed, ((Dk2Lcg)sim.Rng.Algorithm).Seed);
        sim.Tick();
        Assert.Equal(message.Id, Assert.Single(world.Messages.Entries).Id);
    }

    [Fact]
    public void NumericRefusalCountsCreatureAndObjectUnitsAndRetainsLibraryOwnership()
    {
        (GameDatabase original, _) = Start();
        var db = new GameDatabase(original.Terrain.Values, original.Rooms.Values, original.Creatures.Values,
            original.Variables, objects: original.Objects.Values.Select(o =>
                o.ObjectId == ResearchTreeRules.BookObjectTypeId ? o with { RoomCapacity = 1 } : o));
        WorldState world = Map(db);
        RoomInstance room = Library(db, world, new TilePos(1, 1), new TilePos(3, 3), new RoomListPosition(1));
        ObjectState book = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, Keeper, world.TileIndex(Shelf));
        RoomStoredObjects.Link(book, room);
        for (int i = 0; i < 2; i++)
        {
            CreatureState researcher = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Keeper, Shelf);
            researcher.HeldPlace = new RoomPlace(world.TileIndex(Shelf), RoomCapacityRules.Units);
        }
        Assert.False(RoomCapacityRules.HasRoom(world, db, room, units: 0));
        ObjectState box = Box(db, world, Shelf);
        Simulation(db, world, c => Assert.False(ResearchTreeRules.Shelve(c, Keeper, box))).Tick();
        Assert.Equal(Keeper, box.OwnerPlayerId);
        Assert.Equal(-1, box.StoredRoomAnchorTileIndex);
        Assert.True(box.Health > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QueuedConstructionOrSaleSuppressesTheFurnitureWarning(bool selling)
    {
        (GameDatabase db, WorldState world) = Start();
        Library(db, world, new TilePos(1, 1), new TilePos(3, 3), new RoomListPosition(1), bookcase: false);
        ObjectState box = Box(db, world, Shelf);
        RoomRules.Place(db, ref world.Tile(10, 6), db.Room(RoomTypeId.Treasury), Keeper);
        RoomRules.Place(db, ref world.Tile(11, 6), db.Room(RoomTypeId.DungeonHeart), Keeper);
        GoldStore.Deposit(world, db, Keeper, 10000);
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, 17,
            [new RoomBuildSystem(), new RoomSellSystem(), new Probe(c => Assert.False(ResearchTreeRules.Shelve(c, Keeper, box)))]);
        sim.Run(17);
        PlayerCommand command = selling
            ? SellRoomCommand.Rect(Keeper, 1, 1, 3, 3)
            : BuildRoomCommand.Rect(Keeper, RoomTypeId.Lair, 5, 4, 5, 4);

        sim.Tick(InputFrame.Of(command));

        Assert.True(selling ? world.RoomSellWaves.Any(w => w.HasValue) : world.RoomBuildWaves.Any(w => w.HasValue));
        Assert.Empty(world.Messages.Entries);
        Assert.Equal(PlayerIds.Neutral, box.OwnerPlayerId);
    }

    private static (GameDatabase Database, WorldState World) Start()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        return (database, Map(database));
    }

    [Fact]
    public void StoredBooksReceiveTheCommonLiftWithoutTheSpecialScaleOverride()
    {
        (GameDatabase db, WorldState world) = Start();
        Library(db, world, new TilePos(1, 1), new TilePos(3, 3), new RoomListPosition(1));
        ObjectState book = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, PlayerIds.Neutral, world.TileIndex(Shelf));
        Assert.Equal(new Fp32(819), book.DrawHeightOffset);

        Simulation(db, world, c => Assert.True(ResearchTreeRules.Shelve(c, Keeper, book))).Tick();

        Assert.Equal(new Fp32(4864), book.DrawHeightOffset);
        Assert.Null(book.RenderScaleOverride);
        Assert.Equal(FloorHeightRules.Ordinary, book.PosZ);
    }

    [Fact]
    public void TheBookRemovalPhaseVisitsTheNewestBookFirst()
    {
        GameDatabase db = SoundFixture.Database(objects: new Dictionary<byte, string>
        {
            [ResearchTreeRules.BookObjectTypeId] = "OBJECT_BOOK"
        });
        WorldState world = Map(db);
        ObjectState first = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, Keeper, world.TileIndex(Shelf));
        ObjectState second = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, Keeper, world.TileIndex(Shelf));
        first.Health = second.Health = 0;
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, 1, [new LibraryBookRemovalSystem()]);
        sim.ObserveWith(sink);

        sim.Tick();

        Assert.Equal([second.Id, first.Id], SoundFixture.Sounds(sink)
            .Where(s => s.Event == ThingSoundEvent.ObjectRemoved).Select(s => s.Source.Value));
        Assert.Empty(world.Objects);
    }

    private static WorldState Map(GameDatabase database)
    {
        var tiles = new MapTile[14 * 8];
        Array.Fill(tiles, new MapTile(Dk2TerrainFixture.ClaimedPath, Keeper, 0, 0));
        return WorldState.FromMap(database, new LevelMap(14, 8, tiles), [PlayerIds.Unowned, PlayerIds.Neutral, Keeper]);
    }

    private static RoomInstance Library(GameDatabase database, WorldState world, TilePos minimum, TilePos maximum,
        RoomListPosition order, bool bookcase = true)
    {
        for (int y = minimum.Y; y <= maximum.Y; y++)
        {
            for (int x = minimum.X; x <= maximum.X; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.Library), Keeper);
                world.Tile(x, y).RoomListPosition = order;
            }
        }
        if (bookcase)
        {
            ObjectState furniture = world.SpawnObject(database, Dk2TerrainFixture.BookCaseObjectId, Keeper,
                world.TileIndex(minimum + new TilePos(1, 1)));
            furniture.AutoPlaced = true;
        }
        return RoomIndex.RoomAt(world, database, world.TileIndex(minimum))!;
    }

    private static ObjectState Box(GameDatabase database, WorldState world, TilePos tile)
    {
        return world.SpawnObject(database, Dk2TerrainFixture.HealAllSpecialObjectId, PlayerIds.Neutral, world.TileIndex(tile));
    }

    private static GameSimulation Simulation(GameDatabase database, WorldState world, Action<SimulationContext> action)
    {
        return Dk2TerrainFixture.HandFurnished(database, world, new SimRandom(new Dk2Lcg(17)), [new Probe(action)]);
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _action;

        public Probe(Action<SimulationContext> action)
        {
            _action = action;
        }

        public string Name { get { return "LibraryProbe"; } }
        public void Execute(SimulationContext context) { _action(context); }
    }
}
