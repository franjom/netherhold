// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The Workshop (ADR-0203): the category 5 update credits the keeper's manufacture points
/// every turn, and a paid-for order becomes a crate in the Workshop.</summary>
public class ManufactureTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte MakerId = 61;
    private const int Second = SimulationTiming.TicksPerSecond;
    private static readonly TilePos Bench = new TilePos(3, 3);

    /// <summary>A Goblin that manufactures 40 a second: 10 a turn after the loader's division.</summary>
    private static GameDatabase Db()
    {
        return Dk2TerrainFixture.Database(
        Dk2TerrainFixture.Goblin() with { CreatureId = MakerId, Name = "Maker", ManufacturePerSecond = 40 });
    }

    private static WorldState World(GameDatabase db)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 2; x <= 4; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Workshop), Keeper);
            }
        }

        return world;
    }

    private static CreatureState Maker(GameDatabase db, WorldState world)
    {
        CreatureState it = world.SpawnCreature(db, MakerId, Keeper, Bench);
        it.CurrentJob = JobType.Manufacture;
        StatePlacement.As(it, CreatureActivity.AtWork);
        StatePlacement.Place(it, JobRules.StateFor(JobType.Manufacture)!.Value);
        it.JobTileIndex = (Bench.Y * world.Width) + Bench.X;
        world.Player(Keeper).ManufacturingCreatures++; // placed, so no enter hook counted it
        return it;
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world, ListEventSink sink)
    {
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, seed: 42, [new CreatureJobSystem(), new ManufactureDecaySystem()]);
        sim.ObserveWith(sink);
        return sim;
    }

    [Fact]
    public void AManufacturerCreditsItsKeeperEveryTurn()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState maker = Maker(db, world);
        Assert.Equal(10, ManufactureRules.PerOriginalTick(db, db.CreatureById(MakerId), maker));
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(ManufactureRules.DoorKind, 1, 60_000, default));   // 63 idles with none; never paid here

        Simulation(db, world, new ListEventSink()).Run(Second * 5);

        Assert.Equal(200, world.Player(Keeper).ManufacturePoints);
    }

    [Fact]
    public void APaidForOrderBecomesACrateAndThePointsGoToZero()
    {
        // 1000 for a Wooden Door: 100 turns at 10. The overshoot is lost, not carried.
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState maker = Maker(db, world);
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(ManufactureRules.DoorKind, 1, 1000, default));
        world.Player(Keeper).ManufacturePoints = 995;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(Second);

        ObjectState crate = Assert.Single(world.Objects, o => o.ObjectTypeId == Dk2TerrainFixture.WoodenDoorCrateObjectId);
        Assert.Equal(Keeper, crate.OwnerPlayerId);
        Assert.Empty(world.Player(Keeper).ManufactureQueue);
        Assert.Equal(1, world.Player(Keeper).ItemsManufactured);
        Assert.InRange(world.Player(Keeper).ManufacturePoints, 0, 30);
        Assert.Contains(sink.Events, e => e.Kind == "crate_manufactured");
    }

    /// <summary><c>0x004C3B50</c> passes over a Workshop <c>0x004E5480</c> refuses: with none left there is no
    /// crate and the points and the order stay (<c>0x004C3304</c>); another one with somebody in it gets it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFullWorkshopIsPassedOver_AndWithoutAnotherThePointsAndTheOrderStay(bool another)
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Maker(db, world);
        RoomInstance full = RoomIndex.RoomAt(world, db, world.TileIndex(Bench))!;
        foreach (int tile in full.TileIndices)
        {
            for (int k = 0; k < CrateRules.CratesPerTile; k++)
            {
                world.SpawnObject(db, Dk2TerrainFixture.WoodenDoorCrateObjectId, Keeper, tile);
            }
        }

        var second = new TilePos(8, 8);
        if (another)
        {
            for (int i = 0; i < 9; i++)
            {
                RoomRules.Place(db, ref world.Tile(7 + (i % 3), 7 + (i / 3)), db.Room(RoomTypeId.Workshop), Keeper);
            }

            CreatureState other = Maker(db, world);
            (other.PosX, other.PosY) = (CreatureState.CentreOf(second.X), CreatureState.CentreOf(second.Y));
            other.JobTileIndex = world.TileIndex(second);
        }

        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(ManufactureRules.DoorKind, 1, 1000, default));
        world.Player(Keeper).ManufacturePoints = 995;
        int before = world.Objects.Count;

        Simulation(db, world, new ListEventSink()).Run(1);

        Assert.Equal(another ? 1 : 0, world.Objects.Count - before);
        Assert.Equal(another ? 1 : 0, world.Player(Keeper).ItemsManufactured);
        Assert.Equal(another ? 0 : 1, world.Player(Keeper).ManufactureQueue.Count);
        if (another)
        {
            RoomInstance empty = RoomIndex.RoomAt(world, db, world.TileIndex(second))!;
            Assert.True(CrateRules.IsListedIn(world, db, empty, world.Objects[^1]));
        }
        else
        {
            Assert.Equal(1005, world.Player(Keeper).ManufacturePoints);
        }
    }

    /// <summary><c>0x004E54C6</c>: the units of the crates held and of the new one within the Workshop's
    /// capacity. The shipped crates take none.</summary>
    [Fact]
    public void AWorkshopTakesACrateOnlyWithinItsCapacityOfUnits()
    {
        GameDatabase basis = Db();
        WorldState shipped = World(basis);
        Dk2TerrainFixture.FurnishRooms(basis, shipped);
        Assert.True(AutoFurnitureRules.TryTotalCapacity(shipped, RoomIndex.RoomAt(shipped, basis, shipped.TileIndex(Bench))!, out int capacity));
        Assert.True(capacity > 0);
        const byte crate = Dk2TerrainFixture.WoodenDoorCrateObjectId;
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, basis.Variables, basis.KeeperSpells.Values,
            objects: basis.Objects.Values.Select(o => o.ObjectId == crate ? o with { RoomCapacity = (byte)capacity } : o), doors: basis.Doors.Values);
        WorldState world = World(db);
        Dk2TerrainFixture.FurnishRooms(db, world);
        RoomInstance workshop = RoomIndex.RoomAt(world, db, world.TileIndex(Bench))!;
        Assert.True(CrateRules.WorkshopTakes(world, db, workshop, crate));

        world.SpawnObject(db, crate, Keeper, world.TileIndex(Bench));

        Assert.False(CrateRules.WorkshopTakes(world, db, workshop, crate));
        Assert.True(CrateRules.WorkshopTakes(world, db, workshop, Dk2TerrainFixture.AlarmCrateObjectId));
    }

    /// <summary>The tail of <c>0x004F5240</c>: the room's effect over a drawn tile of its chain for every nine
    /// tiles and at least once, 0x1800 up, then the second at the crate; both the maker's. Without the first
    /// nothing is drawn.</summary>
    [Theory]
    [InlineData(2, 1, 1)]
    [InlineData(3, 3, 1)]
    [InlineData(4, 4, 1)]
    [InlineData(6, 3, 2)]
    [InlineData(3, 3, 0)]
    public void AMadeCrateBurstsOverADrawnTileForEveryNineAndThenAtItself(int width, int height, int bursts)
    {
        GameDatabase basis = Db();
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values.Select(r => r.TypeId == RoomTypeId.Workshop
                ? r with { RoomEffect421Id = bursts == 0 ? (ushort)0 : (ushort)12, CreatedObjectEffectId = 49 } : r),
            basis.Creatures.Values, basis.Variables, basis.KeeperSpells.Values, objects: basis.Objects.Values, doors: basis.Doors.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        for (int i = 0; i < width * height; i++)
        {
            RoomRules.Place(db, ref world.Tile(2 + (i % width), 3 + (i / width)), db.Room(RoomTypeId.Workshop), Keeper);
        }

        CreatureState maker = Maker(db, world);
        maker.Heading = 512;
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(ManufactureRules.DoorKind, 1, 1000, default));
        world.Player(Keeper).ManufacturePoints = 995;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        var oracle = SimRandom.Restore(sim.Rng.SaveState());
        int[] chain = SlabChain.Order(world, RoomIndex.RoomAt(world, db, world.TileIndex(Bench))!);
        var expected = new List<FpPosition3>();
        for (int i = 0; i < bursts; i++)
        {
            TilePos at = world.TilePosition(chain[oracle.NextInt(chain.Length)]);
            expected.Add(new FpPosition3(new Fp32(CreatureState.CentreOf(at.X)), new Fp32(CreatureState.CentreOf(at.Y)), new Fp32(0x1800)));
        }

        sim.Run(1);

        ObjectState crate = Assert.Single(world.Objects, o => o.ObjectTypeId == Dk2TerrainFixture.WoodenDoorCrateObjectId);
        expected.Add(new FpPosition3(new Fp32(crate.PosX), new Fp32(crate.PosY), new Fp32(crate.PosZ)));
        List<ViewEffectRequest> shown = [.. sink.Events.Where(e => e.EffectRequest.HasValue).Select(e => e.EffectRequest!.Value)];
        Assert.Equal(expected, shown.Select(r => r.Position));
        Assert.Equal([.. Enumerable.Repeat(new EffectId(12), bursts), new EffectId(49)], shown.Select(r => r.EffectId));
        Assert.All(shown, r => Assert.Equal((new PlayerId(Keeper), new Dk2Angle(512)), (r.Owner, r.Heading)));
        Assert.Equal(oracle.SaveState(), sim.Rng.SaveState());
    }

    [Fact]
    public void AnOrderWrittenOntoSlotZeroAfterTheRingWrapsSetsTheCost()
    {
        var keeper = new PlayerState { ManufactureQueue = [] };
        for (int i = 0; i < ManufactureRules.QueueCapacity; i++)
        {
            ManufactureRules.Enqueue(ref keeper, new ManufactureOrder(ManufactureRules.DoorKind, 1, i == 0 ? 3000 : 1500, default));
        }

        keeper.ManufactureQueue.Clear();   // all paid: the head has moved past every slot
        Assert.Equal(0, keeper.ManufactureRingTail);
        Assert.Equal(3000, keeper.ManufactureSlotZeroCost);

        ManufactureRules.Enqueue(ref keeper, new ManufactureOrder(ManufactureRules.TrapKind, 3, 1500, default));
        Assert.Equal(1500, keeper.ManufactureSlotZeroCost);
        Assert.Equal(1, keeper.ManufactureRingTail);
    }

    [Fact]
    public void WithNothingOrderedTheManufacturerPlaysItsIdleActionAndStops()
    {
        // 63 (0x00470110): the keeper's order count player+0xA1C at zero, action 43 once, then 0.
        GameDatabase db = Db();
        db.Variables.Misc[VariableTypeId.ManufacturePointLossWhileNoWorkersPerSecond] =
            new MiscVariable(VariableTypeId.ManufacturePointLossWhileNoWorkersPerSecond, 0, 0, 0);
        WorldState world = World(db);
        CreatureState maker = Maker(db, world);

        Simulation(db, world, new ListEventSink()).Run(Second * 10);

        Assert.Equal(JobType.None, maker.CurrentJob);
        Assert.InRange(world.Player(Keeper).ManufacturePoints, 1, 399);
        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == Dk2TerrainFixture.WoodenDoorCrateObjectId);
    }

    [Fact]
    public void WithNobodyManufacturingThePointsFallByTheShippedOneASecond()
    {
        // ManufacturePointLossWhileNoWorkersPerSecond, 1 as shipped (0x004C3340).
        GameDatabase db = Db();
        db.Variables.Misc[VariableTypeId.ManufacturePointLossWhileNoWorkersPerSecond] =
            new MiscVariable(VariableTypeId.ManufacturePointLossWhileNoWorkersPerSecond, 1, 0, 0);
        WorldState world = World(db);
        world.Player(Keeper).ManufacturePoints = 3;

        Simulation(db, world, new ListEventSink()).Run(Second * 5);

        Assert.Equal(0, world.Player(Keeper).ManufacturePoints);
    }

    /// <summary>0x005066E0: an order only while the blueprints of a type outnumber its crates. The
    /// loader 0x00520F40 pushes per record, so a crate authored after the doors counts for neither:
    /// crate first gives one order, crate last two.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public void AnAuthoredDoorBlueprintCountsTheCratesLoadedBeforeIt(bool crateFirst, int orders)
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        var crate = new ObjectThing(new byte[24])
        {
            X = 3, Y = 3, ObjectId = Dk2TerrainFixture.WoodenDoorCrateObjectId, PlayerId = Keeper,
            Unknown_0008 = new byte[4],
        };
        ThingProjection.Place(world, db, crateFirst ? [crate, Door(6, 6), Door(7, 6)] : [Door(6, 6), Door(7, 6), crate]);

        // Each order keeps its own door's tile (0x005068C5); the crate stands for the first door.
        Assert.Equal(new[] { new TilePos(6, 6), new TilePos(7, 6) }.TakeLast(orders).Select(at => new ManufactureOrder(ManufactureRules.DoorKind, 1, 1000, at)),
            world.Player(Keeper).ManufactureQueue);
        Assert.Null(JobRules.Refused(world, db, db.CreatureById(MakerId), new CreatureState { OwnerPlayerId = Keeper }, JobType.Manufacture));
    }

    private static DoorThing Door(int x, int y)
    {
        return new DoorThing(new byte[20])
        {
            X = x,
            Y = y,
            DoorId = 1,
            PlayerId = Keeper,
            Flags = 0x02,
            Unknown_0011 = new byte[3],
        };
    }
}
