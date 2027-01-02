// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The research tree: what banked research points buy. See
/// docs/research/research-tree.md and ADR-0247.</summary>
public sealed class ResearchTreeTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const AvailabilityKind SpellKind = AvailabilityKind.Spell;
    private const AvailabilityKind DoorKind = AvailabilityKind.Door;
    private const int Researchable = 2;
    private const int Available = 3;
    private const int CreateImp = Dk2TerrainFixture.CreateImpSpellId;
    private const int WoodenDoor = 1;

    /// <summary>A 3×3 Library's only floor slot, its interior tile.</summary>
    private static readonly TilePos Shelf = new TilePos(2, 2);

    private static int Second
    {
        get
        {
            return SimulationTiming.TicksPerSecond;
        }
    }

    /// <summary>The fixture, with a two-entry research list: Create Imp, then the wooden door.
    /// Each costs <paramref name="cost"/>.</summary>
    private static GameDatabase Db(int cost = 40)
    {
        var level = new GlobalVariables();
        level.Research.Add(new ResearchEntry(ResearchTreeRules.KindSpell, CreateImp, cost));
        level.Research.Add(new ResearchEntry(ResearchTreeRules.KindDoor, WoodenDoor, cost));
        return Dk2TerrainFixture.Database().ForLevel(level);
    }

    /// <summary>The keeper holds rows for both items, in the given states, and a 3×3 Library on
    /// the fixture's claimed square.</summary>
    private static WorldState World(GameDatabase db, int createImp = Researchable, int door = Researchable,
        bool library = true)
    {
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        world.SetAvailability(Keeper, SpellKind, CreateImp, createImp);
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(DoorKind, WoodenDoor, door));

        if (library)
        {
            for (int y = 1; y <= 3; y++)
            {
                for (int x = 1; x <= 3; x++)
                {
                    RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Library), Keeper);
                }
            }
            ObjectState bookcase = world.SpawnObject(db, Dk2TerrainFixture.BookCaseObjectId, Keeper,
                world.TileIndex(Shelf));
            bookcase.AutoPlaced = true;
        }

        return world;
    }

    /// <summary>The fixture's Vampire at work in the Library: one research point a tick.</summary>
    private static CreatureState Researcher(GameDatabase db, WorldState world)
    {
        return Researcher(db, world, new TilePos(1, 1));
    }

    private static CreatureState Researcher(GameDatabase db, WorldState world, TilePos at)
    {
        CreatureState it = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Keeper, at);
        it.CurrentJob = JobType.Research;
        StatePlacement.As(it, CreatureActivity.AtWork);
        StatePlacement.Place(it, JobRules.StateFor(it.CurrentJob)!.Value);
        it.JobTileIndex = (at.Y * world.Width) + at.X;
        it.HeldPlace = new RoomPlace(it.JobTileIndex, RoomCapacityRules.Units);   // the enter hook's claim
        return it;
    }

    private static (GameSimulation Sim, ListEventSink Events) Simulation(GameDatabase db, WorldState world)
    {
        var sim = new GameSimulation(db, world, seed: 42, [new ResearchSystem(), new CreatureJobSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, sink);
    }

    private static List<ObjectState> Books(WorldState world)
    {
        return [.. world.Objects.Where(o => o.ObjectTypeId == ResearchTreeRules.BookObjectTypeId)];
    }

    private static void RegisterBook(GameDatabase database, WorldState world, TilePos tile)
    {
        ObjectState book = world.SpawnObject(database, ResearchTreeRules.BookObjectTypeId, Keeper, world.TileIndex(tile));
        RoomStoredObjects.Link(book, RoomIndex.RoomAt(world, database, world.TileIndex(tile))!);
    }

    [Fact]
    public void StoredMembershipCapacityBlocksLibraryChoiceUntilUnlinked()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Researcher(db, world);
        RoomInstance library = RoomLists.Of(world, db, Keeper).Single();
        Assert.True(AutoFurnitureRules.TryTotalCapacity(world, library, out int capacity));
        for (int i = 0; i <= capacity; i++)
        {
            ObjectState thing = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper,
                library.TileIndices[0]);
            RoomStoredObjects.Link(thing, library);
        }
        world.Player(Keeper).ResearchTarget = 1;
        world.Player(Keeper).ResearchPoints = 40;
        var sim = new GameSimulation(db, world, 1, [new AdvanceResearchProbe()]);
        sim.Run(1);
        Assert.Empty(Books(world));
        RoomStoredObjects.UnlinkAll(world, library);
        sim.Run(1);
        Assert.Single(Books(world));
    }
    private sealed class AdvanceResearchProbe : ISimulationSystem
    {
        public AdvanceResearchProbe()
        {
        }
        public string Name
        {
            get
            {
                return "research-capacity-probe";
            }
        }
        public void Execute(SimulationContext context)
        {
            ResearchTreeRules.Advance(context, Keeper);
        }
    }

    // ---- choosing ---------------------------------------------------------

    [Fact]
    public void TheTargetIsTheFirstEntryStillResearchable_InListOrder()
    {
        GameDatabase db = Db();
        WorldState world = World(db, createImp: Available);

        Simulation(db, world).Sim.Run(1);

        // Create Imp is first on the list but already available, and it can be upgraded, but
        // the upgrade pass only runs when nothing at all is researchable: the door is next.
        Assert.Equal(2, world.Player(Keeper).ResearchTarget);
    }

    [Fact]
    public void WithNothingResearchable_TheTargetIsTheFirstSpellToUpgrade()
    {
        GameDatabase db = Db();
        WorldState world = World(db, createImp: Available, door: Available);

        Simulation(db, world).Sim.Run(1);

        Assert.Equal(1, world.Player(Keeper).ResearchTarget);
    }

    [Fact]
    public void AnUpgradedSpellAndAnAvailableDoorLeaveNothingToResearch()
    {
        // Doors are never upgraded by research: the chooser's second pass takes spells only.
        GameDatabase db = Db();
        WorldState world = World(db, createImp: Available, door: Available);
        world.SetUpgraded(Keeper, SpellKind, CreateImp, true);

        Simulation(db, world).Sim.Run(1);

        Assert.Equal(0, world.Player(Keeper).ResearchTarget);
    }

    // ---- paying for it ----------------------------------------------------

    [Fact]
    public void AFinishedSpellIsABookOnTheShelf_AndTheBookMakesItAvailable()
    {
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db);
        Researcher(db, world);
        (GameSimulation sim, ListEventSink events) = Simulation(db, world);

        sim.Run(Second * 12);   // 48 points at one a tick: the first 40 buy Create Imp

        Assert.Equal(Available, world.Availability(Keeper, SpellKind, CreateImp));
        ObjectState book = Assert.Single(Books(world));
        Assert.Equal((Shelf.Y * world.Width) + Shelf.X, book.TileIndex);
        Assert.Equal(Keeper, book.OwnerPlayerId);
        Assert.Equal((byte)ResearchTreeRules.KindSpell, book.ResearchKind);
        Assert.Equal((byte)CreateImp, book.ResearchTypeId);
        Assert.Contains(events.Events, e => e.Kind == "research_completed");

        // The points reset on delivery and the door is the next target.
        Assert.Equal(2, world.Player(Keeper).ResearchTarget);
        Assert.True(world.Player(Keeper).ResearchPoints < 40);
    }

    [Fact]
    public void AnUpgradeMakesNoBook_ItSetsTheSpellsFlag()
    {
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db, createImp: Available, door: Available);
        Researcher(db, world);
        (GameSimulation sim, ListEventSink events) = Simulation(db, world);

        sim.Run(Second * 12);

        Assert.True(world.IsUpgraded(Keeper, SpellKind, CreateImp));
        Assert.Empty(Books(world));
        Assert.Contains(events.Events, e => e.Kind == "research_upgraded");
        Assert.Contains(events.Events, e => e.Kind == "research_finished");
        Assert.Equal(0, world.Player(Keeper).ResearchTarget);
    }

    /// <summary>Q1461: 0x004E1032 for a new spell's book.</summary>
    [Fact]
    public void ANewSpellsBookIsTold()
    {
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db);
        Researcher(db, world);
        Simulation(db, world).Sim.Run(Second * 12);
        PlayerMessage told = Assert.Single(world.Messages.Entries);
        Assert.Equal((PlayerMessageKind.SpellResearched, Keeper, Assert.Single(Books(world)).Id, 0),
            (told.Kind, told.PlayerId.Value, told.Data1, told.Data2));
    }

    /// <summary>Q1461: 0x004E0F60 for an upgrade, then 0x004C30CB, once, as nothing is left.</summary>
    [Fact]
    public void AnUpgradeAndTheEndOfTheListAreTold()
    {
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db, createImp: Available, door: Available);
        Researcher(db, world);
        Simulation(db, world).Sim.Run(Second * 12);
        Assert.Equal([(PlayerMessageKind.SpellUpgraded, Keeper, CreateImp, 0), (PlayerMessageKind.ResearchFinished, Keeper, 0, 0)],
            world.Messages.Entries.Select(m => (m.Kind, m.PlayerId.Value, m.Data1, m.Data2)));
    }

    /// <summary>Only the spell arm of the grant posts: a door's book is told to nobody.</summary>
    [Fact]
    public void ADoorsBookIsNotTold()
    {
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db, createImp: Available);
        Researcher(db, world);
        Simulation(db, world).Sim.Run(Second * 12);
        Assert.Single(Books(world));
        Assert.Empty(world.Messages.Entries);
    }

    [Fact]
    public void AFullShelfSpendsNothing_AndThePointsKeepBanking()
    {
        // Two books on the only floor slot fill it (0x004E1AC0: fewer than two).
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db);
        RegisterBook(db, world, Shelf);
        RegisterBook(db, world, Shelf);
        Researcher(db, world);
        (GameSimulation sim, ListEventSink events) = Simulation(db, world);

        sim.Run(Second * 12);

        Assert.Equal(Researchable, world.Availability(Keeper, SpellKind, CreateImp));
        Assert.Equal(1, world.Player(Keeper).ResearchTarget);
        Assert.True(world.Player(Keeper).ResearchPoints >= 40);
        Assert.Contains(events.Events, e => e.Kind == "research_no_shelf");
    }

    /// <summary>A shelved item kicks the Library's place-holders to 60 before it is granted
    /// (0x004E08B0); with no shelf nothing is kicked (0x004E0891), ADR-0402.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADeliveredItemKicksTheLibrarysPlaceHolderTo60_OnlyWhenAShelfIsFound(bool shelfFree)
    {
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db);
        if (!shelfFree)
        {
            RegisterBook(db, world, Shelf);
            RegisterBook(db, world, Shelf);
        }
        CreatureState it = Researcher(db, world);
        it.HeldPlace = new RoomPlace(it.JobTileIndex, RoomCapacityRules.Units);   // the enter hook's claim
        (GameSimulation sim, ListEventSink events) = Simulation(db, world);
        var stateAtDelivery = new List<int>();

        for (int i = 0; i < Second * 12; i++)
        {
            int delivered = events.Events.Count(e => e.Kind == "research_completed");
            sim.Tick();
            if (events.Events.Count(e => e.Kind == "research_completed") > delivered)
            {
                stateAtDelivery.Add(it.Dk2StateId);
            }
            else
            {
                Assert.NotEqual(1, it.Dk2StateId);
            }
        }

        // The one holder is the researcher itself, which runs 60 in the same update; with no art in slot 8 that leaves it idle.
        Assert.Equal(shelfFree, stateAtDelivery.Count > 0);
        Assert.All(stateAtDelivery, state => Assert.Equal(1, state));
        Assert.Equal(shelfFree, events.Events.Any(e => e.Kind == "research_completed"));
    }

    /// <summary>0x004C6CF0 counts only a Library whose place-holder list (room+0x0A) is not
    /// empty: with nobody holding a place in it, nothing is delivered and the points bank.</summary>
    [Fact]
    public void ALibraryWithNoPlaceHolderTakesNothing_BinaryInferred()
    {
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db);
        CreatureState it = Researcher(db, world);
        it.HeldPlace = RoomPlace.None;
        (GameSimulation sim, ListEventSink events) = Simulation(db, world);

        for (int i = 0; i < Second * 12; i++)
        {
            sim.Tick();
            it.HeldPlace = RoomPlace.None;   // keep the place empty; the job's own claim would refill it
        }

        Assert.Equal(Researchable, world.Availability(Keeper, SpellKind, CreateImp));
        Assert.True(world.Player(Keeper).ResearchPoints >= 40);
        Assert.Contains(events.Events, e => e.Kind == "research_no_shelf");
    }

    /// <summary>DK2's dispatcher counts a state's Age up before the handler (0x00477029): the
    /// place-holder the sweep has yet to reach when the item is shelved runs 60 in that same tick.
    /// The fixture's Vampire has no art in slot 8, so 60's handler returns 0 and drops it to idle:
    /// having run it means having left 60. So does the kicker, at Age 0: its dispatch reads the state again after
    /// the hook that credits it (0x0047727F).</summary>
    [Fact]
    public void ThePlaceHolderNotYetUpdatedRuns60InTheTickTheItemIsShelved_BinaryInferred()
    {
        // Cost 39 with two researchers, newest updated first: the newer one's credit reaches it.
        GameDatabase db = Db(cost: 39);
        WorldState world = World(db);
        CreatureState older = Researcher(db, world, new TilePos(1, 1));
        CreatureState newer = Researcher(db, world, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink events) = Simulation(db, world);

        for (int i = 0; i < Second * 12 && !events.Events.Any(e => e.Kind == "research_completed"); i++)
        {
            sim.Tick();
        }

        Assert.Contains(events.Events, e => e.Kind == "research_completed" && e.Detail.Contains("book=", StringComparison.Ordinal));

        Assert.Equal((1, 1), (older.Dk2StateId, newer.Dk2StateId));
    }

    // ---- books ------------------------------------------------------------

    [Fact]
    public void ABookForASpellAlreadyHeldIsMarkedDeadThenRemovedByTheLaterSweep()
    {
        GameDatabase db = Db();
        WorldState world = World(db, createImp: Available);
        ObjectState book = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, PlayerIds.Unowned, world.TileIndex(Shelf));
        book.ResearchKind = ResearchTreeRules.KindSpell;
        book.ResearchTypeId = CreateImp;

        Assert.False(ResearchTreeRules.Shelve(world, db, Keeper, book));
        Assert.Equal(0, book.Health);
        Assert.Equal(-1, book.StoredRoomAnchorTileIndex);
        Assert.Same(book, Assert.Single(Books(world)));
        new GameSimulation(db, world, 1, [new LibraryBookRemovalSystem()]).Tick();
        Assert.Empty(Books(world));
    }

    [Fact]
    public void LosingTheLastBookMakesTheItemResearchableAgain_ButKeepsTheUpgrade()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState first = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, PlayerIds.Unowned, world.TileIndex(Shelf));
        first.ResearchKind = ResearchTreeRules.KindDoor;
        first.ResearchTypeId = WoodenDoor;
        ObjectState second = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, PlayerIds.Unowned, world.TileIndex(Shelf));
        second.ResearchKind = ResearchTreeRules.KindDoor;
        second.ResearchTypeId = WoodenDoor;
        Assert.True(ResearchTreeRules.Shelve(world, db, Keeper, first));
        Assert.True(ResearchTreeRules.Shelve(world, db, Keeper, second));
        world.SetUpgraded(Keeper, DoorKind, WoodenDoor, true);

        world.RemoveObject(first.Id);
        ResearchTreeRules.Unshelved(world, db, Keeper, first);
        Assert.Equal(Available, world.Availability(Keeper, DoorKind, WoodenDoor));

        world.RemoveObject(second.Id);
        ResearchTreeRules.Unshelved(world, db, Keeper, second);
        Assert.Equal(Researchable, world.Availability(Keeper, DoorKind, WoodenDoor));
        Assert.True(world.IsUpgraded(Keeper, DoorKind, WoodenDoor));
    }

    private static ObjectState Shelved(GameDatabase db, WorldState world, TilePos at)
    {
        ObjectState book = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, PlayerIds.Unowned, world.TileIndex(at));
        book.ResearchKind = ResearchTreeRules.KindDoor;
        book.ResearchTypeId = WoodenDoor;
        Assert.True(ResearchTreeRules.Shelve(world, db, Keeper, book));
        return book;
    }

    /// <summary>Selling a Library tile frees the old room (<c>0x004E17E0</c>), which hands the tile's book to
    /// <c>0x004E1590</c>: the book goes neutral and, with no other of its kind held, its item researchable.</summary>
    [Fact]
    public void SellingTheTileABookLiesOnReleasesItAndMakesTheItemResearchableAgain()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState book = Shelved(db, world, new TilePos(1, 1));
        world.SetUpgraded(Keeper, DoorKind, WoodenDoor, true);

        SellLibraryTile(db, world, new TilePos(1, 1));

        Assert.Equal(PlayerIds.Neutral, book.OwnerPlayerId);
        Assert.Equal(Researchable, world.Availability(Keeper, DoorKind, WoodenDoor));
        Assert.True(world.IsUpgraded(Keeper, DoorKind, WoodenDoor));
    }

    [Fact]
    public void AnotherBookOfTheSameKindHeldKeepsTheItemAvailable()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        for (int i = 0; i < 9; i++)
        {
            RoomRules.Place(db, ref world.Tile(6 + (i % 3), 1 + (i / 3)), db.Room(RoomTypeId.Library), Keeper);
        }

        world.SpawnObject(db, Dk2TerrainFixture.BookCaseObjectId, Keeper, world.TileIndex(new TilePos(7, 2))).AutoPlaced = true;
        ObjectState lost = Shelved(db, world, Shelf);
        ObjectState kept = Shelved(db, world, new TilePos(7, 2));

        SellLibraryTile(db, world, new TilePos(1, 1));

        Assert.Equal(PlayerIds.Neutral, lost.OwnerPlayerId);
        Assert.Equal(Keeper, kept.OwnerPlayerId);
        Assert.Equal(Available, world.Availability(Keeper, DoorKind, WoodenDoor));
    }

    [Fact]
    public void SellingAnotherTileLeavesTheBookShelved()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        for (int y = 1; y <= 3; y++)
        {
            RoomRules.Place(db, ref world.Tile(4, y), db.Room(RoomTypeId.Library), Keeper);
        }

        ObjectState book = Shelved(db, world, Shelf);

        SellLibraryTile(db, world, new TilePos(4, 3));

        Assert.Equal(Keeper, book.OwnerPlayerId);
        Assert.Equal(world.TileIndex(Shelf), book.TileIndex);
        Assert.Equal(Available, world.Availability(Keeper, DoorKind, WoodenDoor));
    }

    private static void SellLibraryTile(GameDatabase db, WorldState world, TilePos at)
    {
        ref TileState tile = ref world.Tile(at);
        byte terrain = tile.TerrainId, owner = tile.OwnerPlayerId;
        RoomRules.Unmake(world, db, ref tile);
        SlabChain.Changed(world, db, world.TileIndex(at), terrain, owner, new SimRandom(1));
    }

    // ---- what an upgrade changes -----------------------------------------

    [Fact]
    public void AnUpgradedCreateImpMakesALevelFourImp()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        ref TileState heart = ref world.Tile(2, 2);
        heart.TerrainId = Dk2TerrainFixture.DungeonHeartTerrain;
        heart.Health = db.TerrainById(heart.TerrainId).StartingHealth;
        heart.OwnerPlayerId = Keeper;
        world.Player(Keeper).Mana = 100_000;
        world.SetAvailability(Keeper, SpellKind, CreateImp, Available);
        world.SetUpgraded(Keeper, SpellKind, CreateImp, true);
        var sim = new GameSimulation(db, world, 5, [new CreateImpCastSystem(), new ShotSystem(), new ImpSupplySystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);

        sim.Tick(InputFrame.Of(new CreateImpCommand(Keeper)));

        CreatureDef imp = db.CreatureById(Dk2TerrainFixture.ImpCreatureId);
        Assert.NotEmpty(world.Creatures);
        // Process 36 levels through Creature_LevelUp (0x0048B120): three promotions, each effect 339.
        Assert.Equal(3, events.Events.Count(e => e.EffectRequest?.EffectId.Value == 339));
        Assert.All(world.Creatures, c =>
        {
            Assert.Equal(4, c.Level);
            Assert.Equal(CreatureLevelRules.MaxHealth(db, imp, 4), c.Health);
        });
    }

    [Fact]
    public void WithoutTheUpgradeCreateImpMakesALevelOneImp()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        ref TileState heart = ref world.Tile(2, 2);
        heart.TerrainId = Dk2TerrainFixture.DungeonHeartTerrain;
        heart.Health = db.TerrainById(heart.TerrainId).StartingHealth;
        heart.OwnerPlayerId = Keeper;
        world.Player(Keeper).Mana = 100_000;
        world.SetAvailability(Keeper, SpellKind, CreateImp, Available);
        var sim = new GameSimulation(db, world, 5, [new CreateImpCastSystem(), new ShotSystem(), new ImpSupplySystem()]);

        sim.Tick(InputFrame.Of(new CreateImpCommand(Keeper)));

        Assert.NotEmpty(world.Creatures);
        Assert.All(world.Creatures, c => Assert.Equal(CreatureLevelRules.FirstLevel, c.Level));
    }

    // ---- the save ---------------------------------------------------------

    [Fact]
    public void TheTargetTheUpgradeAndTheBookSurviveASave()
    {
        GameDatabase db = Db(cost: 40);
        WorldState world = World(db);
        Researcher(db, world);
        (GameSimulation sim, _) = Simulation(db, world);
        sim.Run(Second * 12);
        world.SetUpgraded(Keeper, DoorKind, WoodenDoor, true);

        GameSimulation loaded = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db,
            [new ResearchSystem(), new CreatureJobSystem()]);

        Assert.Equal(sim.StateHash(), loaded.StateHash());
        Assert.Equal(2, loaded.World.Player(Keeper).ResearchTarget);
        Assert.True(loaded.World.IsUpgraded(Keeper, DoorKind, WoodenDoor));
        ObjectState book = Assert.Single(Books(loaded.World));
        Assert.Equal((byte)CreateImp, book.ResearchTypeId);
    }
}
