// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The Workshop's states 63–65 (workshop-states.md, ADR-0404).</summary>
public class WorkshopStateTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Vampire = Dk2TerrainFixture.VampireCreatureId;

    /// <summary>The Vampire with the work's art (slot 22), and a manufacture rate: with none the
    /// Manufacture hook fails and idles it (ADR-0573).</summary>
    private static GameDatabase Db()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var clip = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        foreach (int slot in new[] { 1, 20, WorkshopStep.WorkArtSlot })
        {
            slots[slot] = clip;
        }

        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Vampire ? c with { ArtSlots = slots, ManufacturePerSecond = 40 } : c),
            basis.Variables, basis.KeeperSpells.Values, objects: basis.Objects.Values, shots: basis.Shots.Values);
    }

    /// <summary>A 5×5 Workshop of the keeper's from (1,1), furnished, with an order too dear to finish.</summary>
    private static WorldState World(GameDatabase db)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 5; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Workshop), Keeper);
            }
        }

        Dk2TerrainFixture.FurnishRooms(db, world);
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(ManufactureRules.DoorKind, 1, 60_000, default));
        return world;
    }

    private static CreatureState Maker(GameDatabase db, WorldState world, TilePos at, int state = WorkshopStep.ChoosingState)
    {
        CreatureState it = world.SpawnCreature(db, Vampire, Keeper, at);
        it.CurrentJob = JobType.Manufacture;
        StatePlacement.As(it, CreatureActivity.AtWork);
        StatePlacement.Place(it, state);
        it.HeldPlace = new RoomPlace((at.Y * world.Width) + at.X, RoomCapacityRules.Units);   // the enter hook's claim
        world.Player(Keeper).ManufacturingCreatures++;   // and its count (ManufactureTests)
        return it;
    }

    private static RoomInstance Workshop(GameDatabase db, WorldState world)
    {
        return RoomIndex.Build(world, db).Single(r => r.Definition.TypeId == RoomTypeId.Workshop);
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world)
    {
        return new GameSimulation(db, world, seed: 42, [new CreatureMovementSystem(), new CreatureJobSystem()]);
    }

    [Fact]
    public void AManufacturerWalksToAMachineFacesItWorksAndChoosesAgain()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        Assert.Contains(world.Objects, o => WorkshopStep.IsMachine(o.ObjectTypeId));
        CreatureState it = Maker(db, world, new TilePos(3, 3));
        GameSimulation sim = Simulation(db, world);
        var seen = new HashSet<int>();

        for (int i = 0; i < 60 * SimulationTiming.TicksPerSecond; i++)
        {
            sim.Tick();
            seen.Add(CreatureStateTable.Get(it.Dk2StateId).IsUtility ? it.UtilityNewState : it.Dk2StateId);
        }

        Assert.Superset(new HashSet<int> { WorkshopStep.ChoosingState, WorkshopStep.AtTheMachineState, WorkshopStep.WorkingState }, seen);
        Assert.Equal(JobType.Manufacture, it.CurrentJob);
        Assert.Equal((ushort)it.StateTargetX, (ushort)(it.StateWord >> 16));
        Assert.NotEqual(0, (ushort)it.StateTargetX);
    }

    /// <summary>A maker that already stands on its machine's tile, but away from the stand point, still walks to the point
    /// (<c>0x0047040C</c>): at work it is as far from the machine as the two footprints, not further each time.</summary>
    [Fact]
    public void AMakerAlreadyOnTheMachinesTileStepsToTheStandPoint()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState it = Maker(db, world, new TilePos(3, 3));
        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 400 && it.Dk2StateId != WorkshopStep.WorkingState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(WorkshopStep.WorkingState, it.Dk2StateId);
        ObjectState machine = world.Objects.First(o => WorkshopStep.IsMachine(o.ObjectTypeId)
            && world.TilePosition(o.TileIndex) == new TilePos(it.StateTargetX >> 12, it.StateTargetY >> 12));
        int reach = ((ushort)db.ObjectById(machine.ObjectTypeId)!.Width.Raw >> 1)
            + ((ushort)db.CreatureById(it.CreatureTypeId).FootprintRadius.Raw >> 1);
        TilePos tile = it.Tile;
        (int cornerX, int cornerY) = (it.StateTargetX < CreatureState.CentreOf(tile.X) ? 0xE00 : 0x200,
            it.StateTargetY < CreatureState.CentreOf(tile.Y) ? 0xE00 : 0x200);
        (int X, int Y) target = (it.StateTargetX, it.StateTargetY);
        StatePlacement.Place(it, WorkshopStep.ChoosingState);
        it.MachineMode = 0;   // as the job's enter hook leaves it, so the maker gets its own machine again
        it.PosX = (tile.X << 12) + cornerX;
        it.PosY = (tile.Y << 12) + cornerY;
        Assert.Equal(tile, it.Tile);
        double before = Distance(it);
        for (int i = 0; i < 400 && it.Dk2StateId != WorkshopStep.WorkingState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(WorkshopStep.WorkingState, it.Dk2StateId);
        Assert.Equal(target, (it.StateTargetX, it.StateTargetY));
        Assert.True(before > reach + 0x200, $"set up {before}, reach {reach}");
        Assert.InRange(Distance(it), reach - 0x100, reach + 0x100);

        static double Distance(CreatureState c)
        {
            return Math.Sqrt(Math.Pow(c.StateTargetX - c.PosX, 2) + Math.Pow(c.StateTargetY - c.PosY, 2));
        }
    }

    [Fact]
    public void TheFinderGivesTheMachineAnotherWorksAtAsASpotBesideIt()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        RoomInstance room = Workshop(db, world);
        CreatureState first = Maker(db, world, new TilePos(3, 3));
        Assert.Equal(WorkshopStep.AtIt, WorkshopStep.Find(world, db, room, first, out ObjectState? machine, out _));
        (first.StateTargetX, first.StateTargetY) = AutoFurnitureRules.FurniturePosition(world, db, room, machine!);
        first.MachineMode = WorkshopStep.AtIt;
        foreach (ObjectState other in world.Objects.Where(o => WorkshopStep.IsMachine(o.ObjectTypeId) && o.Id != machine!.Id).ToList())
        {
            world.RemoveObject(other.Id);
        }

        CreatureState second = Maker(db, world, new TilePos(3, 3));

        byte? mode = WorkshopStep.Find(world, db, room, second, out ObjectState? found, out (int X, int Y) point);

        Assert.Equal(WorkshopStep.BesideIt, mode);
        Assert.Equal(machine!.Id, found!.Id);
        Assert.NotEqual(AutoFurnitureRules.FurniturePosition(world, db, room, machine), point);
    }

    /// <summary>The maker beside the only machine finds both places taken, one by itself: its claim is cleared and it gets
    /// its place again (<c>0x004F610A</c>-<c>0x004F6119</c>), so both makers go on working turn after turn.</summary>
    [Fact]
    public void TwoMakersShareTheOnlyMachineForGood()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        foreach (ObjectState other in world.Objects.Where(o => WorkshopStep.IsMachine(o.ObjectTypeId)).Skip(1).ToList())
        {
            world.RemoveObject(other.Id);
        }

        CreatureState first = Maker(db, world, new TilePos(1, 1)), second = Maker(db, world, new TilePos(5, 5));
        GameSimulation sim = Simulation(db, world);
        int firstWorks = 0, secondWorks = 0;
        int before = 0, beforeSecond = 0;
        for (int i = 0; i < 300 * SimulationTiming.TicksPerSecond; i++)
        {
            sim.Tick();
            firstWorks += first.Dk2StateId == WorkshopStep.WorkingState && before != WorkshopStep.WorkingState ? 1 : 0;
            secondWorks += second.Dk2StateId == WorkshopStep.WorkingState && beforeSecond != WorkshopStep.WorkingState ? 1 : 0;
            (before, beforeSecond) = (first.Dk2StateId, second.Dk2StateId);
        }

        Assert.True(firstWorks > 10 && secondWorks > 10, $"{firstWorks} {secondWorks}");
    }

    /// <summary>With the places taken by others the seeker's clear does not help: none (DK2 would search on for ever, Q936).</summary>
    [Fact]
    public void AThirdMakerAtTheOnlyMachineFindsNoPlace()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        RoomInstance room = Workshop(db, world);
        ObjectState machine = world.Objects.First(o => WorkshopStep.IsMachine(o.ObjectTypeId));
        foreach (ObjectState other in world.Objects.Where(o => WorkshopStep.IsMachine(o.ObjectTypeId) && o.Id != machine.Id).ToList())
        {
            world.RemoveObject(other.Id);
        }

        foreach (byte mode in new[] { WorkshopStep.AtIt, WorkshopStep.BesideIt })
        {
            CreatureState holder = Maker(db, world, new TilePos(2, 2));
            (holder.StateTargetX, holder.StateTargetY) = AutoFurnitureRules.FurniturePosition(world, db, room, machine);
            holder.MachineMode = mode;
        }

        CreatureState third = Maker(db, world, new TilePos(4, 4));
        third.MachineMode = WorkshopStep.BesideIt;
        Assert.Null(WorkshopStep.Find(world, db, room, third, out _, out _));
        Assert.Equal(0, third.MachineMode);
    }

    /// <summary>Starting the job clears the claim of an earlier stint (<c>0x0047B0D0</c>), so the old machine is free to
    /// its maker and to the others.</summary>
    [Fact]
    public void EnteringTheJobClearsTheMachineClaim()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState it = world.SpawnCreature(db, Vampire, Keeper, new TilePos(3, 3));
        it.CurrentJob = JobType.Manufacture;
        it.MachineMode = WorkshopStep.AtIt;
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), it, WorkshopStep.ChoosingState));
        Assert.True(it.HeldPlace.IsHeld);
        Assert.Equal(0, it.MachineMode);
    }

    [Fact]
    public void BesideAFloorMachineTheStandPointIsTheFirstFreeSide_NorthThenEast()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        RoomInstance room = Workshop(db, world);
        ObjectState machine = world.Objects.First(o => WorkshopStep.IsMachine(o.ObjectTypeId)
            && AutoFurnitureRules.WallSide(world, db, room, o.TileIndex) < 0);
        foreach (ObjectState other in world.Objects.Where(o => WorkshopStep.IsMachine(o.ObjectTypeId) && o.Id != machine.Id).ToList())
        {
            world.RemoveObject(other.Id);
        }

        (int mx, int my) = AutoFurnitureRules.FurniturePosition(world, db, room, machine);
        CreatureState worker = Maker(db, world, new TilePos(mx >> 12, my >> 12));
        (worker.StateTargetX, worker.StateTargetY, worker.MachineMode) = (mx, my, WorkshopStep.AtIt);
        CreatureState seeker = Maker(db, world, new TilePos(1, 1));
        // r = (Width / 2 + footprint / 2) × 100 / 100 (0x004F5BE0).
        int r = (((ushort)db.ObjectById(machine.ObjectTypeId)!.Width.Raw >> 1) + ((ushort)db.CreatureById(Vampire).FootprintRadius.Raw >> 1)) * 100 / 100;

        WorkshopStep.Find(world, db, room, seeker, out _, out (int X, int Y) north);
        world.SpawnCreature(db, Vampire, Keeper, new TilePos(mx >> 12, (my >> 12) - 1));   // the north side taken
        WorkshopStep.Find(world, db, room, seeker, out _, out (int X, int Y) east);

        Assert.Equal((mx, my - r), north);   // angle 0: (sin 0, -cos 0) × r
        Assert.Equal((mx + r, my), east);    // angle 0x200
    }

    [Fact]
    public void WithNoOrder63PlaysActionFortyThreeOnceAndThenGoesIdle()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        world.Player(Keeper).ManufactureQueue.Clear();
        CreatureState it = Maker(db, world, new TilePos(3, 3));
        var sim = new GameSimulation(db, world, seed: 1, [new CreatureJobSystem()]);

        sim.Run(2);
        Assert.Equal(WorkshopStep.ChoosingState, it.Dk2StateId);
        Assert.True(it.ActionUntilTick > sim.World.CurrentTick.Value);
        for (int i = 0; i < 100 && it.CurrentJob != JobType.None; i++)
        {
            sim.Tick();
        }

        Assert.Equal(JobType.None, it.CurrentJob);
    }

    [Fact]
    public void TheSeekersOwnTargetCountsAsWorked()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        RoomInstance room = Workshop(db, world);
        CreatureState it = Maker(db, world, new TilePos(3, 3));
        WorkshopStep.Find(world, db, room, it, out ObjectState? first, out _);
        (it.StateTargetX, it.StateTargetY) = AutoFurnitureRules.FurniturePosition(world, db, room, first!);
        it.MachineMode = WorkshopStep.AtIt;

        WorkshopStep.Find(world, db, room, it, out ObjectState? second, out _);

        Assert.NotEqual(first!.Id, second?.Id);
    }

    [Fact]
    public void WithNoMachineOnTheTarget64GoesTo63AndStillStartsTheWork_AsDK2Does()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState it = Maker(db, world, new TilePos(3, 3), WorkshopStep.AtTheMachineState);
        (it.StateTargetX, it.StateTargetY) = (CreatureState.CentreOf(18), CreatureState.CentreOf(18));
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 1, [new CreatureJobSystem()]);
        sim.ObserveWith(sink);

        sim.Tick();

        Assert.Contains(sink.Events, e => e.Kind == "workshop_work");
        Assert.Equal(WorkshopStep.WorkingState, it.Dk2StateId);
    }

    [Fact]
    public void TheWorkIsActionThirtyTwoSixToTwelveMorePlays()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState it = Maker(db, world, new TilePos(3, 3));
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);

        for (int i = 0; i < 400 && it.Dk2StateId != WorkshopStep.WorkingState; i++)
        {
            sim.Tick();
        }

        SimEvent work = Assert.Single(sink.Events, e => e.Kind == "workshop_work");
        int count = int.Parse(work.Detail.Split(' ')[1]["count=".Length..]);
        Assert.InRange(count, 6, 12);
    }

    [Fact]
    public void AManufacturerMovedWhileWorkingEndsTheWorkAndChoosesAgain()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState it = Maker(db, world, new TilePos(3, 3), WorkshopStep.WorkingState);
        it.ActionUntilTick = long.MaxValue;
        (it.WaitPosX, it.WaitPosY) = (it.PosX - 100, it.PosY);
        it.StateEnteredTick = -5;

        new GameSimulation(db, world, seed: 1, [new CreatureJobSystem()]).Tick();

        Assert.Equal(WorkshopStep.ChoosingState, it.Dk2StateId);
        Assert.Equal(0, it.ActionUntilTick);
    }

    // ------------------------------------------------------------------------ 70 (ADR-0402)

    /// <summary>A tile joins the room at (x, y), which stamps the rebuilt room (the type's slot +0x09).</summary>
    private static void Grow(GameDatabase db, WorldState world, RoomTypeId type, int x, int y)
    {
        RoomRules.Place(db, ref world.Tile(x, y), db.Room(type), Keeper);
        SlabChain.Changed(world, db, (y * world.Width) + x, Dk2TerrainFixture.ClaimedPath, Keeper);
    }

    [Fact]
    public void ARebuiltWorkshopSendsItsMakerTo70_WhichEndsItsWorkWaitsATurnAndGoesBackTo63()
    {
        GameDatabase db = Db();
        WorldState world = World(db);
        CreatureState it = Maker(db, world, new TilePos(3, 3), WorkshopStep.WorkingState);
        it.ActionUntilTick = long.MaxValue;
        GameSimulation sim = Simulation(db, world);
        sim.Tick();

        Grow(db, world, RoomTypeId.Workshop, 6, 3);
        var order = new List<int>();
        long? endedIn = null;
        for (int i = 0; i < 6; i++)
        {
            sim.Tick();
            // The return state ends a running action on the turns it runs (0x00496D20).
            if (it.Dk2StateId == WorkshopStep.ReturningState && it.ActionUntilTick == 0)
            {
                endedIn = 0;
            }

            order.Add(CreatureStateTable.Get(it.Dk2StateId).IsUtility ? it.UtilityNewState : it.Dk2StateId);
        }

        int back = order.IndexOf(WorkshopStep.ReturningState);
        Assert.True(back >= 0, string.Join(" ", order));
        Assert.Contains(order.Skip(back + 1), s => s is WorkshopStep.ChoosingState or WorkshopStep.AtTheMachineState);
        Assert.Equal(0, endedIn);   // 70 ends the work (0x00496D20)
    }
}
