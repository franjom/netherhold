// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The room drop <c>0x004E8DA0</c> for the rooms whose drop state is not their job's work state
/// (Q952), the Temple's take-over at the landing (Q951) and the push off a Heart's platform (Q988).</summary>
public sealed class DropRoomStateTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Ally = PlayerIds.FirstKeeper + 1;
    private const byte DroppedId = 61;
    private static readonly TilePos Rim = new TilePos(1, 3);
    private static readonly TilePos Centre = new TilePos(3, 3);
    private static readonly TilePos Aside = new TilePos(8, 3);

    private static GameDatabase Db(params JobType[] hates)
    {
        return Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = DroppedId,
            Name = "Dropped",
            HateJobs = hates,
        });
    }

    /// <summary>A 5×5 room of <paramref name="kind"/> owned by <paramref name="owner"/>, and an aisle of
    /// that owner's path beside it.</summary>
    private static WorldState World(GameDatabase db, RoomTypeId kind, byte owner = Keeper)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, (byte)1, PlayerIds.Neutral, Keeper, Ally]);
        for (int y = 1; y <= 5; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(kind), owner);
            }
        }

        for (int x = 6; x <= 9; x++)
        {
            world.Tile(x, 3).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(x, 3).OwnerPlayerId = owner;
        }

        return world;
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world, ListEventSink sink, bool stored = false)
    {
        var sim = new GameSimulation(db, world, seed: 42,
            [new HandSystem { StoredCommandPickups = stored }, new CreatureStatusSystem(), new CreatureMovementSystem(),
                new TortureSystem(), new CreatureJobSystem()]);
        sim.ObserveWith(sink);
        return sim;
    }

    /// <summary>Taken, dropped, stunned (76 to 255), and up again through 257's room drop.</summary>
    private static void DropAndGetUp(GameSimulation sim, CreatureState creature, TilePos at)
    {
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, creature.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, at)));
        sim.Tick();
        Assert.Equal(255, creature.Dk2StateId);
        for (int t = 0; t < 400 && creature.Dk2StateId is 255 or 257; t++)
        {
            sim.Tick();
        }
    }

    [Theory]
    [InlineData(RoomTypeId.Treasury, PaydayRules.ArrivingState, JobType.None)]
    [InlineData(RoomTypeId.Hatchery, EatingRules.InHatcheryState, JobType.Eat)]
    public void ACreatureGettingUpInTheRoomEntersItsDropState_AndRemembersItsJob(RoomTypeId kind, int state, JobType job)
    {
        GameDatabase db = Db();
        WorldState world = World(db, kind);
        CreatureState dropped = world.SpawnCreature(db, DroppedId, Keeper, Aside);
        dropped.DroppedToDoJob = JobType.Research;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        DropAndGetUp(sim, dropped, Rim);

        Assert.Equal(state, dropped.Dk2StateId);
        Assert.Equal(job, dropped.DroppedToDoJob);
        Assert.Contains(sink.Events, e => e.Kind == "dropped_to_room");
    }

    [Fact]
    public void AKeepersCreatureThatHatesEatingIsLeftIdleInTheHatchery_WithItsOldJob()
    {
        GameDatabase db = Db(JobType.Eat);
        WorldState world = World(db, RoomTypeId.Hatchery);
        CreatureState dropped = world.SpawnCreature(db, DroppedId, Keeper, Aside);
        dropped.DroppedToDoJob = JobType.Research;
        GameSimulation sim = Simulation(db, world, new ListEventSink());

        DropAndGetUp(sim, dropped, Rim);

        Assert.NotEqual(EatingRules.InHatcheryState, dropped.Dk2StateId);
        Assert.Equal(JobType.Research, dropped.DroppedToDoJob);
    }

    /// <summary>The Torture Chamber's arm (<c>0x004E8F66</c>-<c>0x004E8FC6</c>): a free device on another
    /// tile takes the drop state away, and a keeper's creature stands in 250.</summary>
    [Fact]
    public void ACreatureGettingUpInATortureChamberWithAFreeDeviceElsewhereStands()
    {
        GameDatabase db = Db();
        WorldState world = World(db, RoomTypeId.TortureChamber);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, world.TileIndex(Centre));
        CreatureState dropped = world.SpawnCreature(db, DroppedId, Keeper, Aside);
        GameSimulation sim = Simulation(db, world, new ListEventSink());

        DropAndGetUp(sim, dropped, Rim);

        Assert.Equal(DropLandingRules.StandingState, dropped.Dk2StateId);
    }

    /// <summary>With no free device anywhere in the room <c>0x004F2180</c> answers 0, and the arm keeps 130
    /// (<c>0x004E8F86</c>): the creature is set to 130 with job 7 remembered, and 130's handler
    /// (<c>0x00484110</c>) finds no device and idles it. Built as read; suspected DK2 defect.</summary>
    [Fact]
    public void ACreatureGettingUpInATortureChamberWithNoDeviceIsSetTo130_ThenIdles()
    {
        GameDatabase db = Db();
        WorldState world = World(db, RoomTypeId.TortureChamber);
        // A trough, not a device: the room has a place for 130's claim (its furniture count) and no device.
        world.SpawnObject(db, TortureRules.CoalsTroughObjectId, Keeper, world.TileIndex(Centre)).AutoPlaced = true;
        CreatureState dropped = world.SpawnCreature(db, DroppedId, Keeper, Aside);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        DropAndGetUp(sim, dropped, Rim);

        Assert.Equal(TortureRules.StrappingState, dropped.Dk2StateId);
        Assert.Equal(JobType.Torture, dropped.DroppedToDoJob);
        sim.Run(2);
        Assert.NotEqual(TortureRules.StrappingState, dropped.Dk2StateId);
        Assert.NotEqual(DropLandingRules.StandingState, dropped.Dk2StateId);
    }

    /// <summary>State 92 (<c>0x00463500</c>) asks nothing of hunger: a creature that never hungers, dropped
    /// in a Hatchery with a chicken, sets off for the chicken through the eating system's turn.</summary>
    [Fact]
    public void ANeverHungryCreatureDroppedInAHatcheryGoesForTheChicken()
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = DroppedId,
            Name = "Dropped",
            HungerFill = 0,
        });
        WorldState world = World(db, RoomTypeId.Hatchery);
        world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, world.TileIndex(Centre));
        CreatureState dropped = world.SpawnCreature(db, DroppedId, Keeper, Aside);
        Assert.False(CreatureHealthRules.CanGetHungry(db.CreatureById(DroppedId)));
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 42,
            [new HandSystem(), new CreatureStatusSystem(), new CreatureMovementSystem(), new CreatureEatSystem(), new CreatureJobSystem()]);
        sim.ObserveWith(sink);

        DropAndGetUp(sim, dropped, Rim);
        Assert.Equal(EatingRules.InHatcheryState, dropped.Dk2StateId);
        sim.Run(2);

        Assert.Contains(sink.Events, e => e.Kind == "chicken_chosen" && e.Detail.Contains($"creature={dropped.Id}"));
    }

    /// <summary>Job 2's handler (<c>0x004633D0</c>), asked at each idle choice for a creature dropped on a Hatchery:
    /// it starts a meal only for one that owes one and can reach a chicken, and a refusal forgets the job.</summary>
    [Theory]
    [InlineData(1, 1, true, true)]
    [InlineData(0, 1, true, false)]    // fed
    [InlineData(1, 0, true, false)]    // never hungers
    [InlineData(1, 1, false, false)]   // no chicken
    public void AnIdleCreatureGoesBackToTheHatcheryOnlyForAMealItOwes(int owed, int fill, bool stocked, bool goes)
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = DroppedId,
            Name = "Dropped",
            HungerFill = (byte)fill,
            HappyJobs = [],
        });
        WorldState world = World(db, RoomTypeId.Hatchery);
        if (stocked)
        {
            world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, world.TileIndex(Centre));
        }

        CreatureState creature = world.SpawnCreature(db, DroppedId, Keeper, Aside);
        creature.DroppedToDoJob = JobType.Eat;
        creature.HungerNeed = owed;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int t = 0; t < 2 * SimulationTiming.TicksPerSecond && creature.DroppedToDoJob == JobType.Eat
            && creature.Dk2StateId != EatingRules.FindHatcheryState; t++)
        {
            sim.Tick();
        }

        Assert.Equal(goes, creature.Dk2StateId == EatingRules.FindHatcheryState);
        Assert.Equal(goes ? JobType.Eat : JobType.None, creature.DroppedToDoJob);
        Assert.Equal(goes, sink.Events.Any(e => e.Kind == "job_taken" && e.Detail.Contains("job=Eat", StringComparison.Ordinal)));
        Assert.Equal(JobType.None, creature.CurrentJob);   // the meal is no job at a room
    }

    /// <summary>The whole of it: dropped hungry on a Hatchery, it eats what it owes and then lets the job go.</summary>
    [Fact]
    public void ACreatureDroppedHungryOnAHatcheryEatsAndThenForgetsTheJob()
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = DroppedId,
            Name = "Dropped",
            HappyJobs = [],
        });
        WorldState world = World(db, RoomTypeId.Hatchery);
        world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, world.TileIndex(Centre));
        world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, world.TileIndex(Rim));
        CreatureState dropped = world.SpawnCreature(db, DroppedId, Keeper, Aside);
        dropped.HungerNeed = 1;
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 42,
            [new HandSystem(), new CreatureStatusSystem(), new CreatureMovementSystem(), new CreatureEatSystem(), new CreatureJobSystem()]);
        sim.ObserveWith(sink);

        DropAndGetUp(sim, dropped, Rim);
        Assert.Equal(JobType.Eat, dropped.DroppedToDoJob);
        sim.Run(30 * SimulationTiming.TicksPerSecond);

        Assert.Equal(0, dropped.HungerNeed);
        Assert.Equal(JobType.None, dropped.DroppedToDoJob);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "job_taken" && e.Detail.Contains("job=Eat", StringComparison.Ordinal));
    }

    /// <summary>An ally's creature lifted by a stored pick-up and put down on the ally's own Temple pool:
    /// the Temple's query arm (<c>0x004E8ECE</c>) takes it over, so it lands in 101 with the Praying job and
    /// no stun, and 101 offers it on the pool.</summary>
    [Fact]
    public void ACreatureDroppedOnItsKeepersTemplePoolIsTakenInToPrayWithNoStun()
    {
        GameDatabase db = Db();
        WorldState world = World(db, RoomTypeId.Temple, Ally);
        world.SetAllied(Keeper, Ally, true);
        world.SetAllied(Ally, Keeper, true);
        CreatureState dropped = world.SpawnCreature(db, DroppedId, Ally, Aside);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink, stored: true);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, dropped.Id)));
        Assert.True(dropped.InHand);
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Centre)));
        sim.Tick();

        Assert.Equal(TempleStep.EnteringState, dropped.Dk2StateId);
        Assert.Equal(JobType.Praying, dropped.DroppedToDoJob);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "dropped_stunned");
        sim.Run(2);
        Assert.Null(world.CreatureById(dropped.Id));
    }

    /// <summary>The keeper's own creature dropped into its own Temple's pool is not offered at the drop (ADR-0847,
    /// owner 2026-12-17): it lands with no stun, the floor-slot arm (<c>0x004E8ECE</c>, <c>0x0046F173</c>,
    /// <c>0x0046F18A</c>) puts it in 101 with Praying remembered, and 101 offers it the turn after with the
    /// offering's sound (<c>0x004729FB</c>). A keeper's worker takes 76's worker switch to 101 with no job.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AKeepersOwnCreatureDroppedInItsTemplePoolLandsIn101AndIsOfferedThere(bool imp)
    {
        GameDatabase db = Db();
        WorldState world = World(db, RoomTypeId.Temple);
        CreatureState dropped = world.SpawnCreature(db, imp ? Dk2TerrainFixture.ImpCreatureId : DroppedId, Keeper, Aside);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 42,
            [new HandSystem(), new CreatureStatusSystem(), new ImpTaskSystem(), new CreatureMovementSystem(), new CreatureJobSystem()]);
        sim.ObserveWith(sink);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, dropped.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Centre)));
        Assert.NotNull(world.CreatureById(dropped.Id));
        Assert.DoesNotContain(sink.Events, e => e.Kind.StartsWith("sacrifice_", StringComparison.Ordinal));
        sim.Tick();

        Assert.Equal(TempleStep.EnteringState, dropped.Dk2StateId);
        Assert.Equal(imp ? JobType.None : JobType.Praying, dropped.DroppedToDoJob);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "dropped_stunned");
        sim.Run(2);
        Assert.Null(world.CreatureById(dropped.Id));
        Assert.Contains(sink.Events, e => e.Kind == "sacrificed_in_pool" && e.Detail.Contains($"creature={dropped.Id} "));
        Assert.Contains(sink.Events, e => e.ThingSound is { Event: ThingSoundEvent.Sacrificed });
    }

    /// <summary>The room drop refuses a keeper's creature that hates the room's job (<c>0x004E8FD2</c>-<c>0x004E901F</c>):
    /// one that hates Praying, dropped in its own pool, is left in 1, not stunned and not offered. Through the
    /// production systems.</summary>
    [Fact]
    public void AKeepersCreatureThatHatesPrayingIsNotTakenIntoItsPool()
    {
        GameDatabase db = Db(JobType.Praying);
        WorldState world = World(db, RoomTypeId.Temple);
        CreatureState dropped = world.SpawnCreature(db, DroppedId, Keeper, Aside);
        (GameSimulation sim, ListEventSink sink) = Production(db, world);

        DropOn(sim, dropped, Centre);

        Assert.NotEqual(TempleStep.EnteringState, dropped.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "dropped_stunned");
        sim.Run(3);
        Assert.NotNull(world.CreatureById(dropped.Id));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "sacrificed_in_pool");
    }

    /// <summary>A full Temple refuses the enter hook's claim (ADR-0309): the room drop leaves a creature in 1, and
    /// 76's worker switch, its 101 refused, sends a worker on (<c>0x0046F152</c>); neither is offered.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFullTempleTakesNoDroppedCreatureIn(bool imp)
    {
        GameDatabase db = Db();
        WorldState world = World(db, RoomTypeId.Temple);
        RoomInstance temple = RoomIndex.RoomAt(world, db, world.TileIndex(Centre))!;
        Assert.True(AutoFurnitureRules.TryTotalCapacity(world, temple, out int capacity));
        for (int i = 0; i < capacity / RoomCapacityRules.Units; i++)
        {
            world.SpawnCreature(db, DroppedId, Keeper, new TilePos(9, 3)).HeldPlace =
                new RoomPlace(temple.TileIndices[0], RoomCapacityRules.Units);
        }

        Assert.False(RoomCapacityRules.HasRoom(world, db, temple));
        CreatureState dropped = world.SpawnCreature(db, imp ? Dk2TerrainFixture.ImpCreatureId : DroppedId, Keeper, Aside);
        (GameSimulation sim, ListEventSink sink) = Production(db, world);

        DropOn(sim, dropped, Centre);

        Assert.NotEqual(TempleStep.EnteringState, dropped.Dk2StateId);
        sim.Run(3);
        Assert.NotNull(world.CreatureById(dropped.Id));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "sacrificed_in_pool");
    }

    private static (GameSimulation, ListEventSink) Production(GameDatabase db, WorldState world)
    {
        var sim = new GameSimulation(db, world, seed: 42, SimulationSystems.Default());
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, sink);
    }

    /// <summary>Taken, dropped, and the landing turn.</summary>
    private static void DropOn(GameSimulation sim, CreatureState creature, TilePos at)
    {
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, creature.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, at)));
        sim.Tick();
    }

    /// <summary>76's first turn on a Heart's inner 3×3: a velocity of 0x8000 away from the Heart, along the
    /// table bearing; an evil worker is left alone (<c>0x0046EAE7</c>-<c>0x0046EC1F</c>).</summary>
    [Theory]
    [InlineData(false, -DropLandingRules.HeartPushSpeed)]
    [InlineData(true, 0)]
    public void ACreatureLandingWestOfTheHeartIsPushedWest_ButNotAnImp(bool imp, int expectedX)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, (byte)1, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 5; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.DungeonHeart), Keeper);
            }
        }

        CreatureState creature = world.SpawnCreature(db, imp ? Dk2TerrainFixture.ImpCreatureId : Dk2TerrainFixture.GoblinCreatureId,
            Keeper, new TilePos(2, 3));
        new GameSimulation(db, world, 1, [new Push(creature)]).Tick();

        Assert.Equal(expectedX, creature.PhysicalVelocityX);
        Assert.Equal(0, creature.PhysicalVelocityY);
    }

    /// <summary>Byte <c>+0xC</c> is 0xFF only with all eight neighbours of the room's terrain and owner
    /// (<c>0x004EFDE0</c>), which <c>Room_IsFloorSlot</c> tests (<c>0x00454125</c>): an L-shaped Prison's inner
    /// corner is rim, so it holds one cell and one attraction fewer than four neighbours would give.</summary>
    [Fact]
    public void AnLShapedPrisonsInnerCornerIsNotACell()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, (byte)1, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 6; y++)
        {
            for (int x = 1; x <= 6; x++)
            {
                if (x < 4 || y > 3)
                {
                    RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), Keeper);
                }
            }
        }

        RoomInstance prison = RoomIndex.Build(world, db).Single(r => r.Definition.TypeId == RoomTypeId.Prison);
        int innerCorner = world.TileIndex(new TilePos(3, 4));

        Assert.False(prison.IsInterior(innerCorner));
        Assert.False(AutoFurnitureRules.IsFloorSlot(world, prison, innerCorner));
        // (2,2) to (2,5), (3,5), (4,5) and (5,5); four neighbours would add (3,4).
        Assert.Equal(7, prison.InteriorTileCount);
        Assert.Equal(8, PrisonRules.Capacity(prison));
    }

    /// <summary>What stands round the Heart a creature is pushed off.</summary>
    public enum HeartSurroundings
    {
        Floor,
        Creatures,
        Rock,
    }

    /// <summary>A computer keeper's creature goes down on its own live Heart (<c>0x004FE22E</c>, <c>0x004FF530</c>; the owner's
    /// choice, 2026-12-30) and is pushed off: from each of the nine tiles it is outside the platform's disk within five turns,
    /// never enters it again and never stands in rock.</summary>
    [Theory]
    [InlineData(HeartSurroundings.Floor)]
    [InlineData(HeartSurroundings.Creatures)]
    [InlineData(HeartSurroundings.Rock)]
    public void AComputerKeepersCreatureIsPushedOffItsOwnHeart(HeartSurroundings around)
    {
        const float radius = 1.5f;
        for (int at = 0; at < 9; at++)
        {
            GameDatabase db = Dk2TerrainFixture.Database();
            WorldState world = HeartWorld(db, around);
            CreatureState goblin = HeldGoblin(db, world);
            (GameSimulation sim, ListEventSink sink) = Production(db, world);

            sim.Tick(InputFrame.Of(DropCommand.ByComputerKeeper(Keeper, new TilePos(4 + (at % 3), 4 + (at / 3)))));
            Assert.Empty(world.Player(Keeper).Hand);
            sim.Run(5);
            Assert.Contains(sink.Events, e => e.Kind == "pushed_off_heart");
            for (int turn = 0; turn < 100; turn++)
            {
                float x = (goblin.PosX / 4096f) - 5.5f, y = (goblin.PosY / 4096f) - 5.5f;
                Assert.True((x * x) + (y * y) >= radius * radius, $"tile {at}, turn {turn}: {x}, {y}");
                Assert.False(db.TerrainById(world.Tile(goblin.Tile).TerrainId).IsSolid);
                sim.Tick();
            }
        }
    }

    /// <summary>A computer keeper's Imp, which nothing pushes (<c>0x0046EB02</c>), goes down on the Heart's centre only, the one
    /// Heart tile DK2's two drops name (player <c>+0xB43</c>); there it is given back for its mana (<c>0x0046F0BE</c>, state 71),
    /// so none is left standing on the platform.</summary>
    [Theory]
    [InlineData(5, 5, true)]
    [InlineData(4, 4, false)]
    public void AComputerKeepersImpIsGivenBackAtItsOwnHeartsCentre(int x, int y, bool given)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = HeartWorld(db, HeartSurroundings.Floor);
        CreatureState imp = Held(db, world, Dk2TerrainFixture.ImpCreatureId);
        imp.GoldHeld = 75;
        (GameSimulation sim, ListEventSink sink) = Production(db, world);

        sim.Tick(InputFrame.Of(DropCommand.ByComputerKeeper(Keeper, new TilePos(x, y))));
        sim.Run(5);

        Assert.DoesNotContain(world.Objects, o => o.GoldHeld == 75); // spent, not spilled (0x004592FF)
        Assert.Equal(given, world.CreatureById(imp.Id) is null);
        Assert.Equal(given, sink.Events.Any(e => e.Kind == "worker_given_back"));
        Assert.Equal(given ? 1 : 0, world.Player(Keeper).Statistics.OwnCreaturesKilled); // Q2468
        Assert.Equal(given ? 0 : 1, world.Player(Keeper).Hand.Count);
    }

    /// <summary>A person's Hand is refused the same Heart (ADR-0830).</summary>
    [Fact]
    public void APersonsCreatureStaysInTheHandOverItsOwnHeart()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = HeartWorld(db, HeartSurroundings.Floor);
        HeldGoblin(db, world);
        (GameSimulation sim, _) = Production(db, world);

        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(5, 5))));

        Assert.Single(world.Player(Keeper).Hand);
    }

    private static CreatureState HeldGoblin(GameDatabase db, WorldState world)
    {
        return Held(db, world, Dk2TerrainFixture.GoblinCreatureId);
    }

    private static CreatureState Held(GameDatabase db, WorldState world, byte type)
    {
        CreatureState creature = world.SpawnCreature(db, type, Keeper, new TilePos(3, 3));
        creature.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(creature));
        return creature;
    }

    /// <summary>A Heart on (3, 3) to (7, 7) in rock, with a ring of floor unless <paramref name="around"/> is rock.</summary>
    private static WorldState HeartWorld(GameDatabase db, HeartSurroundings around)
    {
        const int size = 12;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(Dk2TerrainFixture.Rock, 0, 0, 0));
        var world = WorldState.FromMap(db, new LevelMap(size, size, tiles), [(byte)0, (byte)1, PlayerIds.Neutral, Keeper]);
        int margin = around == HeartSurroundings.Rock ? 0 : 1;
        for (int y = 3 - margin; y <= 7 + margin; y++)
        {
            for (int x = 3 - margin; x <= 7 + margin; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = Keeper;
            }
        }
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 3; x <= 7; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.DungeonHeart), Keeper);
            }
        }
        if (around == HeartSurroundings.Creatures)
        {
            for (int y = 3; y <= 7; y++)
            {
                for (int x = 3; x <= 7; x++)
                {
                    if (x is 3 or 7 || y is 3 or 7)
                    {
                        world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(x, y));
                    }
                }
            }
        }
        return world;
    }

    private sealed class Push : ISimulationSystem
    {
        private readonly CreatureState _creature;

        public Push(CreatureState creature)
        {
            _creature = creature;
        }

        public string Name
        {
            get
            {
                return "heart push test";
            }
        }

        public void Execute(SimulationContext context)
        {
            DropLandingRules.PushOffTheHeart(context, Name, _creature);
        }
    }
}
