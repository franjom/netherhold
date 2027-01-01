// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>
/// DK2's imp task <b>kind 8</b>: carry a loose object to the room it belongs in
/// (ADR-0065).
///
/// <para>The third and last of the carrying tasks. Kind 13 carries the
/// unconscious to a bed or a cell and kind 12 carries the dead to a graveyard;
/// this one carries <i>things</i>, and unlike either of those it sits
/// <b>second</b> in the original's Tier A table — above marked excavation and
/// above claiming.</para>
/// </summary>
public class ObjectCarryingTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 1;
    private const byte ImpId = Dk2TerrainFixture.ImpCreatureId;
    private const byte GoblinId = 7;
    private const byte SpellBook = Dk2TerrainFixture.SpellBookObjectId;
    private const int Second = SimulationTiming.TicksPerSecond;

    // The fixture map's walkable ground is a 3x3 claimed room at (1..3, 1..3).
    private static readonly TilePos Shelf = new TilePos(4, 2);
    private static readonly TilePos Loose = new TilePos(1, 1);
    private static readonly TilePos Middle = new TilePos(2, 2);

    private static GameDatabase Db
    {
        get
        {
            return Dk2TerrainFixture.Database();
        }
    }

    private static WorldState World(GameDatabase db)
    {
        return WorldState.FromMap(
        db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper]);
    }

    private static GameSimulation Simulation(
        GameDatabase db, WorldState world, ListEventSink? sink = null)
    {
        var sim = new GameSimulation(db, world, seed: 42,
        [
            new HandSystem(),
            new TileTagSystem(),
            new CreatureMovementSystem(),
            new ImpTaskSystem(),
            new TileWorkSystem(),
        ]);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    private static void Paint(GameDatabase db, WorldState world, RoomTypeId type, params TilePos[] at)
    {
        foreach (TilePos tile in at)
        {
            ref TileState state = ref world.Tile(tile.X, tile.Y);
            RoomRules.Place(db, ref state, db.Room(type), Keeper);
        }
    }

    private static void Library(GameDatabase database, WorldState world)
    {
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 3; x <= 5; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.Library), Keeper);
            }
        }
        ObjectState bookcase = world.SpawnObject(database, Dk2TerrainFixture.BookCaseObjectId, Keeper, world.TileIndex(Shelf));
        bookcase.AutoPlaced = true;
    }

    private static ObjectState Drop(
        GameDatabase db, WorldState world, TilePos at, byte type = SpellBook,
        byte owner = PlayerIds.Neutral)
    {
        return world.SpawnObject(db, type, owner, (at.Y * world.Width) + at.X);
    }

    // ---- where a thing belongs ---------------------------------------------

    [Fact]
    public void AnObjectsCarryFlagIsWhatSaysWhereALooseThingBelongs()
    {
        // DK2's destination helper 0x0046E480 tests the object's own flags (ADR-0183): a
        // spell book or a Special to the Library, a crate to the Workshop.
        GameDatabase db = Db;

        Assert.Equal(RoomTypeId.Library, ObjectCarryRules.HomeRoomFor(db, SpellBook));
        Assert.Equal(RoomTypeId.Library,
            ObjectCarryRules.HomeRoomFor(db, Dk2TerrainFixture.RevealMapSpecialObjectId));
        Assert.Equal(RoomTypeId.Workshop,
            ObjectCarryRules.HomeRoomFor(db, Dk2TerrainFixture.AlarmCrateObjectId));

        // The Library's own furniture has no carry flag, though the room lists it, and a
        // bed belongs to a creature.
        Assert.Null(ObjectCarryRules.HomeRoomFor(db, Dk2TerrainFixture.BookCaseObjectId));
        Assert.Null(ObjectCarryRules.HomeRoomFor(db, Dk2TerrainFixture.LibraryBookObjectId));
        Assert.Null(ObjectCarryRules.HomeRoomFor(db, Dk2TerrainFixture.GoblinBedObjectId));
    }

    [Fact]
    public void ABedIsNeverFetchedHoweverLongItLies()
    {
        // Two reasons, and either alone would do: a bed has no carry flag, and a
        // bed carries the creature id of whoever put it down.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Lair, Loose);
        Library(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Loose);
        Assert.True(LairRules.TryPlaceBedInAnyLair(world, db, goblin));
        world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        ObjectState bed = Assert.Single(world.Objects, o => o.ObjectTypeId == Dk2TerrainFixture.GoblinBedObjectId);
        Assert.Equal(goblin.Id, bed.CreatureId);
        Assert.Equal(-1, bed.CarriedByCreatureId);
    }

    // ---- the carry ----------------------------------------------------------

    /// <summary>
    /// <b>Gold in the hands does not stop an imp shelving a book.</b> The objects handler
    /// (<c>0x0046B9C0</c>) reads nothing about what the imp holds (imp-task-objects-and-walks.md §1).
    /// </summary>
    [Fact]
    public void AnImpHoldingGoldStillPicksUpABook()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);
        imp.GoldHeld = 500;

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Run(4);

        Assert.Contains(sink.Events, e => e.Kind == "object_claimed");
    }

    /// <summary>
    /// <b>A failed Workshop search on a tile skips its books too.</b> The handler keeps one latch
    /// for specials and one shared by crates and books: a crate first in the tile's list with no
    /// Workshop to go to leaves the book beside it, though the Library has room. Alone, the book
    /// is taken.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AFailedWorkshopSearchOnATileSkipsItsBooksToo(bool crateFirst, bool bookTaken)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        world.Player(Keeper).Blueprints.Clear();
        Drop(db, world, Loose);
        if (crateFirst)
        {
            Drop(db, world, Loose, Dk2TerrainFixture.AlarmCrateObjectId);
        }
        world.SpawnCreature(db, ImpId, Keeper, Middle);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Run(4);

        Assert.Equal(bookTaken, sink.Events.Any(e => e.Kind == "object_claimed"));
    }

    [Fact]
    public void AnImpCarriesALooseSpellBookToTheLibrary()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Loose);
        world.SpawnCreature(db, ImpId, Keeper, Middle);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        // On a library tile, and the keeper's rather than nobody's - which is
        // what takes it out of IsLoose and stops it being fetched for ever.
        Assert.Equal(world.TileIndex(Shelf), book.TileIndex);
        Assert.Equal(Keeper, book.OwnerPlayerId);
        Assert.Equal(-1, book.CarriedByCreatureId);
        Assert.Contains(sink.Events, e => e.Kind == "object_stored");
    }

    [Theory]
    [InlineData(Dk2TerrainFixture.RevealMapSpecialObjectId, PlayerIds.Neutral, true)]
    [InlineData(Dk2TerrainFixture.RevealMapSpecialObjectId, PlayerIds.Unowned, false)]
    [InlineData(Dk2TerrainFixture.RevealMapSpecialObjectId, Keeper, false)]
    [InlineData(Dk2TerrainFixture.RevealMapSpecialObjectId, Rival, false)]
    [InlineData(SpellBook, PlayerIds.Neutral, true)]
    [InlineData(SpellBook, PlayerIds.Unowned, false)]
    public void ABookOrSpecialIsFetchedOnlyFromTheNeutralPlayer(byte objectType, byte objectOwner, bool stored)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState box = Drop(db, world, Loose,
            objectType, objectOwner);
        world.SpawnCreature(db, ImpId, Keeper, Middle);
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(20 * Second);

        Assert.Equal(stored, sink.Events.Any(e => e.Kind == "object_stored"));
        Assert.Equal(stored ? Keeper : objectOwner, box.OwnerPlayerId);
        Assert.Equal(-1, box.CarriedByCreatureId);
        Assert.Equal(stored ? world.TileIndex(Shelf) : world.TileIndex(Loose), box.TileIndex);
        Assert.Equal(stored, box.StoredRoomAnchorTileIndex >= 0);
    }

    [Fact]
    public void AShelvedObjectIsNotFetchedAgain()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Shelf, owner: Keeper);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        Assert.False(ObjectCarryRules.IsLoose(db, book));
        Assert.Equal((Shelf.Y * world.Width) + Shelf.X, book.TileIndex);
        Assert.NotEqual(CreatureActivity.CarryingObject, imp.Activity);
    }

    [Fact]
    public void AnImpLeavesALooseThingWhereItIsWhenItsRoomDoesNotExist()
    {
        // The destination is settled before the walk, so an imp with nowhere to
        // put a book does not cross the dungeon to stand over one.
        GameDatabase db = Db;
        WorldState world = World(db);
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal((Loose.Y * world.Width) + Loose.X, book.TileIndex);
        Assert.NotEqual(CreatureActivity.FetchingObject, imp.Activity);
        Assert.NotEqual(CreatureActivity.CarryingObject, imp.Activity);
    }

    [Fact]
    public void AnImpLeavesALooseThingWhereItIsWhenTheLibraryIsFull()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        RoomInstance library = RoomIndex.RoomAt(world, db, world.TileIndex(Shelf))!;
        RoomStoredObjects.Link(Drop(db, world, Shelf, owner: Keeper), library);
        RoomStoredObjects.Link(Drop(db, world, Shelf, owner: Keeper), library);

        ObjectState book = Drop(db, world, Loose);
        world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal((Loose.Y * world.Width) + Loose.X, book.TileIndex);
        Assert.Equal(PlayerIds.Neutral, book.OwnerPlayerId);
    }

    [Fact]
    public void ALooseThingOnSomebodyElsesFloorIsLeftAloneUntilTheFloorIsTaken()
    {
        // DK2's test is "own floor or water": a keeper's imps tidy the keeper's
        // dungeon. **The rule is about the ground, not the object**, which is
        // what the second half of this shows - the imp claims the tile out from
        // under the book and then comes back for it.
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);

        world.Tile(Loose.X, Loose.Y).OwnerPlayerId = Rival;
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        sim.Tick();

        // Kind 8 outranks claiming, so an imp that took the claim job on that
        // tile is an imp that was not offered the book standing on it.
        Assert.NotEqual(CreatureActivity.FetchingObject, imp.Activity);
        Assert.Equal((Loose.Y * world.Width) + Loose.X, book.TileIndex);

        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal(Keeper, world.Tile(Loose.X, Loose.Y).OwnerPlayerId);
        Assert.Equal(Keeper, book.OwnerPlayerId);
    }

    [Fact]
    public void ARefusedSpecialDeliveryRetriesWithoutPublishingAStoreOrTakingOwnership()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState box = Drop(db, world, Loose, Dk2TerrainFixture.HealAllSpecialObjectId, PlayerIds.Neutral);
        world.SpawnCreature(db, ImpId, Keeper, Middle);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int tick = 0; tick < 200 && box.CarriedByCreatureId < 0; tick++)
        {
            sim.Tick();
        }
        Assert.True(box.BeingDragged);
        int[] bookcases = [.. world.Objects.Where(o => o.ObjectTypeId == Dk2TerrainFixture.BookCaseObjectId).Select(o => o.Id)];
        foreach (int id in bookcases)
        {
            world.RemoveObject(id);
        }

        sim.Run(80);

        Assert.DoesNotContain(sink.Events, e => e.Kind == "object_stored");
        Assert.Equal(PlayerIds.Neutral, box.OwnerPlayerId);
        Assert.Equal(-1, box.StoredRoomAnchorTileIndex);
        Assert.Contains(world.Messages.Entries, m => m.Kind == PlayerMessageKind.LibraryStorageUnavailable);
    }

    [Fact]
    public void EnteringTheObjectsTileDoesNotFinishAnUncompletedPickupRoute()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState box = Drop(db, world, Loose, Dk2TerrainFixture.HealAllSpecialObjectId, PlayerIds.Neutral);
        CreatureState worker = world.SpawnCreature(db, ImpId, Keeper, Loose);
        StatePlacement.Place(worker, 6);
        worker.UtilityNewState = 30;
        worker.TargetObjectId = box.Id;
        worker.TargetTileIndex = box.TileIndex;
        worker.Body.PathTotalCount = 1;
        worker.Body.PathTotalDist = DK2.Simulation.Steering.Fixed16.One;
        worker.Body.PathTailDist = DK2.Simulation.Steering.Fixed16.One / 2;
        worker.Body.PathFinished = false;
        Assert.True(worker.HasRoute);
        Assert.Equal(CreatureActivity.FetchingObject, worker.Activity);

        new GameSimulation(db, world, 42, [new ImpTaskSystem()]).Tick();

        Assert.True(worker.HasRoute);
        Assert.Equal(CreatureActivity.FetchingObject, worker.Activity);
        Assert.Equal(-1, worker.CarriedObjectId);
        Assert.False(box.BeingDragged);
        Assert.Equal(PlayerIds.Neutral, box.OwnerPlayerId);
    }

    // ---- the ordering, which is the interesting part -------------------------

    [Fact]
    public void PuttingABookAwayComesBeforeDiggingAWallTheKeeperMarked()
    {
        // Kind 8 is SECOND in DK2's Tier A table - `14, 8, 9, 1, 3, 13, 12` -
        // so it outranks marked excavation and claiming both. Nobody would
        // guess that; the table says it plainly, and this is the assertion that
        // would fail if somebody quietly moved it down the list.
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        // A wall marked right next to the imp, which is as favourable as
        // marked excavation ever gets.
        sim.Tick(InputFrame.Of(TagTilesCommand.Tag(Keeper, new TilePos(4, 2))));
        sim.Tick();

        Assert.Equal(CreatureActivity.FetchingObject, imp.Activity);

        SimEvent first = sink.Events.First(e => e.Kind is "object_claimed" or "job_taken");
        Assert.Equal("object_claimed", first.Kind);
    }

    // ---- one load at a time --------------------------------------------------

    [Fact]
    public void AnImpCarryingABookIsNotOfferedAnother()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState first = Drop(db, world, Loose);
        ObjectState second = Drop(db, world, new TilePos(1, 2));
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 3 * Second; i++)
        {
            sim.Tick();
            if (imp.CarriedObjectId >= 0)
            {
                break;
            }
        }

        Assert.True(imp.CarriedObjectId >= 0);
        int carried = imp.CarriedObjectId;

        // The other one is still on the floor and in nobody's hands.
        ObjectState other = carried == first.Id ? second : first;
        Assert.Equal(-1, other.CarriedByCreatureId);
    }

    [Fact]
    public void ACarriedBookFollowsTheImpTileByTile()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
            if (imp.CarriedObjectId != book.Id)
            {
                continue;
            }

            // While it is held, the book is wherever the imp is - never a tile
            // behind, because the follow runs after the mover.
            Assert.Equal((imp.Tile.Y * world.Width) + imp.Tile.X, book.TileIndex);
        }
    }

    [Fact]
    public void ACarriedBookIsAtTheImpsPointAndTurnedHalfATurnFromIt()
    {
        // Creature_UpdateCarriedThing (0x0048B5F0) copies the carrier's position into the thing on
        // every update and sets its heading to the carrier's minus 0x400, half of the 0x800 to a turn:
        // the book is attached, not standing on the imp's tile centre.
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        int held = 0, offCentre = 0;
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
            if (imp.CarriedObjectId != book.Id)
            {
                continue;
            }

            held++;
            Assert.Equal(imp.PosX, book.PosX);
            Assert.Equal(imp.PosY, book.PosY);
            Assert.Equal((imp.Heading - 0x400) & 0x7FF, book.Heading);
            if (imp.PosX % Fp32.One != Fp32.One / 2 || imp.PosY % Fp32.One != Fp32.One / 2)
            {
                offCentre++;
            }
        }

        Assert.True(held > 0);
        Assert.True(offCentre > 0, "the imp was never between tile centres, so the test proves nothing");
    }

    [Fact]
    public void ADroppedThingLiesAtTheCarriersPointAndKeepsItsHeading()
    {
        // Creature_DropDraggedThing (0x0048B500) sets the thing at the carrier's own point
        // (0x0048B52F, 0x0048B535) and copies +0xF4 to +0x102: the heading is left as it was. Ours
        // used to leave the position of the last attach and draw the thing on its tile's centre.
        GameDatabase db = Db;
        WorldState world = World(db);
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);
        imp.Heading = 0x2A0;
        ObjectCarryRules.TakeHold(imp, book);
        int attachedHeading = (0x2A0 - 0x400) & 0x7FF;
        Assert.Equal(attachedHeading, book.Heading);

        imp.PosX += 0x321;
        imp.PosY -= 0x123;
        imp.Heading = 0x100;
        ObjectCarryRules.Drop(world, imp, book);

        Assert.Equal(imp.PosX, book.PosX);
        Assert.Equal(imp.PosY, book.PosY);
        Assert.Equal((imp.Tile.Y * world.Width) + imp.Tile.X, book.TileIndex);
        Assert.Equal(attachedHeading, book.Heading);
        Assert.Equal(-1, book.CarriedByCreatureId);
        Assert.Equal(-1, imp.CarriedObjectId);
        Assert.True(ObjectCarryRules.StandsAtOwnPoint(db, world.Width, book));
    }

    [Fact]
    public void AThingNeverHeldStandsOnItsTilesCentre_AndOneMovedToAnotherTileLosesItsOldPoint()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        ObjectState book = Drop(db, world, Loose);
        Assert.True(ObjectCarryRules.StandsAtOwnPoint(db, world.Width, book));
        Assert.Equal((CreatureState.CentreOf(Loose.X), CreatureState.CentreOf(Loose.Y)), (book.PosX, book.PosY));

        // A point left on another tile is not the thing's own any more (the hand's drop, a relisting).
        book.PosX = CreatureState.CentreOf(Middle.X) + 0x100;
        book.PosY = CreatureState.CentreOf(Middle.Y);
        Assert.False(ObjectCarryRules.StandsAtOwnPoint(db, world.Width, book));
        book.TileIndex = (Middle.Y * world.Width) + Middle.X;
        Assert.True(ObjectCarryRules.StandsAtOwnPoint(db, world.Width, book));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(10)]
    [InlineData(80)]
    [InlineData(200)]
    public void ACarriedThingTakesItsCarriersPointInAnyState(int state)
    {
        // Creature_Update calls 0x0048B5F0 whenever +0x3C5 is set (0x0048A4A2-0x0048A4AE), whatever
        // state the creature is in; none of these is a carry state (31-33, 35, 37).
        GameDatabase db = Db;
        WorldState world = World(db);
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);
        ObjectCarryRules.TakeHold(imp, book);
        imp.Dk2StateId = state;
        imp.UtilityNewState = CreatureStateMachine.Idle;   // a walk (state 6) names its activity by its resume state
        var sim = new GameSimulation(db, world, seed: 42, [new CarriedThingAttachSystem()]);

        imp.PosX += 0x2C3;
        imp.PosY += 0x1D1;
        imp.Heading = 0x333;
        sim.Tick();

        Assert.Equal((imp.PosX, imp.PosY), (book.PosX, book.PosY));
        Assert.Equal((0x333 - 0x400) & 0x7FF, book.Heading);
        Assert.Equal((imp.Tile.Y * world.Width) + imp.Tile.X, book.TileIndex);
    }

    [Fact]
    public void APortalGemHeldThroughPickUpIsNotMovedByTheCarrierAndDropsOnItsTileCentre()
    {
        // 0x0048B350 writes +0x3C3, which 0x0048B5F0 never reads (ADR-0680): a negative control for
        // the attachment, which would otherwise move the gem with its carrier. Its drop twin
        // 0x0048B3A0 then sets an object of type 28 on the carrier's tile centre at height 0.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);
        var gem = new ObjectState
        {
            Id = 900, ObjectTypeId = TriggerExecutor.PortalGemObjectId, TileIndex = (Loose.Y * world.Width) + Loose.X,
            PosX = 0x5123, PosY = 0x6456, PosZ = 0x300,
        };
        ObjectCarryRules.PickUp(imp, gem);
        imp.PosX += 0x321;

        Assert.False(ObjectCarryRules.IsAttachable(gem));
        Assert.False(ObjectCarryRules.IsAttached(gem));
        Assert.Equal((0x5123, 0x6456), (gem.PosX, gem.PosY));

        ObjectCarryRules.Drop(world, imp, gem);

        Assert.Equal((CreatureState.CentreOf(imp.Tile.X), CreatureState.CentreOf(imp.Tile.Y), 0), (gem.PosX, gem.PosY, gem.PosZ));
        Assert.NotEqual((imp.PosX, imp.PosY), (gem.PosX, gem.PosY));
        Assert.Equal((imp.Tile.Y * world.Width) + imp.Tile.X, gem.TileIndex);
    }

    [Fact]
    public void AnImpPickedUpByTheKeeperLeavesTheBookOnTheFloor()
    {
        // An imp in the hand is out of the dungeon, and a book that went up
        // there with it would be somewhere no rule could reach.
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
            if (imp.CarriedObjectId == book.Id)
            {
                break;
            }
        }
        Assert.Equal(book.Id, imp.CarriedObjectId);

        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, imp.Id)));
        sim.Run(2); // hand state 1 takes the prepared creature two turns after the command
        TilePos where = imp.Tile; // the walk goes on in 75 until then, so this is where it was taken

        Assert.True(imp.InHand);
        Assert.Equal(-1, imp.CarriedObjectId);
        Assert.Equal(-1, book.CarriedByCreatureId);
        Assert.Equal((where.Y * world.Width) + where.X, book.TileIndex);

        // And it is still loose, so the next imp along takes it to the same
        // library.
        Assert.True(ObjectCarryRules.IsLoose(db, book));
        // The prepared state leaves WorkerJob, whose leave hook (0x004647D0) lets go first.
        Assert.Contains(sink.Events,
            e => e.Kind == "object_dropped" && e.Detail.Contains("left_worker_job"));
    }

    /// <summary>A book in the keeper's hand is off the map: no imp takes it as a fetch, and one already
    /// walking to it gives up (OpenKeeper #1075 found ours could pick it).</summary>
    [Fact]
    public void ABookInTheKeepersHandIsNotFetched()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Loose);
        Assert.True(ObjectCarryRules.IsLoose(db, book));
        book.InHand = true;
        Assert.False(ObjectCarryRules.IsLoose(db, book));
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(5 * Second);

        Assert.Equal(-1, imp.CarriedObjectId);
        Assert.Equal(-1, imp.TargetObjectId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "object_claimed");
    }

    /// <summary>An object in a creature's arms without the drag flag (the portal gem's
    /// <see cref="ObjectCarryRules.PickUp"/> path) is not loose either.</summary>
    [Fact]
    public void ABookCarriedWithoutTheDragFlagIsNotLoose()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Loose);
        CreatureState carrier = world.SpawnCreature(db, ImpId, Keeper, Middle);
        ObjectCarryRules.PickUp(carrier, book);
        Assert.False(book.BeingDragged);
        Assert.False(ObjectCarryRules.IsLoose(db, book));
    }

    [Fact]
    public void AnImpWalkingToABookTheKeeperLiftsGivesUpWhereTheWalkEnds()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 5 * Second && imp.TargetObjectId != book.Id; i++)
        {
            sim.Tick();
        }

        Assert.Equal(book.Id, imp.TargetObjectId);

        book.InHand = true;
        sim.Tick();

        // State 6 does not look at the book (0x00470C80); state 30 finds none there and sets 10.
        Assert.Equal(6, imp.Dk2StateId);
        for (int i = 0; i < 20 * Second && imp.Dk2StateId == 6; i++)
        {
            sim.Tick();
        }

        Assert.Equal(ImpStates.PickingUpObject, imp.Dk2StateId);
        Assert.Equal(book.TileIndex, world.TileIndex(imp.Tile));
        sim.Tick();
        Assert.Equal(-1, imp.TargetObjectId);
        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Contains(sink.Events, e => e.Kind == "object_abandoned" && e.Detail.Contains("reason=gone"));
    }

    [Fact]
    public void ACarriedBookSurvivesASnapshot()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Library(db, world);
        ObjectState book = Drop(db, world, Loose);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Middle);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
            if (imp.CarriedObjectId == book.Id)
            {
                break;
            }
        }
        Assert.Equal(book.Id, imp.CarriedObjectId);

        byte[] bytes = WorldSnapshot.ToBytes(sim);
        GameSimulation restored = WorldSnapshot.FromBytes(
            bytes, db, SimulationSystems.Default());

        Assert.Equal(sim.StateHash(), restored.StateHash());

        CreatureState? back = restored.World.CreatureById(imp.Id);
        Assert.NotNull(back);
        Assert.Equal(book.Id, back!.CarriedObjectId);

        ObjectState? carried = restored.World.ObjectById(book.Id);
        Assert.NotNull(carried);
        Assert.Equal(imp.Id, carried!.CarriedByCreatureId);
    }
}
