// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A Library lets its books and Specials go and takes them in again when it changes shape, changes hands or is
/// loaded (<c>0x004E10D0</c>, <c>0x004E1830</c>), what its books do on a shelf and off it (<c>0x004A15B0</c>,
/// <c>0x004A3D90</c>), and where and how a finished item is delivered (<c>0x004C6CF0</c>, <c>0x004E0870</c>).</summary>
public sealed class LibraryBooksTests
{
    private const byte Keeper = PlayerIds.FirstKeeper, Rival = Keeper + 1;
    private const int Door = 1, Trap = 1, Researchable = 2, Available = 3;
    private const ushort DeliveryEffect = 13, BookEffect = 47;
    private const byte Special = Dk2TerrainFixture.HealAllSpecialObjectId;

    private sealed class Draws : IRandomAlgorithm
    {
        public List<int> Bounds { get; } = [];
        public Queue<int> Next { get; } = [];
        public int NextInt(int exclusiveMax) { Bounds.Add(exclusiveMax); return Next.Count > 0 ? Next.Dequeue() : 0; }
        public void HashInto(ref Hash64 hash) { }
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _action;

        public Probe(Action<SimulationContext> action)
        {
            _action = action;
        }

        public string Name
        {
            get
            {
                return "probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            _action(context);
        }
    }

    private static GameDatabase Db(int kind = ResearchTreeRules.KindDoor, bool cheers = false, bool effects = true)
    {
        var level = new GlobalVariables();
        level.Research.Add(new ResearchEntry(kind, kind == ResearchTreeRules.KindSpell ? Dk2TerrainFixture.CreateImpSpellId : 1, 10));
        GameDatabase basis = Dk2TerrainFixture.Database();
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[8] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 8, FramesPerSecond = 8 };
        return new GameDatabase(basis.Terrain.Values,
            basis.Rooms.Values.Select(r => r.TypeId == RoomTypeId.Library ? r with { RoomEffect421Id = effects ? DeliveryEffect : (ushort)0 } : r),
            basis.Creatures.Values.Select(c => cheers && c.CreatureId == Dk2TerrainFixture.VampireCreatureId ? c with { ArtSlots = slots } : c),
            basis.Variables, objects: basis.Objects.Values.Select(o =>
                o.ObjectId == ResearchTreeRules.BookObjectTypeId ? o with { IdleEffectId = effects ? BookEffect : (ushort)0 } : o),
            keeperSpells: basis.KeeperSpells.Values).ForLevel(level);
    }

    private static WorldState World(GameDatabase db)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(30, 30), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
        foreach (byte keeper in new[] { Keeper, Rival })
        {
            world.Player(keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Door, Door, Researchable));
            world.Player(keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Trap, Trap, Researchable));
        }

        return world;
    }

    private static void Build(GameDatabase db, WorldState world, int x, int y, int width = 3, int height = 3, byte owner = Keeper, RoomTypeId type = RoomTypeId.Library)
    {
        for (int i = 0; i < width * height; i++)
        {
            int tile = world.TileIndex(new TilePos(x + (i % width), y + (i / width)));
            ref TileState state = ref world.TileAtIndex(tile);
            (byte terrain, PlayerId before) = (state.TerrainId, state.OwnerPlayerId);
            RoomRules.Place(db, ref state, db.Room(type), owner);
            SlabChain.Changed(world, db, tile, terrain, before);
        }
    }

    private static void Sell(GameDatabase db, WorldState world, int x, int y)
    {
        ref TileState tile = ref world.Tile(x, y);
        (byte terrain, PlayerId owner) = (tile.TerrainId, tile.OwnerPlayerId);
        RoomRules.Unmake(world, db, ref tile);
        SlabChain.Changed(world, db, world.TileIndex(new TilePos(x, y)), terrain, owner);
    }

    private static ObjectState Loose(GameDatabase db, WorldState world, int x, int y, byte type = ResearchTreeRules.BookObjectTypeId,
        int kind = ResearchTreeRules.KindDoor, byte owner = PlayerIds.Neutral)
    {
        ObjectState thing = world.SpawnObject(db, type, owner, world.TileIndex(new TilePos(x, y)));
        if (type == ResearchTreeRules.BookObjectTypeId)
        {
            (thing.ResearchKind, thing.ResearchTypeId) = ((byte)kind, 1);
        }

        return thing;
    }

    private static ObjectState Shelved(GameDatabase db, WorldState world, int x, int y, byte type = ResearchTreeRules.BookObjectTypeId,
        int kind = ResearchTreeRules.KindDoor)
    {
        ObjectState thing = Loose(db, world, x, y, type, kind);
        Assert.True(ResearchTreeRules.Shelve(world, db, world.Tile(x, y).OwnerPlayerId, thing));
        return thing;
    }

    private static RoomInstance RoomAt(GameDatabase db, WorldState world, int x, int y)
    {
        return RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(x, y)))!;
    }

    private static (GameSimulation Sim, Draws Draws) Run(GameDatabase db, WorldState world, params ISimulationSystem[] systems)
    {
        var draws = new Draws();
        var sim = new GameSimulation(db, world, new SimRandom(draws), systems);
        draws.Bounds.Clear();
        return (sim, draws);
    }

    private static bool IsStoredIn(ObjectState thing, RoomInstance room)
    {
        return room.Contains(thing.StoredRoomAnchorTileIndex);
    }

    [Fact]
    public void ABookWhoseShelfIsLostGoesToAnotherAndStaysAvailable()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4, width: 5);   // shelves at 5, 6 and 7
        (GameSimulation _, Draws draws) = Run(db, world);
        ObjectState moved = Shelved(db, world, 7, 5), kept = Shelved(db, world, 5, 5, kind: ResearchTreeRules.KindTrap);
        draws.Bounds.Clear();

        Sell(db, world, 8, 4);   // 7 no longer has a full ring

        RoomInstance library = RoomAt(db, world, 4, 4);
        Assert.Equal(world.TileIndex(new TilePos(5, 5)), kept.TileIndex);
        Assert.Contains(world.TilePosition(moved.TileIndex), new[] { new TilePos(5, 5), new TilePos(6, 5) });
        Assert.Equal(moved.TileIndex, (moved.PosY >> 12) * world.Width + (moved.PosX >> 12));
        Assert.True(IsStoredIn(moved, library) && IsStoredIn(kept, library));
        Assert.Equal((Keeper, Keeper), (moved.OwnerPlayerId, kept.OwnerPlayerId));
        Assert.Equal((Available, Available), (world.Availability(Keeper, AvailabilityKind.Door, Door), world.Availability(Keeper, AvailabilityKind.Trap, Trap)));
        // One search for the new shelf, then one at each admission (0x004E5480).
        Assert.Equal([14, 14, 14], draws.Bounds);
    }

    [Fact]
    public void ALibraryLeftWithNoShelfLosesEveryBookItHeld()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4);
        ObjectState book = Shelved(db, world, 5, 5), special = Shelved(db, world, 5, 5, Special);

        Sell(db, world, 6, 6);

        Assert.Equal((PlayerIds.Neutral, PlayerIds.Neutral), (book.OwnerPlayerId, special.OwnerPlayerId));
        Assert.Equal((-1, -1), (book.StoredRoomAnchorTileIndex, special.StoredRoomAnchorTileIndex));
        Assert.Equal(Researchable, world.Availability(Keeper, AvailabilityKind.Door, Door));
        Assert.Equal(LibraryBookRules.ReleasedProcess, book.ProcessState);
    }

    [Fact]
    public void TheBooksOfALibrarySoldFromItsFirstTileStillCountInIt()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4, width: 5);
        ObjectState first = Shelved(db, world, 7, 5), second = Shelved(db, world, 7, 5, Special);

        Sell(db, world, 4, 4);   // the tile ours names the room by

        RoomInstance library = RoomAt(db, world, 8, 4);
        Assert.True(IsStoredIn(first, library) && IsStoredIn(second, library));
        Assert.False(LibraryStorageRules.CanStoreAt(world, db, library, new TilePos(7, 5)));
    }

    [Fact]
    public void AnExtendedLibraryTakesInWhatLiesOnItsNewTilesWhoseverItIs()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState special = Loose(db, world, 5, 5, Special), rivals = Loose(db, world, 5, 5, owner: Rival);

        Build(db, world, 4, 4);

        RoomInstance library = RoomAt(db, world, 4, 4);
        Assert.True(IsStoredIn(special, library) && IsStoredIn(rivals, library));
        Assert.Equal((Keeper, Keeper), (special.OwnerPlayerId, rivals.OwnerPlayerId));
        Assert.Equal(Available, world.Availability(Keeper, AvailabilityKind.Door, Door));
    }

    [Theory]
    [InlineData(Keeper, true)]
    [InlineData(Rival, false)]
    public void AnEmptyShelfTakesABookOnlyForTheLibrarysOwner(byte forWhom, bool taken)
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4);
        ObjectState book = Loose(db, world, 5, 5);

        Assert.Equal(taken, ResearchTreeRules.Shelve(world, db, forWhom, book));

        Assert.Equal((taken ? Keeper : PlayerIds.Neutral, taken), (book.OwnerPlayerId, IsStoredIn(book, RoomAt(db, world, 4, 4))));
    }

    [Fact]
    public void AThingAnImpIsCarryingIsLeftToIt()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState special = Loose(db, world, 5, 5, Special);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(5, 5));
        ObjectCarryRules.TakeHold(imp, special);

        Build(db, world, 4, 4);

        Assert.Equal((-1, PlayerIds.Neutral), (special.StoredRoomAnchorTileIndex, special.OwnerPlayerId));
    }

    /// <summary>After a move the walk goes on from where the thing now lies (<c>0x004E19E2</c>), so what else lay on the
    /// old tile is passed by. The newest thing of a tile comes first.</summary>
    [Fact]
    public void AMovedThingTakesTheWalkWithItAndTheRestOfItsTileIsPassedBy()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4, width: 4);
        ObjectState older = Loose(db, world, 4, 4, Special), newer = Loose(db, world, 4, 4, Special);

        Build(db, world, 8, 4, width: 1, height: 1);

        RoomInstance library = RoomAt(db, world, 4, 4);
        Assert.True(IsStoredIn(newer, library));
        Assert.Equal((new TilePos(5, 5), CreatureState.CentreOf(5), CreatureState.CentreOf(5)), (world.TilePosition(newer.TileIndex), newer.PosX, newer.PosY));
        Assert.Equal((-1, world.TileIndex(new TilePos(4, 4))), (older.StoredRoomAnchorTileIndex, older.TileIndex));
    }

    /// <summary>What lies on the shelf the moved thing went to is met from the old tile, which is no shelf: it too is
    /// sent to a shelf found by a draw (<c>0x004E193C</c> asks the walk's tile, not the thing's).</summary>
    [Fact]
    public void AThingMetAfterAMoveIsJudgedByTheTileTheWalkCameFrom()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4, width: 4);
        ObjectState onShelf = Loose(db, world, 5, 5, Special), moved = Loose(db, world, 4, 4, Special);
        (GameSimulation _, Draws draws) = Run(db, world);

        Build(db, world, 8, 4, width: 1, height: 1);

        RoomInstance library = RoomAt(db, world, 4, 4);
        Assert.True(IsStoredIn(onShelf, library) && IsStoredIn(moved, library));
        Assert.Equal([13, 13, 13, 13], draws.Bounds);   // a search and an admission for each
    }

    /// <summary>A thing already the owner's is passed by though no Library holds it (<c>0x004E1923</c>), and so is one
    /// that is neither a book nor a Special (<c>0x004E1912</c>).</summary>
    [Theory]
    [InlineData(Special, Keeper)]
    [InlineData(HatcheryRules.EggObjectId, PlayerIds.Neutral)]
    public void AThingThatIsTheOwnersOrNoBookIsNotTakenIn(byte type, byte owner)
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState thing = Loose(db, world, 5, 5, type, owner: owner);

        Build(db, world, 4, 4);

        Assert.Equal((-1, owner), (thing.StoredRoomAnchorTileIndex, thing.OwnerPlayerId));
    }

    /// <summary>Two books of a spell: the second finds the spell held again and is destroyed (<c>0x004E1316</c>).</summary>
    [Fact]
    public void TheSecondBookOfASpellIsDestroyedWhenTheLibraryTakesItsBooksInAgain()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        world.SetAvailability(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, Researchable);
        Build(db, world, 4, 4);
        ObjectState first = Loose(db, world, 5, 5), second = Loose(db, world, 5, 5);
        foreach (ObjectState book in new[] { first, second })
        {
            (book.ResearchKind, book.ResearchTypeId) = (ResearchTreeRules.KindSpell, Dk2TerrainFixture.CreateImpSpellId);
        }

        Build(db, world, 7, 4, width: 1, height: 1);

        Assert.Equal(0, first.Health);
        Assert.NotEqual(0, second.Health);   // the newest of the tile is met first
        Assert.Equal(Available, world.Availability(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId));
    }

    [Fact]
    public void ACapturedLibraryGivesItsBooksToTheCaptor()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4, width: 4);
        ObjectState book = Shelved(db, world, 5, 5), special = Shelved(db, world, 6, 5, Special);

        RoomHealthRules.Apply(world, db, RoomAt(db, world, 4, 4), -1_000_000, Rival);

        RoomInstance library = RoomAt(db, world, 4, 4);
        Assert.Equal(Rival, library.OwnerPlayerId);
        Assert.Equal((Rival, Rival), (book.OwnerPlayerId, special.OwnerPlayerId));
        Assert.True(IsStoredIn(book, library) && IsStoredIn(special, library));
        Assert.Equal((Researchable, Available), (world.Availability(Keeper, AvailabilityKind.Door, Door), world.Availability(Rival, AvailabilityKind.Door, Door)));
    }

    /// <summary>The general defeat (<c>0x004DAB09</c>) hands each Library to the neutral player, who takes nothing that is
    /// neutral: the books are let go, and lie there for the next keeper.</summary>
    [Fact]
    public void AFallenKeepersLibraryLetsItsBooksGo()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4);
        ref TileState heart = ref world.Tile(20, 20);
        (heart.TerrainId, heart.OwnerPlayerId) = (Dk2TerrainFixture.DungeonHeartTerrain, Keeper);
        ObjectState book = Shelved(db, world, 5, 5), special = Shelved(db, world, 5, 5, Special);
        (GameSimulation sim, Draws draws) = Run(db, world, new Probe(c => DefeatRules.OnDeathTurn(c, Keeper)));

        sim.Tick();

        Assert.Equal(PlayerIds.Neutral, world.Tile(5, 5).OwnerPlayerId);
        Assert.Equal((PlayerIds.Neutral, PlayerIds.Neutral), (book.OwnerPlayerId, special.OwnerPlayerId));
        Assert.Equal((-1, -1, LibraryBookRules.ReleasedProcess), (book.StoredRoomAnchorTileIndex, special.StoredRoomAnchorTileIndex, book.ProcessState));
        Assert.Equal(Researchable, world.Availability(Keeper, AvailabilityKind.Door, Door));
        Assert.Empty(draws.Bounds);
    }

    [Fact]
    public void TwoLibrariesJoinedKeepTheBooksOfBoth()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4);
        Build(db, world, 8, 4);
        ObjectState west = Shelved(db, world, 5, 5), east = Shelved(db, world, 9, 5, kind: ResearchTreeRules.KindTrap);

        Build(db, world, 7, 4, width: 1, height: 1);

        RoomInstance joined = RoomAt(db, world, 7, 4);
        Assert.Equal(19, joined.TileCount);
        Assert.True(IsStoredIn(west, joined) && IsStoredIn(east, joined));
        Assert.Equal((Available, Available), (world.Availability(Keeper, AvailabilityKind.Door, Door), world.Availability(Keeper, AvailabilityKind.Trap, Trap)));
    }

    /// <summary>The restore slot (<c>0x004EC410</c>) shelves each Library's books again, its readers kicked; an exact copy
    /// leaves all as it was.</summary>
    [Fact]
    public void ALoadedGameShelvesItsBooksAgain()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4);
        ObjectState book = Shelved(db, world, 5, 5), loose = Loose(db, world, 5, 5, Special);
        (book.ProcessAgeTicks, book.TimerTicks) = (30, 5);
        var saved = new GameSimulation(db, world, 7, []);
        saved.Run(5);
        byte[] save = WorldSnapshot.ToBytes(saved);

        WorldState exact = WorldSnapshot.FromBytes(save, db, []).World, loaded = WorldSnapshot.LoadGame(save, db, []).World;

        Assert.Equal((30, -1), (exact.Objects.Single(o => o.Id == book.Id).ProcessAgeTicks, exact.Objects.Single(o => o.Id == loose.Id).StoredRoomAnchorTileIndex));
        ObjectState again = loaded.Objects.Single(o => o.Id == book.Id);
        Assert.Equal((LibraryBookRules.ShelvedProcess, 0, Keeper), (again.ProcessState, again.ProcessAgeTicks, again.OwnerPlayerId));
        Assert.True(IsStoredIn(loaded.Objects.Single(o => o.Id == loose.Id), RoomAt(db, loaded, 4, 4)));
        Assert.Equal(Available, loaded.Availability(Keeper, AvailabilityKind.Door, Door));
        Assert.Equal((5, 5), (loaded.CurrentTick.Value, loaded.Tile(4, 4).RoomKickedTick));
    }

    /// <summary>The newest Library is first, and its search takes the saved stream's first draw: the furniture is made
    /// after it.</summary>
    [Fact]
    public void ALoadsFirstDrawFindsTheNewestLibrarysShelf()
    {
        // Row-major, a 5 x 3 Library's shelves are its slabs 6, 7 and 8: wanted is a first search from 7, the second from elsewhere.
        GameDatabase db = Db();
        ulong seed = 0;
        byte[] save;
        ObjectState north, south;
        int[] draws;
        do
        {
            WorldState world = World(db);
            Build(db, world, 4, 4, width: 5);
            Build(db, world, 4, 14, width: 5);
            Build(db, world, 20, 20, type: RoomTypeId.Hatchery);   // its coop draws when it is made
            (north, south) = (Loose(db, world, 4, 4, Special), Loose(db, world, 4, 14, Special));
            save = WorldSnapshot.ToBytes(new GameSimulation(db, world, ++seed, []));
            SimRandom stream = WorldSnapshot.FromBytes(save, db, []).Rng;
            draws = [stream.NextInt(15), stream.NextInt(15), stream.NextInt(15)];
        }
        while (draws[0] != 7 || draws[2] is 7 or 8);

        WorldState loaded = WorldSnapshot.LoadGame(save, db, []).World;

        Assert.Equal((new TilePos(5, 5), new TilePos(6, 15)),
            (loaded.TilePosition(loaded.Objects.Single(o => o.Id == north.Id).TileIndex), loaded.TilePosition(loaded.Objects.Single(o => o.Id == south.Id).TileIndex)));
    }

    /// <summary>Three things for a shelf of two: the last one met finds none and is left where and whose it was.</summary>
    [Fact]
    public void AThingForWhichThereIsNoShelfIsLeftAlone()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4);
        ObjectState one = Shelved(db, world, 5, 5, Special), two = Shelved(db, world, 5, 5, Special);
        ObjectState third = Loose(db, world, 7, 4, Special);
        third.PosX += 0x100;
        ObjectState[] all = [one, two, third];
        (int, int)[] before = [.. all.Select(o => (o.PosX, o.PosY))];

        Build(db, world, 7, 4, width: 1, height: 1);

        ObjectState left = Assert.Single(all, o => o.StoredRoomAnchorTileIndex < 0);
        Assert.Equal(PlayerIds.Neutral, left.OwnerPlayerId);
        Assert.Equal(before[Array.IndexOf(all, left)], (left.PosX, left.PosY));
        Assert.Equal(2, all.Count(o => o.OwnerPlayerId == Keeper));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABooksProcessDrawsOnceTurnsItAndAsksItsEffectOnTheCountdown(bool shelved)
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4);
        ObjectState book = Shelved(db, world, 5, 5);
        if (!shelved)
        {
            ResearchTreeRules.Unshelved(world, db, Keeper, book);
        }

        (GameSimulation sim, Draws draws) = Run(db, world, new ObjectMovementSystem());
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        draws.Next.Enqueue(2);
        book.Heading = 0x780;
        int interval = 2 * SimulationTiming.OriginalTicksPerGameSecond;
        var asked = new List<int>();
        for (int turn = 1; turn <= 3 + (2 * (interval + 1)); turn++)
        {
            int before = sink.Events.Count(e => e.EffectRequest?.EffectId.Value == BookEffect);
            sim.Tick();
            if (sink.Events.Count(e => e.EffectRequest?.EffectId.Value == BookEffect) > before)
            {
                asked.Add(turn);
            }

            Assert.Equal((0x780 + (turn * 0x80)) & 0x7FF, book.Heading);
        }

        Assert.Equal([interval + 1], draws.Bounds);
        Assert.Equal([3, 3 + interval + 1, 3 + (2 * (interval + 1))], asked);
        ViewEffectRequest first = sink.Events.First(e => e.EffectRequest?.EffectId.Value == BookEffect).EffectRequest!.Value;
        Assert.Equal((book.PosX, book.PosY, Fp32.One, shelved ? Keeper : PlayerIds.Neutral),
            (first.Position.X.Raw, first.Position.Y.Raw, first.Position.Z.Raw, first.Owner.Value));
    }

    private static CreatureState Reader(GameDatabase db, WorldState world, int x, int y)
    {
        CreatureState it = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Keeper, new TilePos(x, y));
        it.CurrentJob = JobType.Research;
        StatePlacement.As(it, CreatureActivity.AtWork);
        StatePlacement.Place(it, ResearchStep.ReadingLongState);
        it.JobTileIndex = world.TileIndex(new TilePos(x, y));
        it.HeldPlace = new RoomPlace(it.JobTileIndex, RoomCapacityRules.Units);
        return it;
    }

    [Theory]
    [InlineData(ResearchTreeRules.KindDoor, 3, 1)]
    [InlineData(ResearchTreeRules.KindTrap, 5, 1)]
    [InlineData(ResearchTreeRules.KindDoor, 6, 2)]
    [InlineData(ResearchTreeRules.KindSpell, 6, 0)]
    public void AFinishedItemButASpellPlaysTheLibrarysEffectOncePerNineTiles(int kind, int width, int rounds)
    {
        GameDatabase db = Db(kind);
        WorldState world = World(db);
        world.SetAvailability(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, Researchable);
        Build(db, world, 4, 4, width);
        CreatureState reader = Reader(db, world, 4, 4);
        reader.Heading = 0x123;
        world.Player(Keeper).ResearchTarget = 1;
        world.Player(Keeper).ResearchPoints = 10;
        (GameSimulation sim, Draws draws) = Run(db, world, new Probe(c => ResearchTreeRules.Advance(c, Keeper, reader)));
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Tick();

        Assert.Single(world.Objects, o => o.ObjectTypeId == ResearchTreeRules.BookObjectTypeId);
        ViewEffectRequest[] asked = [.. sink.Events.Where(e => e.EffectRequest?.EffectId.Value == DeliveryEffect).Select(e => e.EffectRequest!.Value)];
        Assert.Equal(rounds, asked.Length);
        Assert.All(asked, a => Assert.Equal((0x1800, 0x123, Keeper, new TilePos(4, 4)), (a.Height.Raw, a.Heading.Value, a.Owner.Value, a.Tile)));
        // Two counts of the one Library, the pick, a shelf before the grant, one in it, one at the admission; then the rounds.
        int tiles = 3 * width;
        Assert.Equal([tiles, 1, tiles, tiles, tiles, tiles, .. Enumerable.Repeat(tiles, rounds)], draws.Bounds);
    }

    [Fact]
    public void WithoutEffectsNothingIsAskedOrDrawnForThem()
    {
        GameDatabase db = Db(effects: false);
        WorldState world = World(db);
        Build(db, world, 4, 4);
        CreatureState reader = Reader(db, world, 4, 4);
        world.Player(Keeper).ResearchTarget = 1;
        world.Player(Keeper).ResearchPoints = 10;
        (GameSimulation sim, Draws draws) = Run(db, world, new Probe(c => ResearchTreeRules.Advance(c, Keeper, reader)), new ObjectMovementSystem());
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Run(3);

        Assert.Equal([9, 1, 9, 9, 9, 9, (2 * SimulationTiming.OriginalTicksPerGameSecond) + 1], draws.Bounds);
        Assert.DoesNotContain(sink.Events, e => e.EffectRequest is { } asked && asked.EffectId.Value is 0 or BookEffect or DeliveryEffect);
    }

    /// <summary>The choice counts down the keeper's list, the newest room first (<c>0x004C6CFB</c>).</summary>
    [Theory]
    [InlineData(0, 14)]
    [InlineData(1, 4)]
    public void TheDrawnLibraryIsCountedFromTheNewest(int pick, int expectedX)
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Build(db, world, 4, 4);
        Build(db, world, 14, 4);   // the newer one comes later on the map too, so map order would choose the other
        Build(db, world, 20, 4, owner: Rival);
        CreatureState one = Reader(db, world, 4, 4), other = Reader(db, world, 14, 4);
        Assert.NotEqual(one.HeldPlace, other.HeldPlace);
        world.Player(Keeper).ResearchTarget = 1;
        world.Player(Keeper).ResearchPoints = 10;
        (GameSimulation sim, Draws draws) = Run(db, world, new Probe(c => ResearchTreeRules.Advance(c, Keeper)));
        draws.Next.Enqueue(0);
        draws.Next.Enqueue(0);
        draws.Next.Enqueue(pick);

        sim.Tick();

        ObjectState book = world.Objects.Single(o => o.ObjectTypeId == ResearchTreeRules.BookObjectTypeId);
        Assert.Equal(new TilePos(expectedX + 1, 5), world.TilePosition(book.TileIndex));
    }

    /// <summary>The researcher whose points finish the item runs 60 in that same update at Age 0 (<c>0x0047727F</c>): a
    /// running action is left to end, and with none it draws its cheer and is done.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheResearcherThatFinishesTheItemCheersInTheSameUpdate(bool reading)
    {
        GameDatabase db = Db(cheers: true);
        WorldState world = World(db);
        Build(db, world, 4, 4);
        CreatureState reader = Reader(db, world, 4, 4);
        reader.Heading = 0x123;
        reader.ActionUntilTick = reading ? 100 : 0;
        world.Player(Keeper).ResearchTarget = 1;
        world.Player(Keeper).ResearchPoints = 10;
        var sim = new GameSimulation(db, world, 42, [new CreatureJobSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        for (int i = 0; i < 8 && !sink.Events.Any(e => e.Kind == "research_completed"); i++)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "research_completed");
        Assert.Equal(reading ? ResearchStep.CelebratingState : 1, reader.Dk2StateId);
        Assert.Equal(!reading, sink.Events.Any(e => e.Kind == "research_cheer"));
        Assert.NotEqual(0, reader.Heading);
        Assert.Equal(reader.Heading, sink.Events.Single(e => e.EffectRequest?.EffectId.Value == DeliveryEffect).EffectRequest!.Value.Heading.Value);
    }
}
