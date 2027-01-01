// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Trap and door crates (ADR-0214): the Workshop that holds them, the keeper's blueprint
/// list, and the imp that carries a crate to a blueprint and builds it (task kinds 9 and 10,
/// states 34 to 37).</summary>
public class CrateTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte ImpId = Dk2TerrainFixture.ImpCreatureId;
    private const byte MakerId = 61;
    private const byte DoorCrate = Dk2TerrainFixture.WoodenDoorCrateObjectId;
    private const byte TrapCrate = Dk2TerrainFixture.AlarmCrateObjectId;
    private const int Second = SimulationTiming.TicksPerSecond;

    // The fixture's claimed 3x3 at (1..3, 1..3) is the Workshop; a corridor runs east along y = 2.
    private static readonly TilePos DoorAt = new TilePos(9, 2);
    private static readonly TilePos ImpAt = new TilePos(6, 2);

    /// <summary>A maker at 40 a second whose content table is Manufacture alone, as the shipped
    /// Troll's is.</summary>
    private static GameDatabase Db()
    {
        return Dk2TerrainFixture.Database(
        Dk2TerrainFixture.Goblin() with
        {
            CreatureId = MakerId,
            Name = "Maker",
            ManufacturePerSecond = 40,
            HappyJobs = [new CreatureJobPreference(JobType.Manufacture, 0, 0, 100)],
        });
    }

    private static WorldState World(GameDatabase db)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, (byte)1, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 3; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Workshop), Keeper);
            }
        }

        for (int x = 4; x <= 12; x++)
        {
            world.Tile(x, 2).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(x, 2).OwnerPlayerId = Keeper;
        }

        Dk2TerrainFixture.FurnishRooms(db, world);
        return world;
    }

    private static DoorThing Door(TilePos at, byte flags = 0x02)
    {
        return new DoorThing(new byte[20])
        {
            X = at.X,
            Y = at.Y,
            DoorId = 1,
            PlayerId = Keeper,
            Flags = flags,
            Unknown_0011 = new byte[3],
        };
    }

    private static TrapThing Trap(TilePos at, byte shots = 0)
    {
        return new TrapThing(new byte[16])
        {
            X = at.X,
            Y = at.Y,
            TrapId = 7,
            PlayerId = Keeper,
            NumberOfShots = shots,
        };
    }

    private static List<int> Listed(GameDatabase db, WorldState world)
    {
        var crates = new List<ObjectState>();
        CrateRules.CratesIn(world, db, Workshop(db, world), crates);
        return [.. crates.Select(c => c.Id)];
    }

    private static ObjectState Store(GameDatabase db, WorldState world, byte crate = DoorCrate)
    {
        ObjectState thing = world.SpawnObject(db, crate, PlayerIds.Neutral, world.Width + 1);
        Assert.True(CrateRules.List(new StateHookContext(world, db), Workshop(db, world), thing));
        return thing;
    }

    [Fact]
    public void ACrateThatComesBackGoesToTheHeadOfTheList()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState first = Store(db, world), second = Store(db, world);
        Assert.Equal([second.Id, first.Id], Listed(db, world));

        CrateRules.Unlist(world, db, Workshop(db, world), first);
        Assert.True(CrateRules.List(new StateHookContext(world, db), Workshop(db, world), first));

        Assert.Equal([first.Id, second.Id], Listed(db, world));
        Assert.Same(first, CrateRules.CrateIn(world, db, Workshop(db, world), CrateRules.DoorKind, DoorCrate));
    }

    [Fact]
    public void AWorkshopThatGrowsAdoptsItsCratesAfresh()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState loose = world.SpawnObject(db, TrapCrate, PlayerIds.Neutral, (2 * world.Width) + 4);
        ObjectState first = Store(db, world), second = Store(db, world);

        BuildWorkshopTile(db, world, new TilePos(4, 2));

        // The release leaves the second crate on the first tile, then moves the first one up to it; both were
        // there already, so the tile still has the second on top, and it is adopted before the first.
        Assert.Equal([loose.Id, first.Id, second.Id], Listed(db, world));
        Assert.Equal(Keeper, loose.OwnerPlayerId);
    }

    [Fact]
    public void ACrateOnASoldTileIsTheNeutralPlayersAndTheRestStayListed()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState kept = Store(db, world), sold = Store(db, world);
        (sold.TileIndex, sold.PosX, sold.PosY) = ((3 * world.Width) + 3, CreatureState.CentreOf(3), CreatureState.CentreOf(3));

        ref TileState tile = ref world.Tile(3, 3);
        byte terrain = tile.TerrainId;
        RoomRules.Unmake(world, db, ref tile);
        SlabChain.Changed(world, db, (3 * world.Width) + 3, terrain, Keeper);

        Assert.Equal([kept.Id], Listed(db, world));
        Assert.Equal(PlayerIds.Neutral, sold.OwnerPlayerId);
    }

    [Fact]
    public void ACapturedWorkshopsCratesAreTheNewKeepers()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState crate = Store(db, world);

        RoomHealthRules.Apply(world, db, Workshop(db, world), int.MinValue / 2, PlayerIds.Good);

        Assert.Equal(PlayerIds.Good, crate.OwnerPlayerId);
        Assert.Equal([crate.Id], Listed(db, world));
    }

    private static void BuildWorkshopTile(GameDatabase db, WorldState world, TilePos at)
    {
        ref TileState tile = ref world.Tile(at);
        byte terrain = tile.TerrainId;
        PlayerId owner = tile.OwnerPlayerId;
        RoomRules.Place(db, ref tile, db.Room(RoomTypeId.Workshop), Keeper);
        SlabChain.Changed(world, db, world.TileIndex(at), terrain, owner);
    }

    private static RoomInstance Workshop(GameDatabase db, WorldState world)
    {
        return RoomIndex.RoomAt(world, db, world.Width + 1)!;
    }

    private static ObjectState Crate(GameDatabase db, WorldState world, byte type, TilePos at, byte owner = Keeper)
    {
        return world.SpawnObject(db, type, owner, (at.Y * world.Width) + at.X);
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world, ListEventSink sink, params ISimulationSystem[] extra)
    {
        return Observed(new GameSimulation(db, world, seed: 42,
        [
            new HandSystem(), new CreatureMovementSystem(), new ImpTaskSystem(), new CreatureJobSystem(), .. extra,
        ]), sink);
    }

    private static GameSimulation Observed(GameSimulation sim, ListEventSink sink)
    {
        sim.ObserveWith(sink);
        return sim;
    }

    private static CreatureState Maker(GameDatabase db, WorldState world, TilePos at)
    {
        CreatureState it = world.SpawnCreature(db, MakerId, Keeper, at);
        it.CurrentJob = JobType.Manufacture;
        StatePlacement.As(it, CreatureActivity.AtWork);
        StatePlacement.Place(it, JobRules.StateFor(JobType.Manufacture)!.Value);
        it.JobTileIndex = (at.Y * world.Width) + at.X;
        world.Player(Keeper).ManufacturingCreatures++; // placed, so no enter hook counted it
        return it;
    }

    // ---- kinds and the blueprint list -------------------------------------------

    [Fact]
    public void KindZeroIsADoorAndKindOneATrap_OnAnOrderAndOnACrate()
    {
        // 0x00506BA0: the door definition for kind 0, the trap definition for 1.
        GameDatabase db = Db();
        Assert.Equal(DoorCrate, ManufactureRules.CrateObjectId(db, new ManufactureOrder(0, 1, 1000, default)));
        Assert.Equal(TrapCrate, ManufactureRules.CrateObjectId(db, new ManufactureOrder(1, 7, 1000, default)));
        Assert.Equal((byte)0, CrateRules.KindOf(db, DoorCrate));
        Assert.Equal((byte)1, CrateRules.KindOf(db, TrapCrate));
        Assert.Equal((byte)0, CrateRules.DoorKind);
        Assert.Equal((byte)1, ManufactureRules.TrapKind);
    }

    [Fact]
    public void ADoorBlueprintInTheLevelJoinsTheList_AndATrapBlueprintIsNeitherListedNorOrdered()
    {
        // The door loader 0x00520F40 pushes both; the trap loader pushes neither.
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt), Trap(new TilePos(11, 2))]);

        Assert.Equal([new BlueprintRef(CrateRules.DoorKind, world.Doors[0].Id)], world.Player(Keeper).Blueprints);
        ManufactureOrder order = Assert.Single(world.Player(Keeper).ManufactureQueue);
        Assert.Equal(CrateRules.DoorKind, order.Kind);
        Assert.True(Assert.Single(world.Traps).UnderConstruction);
    }

    // ---- the crate maker ----------------------------------------------------------

    [Fact]
    public void AMadeCrateIsTheWorkshops_AndEveryoneWorkingThereIsSentThrough68ToIdle()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState maker = Maker(db, world, new TilePos(2, 2));
        CreatureState other = Maker(db, world, new TilePos(3, 3));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, default));
        world.Player(Keeper).ManufacturePoints = 995;
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(Second);

        ObjectState crate = Assert.Single(world.Objects, o => o.ObjectTypeId == DoorCrate);
        Assert.Equal(Keeper, crate.OwnerPlayerId);
        Assert.True(CrateRules.IsListedIn(world, db, Workshop(db, world), crate));
        Assert.Equal(2, sink.Events.Count(e => e.Kind == "crate_celebrated"));
        Assert.Equal(1, world.Player(Keeper).ItemsManufactured);
        PlayerMessage told = Assert.Single(world.Messages.Entries, m => m.Kind == PlayerMessageKind.ItemManufactured);   // 0x004F540E
        Assert.Equal((Keeper, (int)DoorCrate, crate.Id), (told.PlayerId.Value, told.Data1, told.Data2));
    }

    /// <summary>Two staffed Workshops and one order: the crate is made in the one whose position is nearest the ordered
    /// door, whoever the maker is (<c>0x004C3BAC</c>-<c>0x004C3C1B</c>, Q1497). The big one's position is (2,2), the small one's (9,9).</summary>
    [Theory]
    [InlineData(1, 5, false)]
    [InlineData(8, 2, false)]
    [InlineData(9, 3, true)]
    [InlineData(11, 9, true)]
    public void TheCrateIsMadeInTheStaffedWorkshopNearestTheOrderedDoor(int x, int y, bool small)
    {
        foreach (bool smallMakes in new[] { false, true })
        {
            GameDatabase db = Db();
            WorldState world = TwoWorkshops(db);
            CreatureState big = Maker(db, world, new TilePos(2, 2)), little = Maker(db, world, new TilePos(9, 9));
            ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, new TilePos(x, y)));
            world.Player(Keeper).ManufacturePoints = 995;

            ObjectState crate = Assert.IsType<ObjectState>(
                ManufactureRules.Credit(new StateHookContext(world, db), smallMakes ? little : big, 10));

            Assert.Equal(small ? 9 : 1, crate.TileIndex % world.Width);
        }
    }

    /// <summary>From (5,6) the big Workshop's position (2,2) is 25 away and the small one at (10,9) 34; the big one's first tile (1,1) is 41.</summary>
    [Fact]
    public void TheDistanceIsToTheRoomsPosition_NotItsFirstTile()
    {
        GameDatabase db = Db();
        WorldState world = TwoWorkshops(db, smallX: 10);
        CreatureState maker = Maker(db, world, new TilePos(2, 2));
        Maker(db, world, new TilePos(10, 9));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, new TilePos(5, 6)));
        world.Player(Keeper).ManufacturePoints = 995;

        ObjectState crate = Assert.IsType<ObjectState>(ManufactureRules.Credit(new StateHookContext(world, db), maker, 10));

        Assert.Equal(1, crate.TileIndex % world.Width);
    }

    /// <summary>The compare is strict (<c>0x004C3C1B</c>), so of two as near the first in the keeper's room list stands.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WorkshopsAsFarFromTheDoorAsEachOther_TheFirstInTheRoomListGetsTheCrate(bool smallNewest)
    {
        GameDatabase db = Db();
        WorldState world = TwoWorkshops(db);
        world.Tile(1, 1).RoomListPosition = new RoomListPosition(smallNewest ? 1 : 2);
        world.Tile(9, 9).RoomListPosition = new RoomListPosition(smallNewest ? 2 : 1);
        CreatureState maker = Maker(db, world, new TilePos(2, 2));
        Maker(db, world, new TilePos(9, 9));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, new TilePos(9, 2)));
        world.Player(Keeper).ManufacturePoints = 995;

        ObjectState crate = Assert.IsType<ObjectState>(ManufactureRules.Credit(new StateHookContext(world, db), maker, 10));

        Assert.Equal(smallNewest ? 9 : 1, crate.TileIndex % world.Width);
    }

    [Fact]
    public void AnOrdersTileSurvivesASave_AndIsHashed()
    {
        GameDatabase db = Db();
        ulong Hash(TilePos at, out ManufactureOrder loaded)
        {
            WorldState world = World(db);
            ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, at));
            GameSimulation sim = Simulation(db, world, new ListEventSink());
            loaded = Assert.Single(WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db, []).World.Player(Keeper).ManufactureQueue);
            return sim.StateHash();
        }

        ulong first = Hash(new TilePos(11, 2), out ManufactureOrder order);
        Assert.Equal(new TilePos(11, 2), order.At);
        Assert.NotEqual(first, Hash(new TilePos(10, 2), out _));
        Assert.NotEqual(first, Hash(new TilePos(11, 3), out _));
    }

    /// <summary>The 3x3 Workshop at (1..3, 1..3) and a one-tile one on row 9.</summary>
    private static WorldState TwoWorkshops(GameDatabase db, int smallX = 9)
    {
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(smallX, 9), db.Room(RoomTypeId.Workshop), Keeper);
        Dk2TerrainFixture.FurnishRooms(db, world);
        return world;
    }

    /// <summary>State 68 (<c>0x00470B20</c>) draws the celebration's play count, <c>random(2)</c>, for a
    /// creature whose art record 8 resolves present (ADR-0671), and nothing otherwise: two workers whose
    /// slot 8 is present make the two runs part by one draw per celebration. The maker's own run comes
    /// the turn of the crate with its action 32 still running, so it waits and draws a turn later.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACelebratingWorkerDrawsItsPlayCountOnlyWithArtSlotEight(bool actionRunning)
    {
        (GameSimulation Sim, ListEventSink Sink) Run(bool slotEight)
        {
            CreatureDef maker = Dk2TerrainFixture.Goblin() with
            {
                CreatureId = MakerId, Name = "Maker", ManufacturePerSecond = 40,
                HappyJobs = [new CreatureJobPreference(JobType.Manufacture, 0, 0, 100)],
            };
            if (slotEight)
            {
                var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
                slots[8] = new CreatureAnimationTiming { ResourceType = 1, Flags = CreatureAnimationFlags.Present };
                maker = maker with { ArtSlots = slots };
            }
            GameDatabase db = Dk2TerrainFixture.Database(maker);
            WorldState world = World(db);
            CreatureState a = Maker(db, world, new TilePos(2, 2));
            CreatureState b = Maker(db, world, new TilePos(3, 3));
            // Action 32 still playing, as it is mid-work (state 64's random(7) + 6 plays).
            if (actionRunning)
            {
                a.ActionUntilTick = b.ActionUntilTick = 1000;
            }

            ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, default));
            world.Player(Keeper).ManufacturePoints = 995;
            var sink = new ListEventSink();
            var sim = new GameSimulation(db, world, new SimRandom(new Dk2Lcg(42)),
                [new HandSystem(), new CreatureMovementSystem(), new ImpTaskSystem(), new CreatureJobSystem()]);
            sim.ObserveWith(sink);
            return (sim, sink);
        }

        (GameSimulation? with, ListEventSink? withSink) = Run(slotEight: true);
        (GameSimulation? without, ListEventSink? withoutSink) = Run(slotEight: false);
        var celebratedAt = new List<long>();
        for (int tick = 0; tick < Second; tick++)
        {
            with.Tick();
            without.Tick();
            // Each celebration in the flagged run is one draw more; a maker whose action still runs
            // celebrates a turn after the crate, where the flagless run's does at once.
            int celebrated = withSink.Events.Count(e => e.Kind == "crate_celebrated");
            while (celebratedAt.Count < celebrated)
            {
                celebratedAt.Add(tick);
            }

            var expected = new Dk2Lcg(((Dk2Lcg)without.Rng.Algorithm).Seed);
            for (int i = 0; i < celebrated; i++)
            {
                expected.NextInt(2);
            }

            Assert.Equal(expected.Seed, ((Dk2Lcg)with.Rng.Algorithm).Seed);
            if (celebrated < 2)
            {
                continue;
            }

            Assert.Equal(2, withoutSink.Events.Count(e => e.Kind == "crate_celebrated"));
            // The crate is made on the first turn; the flagless run's two celebrate at once.
            Assert.Equal(actionRunning ? 1 : 0, celebratedAt.Max());
            return;
        }
        Assert.Fail("no crate in a second");
    }

    [Fact]
    public void TwoMakersWorkOneQueue_OneCrateAtATime_InHalfTheTime()
    {
        // CONFIRMED (owner, 2026-09-25): one queue for the keeper; more workers make the same
        // crate sooner, not a crate each. 1000 points at 40 a second each: 12.5 s for two.
        GameDatabase db = Db();
        WorldState world = World(db);
        Maker(db, world, new TilePos(1, 1));
        Maker(db, world, new TilePos(3, 3));
        List<ManufactureOrder> queue = world.Player(Keeper).ManufactureQueue;
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, default));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, default));
        GameSimulation sim = Simulation(db, world, new ListEventSink());

        sim.Run(Second * 12);
        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == DoorCrate);
        sim.Run(Second * 2);
        Assert.Single(world.Objects, o => o.ObjectTypeId == DoorCrate);
        Assert.Single(queue);
    }

    [Fact]
    public void AMakerWhoseTableIsManufactureAloneGoesStraightBackToWorkAfterACrate()
    {
        // CONFIRMED (owner, 2026-09-25, Q432): they carry on working. 68 ends in idle, and idle's
        // chooser takes Manufacture again for a creature whose content table holds nothing else.
        GameDatabase db = Db();
        WorldState world = World(db);
        var at = new TilePos(2, 2);
        CreatureState maker = Maker(db, world, at);
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, default));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, default));
        world.Player(Keeper).ManufacturePoints = 995;
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(Second);

        Assert.Contains(sink.Events, e => e.Kind == "crate_celebrated");
        Assert.True(maker.CurrentJob == JobType.Manufacture,
            string.Join(" | ", sink.Events.Select(e => $"{e.Tick} {e.Kind} {e.Detail}")));
        Assert.Equal(CreatureStateCategory.Manufacture, CreatureStateMachine.UpdatingCategory(maker));
        Assert.Equal(at, maker.Tile);
    }

    [Fact]
    public void TheNextCrateIsPaidAtSlotZerosCostNotTheHeadsOwn_Q618()
    {
        // 0x00506B50 compares the points with the cost word at ring slot 0, and the pop 0x00506970
        // only moves the head: after the 1000-point order is paid, the 500-point one waits for
        // 1000 too. Level 4's captures make every 1500-point Sentry crate at 3000, the first order's.
        GameDatabase db = Db();
        WorldState world = World(db);
        Maker(db, world, new TilePos(2, 2));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 1000, default));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 500, default));
        Assert.Equal(1000, world.Player(Keeper).ManufactureSlotZeroCost);
        Assert.Equal(2, world.Player(Keeper).ManufactureRingTail);
        world.Player(Keeper).ManufacturePoints = 995;
        GameSimulation sim = Simulation(db, world, new ListEventSink());

        sim.Run(Second);
        Assert.Equal(500, Assert.Single(world.Player(Keeper).ManufactureQueue).Cost);

        // Past the head's 500 and still being credited, short of slot 0's 1000: no crate.
        world.Player(Keeper).ManufacturePoints = 600;
        sim.Run(Second * 5);
        Assert.InRange(world.Player(Keeper).ManufacturePoints, 601, 999);
        Assert.Single(world.Player(Keeper).ManufactureQueue);
        Assert.Equal(1, world.Player(Keeper).ItemsManufactured);

        sim.Run(Second * 10);
        Assert.Empty(world.Player(Keeper).ManufactureQueue);
        Assert.Equal(2, world.Player(Keeper).ItemsManufactured);
    }

    [Fact]
    public void AWorkshopWhoseCratesFillItsTilesTakesNoOtherCrate_AndRefusesAWorker()
    {
        // 0x004F6140: crates / 3 must stay below the tiles less the furniture; 27 crates fill 9.
        GameDatabase db = Db();
        WorldState world = World(db);
        RoomInstance workshop = Workshop(db, world);
        foreach (int tile in workshop.TileIndices)
        {
            for (int k = 0; k < 3; k++)
            {
                world.SpawnObject(db, DoorCrate, Keeper, tile);
            }
        }

        Assert.False(CrateRules.WorkshopHasRoom(world, db, workshop));
        Assert.False(RoomCapacityRules.HasRoom(world, db, workshop));

        ObjectState made = world.SpawnObject(db, DoorCrate, PlayerIds.Neutral, workshop.TileIndices[0]);
        Assert.False(CrateRules.List(new StateHookContext(world, db), workshop, made));
        Assert.Equal(PlayerIds.Neutral, made.OwnerPlayerId);
    }

    [Fact]
    public void CratesAreSetDownThreeToATile_NewestFirst_OffTheFurnitureSlots()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        RoomInstance workshop = Workshop(db, world);
        var crates = new List<ObjectState>();
        for (int i = 0; i < 4; i++)
        {
            ObjectState crate = world.SpawnObject(db, DoorCrate, PlayerIds.Neutral, workshop.TileIndices[0]);
            Assert.True(CrateRules.List(new StateHookContext(world, db), workshop, crate));
            crates.Add(crate);
        }

        var tiles = new List<int>();
        CrateRules.CrateTiles(world, db, workshop, tiles);
        var slots = new HashSet<int>();
        AutoFurnitureRules.FurnitureSlots(world, db, workshop, slots);
        Assert.DoesNotContain(tiles, slots.Contains);
        Assert.Contains(world.Width * 2 + 2, slots);  // the centre, the only interior tile
        Assert.Equal(tiles[0], crates[3].TileIndex);
        Assert.Equal(tiles[0], crates[1].TileIndex);
        Assert.Equal(tiles[1], crates[0].TileIndex);

        // 0x004F5040 sets each crate at the centre of its tile, so a point left by the imp that set it down is gone.
        Assert.All(crates, c =>
        {
            Assert.Equal(CreatureState.CentreOf(c.TileIndex % world.Width), c.PosX);
            Assert.Equal(CreatureState.CentreOf(c.TileIndex / world.Width), c.PosY);
        });

        // Enough crates to pass the slots in index order: none is set down on one.
        for (int i = 0; i < 11; i++)
        {
            Assert.True(CrateRules.List(new StateHookContext(world, db), workshop, world.SpawnObject(db, DoorCrate, PlayerIds.Neutral, workshop.TileIndices[0])));
        }

        Assert.All(world.Objects.Where(o => o.ObjectTypeId == DoorCrate), o => Assert.DoesNotContain(o.TileIndex, slots));
    }

    // ---- the imp ------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(500)] // kinds 9 and 10 ask nothing about gold either (0x0046BD70; Q1409)
    public void AnImpTakesTheWorkshopsCrateToTheListedDoor_AndBuildsIt(int gold)
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(2, 2));
        Assert.True(CrateRules.List(new StateHookContext(world, db), Workshop(db, world), crate));
        world.SpawnCreature(db, ImpId, Keeper, ImpAt).GoldHeld = gold;
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(Second * 20);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=blueprint_list"));
        Assert.Contains(sink.Events, e => e.Kind == "door_built");
        Assert.False(world.Doors[0].UnderConstruction);
        Assert.DoesNotContain(world.Objects, o => o.Id == crate.Id);
        Assert.Empty(world.Player(Keeper).Blueprints);
    }

    [Fact]
    public void TheCrateTakenOutOfTheWorkshopIsTheNeutralPlayersWhileCarried()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(2, 2));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), crate);
        world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        while (!sink.Events.Any(e => e.Kind == "crate_picked_up") && sim.CurrentTick.Value < Second * 20)
        {
            sim.Tick();
        }

        Assert.True(crate.CarriedByCreatureId >= 0);
        Assert.Equal(PlayerIds.Neutral, crate.OwnerPlayerId);
    }

    [Fact]
    public void OneImpTakesABlueprint_TheOtherLeavesIt()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), Crate(db, world, DoorCrate, new TilePos(2, 2)));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), Crate(db, world, DoorCrate, new TilePos(2, 2)));
        world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        world.SpawnCreature(db, ImpId, Keeper, new TilePos(7, 2));
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(Second * 3);

        Assert.Single(sink.Events, e => e.Kind == "crate_claimed");
    }

    /// <summary>States 51 and 52 release nothing (<c>0x0046482C</c>): a blueprint stays its Imp's while that one teleports
    /// to the crate.</summary>
    [Theory]
    [InlineData(ImpStates.TeleportingOut, true)]
    [InlineData(ImpStates.TeleportingIn, true)]
    [InlineData(ImpStates.TeleportingOut, false)]
    public void ABlueprintStaysItsImpsWhileItTeleports(int state, bool fetching)
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), Crate(db, world, DoorCrate, new TilePos(2, 2)));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), Crate(db, world, DoorCrate, new TilePos(2, 2)));
        CreatureState first = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        while (!sink.Events.Any(e => e.Kind == "crate_claimed") && sim.CurrentTick.Value < Second * 5)
        {
            sim.Tick();
        }

        int fetch = CreatureStateTable.Get(first.Dk2StateId).IsUtility ? first.UtilityNewState : first.Dk2StateId;
        StatePlacement.Place(first, state);
        first.UtilityNewState = fetching ? fetch : ImpStates.TaskSelection;
        first.TeleportAction = state == ImpStates.TeleportingOut ? ImpTeleportAction.Departure : ImpTeleportAction.Arrival;
        first.TeleportActionUntilTick = long.MaxValue;
        world.SpawnCreature(db, ImpId, Keeper, new TilePos(7, 2));
        sim.Run(Second);

        Assert.Equal(fetching ? 1 : 2, sink.Events.Count(e => e.Kind == "crate_claimed"));
    }

    [Fact]
    public void AListedBlueprintThatIsAlreadyBuiltLeavesTheList()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        world.Doors[0].UnderConstruction = false;
        world.SpawnCreature(db, ImpId, Keeper, ImpAt);

        Simulation(db, world, new ListEventSink()).Run(Second * 2);

        Assert.Empty(world.Player(Keeper).Blueprints);
    }

    [Fact]
    public void ALooseTrapCrateGoesStraightToATrapBlueprint_ThoughNoListNamesIt()
    {
        // Kind 8's crate branch 0x00468910 walks the keeper's traps, not the blueprint list.
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Trap(new TilePos(11, 2))]);
        ObjectState crate = Crate(db, world, TrapCrate, new TilePos(5, 2), PlayerIds.Neutral);
        world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(Second * 20);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=loose"));
        Assert.Contains(sink.Events, e => e.Kind == "trap_built");
        Assert.False(world.Traps[0].UnderConstruction);
        Assert.DoesNotContain(world.Objects, o => o.Id == crate.Id);
    }

    /// <summary>The objects handler asks a crate's blueprint branch (<c>0x00468910</c>) before the
    /// latch it shares with books (<c>0x0046B9C0</c>, ADR-0381): a book with no Library, earlier
    /// in the tile's list, does not hide the trap crate after it from its blueprint.</summary>
    [Fact]
    public void ABookWithNoLibraryDoesNotHideACrateFromItsBlueprint()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Trap(new TilePos(11, 2))]);
        world.SpawnObject(db, Dk2TerrainFixture.SpellBookObjectId, PlayerIds.Neutral, (2 * world.Width) + 5);
        Crate(db, world, TrapCrate, new TilePos(5, 2), PlayerIds.Neutral);
        world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(Second * 2);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=loose"));
    }

    // ---- Q1579: the loose-crate blueprint by the imp's exact point, newest first on a tie ----
    // Native 0x00468910 walks the list head first (a fresh placement prepended newest, 0x004B4C5C-8D),
    // replacing the best only on a strictly nearer candidate: the imp's live +0x1A/+0x1E point against
    // the blueprint's own point (0x004689AB-BF, the door arm 0x00468B59-BAB), per axis |d| squared in 64
    // bits, >>12, summed unsigned, initial best 0x7FFFFFFF, so a true tie keeps the head; ours measured
    // tile to tile, first in the forward list.

    /// <summary>The imp's point and tile at the selection, as the pipeline ran it: one tick at a
    /// time, the point and tile read before the tick in which the claim lands. Before every tick
    /// the imp is asserted routeless and standing where it stood, so that read point is the one
    /// the selector measured. Distances are the native per-axis squared fixed-point distances
    /// scaled by 4096, ordinary and below the 0x7FFFFFFF sentinel.</summary>
    private static (long X, long Y, TilePos Tile) ExactPointAtClaim(CreatureState imp, GameSimulation sim, ListEventSink sink)
    {
        (long X, long Y, TilePos Tile) point = (imp.PosX, imp.PosY, imp.Tile);
        while (!sink.Events.Any(e => e.Kind == "crate_claimed") && sim.CurrentTick.Value < Second * 20)
        {
            Assert.False(imp.HasRoute);
            Assert.Equal(point.X, imp.PosX);
            Assert.Equal(point.Y, imp.PosY);
            Assert.Equal(point.Tile, imp.Tile);
            point = (imp.PosX, imp.PosY, imp.Tile);
            sim.Tick();
        }

        return point;
    }

    /// <summary>The door's native +0x1A point: the centre of its tile, as the door keeps it
    /// (DoorState holds the tile; the trap's is TrapState.PosX).</summary>
    private static (long X, long Y) DoorPoint(DoorState door)
    {
        return (CreatureState.CentreOf(door.X), CreatureState.CentreOf(door.Y));
    }

    /// <summary>Two traps one tile each side of the imp, the farther one (7,2) placed first:
    /// equal in whole tiles, 1600 vs 7744 at the imp's live point nudged west. The nearer one,
    /// the second placed, must take the crate, and the original took the first placed. With the
    /// reversed-placement companion, only a fix with both the point measure and the newest-first
    /// walk passes: this one fails the original's tile walk, the companion an iteration-only fix
    /// that reverses the order, and the tie test a point measure that keeps the forward order on
    /// a tie.</summary>
    [Fact]
    public void ALooseTrapCrateGoesToTheNearerTrapByTheImpsExactPoint_NotItsTile()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        TilePos older = new TilePos(7, 2), newer = new TilePos(5, 2);
        ThingProjection.Place(world, db, [Trap(older), Trap(newer)]);
        // The crate on the imp's own tile: the claim is navigation-free, and the walk after it
        // lands on a blueprint tile, which the build tests prove reachable.
        ObjectState crate = Crate(db, world, TrapCrate, ImpAt, PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        imp.PosX = CreatureState.CentreOf(6) - 0x600;   // 25088: 0x600 west of tile 6's centre, toward (5,2)
        imp.PosY = CreatureState.CentreOf(2);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        // The selector's measure is the live point, not the tile: whole-tile distances are equal,
        // the quantized ones are not, both ordinary and below the 0x7FFFFFFF sentinel.
        Assert.Equal(new TilePos(6, 2), imp.Tile);
        (long claimX, long claimY, TilePos claimTile) = ExactPointAtClaim(imp, sim, sink);
        Assert.Equal(25088L, claimX);
        Assert.Equal(CreatureState.CentreOf(2), claimY);
        Assert.Equal(ImpAt, claimTile);
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 7));
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 5));
        Assert.Equal(1600, TaskStealing.DistanceSquared(claimX, claimY, world.Traps[1].PosX, world.Traps[1].PosY));
        Assert.Equal(7744, TaskStealing.DistanceSquared(claimX, claimY, world.Traps[0].PosX, world.Traps[0].PosY));
        Assert.True(7744 < 0x7FFFFFFF);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=loose"));
        Assert.Equal((2 * world.Width) + 5, imp.TargetTileIndex);

        sim.Run(Second * 30);
        Assert.Contains(sink.Events, e => e.Kind == "trap_built");
        Assert.False(world.Traps[1].UnderConstruction);
        Assert.True(world.Traps[0].UnderConstruction);
        Assert.DoesNotContain(world.Objects, o => o.Id == crate.Id);
    }

    /// <summary>The point, not the placement, is the measure: the older trap (5,2) is nearer the
    /// imp's live point than the newer one (7,2), 1600 vs 7744, so the older must take the crate.
    /// A fix that only reverses the walk to newest-first takes the newer one and fails here; the
    /// reversed-placement companion rejects the original's tile walk with the forward order.</summary>
    [Fact]
    public void ALooseTrapCrateTakesTheNearerTrap_EvenWhenItIsTheOlderPlaced()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        TilePos older = new TilePos(5, 2), newer = new TilePos(7, 2);
        ThingProjection.Place(world, db, [Trap(older), Trap(newer)]);
        ObjectState crate = Crate(db, world, TrapCrate, ImpAt, PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        imp.PosX = CreatureState.CentreOf(6) - 0x600;
        imp.PosY = CreatureState.CentreOf(2);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Assert.Equal(new TilePos(6, 2), imp.Tile);
        (long claimX, long claimY, TilePos claimTile) = ExactPointAtClaim(imp, sim, sink);
        Assert.Equal(25088L, claimX);
        Assert.Equal(CreatureState.CentreOf(2), claimY);
        Assert.Equal(ImpAt, claimTile);
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 5));
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 7));
        Assert.Equal(1600, TaskStealing.DistanceSquared(claimX, claimY, world.Traps[0].PosX, world.Traps[0].PosY));
        Assert.Equal(7744, TaskStealing.DistanceSquared(claimX, claimY, world.Traps[1].PosX, world.Traps[1].PosY));
        Assert.True(7744 < 0x7FFFFFFF);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=loose"));
        Assert.Equal((2 * world.Width) + 5, imp.TargetTileIndex);

        sim.Run(Second * 30);
        Assert.Contains(sink.Events, e => e.Kind == "trap_built");
        Assert.False(world.Traps[0].UnderConstruction);
        Assert.True(world.Traps[1].UnderConstruction);
        Assert.DoesNotContain(world.Objects, o => o.Id == crate.Id);
    }

    /// <summary>Two traps equidistant from the imp's exact point, 4096 each, placed in distinct
    /// orders (<c>older</c> first, so world.Traps[0] is the oldest and [1] the newest): the list
    /// head, the second placed, must take the crate, and the original kept the oldest.</summary>
    [Fact]
    public void ALooseTrapCrateOnATrueDistanceTieGoesToTheNewestPlacedTrap()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        TilePos older = new TilePos(5, 2), newer = new TilePos(7, 2);
        ThingProjection.Place(world, db, [Trap(older), Trap(newer)]);
        ObjectState crate = Crate(db, world, TrapCrate, new TilePos(8, 2), PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        imp.PosX = CreatureState.CentreOf(6);
        imp.PosY = CreatureState.CentreOf(2);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        // A true tie in the native measure, not a geometric near-equality: the quantized distances
        // are equal integers, both ordinary and below the 0x7FFFFFFF sentinel, the whole-tile ones
        // equal too, and the two traps are placed in different orders.
        (long claimX, long claimY, TilePos claimTile) = ExactPointAtClaim(imp, sim, sink);
        Assert.Equal(CreatureState.CentreOf(6), claimX);
        Assert.Equal(CreatureState.CentreOf(2), claimY);
        Assert.Equal(ImpAt, claimTile);
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 5));
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 7));
        Assert.Equal(TaskStealing.DistanceSquared(claimX, claimY, world.Traps[0].PosX, world.Traps[0].PosY),
            TaskStealing.DistanceSquared(claimX, claimY, world.Traps[1].PosX, world.Traps[1].PosY));
        Assert.Equal(4096, TaskStealing.DistanceSquared(claimX, claimY, world.Traps[0].PosX, world.Traps[0].PosY));
        Assert.True(4096 < 0x7FFFFFFF);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=loose"));
        Assert.Equal((2 * world.Width) + 7, imp.TargetTileIndex);

        sim.Run(Second * 30);
        Assert.Contains(sink.Events, e => e.Kind == "trap_built");
        Assert.False(world.Traps[1].UnderConstruction);
        Assert.True(world.Traps[0].UnderConstruction);
        Assert.DoesNotContain(world.Objects, o => o.Id == crate.Id);
    }

    /// <summary>The door arm 0x00468B59-0x00468BAB inlines the same measure: both doors are
    /// equally near in whole tiles, so only the imp's live point separates them; the nearer one,
    /// the second placed, must take the crate, and the original took the first placed.</summary>
    [Fact]
    public void ALooseDoorCrateGoesToTheNearerDoorByTheImpsExactPoint_NotItsTile()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        TilePos older = new TilePos(7, 2), newer = new TilePos(5, 2);
        ThingProjection.Place(world, db, [Door(older), Door(newer)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(8, 2), PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        imp.PosX = CreatureState.CentreOf(6) - 0x600;
        imp.PosY = CreatureState.CentreOf(2);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Assert.Equal(new TilePos(6, 2), imp.Tile);
        (long claimX, long claimY, TilePos claimTile) = ExactPointAtClaim(imp, sim, sink);
        Assert.Equal(25088L, claimX);
        Assert.Equal(CreatureState.CentreOf(2), claimY);
        Assert.Equal(ImpAt, claimTile);
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 7));
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 5));
        (long xa, long ya) = DoorPoint(world.Doors[0]);
        (long xb, long yb) = DoorPoint(world.Doors[1]);
        Assert.Equal(1600, TaskStealing.DistanceSquared(claimX, claimY, xb, yb));
        Assert.Equal(7744, TaskStealing.DistanceSquared(claimX, claimY, xa, ya));
        Assert.True(7744 < 0x7FFFFFFF);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=loose"));
        Assert.Equal((2 * world.Width) + 5, imp.TargetTileIndex);

        sim.Run(Second * 30);
        Assert.Contains(sink.Events, e => e.Kind == "door_built");
        Assert.False(world.Doors[1].UnderConstruction);
        Assert.True(world.Doors[0].UnderConstruction);
        Assert.DoesNotContain(world.Objects, o => o.Id == crate.Id);
    }

    /// <summary>The point, not the placement, is the measure in the door arm too: the older door
    /// (5,2) is nearer the imp's live point than the newer one (7,2), 1600 vs 7744, so the older
    /// must take the crate; a fix that only reverses the walk to newest-first takes the newer one
    /// and fails here.</summary>
    [Fact]
    public void ALooseDoorCrateTakesTheNearerDoor_EvenWhenItIsTheOlderPlaced()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        TilePos older = new TilePos(5, 2), newer = new TilePos(7, 2);
        ThingProjection.Place(world, db, [Door(older), Door(newer)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState crate = Crate(db, world, DoorCrate, ImpAt, PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        imp.PosX = CreatureState.CentreOf(6) - 0x600;
        imp.PosY = CreatureState.CentreOf(2);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Assert.Equal(new TilePos(6, 2), imp.Tile);
        (long claimX, long claimY, TilePos claimTile) = ExactPointAtClaim(imp, sim, sink);
        Assert.Equal(25088L, claimX);
        Assert.Equal(CreatureState.CentreOf(2), claimY);
        Assert.Equal(ImpAt, claimTile);
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 5));
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 7));
        (long xa, long ya) = DoorPoint(world.Doors[0]);
        (long xb, long yb) = DoorPoint(world.Doors[1]);
        Assert.Equal(1600, TaskStealing.DistanceSquared(claimX, claimY, xa, ya));
        Assert.Equal(7744, TaskStealing.DistanceSquared(claimX, claimY, xb, yb));
        Assert.True(7744 < 0x7FFFFFFF);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=loose"));
        Assert.Equal((2 * world.Width) + 5, imp.TargetTileIndex);

        sim.Run(Second * 30);
        Assert.Contains(sink.Events, e => e.Kind == "door_built");
        Assert.False(world.Doors[0].UnderConstruction);
        Assert.True(world.Doors[1].UnderConstruction);
        Assert.DoesNotContain(world.Objects, o => o.Id == crate.Id);
    }

    /// <summary>The door arm's tie: equal quantized distances, placed in distinct orders
    /// (<c>older</c> first, so world.Doors[0] is the oldest and [1] the newest); the second
    /// placed must win, and the original kept the oldest.</summary>
    [Fact]
    public void ALooseDoorCrateOnATrueDistanceTieGoesToTheNewestPlacedDoor()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        TilePos older = new TilePos(5, 2), newer = new TilePos(7, 2);
        ThingProjection.Place(world, db, [Door(older), Door(newer)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(8, 2), PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        imp.PosX = CreatureState.CentreOf(6);
        imp.PosY = CreatureState.CentreOf(2);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        (long claimX, long claimY, TilePos claimTile) = ExactPointAtClaim(imp, sim, sink);
        Assert.Equal(CreatureState.CentreOf(6), claimX);
        Assert.Equal(CreatureState.CentreOf(2), claimY);
        Assert.Equal(ImpAt, claimTile);
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 5));
        Assert.Equal(1, EatingRules.DistanceSquared(world, claimTile, (2 * world.Width) + 7));
        (long xa, long ya) = DoorPoint(world.Doors[0]);
        (long xb, long yb) = DoorPoint(world.Doors[1]);
        Assert.Equal(TaskStealing.DistanceSquared(claimX, claimY, xa, ya), TaskStealing.DistanceSquared(claimX, claimY, xb, yb));
        Assert.Equal(4096, TaskStealing.DistanceSquared(claimX, claimY, xa, ya));
        Assert.True(4096 < 0x7FFFFFFF);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=loose"));
        Assert.Equal((2 * world.Width) + 7, imp.TargetTileIndex);

        sim.Run(Second * 30);
        Assert.Contains(sink.Events, e => e.Kind == "door_built");
        Assert.False(world.Doors[1].UnderConstruction);
        Assert.True(world.Doors[0].UnderConstruction);
        Assert.DoesNotContain(world.Objects, o => o.Id == crate.Id);
    }

    [Fact]
    public void ALooseCrateNoBlueprintNeedsIsCarriedIntoTheWorkshop_AndJoinsIt()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(8, 2), PlayerIds.Neutral);
        world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(Second * 20);

        Assert.Equal(Keeper, crate.OwnerPlayerId);
        Assert.True(CrateRules.IsListedIn(world, db, Workshop(db, world), crate));
        Assert.Contains(sink.Events, e => e.Kind == "object_stored");
    }

    /// <summary>Q1340 (0x00466EAE): the capacity is asked before the Workshop's take, so the one
    /// that fills while the crate is still carried refuses without reaching the kick inside
    /// 0x004F57F0: the worker still working there keeps working in place, and with no alternative
    /// Workshop the crate lies loose on the floor of the room that refused it.</summary>
    [Fact]
    public void AWorkshopThatFillsWhileTheCrateIsCarriedKeepsItsWorkerWorking_AndLeavesTheCrateLoose()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        RoomInstance workshop = Workshop(db, world);
        // A too-dear order keeps the worker working without ever celebrating a crate (WorkshopStateTests).
        world.Player(Keeper).ManufactureQueue.Clear();
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 60_000, default));
        world.Player(Keeper).ManufacturePoints = 0;
        var at = new TilePos(2, 2);   // the machine tile: a working maker there never walks (AMakerWhoseTableIsManufactureAlone)
        CreatureState worker = Maker(db, world, at);
        worker.HeldPlace = new RoomPlace((at.Y * world.Width) + at.X, RoomCapacityRules.Units);   // the enter hook's claim
        RoomPlace place = worker.HeldPlace;
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(8, 2), PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        // The imp claims the crate and, still outside the room, has its ongoing route into it.
        while (crate.CarriedByCreatureId != imp.Id && sim.CurrentTick.Value < Second * 20)
        {
            sim.Tick();
        }
        Assert.Equal(imp.Id, crate.CarriedByCreatureId);
        Assert.True(CrateRules.WorkshopHasRoom(world, db, workshop));
        Assert.True(workshop.Contains(imp.TargetTileIndex));
        Assert.True(imp.HasRoute);
        Assert.False(workshop.Contains((imp.Tile.Y * world.Width) + imp.Tile.X));

        // Fill the last capacity place while the crate is still on the way, as 27 crates do in
        // AWorkshopWhoseCratesFillItsTilesTakesNoOtherCrate_AndRefusesAWorker.
        foreach (int tile in workshop.TileIndices)
        {
            for (int k = 0; k < 3; k++)
            {
                world.SpawnObject(db, DoorCrate, Keeper, tile);
            }
        }
        Assert.False(CrateRules.WorkshopHasRoom(world, db, workshop));

        // The fill did not disturb the worker: it still works in the room the imp is walking to.
        Assert.Equal(CreatureActivity.AtWork, ActivityRules.Of(worker));
        Assert.Equal(at, worker.Tile);
        Assert.Equal(place, worker.HeldPlace);

        while (crate.CarriedByCreatureId >= 0 && sim.CurrentTick.Value < Second * 60)
        {
            sim.Tick();
        }

        Assert.True(crate.CarriedByCreatureId < 0);
        Assert.Contains(sink.Events, e => e.Kind == "object_dropped" && e.Detail.Contains("workshop_full"));

        // The refusal never reached the kick: the worker is still working on its own tile...
        Assert.Equal(CreatureActivity.AtWork, ActivityRules.Of(worker));
        Assert.Equal(at, worker.Tile);
        Assert.Equal(place, worker.HeldPlace);
        // ...and the crate lies loose on the floor of the room that refused it, not in it.
        Assert.Contains(world.Objects, o => o.Id == crate.Id);
        Assert.Equal((imp.Tile.Y * world.Width) + imp.Tile.X, crate.TileIndex);
        Assert.Equal(PlayerIds.Neutral, crate.OwnerPlayerId);
        Assert.False(CrateRules.IsListedIn(world, db, workshop, crate));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "object_stored");
    }

    /// <summary>Q1340 (0x00466EB8): the refusal asks the destination helper for another home. With a
    /// second Workshop that has space, the same crate is carried on and joins it, and the first
    /// Workshop's worker is never kicked by a refusal that stops before its take.</summary>
    [Fact]
    public void AFullWorkshopReroutesTheCarriedCrateToTheOtherWorkshop_AndLeavesItsWorkerWorking()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        // One-tile Workshop on the corridor's far end. The imp picks the crate up on (6,2), where
        // the big one's first tile (1,1) is 26 away and the small one 36, so it sets out for the
        // big while both have space.
        BuildWorkshopTile(db, world, new TilePos(12, 2));
        RoomInstance big = Workshop(db, world);
        RoomInstance small = RoomIndex.Build(world, db).Single(r => r.TileIndices.Count == 1 && r.TileIndices[0] == (2 * world.Width) + 12);
        world.Player(Keeper).ManufactureQueue.Clear();
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(CrateRules.DoorKind, 1, 60_000, default));
        world.Player(Keeper).ManufacturePoints = 0;
        var at = new TilePos(2, 2);   // the machine tile: a working maker there never walks (AMakerWhoseTableIsManufactureAlone)
        CreatureState worker = Maker(db, world, at);
        worker.HeldPlace = new RoomPlace((at.Y * world.Width) + at.X, RoomCapacityRules.Units);   // the enter hook's claim
        RoomPlace place = worker.HeldPlace;
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(6, 2), PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, new TilePos(7, 2));
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        // The imp claims the crate and, still outside the room, has its ongoing route into the big.
        while (crate.CarriedByCreatureId != imp.Id && sim.CurrentTick.Value < Second * 20)
        {
            sim.Tick();
        }
        Assert.Equal(imp.Id, crate.CarriedByCreatureId);
        Assert.True(CrateRules.WorkshopHasRoom(world, db, big));
        Assert.True(big.Contains(imp.TargetTileIndex));
        Assert.True(imp.HasRoute);
        Assert.False(big.Contains((imp.Tile.Y * world.Width) + imp.Tile.X));

        // Fill the big one's last capacity place while the crate is still on the way.
        foreach (int tile in big.TileIndices)
        {
            for (int k = 0; k < 3; k++)
            {
                world.SpawnObject(db, DoorCrate, Keeper, tile);
            }
        }
        Assert.False(CrateRules.WorkshopHasRoom(world, db, big));

        // The fill did not disturb the worker: it still works in the room the imp is walking to.
        Assert.Equal(CreatureActivity.AtWork, ActivityRules.Of(worker));
        Assert.Equal(at, worker.Tile);
        Assert.Equal(place, worker.HeldPlace);

        while (!sink.Events.Any(e => e.Kind == "object_stored") && sim.CurrentTick.Value < Second * 60)
        {
            sim.Tick();
        }
        Assert.Contains(sink.Events, e => e.Kind == "object_stored");

        // The same crate joined the other Workshop...
        Assert.Equal(Keeper, crate.OwnerPlayerId);
        Assert.True(CrateRules.IsListedIn(world, db, small, crate));
        Assert.False(CrateRules.IsListedIn(world, db, big, crate));
        // ...and the first Workshop's worker was never kicked by the refusal: it still works there.
        Assert.Equal(CreatureActivity.AtWork, ActivityRules.Of(worker));
        Assert.Equal(at, worker.Tile);
        Assert.Equal(place, worker.HeldPlace);
    }

    [Fact]
    public void ACrateCarriedToABlueprintThatIsGoneIsSetDownLoose()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(2, 2));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), crate);
        world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        while (!sink.Events.Any(e => e.Kind == "crate_picked_up") && sim.CurrentTick.Value < Second * 20)
        {
            sim.Tick();
        }

        world.Doors[0].UnderConstruction = false;
        sim.Run(Second * 10);

        Assert.Contains(sink.Events, e => e.Kind == "crate_dropped" && e.Detail.Contains("reason=no_blueprint"));
        Assert.Contains(world.Objects, o => o.Id == crate.Id);
    }

    [Fact]
    public void ACarrierWhoseWalkEndsShortOfTheBlueprintBuildsNothing_AndGoesIdle()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState crate = Crate(db, world, DoorCrate, new TilePos(2, 2));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), crate);
        world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        while (!sink.Events.Any(e => e.Kind == "crate_picked_up") && sim.CurrentTick.Value < Second * 20)
        {
            sim.Tick();
        }

        world.Tile(8, 2).TerrainId = Dk2TerrainFixture.Rock;   // the corridor is cut before the door
        world.Tile(8, 2).OwnerPlayerId = PlayerIds.Unowned;
        sim.Run(Second * 10);

        Assert.True(world.Doors[0].UnderConstruction);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "door_built");
        Assert.Contains(sink.Events, e => e.Kind == "crate_dropped" && e.Detail.Contains("reason=no_route"));
    }

    [Fact]
    public void AnImpDroppedOnABlueprintTakesItsCrateBeforeTheWallsBesideIt()
    {
        // The drop scan's third step is 0x0046C1A0, traps and doors, and its ring scan hands the
        // landing tile to the chain first: the rock beside it is on ring 1 (ADR-0292). Dropped one
        // tile short, the imp would reinforce (8,1), which the chooser visits first.
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        world.Player(Keeper).Blueprints.Clear();   // so only the drop scan can find it
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), Crate(db, world, DoorCrate, new TilePos(2, 2)));
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, DoorAt);
        imp.JustDropped = true;
        var sink = new ListEventSink();

        Simulation(db, world, sink).Run(2);

        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains("how=dropped"));
    }

    // ---- Q1577: the crate the fetch job names may be gone by arrival ---------------------------
    //
    // The native fetch (0x004670AC, 0x0046735B) compares the candidate's object definition (thing+14E)
    // with the crate type word the job stored at task+94 (00468AC9, 00468CBA): the retained value is
    // the crate's OBJECT DEFINITION, not the blueprint's kind nor the instance's id, so a matching
    // loose replacement is taken after the original instance is gone; ours read the live original, 0.

    /// <summary>The claim named the intended crate, and the imp is still on its way: it is in the walk
    /// to the crate (state 6, StateShadow.TravelToPoint) resuming the pending 34/36 fetch, holds an
    /// active route, stands outside the pickup tile and carries nothing. The window is real.</summary>
    private static void AssertPendingFetchWindow(
        GameDatabase db, WorldState world, ObjectState original, ListEventSink sink, CreatureState imp)
    {
        Assert.Contains(sink.Events, e => e.Kind == "crate_claimed" && e.Detail.Contains($"crate={original.Id} type="));
        byte? kind = CrateRules.KindOf(db, original.ObjectTypeId);
        Assert.NotNull(kind);
        int fetch = kind == CrateRules.DoorKind ? CrateRules.FetchDoorCrateState : CrateRules.FetchTrapCrateState;
        Assert.Equal(6, imp.Dk2StateId);           // the walk to the crate (StateShadow.TravelToPoint)
        Assert.Equal(fetch, imp.UtilityNewState);  // the walk resumes the pending fetch
        Assert.True(imp.HasRoute);
        Assert.Equal(original.Id, imp.TargetObjectId);
        Assert.NotEqual(original.TileIndex, (imp.Tile.Y * world.Width) + imp.Tile.X);
        Assert.True(imp.CarriedObjectId < 0);
    }

    /// <summary>Ticks until the imp claims the crate, then takes the original instance out of the world
    /// before the imp arrives; a wrong-kind crate may take its place, or nothing may.</summary>
    private static (GameSimulation Sim, ListEventSink Sink, int CrateTile) FetchWithOriginalGone(
        GameDatabase db, WorldState world, ObjectState original, byte? wrongKindType, ListEventSink sink, CreatureState imp)
    {
        GameSimulation sim = Simulation(db, world, sink);
        while (!sink.Events.Any(e => e.Kind == "crate_claimed") && sim.CurrentTick.Value < Second * 20)
        {
            sim.Tick();
        }

        AssertPendingFetchWindow(db, world, original, sink, imp);
        int crateTile = original.TileIndex;
        Assert.True(world.RemoveObject(original.Id));
        if (wrongKindType is { } other)
        {
            world.SpawnObject(db, other, PlayerIds.Neutral, crateTile);
        }

        return (sim, sink, crateTile);
    }

    private static ObjectState SpawnReplacement(GameDatabase db, WorldState world, byte crateType, int tile)
    {
        return world.SpawnObject(db, crateType, PlayerIds.Neutral, tile);
    }

    [Fact]
    public void ATrapFetchWhoseCrateGoesGoneBeforeArrivalTakesTheMatchingLooseReplacement()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Trap(new TilePos(11, 2))]);
        ObjectState original = Crate(db, world, TrapCrate, new TilePos(5, 2), PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();

        (GameSimulation sim, _, int crateTile) = FetchWithOriginalGone(db, world, original, null, sink, imp);
        ObjectState replacement = SpawnReplacement(db, world, TrapCrate, crateTile);
        sim.Run(Second * 30);

        Assert.DoesNotContain(sink.Events, e => e.Kind == "crate_abandoned");
        Assert.Contains(sink.Events, e => e.Kind == "crate_picked_up" && e.Detail.Contains($"crate={replacement.Id} to="));
        Assert.Contains(sink.Events, e => e.Kind == "trap_built");
        Assert.False(world.Traps[0].UnderConstruction);
    }

    [Fact]
    public void ADoorFetchWhoseCrateGoesGoneBeforeArrivalTakesTheMatchingLooseReplacement()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState original = Crate(db, world, DoorCrate, new TilePos(2, 2));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), original);
        Assert.True(CrateRules.IsListedIn(world, db, Workshop(db, world), original));
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();

        (GameSimulation sim, _, int crateTile) = FetchWithOriginalGone(db, world, original, null, sink, imp);
        ObjectState replacement = SpawnReplacement(db, world, DoorCrate, crateTile);
        sim.Run(Second * 30);

        Assert.DoesNotContain(sink.Events, e => e.Kind == "crate_abandoned");
        Assert.Contains(sink.Events, e => e.Kind == "crate_picked_up" && e.Detail.Contains($"crate={replacement.Id} to="));
        Assert.Contains(sink.Events, e => e.Kind == "door_built");
        Assert.False(world.Doors[0].UnderConstruction);
    }

    [Fact]
    public void ADoorFetchWhoseCrateGoesGoneRefusesATrapCrateOnTheTile()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState original = Crate(db, world, DoorCrate, new TilePos(2, 2));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), original);
        Assert.True(CrateRules.IsListedIn(world, db, Workshop(db, world), original));
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();

        (GameSimulation sim, _, int crateTile) = FetchWithOriginalGone(db, world, original, TrapCrate, sink, imp);
        ObjectState wrong = Assert.Single(world.Objects, o => o.ObjectTypeId == TrapCrate);
        sim.Run(Second * 30);

        Assert.Contains(sink.Events, e => e.Kind == "crate_abandoned");
        Assert.DoesNotContain(sink.Events, e => e.Kind == "crate_picked_up");
        Assert.Contains(world.Objects, o => o.Id == wrong.Id);
        Assert.True(world.Doors[0].UnderConstruction);
    }

    [Fact]
    public void ATrapFetchWhoseCrateGoesGoneWithNoReplacementIsLetGo()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Trap(new TilePos(11, 2))]);
        ObjectState original = Crate(db, world, TrapCrate, new TilePos(5, 2), PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();

        (GameSimulation sim, _, _) = FetchWithOriginalGone(db, world, original, null, sink, imp);
        sim.Run(Second * 30);

        Assert.Contains(sink.Events, e => e.Kind == "crate_abandoned");
        Assert.DoesNotContain(sink.Events, e => e.Kind == "crate_picked_up");
        Assert.True(world.Traps[0].UnderConstruction);
    }

    [Fact]
    public void TheNewestMatchingCrateOnTheArrivalTileIsTakenFirst()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState original = Crate(db, world, DoorCrate, new TilePos(2, 2));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), original);
        Assert.True(CrateRules.IsListedIn(world, db, Workshop(db, world), original));
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        while (!sink.Events.Any(e => e.Kind == "crate_claimed") && sim.CurrentTick.Value < Second * 20)
        {
            sim.Tick();
        }

        AssertPendingFetchWindow(db, world, original, sink, imp);
        int crateTile = original.TileIndex;
        ObjectState older = SpawnReplacement(db, world, DoorCrate, crateTile);
        ObjectState newer = SpawnReplacement(db, world, DoorCrate, crateTile);
        sim.Run(Second * 30);

        Assert.DoesNotContain(sink.Events, e => e.Kind == "crate_abandoned");
        Assert.Contains(sink.Events, e => e.Kind == "crate_picked_up" && e.Detail.Contains($"crate={newer.Id} to="));
        Assert.Contains(world.Objects, o => o.Id == older.Id);
    }

    [Fact]
    public void APendingCrateFetchSurvivesASave_AndStillTakesTheMatchingReplacement()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        ThingProjection.Place(world, db, [Door(DoorAt)]);
        world.Player(Keeper).ManufactureQueue.Clear();
        ObjectState original = Crate(db, world, DoorCrate, new TilePos(2, 2));
        CrateRules.List(new StateHookContext(world, db), Workshop(db, world), original);
        Assert.True(CrateRules.IsListedIn(world, db, Workshop(db, world), original));
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, ImpAt);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        while (!sink.Events.Any(e => e.Kind == "crate_claimed") && sim.CurrentTick.Value < Second * 20)
        {
            sim.Tick();
        }

        AssertPendingFetchWindow(db, world, original, sink, imp);
        int crateTile = original.TileIndex;
        byte[] bytes = WorldSnapshot.ToBytes(sim);
        GameSimulation loaded = WorldSnapshot.FromBytes(
            bytes, db, [new HandSystem(), new CreatureMovementSystem(), new ImpTaskSystem(), new CreatureJobSystem()]);
        Assert.Equal(sim.StateHash(), loaded.StateHash());   // the pending job round-tripped whole
        Assert.True(loaded.World.RemoveObject(original.Id));
        ObjectState replacement = SpawnReplacement(db, loaded.World, DoorCrate, crateTile);
        var loadedSink = new ListEventSink();
        loaded.ObserveWith(loadedSink);
        loaded.Run(Second * 30);

        Assert.DoesNotContain(loadedSink.Events, e => e.Kind == "crate_abandoned");
        Assert.Contains(loadedSink.Events, e => e.Kind == "crate_picked_up" && e.Detail.Contains($"crate={replacement.Id} to="));
        Assert.Contains(loadedSink.Events, e => e.Kind == "door_built");
        Assert.False(loaded.World.Doors[0].UnderConstruction);
    }
}
