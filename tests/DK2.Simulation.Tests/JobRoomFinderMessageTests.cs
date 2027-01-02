// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The job-room finders' messages 41 to 44 (<c>0x004F3560</c>, <c>0x004F1A20</c>,
/// <c>0x004F2B80</c>, <c>0x004D75F0</c>, <c>0x004E2500</c>, <c>0x004F6200</c>; ADR-0353).</summary>
public class JobRoomFinderMessageTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte GoblinId = Dk2TerrainFixture.GoblinCreatureId;
    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    /// <summary>Paved ground at (1..12, 1..8) the keeper owns, a treasury tile at (12, 8); rock beyond.</summary>
    private static WorldState World()
    {
        var world = WorldState.FromMap(Db, Dk2TerrainFixture.Map(width: 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 12; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        ref TileState treasury = ref world.Tile(12, 8);
        treasury.TerrainId = Dk2TerrainFixture.TreasuryTerrain;
        treasury.GoldHeld = 100_000;
        return world;
    }

    private static void Available(WorldState world, RoomTypeId room, int value = RoomNeedRules.Available)
    {
        List<AvailabilityState> rows = world.Player(Keeper).Availabilities;
        rows.RemoveAll(a => a.Kind == AvailabilityKind.Room && a.TypeId == (int)room);
        if (value != 1)
        {
            rows.Add(new AvailabilityState(AvailabilityKind.Room, (int)room, value));
        }
    }

    private static void Room(WorldState world, RoomTypeId type, int x0, int y0, int size = 3)
    {
        for (int y = y0; y < y0 + size; y++)
        {
            for (int x = x0; x < x0 + size; x++)
            {
                RoomRules.Place(Db, ref world.Tile(x, y), Db.Room(type), Keeper);
            }
        }
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _act;

        public Probe(Action<SimulationContext> act)
        {
            _act = act;
        }

        public string Name
        {
            get
            {
                return "Probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            _act(context);
        }
    }

    /// <summary>Lets <paramref name="ticks"/> pass, then asks the finder for a goblin at (2, 2).</summary>
    private static PlayerMessage? Seek(WorldState world, RoomTypeId wants, int ticks = 30, byte creatureType = GoblinId)
    {
        Dk2TerrainFixture.HandFurnished(Db, world, 1, []).Run(ticks);
        CreatureState seeker = world.SpawnCreature(Db, creatureType, Keeper, new TilePos(2, 2));
        PlayerMessage? posted = null;
        Dk2TerrainFixture.HandFurnished(Db, world, 1, [new Probe(c =>
            posted = RoomNeedRules.NoJobRoomFor(c, seeker, Db.CreatureById(seeker.CreatureTypeId), wants))]).Tick();
        return posted;
    }

    /// <summary>A furnished 3×3 Training Room at (5..7, 1..3), its two places taken.</summary>
    private static WorldState FullTraining(bool furnished = true)
    {
        WorldState world = World();
        Available(world, RoomTypeId.TrainingRoom);
        Room(world, RoomTypeId.TrainingRoom, 5, 1);
        if (furnished)
        {
            Dk2TerrainFixture.FurnishRooms(Db, world);
        }

        var hooks = new StateHookContext(world, Db);
        for (int i = 0; i < 2 && furnished; i++)
        {
            Assert.True(CreatureStateMachine.TrySetState(hooks, world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(6, 2)),
                JobRules.StateFor(JobType.Train)!.Value));
        }

        return world;
    }

    /// <summary>Two furnished Training Rooms at <paramref name="first"/> and <paramref name="second"/> columns, and where a
    /// content goblin at <paramref name="from"/> goes to train with the first one's place held by <paramref name="occupant"/>.</summary>
    private static int TrainsAtColumn(int first, int second, TilePos from, byte? occupant, int newest = 0)
    {
        return GoesToColumn(JobType.Train, first, second, from, occupant, newest);
    }

    /// <summary>The same for any job with a room of its own; <paramref name="newest"/> names the column of the room built last.</summary>
    private static int GoesToColumn(JobType job, int first, int second, TilePos from, byte? occupant, int newest = 0, bool party = false,
        int top = 4, int size = 3)
    {
        RoomTypeId room = JobRules.RoomFor(job)!.Value;
        var database = new GameDatabase(Db.Terrain.Values, Db.Rooms.Values,
            Db.Creatures.Values.Select(c => c.CreatureId == GoblinId ? c with { HappyJobs = [new CreatureJobPreference(job, 0, 0, 100)] } : c),
            Db.Variables, objects: Db.Objects.Values);
        WorldState world = World();
        Room(world, room, first, top, size);
        Room(world, room, second, top, size);
        Dk2TerrainFixture.FurnishRooms(Db, world);
        if (newest != 0)
        {
            RoomInstance last = RoomIndex.RoomAt(world, Db, world.TileIndex(new TilePos(newest, top)))!;
            foreach (int tile in last.TileIndices)
            {
                world.TileAtIndex(tile).RoomListPosition = new RoomListPosition(1000);
            }
        }

        if (party)
        {
            world.Player(Keeper).CasinoParties = 2;
            world.Tile(first, 4).CasinoParty = world.Tile(second, 4).CasinoParty = 1;
        }

        if (occupant is byte type)
        {
            CreatureState trainee = world.SpawnCreature(Db, type, Keeper, new TilePos(first + 1, top + 1));
            Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, Db), trainee, JobRules.StateFor(job)!.Value));
        }

        CreatureState goblin = world.SpawnCreature(database, GoblinId, Keeper, from);
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new CreatureJobSystem()]);
        for (int i = 0; i < 200 && goblin.CurrentJob != job; i++)
        {
            simulation.Tick();
        }

        Assert.Equal(job, goblin.CurrentJob);
        return RoomIndex.RoomAt(world, Db, goblin.JobTileIndex)!.MinX;
    }

    /// <summary>The finders take the nearest room whose occupants raise no alignment objection (<c>0x0045C640</c>)
    /// and any other only when there is none (<c>0x004F3560</c>).</summary>
    [Fact]
    public void AnEvilCreaturePassesOverTheNearerRoomAGoodOneTrainsIn()
    {
        var from = new TilePos(2, 2);
        Assert.Equal(3, TrainsAtColumn(3, 9, from, occupant: null));
        Assert.Equal(3, TrainsAtColumn(3, 9, from, occupant: GoblinId));
        Assert.Equal(9, TrainsAtColumn(3, 9, from, occupant: Dk2TerrainFixture.KnightCreatureId));
    }

    /// <summary>The distance is to a room's first slab (<c>+0x2D</c>), not to its middle: from (4, 4) the left room's
    /// middle is nearer and the right room's first slab.</summary>
    [Fact]
    public void RoomsAreRankedByTheirFirstSlab()
    {
        Assert.Equal(6, TrainsAtColumn(1, 6, new TilePos(4, 4), occupant: null));
    }

    /// <summary>Equal in company and distance, the room built last wins: DK2 walks its list newest first and asks for strictly nearer.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void ATieGoesToTheNewestRoom(int newest)
    {
        Assert.Equal(newest, TrainsAtColumn(1, 7, new TilePos(4, 4), occupant: null, newest));
    }

    /// <summary>The other finders: the Temple's is the Training Room's, the Guard Room's ranks by the middle
    /// (<c>0x004C6AE0</c>).</summary>
    [Theory]
    [InlineData(JobType.Praying, 9, 6)]
    [InlineData(JobType.Guard, 9, 1)]
    public void EachFinderHasItsOwnRanking(JobType job, int pastAGoodOccupant, int between)
    {
        Assert.Equal(pastAGoodOccupant, GoesToColumn(job, 3, 9, new TilePos(2, 2), Dk2TerrainFixture.KnightCreatureId));
        Assert.Equal(between, GoesToColumn(job, 1, 6, new TilePos(4, 4), occupant: null));
    }

    /// <summary>The Torture Chamber's finder (<c>0x004F2B80</c>) ranks by the first slab and asks nothing about company. It
    /// wants two free places, so the chambers are 5x5; their middles are equally far and the other one is newer.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(Dk2TerrainFixture.KnightCreatureId)]
    public void ATorturerTakesTheNearerFirstSlabWhateverTheCompany(byte? occupant)
    {
        Assert.Equal(7, GoesToColumn(JobType.Torture, 7, 1, new TilePos(6, 2), occupant, newest: 1, top: 3, size: 5));
    }

    /// <summary>While a party is on, the oldest Casino with one is taken, near or far (<c>0x004D75F0</c>: the last of the list).</summary>
    [Theory]
    [InlineData(3, 9)]
    [InlineData(9, 3)]
    public void APartyDrawsToTheOldestCasino(int newest, int oldest)
    {
        Assert.Equal(oldest, GoesToColumn(JobType.Drink, 3, 9, new TilePos(2, 2), occupant: null, newest, party: true));
    }

    [Fact]
    public void NoRoomOfTheTypePosts41OnlyAtAvailabilityThree()
    {
        WorldState world = World();
        Assert.Null(Seek(world, RoomTypeId.TrainingRoom));
        Available(world, RoomTypeId.TrainingRoom);
        Assert.Equal((PlayerMessageKind.RoomNeeded, (int)RoomTypeId.TrainingRoom),
            Seek(world, RoomTypeId.TrainingRoom) is PlayerMessage m ? (m.Kind, m.Data1) : default);
    }

    [Fact]
    public void TheLibraryFinderReadsTheLairsAvailabilityNotTheLibrarys()
    {
        WorldState world = World();
        Available(world, RoomTypeId.Library);
        Assert.Null(Seek(world, RoomTypeId.Library));
        Available(world, RoomTypeId.Lair);
        Available(world, RoomTypeId.Library, 1);
        Assert.Equal((int)RoomTypeId.Library, Seek(world, RoomTypeId.Library)?.Data1);
    }

    [Fact]
    public void AMistressWithNoTortureChamberPosts99AndAnyoneElse41()
    {
        WorldState world = World();
        Available(world, RoomTypeId.TortureChamber);
        PlayerMessage wanted = Seek(world, RoomTypeId.TortureChamber, creatureType: RoomNeedRules.MistressCreatureId)!.Value;
        Assert.Equal((PlayerMessageKind.RoomWanted, (int)RoomTypeId.TortureChamber, (uint)SimulationTiming.TicksFromSeconds(300)),
            (wanted.Kind, wanted.Data1, wanted.Timeout));
        Assert.Equal(PlayerMessageKind.RoomNeeded, Seek(world, RoomTypeId.TortureChamber)?.Kind);
    }

    [Fact]
    public void AReachedFullEquippedRoomPastFourSecondsPosts42()
    {
        WorldState world = FullTraining();
        Assert.Equal((PlayerMessageKind.RoomFull, (int)RoomTypeId.TrainingRoom),
            Seek(world, RoomTypeId.TrainingRoom) is PlayerMessage m ? (m.Kind, m.Data1) : default);
    }

    [Fact]
    public void AFullRoomWithinFourSecondsOfItsLastSizeChangeIsSilent()
    {
        WorldState world = FullTraining();
        Assert.Null(Seek(world, RoomTypeId.TrainingRoom, ticks: 4 * SimulationTiming.TicksPerSecond - 2));
    }

    [Fact]
    public void ATrainingRoomWithNoDummyPosts44NamingTheRoom()
    {
        WorldState world = FullTraining(furnished: false);
        PlayerMessage message = Seek(world, RoomTypeId.TrainingRoom)!.Value;
        RoomInstance room = RoomIndex.RoomAt(world, Db, 2 * world.Width + 6)!;
        Assert.Equal((PlayerMessageKind.RoomUnequipped, (int)RoomTypeId.TrainingRoom, SlabChain.FirstSlab(world, room)),
            (message.Kind, message.Data1, message.Data2));
        Assert.Equal((uint)SimulationTiming.TicksFromSeconds(240), message.Timeout);
    }

    [Theory]
    [InlineData(RoomTypeId.Temple)]
    [InlineData(RoomTypeId.CombatPit)]
    public void ATempleOrCombatPitHoldsOnePerRimTile(RoomTypeId type)
    {
        // Room_ComputeTotalCapacity's arm for types 13 and 16 counts the tiles Room_IsFloorSlot
        // rejects: a 3x3's eight rim tiles, with no +1.
        WorldState world = World();
        Room(world, type, 5, 1);
        Dk2TerrainFixture.FurnishRooms(Db, world);
        RoomInstance room = RoomIndex.RoomAt(world, Db, 2 * world.Width + 6)!;
        Assert.True(AutoFurnitureRules.TryTotalCapacity(world, room, out int capacity));
        Assert.Equal(8, capacity);
    }

    [Fact]
    public void ATemplesA3IsNeverSetSoAFullTemplePosts44()
    {
        WorldState world = World();
        Available(world, RoomTypeId.Temple);
        for (int x = 5; x < 7; x++)
        {
            RoomRules.Place(Db, ref world.Tile(x, 1), Db.Room(RoomTypeId.Temple), Keeper);
        }

        RoomInstance temple = RoomIndex.RoomAt(world, Db, 1 * world.Width + 5)!;
        Assert.False(RoomNeedRules.IsEquipped(world, temple));
        for (int i = 0; i < 2; i++)
        {
            world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(5 + i, 1)).HeldPlace = new RoomPlace(1 * world.Width + 5 + i, RoomCapacityRules.Units);
        }

        Assert.Equal(PlayerMessageKind.RoomUnequipped, Seek(world, RoomTypeId.Temple)?.Kind);
    }

    [Fact]
    public void AFullWorkshopIsReportedOnlyWhileAnOrderIsQueued()
    {
        // A Workshop with no Anvil, Bucket or Bench has no place and +0xA3 clear: 44.
        WorldState world = World();
        Available(world, RoomTypeId.Workshop);
        Room(world, RoomTypeId.Workshop, 5, 1);
        Assert.Null(Seek(world, RoomTypeId.Workshop));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(ManufactureRules.TrapKind, 1, 100, default));
        Assert.Equal(PlayerMessageKind.RoomUnequipped, Seek(world, RoomTypeId.Workshop)?.Kind);
    }

    [Fact]
    public void AFullLibraryWithAShelfPosts42OnlyWithSomethingToResearch()
    {
        WorldState world = World();
        Available(world, RoomTypeId.Lair);
        Room(world, RoomTypeId.Library, 5, 1);
        world.Player(Keeper).ResearchTarget = 0;
        Assert.Null(Seek(world, RoomTypeId.Library));
        world.Player(Keeper).ResearchTarget = 1;
        Assert.Equal(PlayerMessageKind.RoomFull, Seek(world, RoomTypeId.Library)?.Kind);
    }

    [Fact]
    public void ALibraryWithEveryShelfFullPosts45NamingTheRoom()
    {
        WorldState world = World();
        Available(world, RoomTypeId.Lair);
        Room(world, RoomTypeId.Library, 5, 1);
        world.Player(Keeper).ResearchTarget = 1;
        int middle = 2 * world.Width + 6;
        for (int i = 0; i < 2; i++)
        {
            ObjectState book = world.SpawnObject(Db, ResearchTreeRules.BookObjectTypeId, Keeper, middle);
            RoomStoredObjects.Link(book, RoomIndex.RoomAt(world, Db, middle)!);
        }

        PlayerMessage message = Seek(world, RoomTypeId.Library)!.Value;
        RoomInstance room = RoomIndex.RoomAt(world, Db, middle)!;
        Assert.Equal((PlayerMessageKind.RoomStorageFull, (int)RoomTypeId.Library, SlabChain.FirstSlab(world, room), (uint)SimulationTiming.TicksFromSeconds(120)),
            (message.Kind, message.Data1, message.Data2, message.Timeout));
    }

    private static void QueueABuild(WorldState world)
    {
        RoomBuildWaveState?[] slots = Assert.IsType<RoomBuildWaveState?[]>(world.RoomBuildWaves);
        slots[^1] = new RoomBuildWaveState(RoomTypeId.Treasury, new TilePos(1, 1), new TilePos(1, 1), GameTick.Zero, 0);
    }

    private static void QueueASale(WorldState world)
    {
        RoomSellWaveState?[] slots = Assert.IsType<RoomSellWaveState?[]>(world.RoomSellWaves);
        slots[^1] = new RoomSellWaveState(new TilePos(1, 1), new TilePos(1, 1), GameTick.Zero);
    }

    [Fact]
    public void AQueuedSaleWithholdsEveryJobRoomMessage()
    {
        // Each finder asks 0x004C7340 and 0x004C7360 before each of its posts.
        WorldState none = World();
        RoomTypeId[] types = [RoomTypeId.TrainingRoom, RoomTypeId.Temple, RoomTypeId.TortureChamber, RoomTypeId.Casino,
            RoomTypeId.Workshop, RoomTypeId.Library, RoomTypeId.Lair];
        foreach (RoomTypeId type in types)
        {
            Available(none, type);
        }

        QueueASale(none);
        foreach (RoomTypeId type in types[..^1])
        {
            Assert.Null(Seek(none, type));
        }

        Assert.Null(Seek(none, RoomTypeId.TortureChamber, creatureType: RoomNeedRules.MistressCreatureId));
        Assert.Empty(none.Messages.Entries);

        foreach (bool furnished in new[] { true, false })
        {
            WorldState training = FullTraining(furnished);
            QueueASale(training);
            Assert.Null(Seek(training, RoomTypeId.TrainingRoom));
            Assert.Empty(training.Messages.Entries);
        }
    }

    [Theory]
    [InlineData(RoomTypeId.Casino, PlayerMessageKind.RoomFull)]
    [InlineData(RoomTypeId.Library, PlayerMessageKind.RoomFull)]
    [InlineData(RoomTypeId.Workshop, PlayerMessageKind.RoomUnequipped)]
    [InlineData(RoomTypeId.TortureChamber, PlayerMessageKind.RoomUnequipped)]
    public void AQueuedBuildWithholdsWhatARoomThatStandsWouldPost(RoomTypeId type, PlayerMessageKind kind)
    {
        foreach (bool queued in new[] { false, true })
        {
            WorldState world = World();
            Available(world, type);
            Available(world, RoomTypeId.Lair);
            Room(world, type, 5, 1);
            world.Player(Keeper).ResearchTarget = 1;
            ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(ManufactureRules.TrapKind, 1, 100, default));
            if (queued)
            {
                QueueABuild(world);
            }

            Assert.Equal(queued ? null : kind, Seek(world, type)?.Kind);
        }
    }

    [Fact]
    public void AQueuedSaleWithholdsTheFightersPitMessageAfterItsSearchHasDrawn()
    {
        static (int Draws, PlayerMessage? Posted) Ask(bool sale)
        {
            WorldState world = World();
            Available(world, RoomTypeId.CombatPit);
            Room(world, RoomTypeId.CombatPit, 5, 1);
            CreatureState seeker = world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(2, 2));
            new GameSimulation(Db, world, 1, []).Run(30);
            world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(6, 2));
            if (sale)
            {
                QueueASale(world);
            }

            var draws = new Counting();
            PlayerMessage? posted = null;
            new GameSimulation(Db, world, new SimRandom(draws), [new Probe(c =>
                posted = RoomNeedRules.NoFightingPitFor(c, seeker, Db.CreatureById(GoblinId)))]).Tick();
            return (draws.ByBound.Values.Sum(), posted);
        }

        (int draws, PlayerMessage? posted) = Ask(sale: false);
        Assert.Equal(PlayerMessageKind.RoomFull, posted?.Kind);
        Assert.NotEqual(0, draws);
        Assert.Equal((draws, null), Ask(sale: true));
    }

    private sealed class Counting : IRandomAlgorithm
    {
        public readonly Dictionary<int, int> ByBound = [];
        public int NextInt(int exclusiveMax)
        {
            ByBound[exclusiveMax] = ByBound.GetValueOrDefault(exclusiveMax) + 1;
            return 0;
        }
        public void HashInto(ref Hash64 hash) { }
    }

    /// <summary>The Library finder for a goblin at (2, 2), on a counting stream.</summary>
    private static RoomInstance? FindLibrary(WorldState world, Counting draws)
    {
        CreatureState seeker = world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(2, 2));
        RoomInstance? found = null;
        Dk2TerrainFixture.HandFurnished(Db, world, new SimRandom(draws), [new Probe(c =>
            found = RoomNeedRules.FindLibrary(c, seeker, Db.CreatureById(GoblinId), out _))]).Tick();
        return found;
    }

    [Fact]
    public void TheLibraryFinderChecksTheShelfAgainForCapacityInEachReachableLibrary()
    {
        WorldState world = World();
        Room(world, RoomTypeId.Library, 5, 1);
        Room(world, RoomTypeId.Library, 5, 5);
        Dk2TerrainFixture.FurnishRooms(Db, world);
        var draws = new Counting();

        Assert.NotNull(FindLibrary(world, draws));
        Assert.Equal(4, draws.ByBound.GetValueOrDefault(9));
    }

    [Fact]
    public void TheNearestLibraryByItsFirstSlabWinsUnlessAHolderIsOfTheOtherAlignment()
    {
        // From (2, 2): the first slab (5, 1) is nearer than (5, 5).
        WorldState world = World();
        Room(world, RoomTypeId.Library, 5, 1);
        Room(world, RoomTypeId.Library, 5, 5);
        Dk2TerrainFixture.FurnishRooms(Db, world);
        Assert.True(FindLibrary(world, new Counting())!.Contains((1 * world.Width) + 5));

        CreatureState knight = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, Keeper, new TilePos(6, 2));
        knight.HeldPlace = new RoomPlace((2 * world.Width) + 6, RoomCapacityRules.Units);
        Assert.True(FindLibrary(world, new Counting())!.Contains((5 * world.Width) + 5));

        // Objected to in both: the nearest again.
        CreatureState other = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, Keeper, new TilePos(6, 6));
        other.HeldPlace = new RoomPlace((6 * world.Width) + 6, RoomCapacityRules.Units);
        Assert.True(FindLibrary(world, new Counting())!.Contains((1 * world.Width) + 5));
    }

    [Fact]
    public void WhileAJackpotPartyIsOnACasinoWithoutOneIsNotReported()
    {
        WorldState world = World();
        Available(world, RoomTypeId.Casino);
        Room(world, RoomTypeId.Casino, 5, 1);
        Assert.Equal(PlayerMessageKind.RoomFull, Seek(world, RoomTypeId.Casino)?.Kind);
        world.Player(Keeper).CasinoParties = 1;
        Assert.Null(Seek(world, RoomTypeId.Casino));
    }

    [Fact]
    public void TheSpectatorsPitSearchNeverAsksForAPit()
    {
        WorldState world = World();
        Available(world, RoomTypeId.CombatPit);
        CreatureState seeker = world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(2, 2));
        PlayerMessage? posted = null;
        new GameSimulation(Db, world, 1, [new Probe(c =>
            posted = RoomNeedRules.NoSpectatorPitFor(c, seeker, Db.CreatureById(GoblinId)))]).Tick();
        Assert.Null(posted);
    }

    [Fact]
    public void TheFightersPitSearchAsksForAPitAndReportsOneWithNoInterior()
    {
        WorldState world = World();
        Available(world, RoomTypeId.CombatPit);
        CreatureState seeker = world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(2, 2));
        PlayerMessage? Ask()
        {
            PlayerMessage? posted = null;
            new GameSimulation(Db, world, 1, [new Probe(c =>
                posted = RoomNeedRules.NoFightingPitFor(c, seeker, Db.CreatureById(GoblinId)))]).Tick();
            return posted;
        }

        Assert.Equal(PlayerMessageKind.RoomNeeded, Ask()?.Kind);
        for (int x = 5; x < 7; x++)
        {
            RoomRules.Place(Db, ref world.Tile(x, 1), Db.Room(RoomTypeId.CombatPit), Keeper);
        }

        new GameSimulation(Db, world, 1, []).Run(30);
        Assert.Equal(PlayerMessageKind.RoomFull, Ask()?.Kind);
    }

    [Fact]
    public void AFightersPitWhoseFloorSlotsAreAllStoodOnFailsTheDropTestAndPosts42()
    {
        // 0x004D8430 passes while fewer creatures stand on the floor slots than there are slots: a
        // 3x3 has one, so one creature on it fails the pit; the pit has an interior, +0xA3, so 42.
        WorldState world = World();
        Available(world, RoomTypeId.CombatPit);
        Room(world, RoomTypeId.CombatPit, 5, 1);
        CreatureState seeker = world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(2, 2));
        new GameSimulation(Db, world, 1, []).Run(30);
        PlayerMessage? Ask()
        {
            PlayerMessage? posted = null;
            new GameSimulation(Db, world, 1, [new Probe(c =>
                posted = RoomNeedRules.NoFightingPitFor(c, seeker, Db.CreatureById(GoblinId)))]).Tick();
            return posted;
        }

        Assert.Null(Ask());
        world.SpawnCreature(Db, GoblinId, Keeper, new TilePos(6, 2));
        Assert.Equal(PlayerMessageKind.RoomFull, Ask()?.Kind);
    }

    /// <summary>0x004D6ED0 sets +0xA3 when a lever spot exists; ours takes that as any interior tile.</summary>
    [Fact]
    public void ACasinoCountsAsEquippedWithAnInteriorTile_InferredFromItsLeverSpot()
    {
        WorldState world = World();
        Room(world, RoomTypeId.Casino, 5, 1);
        Assert.True(RoomNeedRules.IsEquipped(world, RoomIndex.RoomAt(world, Db, 2 * world.Width + 6)!));

        WorldState strip = World();
        for (int x = 5; x < 8; x++)
        {
            RoomRules.Place(Db, ref strip.Tile(x, 1), Db.Room(RoomTypeId.Casino), Keeper);
        }

        Assert.False(RoomNeedRules.IsEquipped(strip, RoomIndex.RoomAt(strip, Db, 1 * strip.Width + 6)!));
    }

    [Fact]
    public void ARoomWithAPlaceBehindRockPosts43AndOneWithAReachablePlacePostsNothing()
    {
        WorldState world = World();
        Available(world, RoomTypeId.TrainingRoom);
        Room(world, RoomTypeId.TrainingRoom, 16, 1);
        Dk2TerrainFixture.FurnishRooms(Db, world);
        Assert.Equal(PlayerMessageKind.RoomUnreachable, Seek(world, RoomTypeId.TrainingRoom)?.Kind);

        WorldState open = World();
        Available(open, RoomTypeId.TrainingRoom);
        Room(open, RoomTypeId.TrainingRoom, 5, 1);
        Dk2TerrainFixture.FurnishRooms(Db, open);
        Assert.Null(Seek(open, RoomTypeId.TrainingRoom));
    }

    [Fact]
    public void AnExistingWorkshopRaisesNothingBeyond41HereForItsUnreadByte()
    {
        WorldState world = World();
        Available(world, RoomTypeId.Workshop);
        Room(world, RoomTypeId.Workshop, 16, 1);
        Assert.Null(Seek(world, RoomTypeId.Workshop));
    }
}
