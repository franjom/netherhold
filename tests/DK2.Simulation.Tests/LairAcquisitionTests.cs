// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>
/// How a creature gets a bed: a room chosen by distance, a walk, and a tile
/// chosen on arrival (ADR-0060; <c>docs/research/lair-acquisition.md</c> §4,
/// §5). Every test here is on the fixture map — a 3×3 claimed room at (1..3,
/// 1..3) in rock — with corridors and lairs painted onto the rock as needed,
/// so that reach is a real thing a test can take away.
///
/// <para>A Goblin walks 0.7 tiles a second, so a tile is about 29 ticks and the
/// five-tile corridor most of these use is about seven seconds.</para>
/// </summary>
public class LairAcquisitionTests
{
    private const byte Keeper = 3;
    private const byte GoblinId = 7;
    private const int Second = SimulationTiming.TicksPerSecond;

    /// <summary>
    /// A creature of the other side, for the alignment preference. Synthetic:
    /// a Goblin with <c>IsEvil</c> swapped for <c>IsGood</c>, because the
    /// fixture transcribes no hero and one test needs one. Not a claim about
    /// any shipped record.
    /// </summary>
    private const byte HeroId = 40;

    private static CreatureDef Hero()
    {
        return Dk2TerrainFixture.Goblin() with
        {
            Name = "Test Hero",
            CreatureId = HeroId,
            Flags = CreatureFlags.IsGood | CreatureFlags.CanWalkOnWater,
        };
    }

    private static GameDatabase Db
    {
        get
        {
            return Dk2TerrainFixture.Database(Hero());
        }
    }

    private static WorldState World(GameDatabase db)
    {
        return WorldState.FromMap(
        db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
    }

    private static GameSimulation Walking(
        GameDatabase db, WorldState world, ListEventSink? sink = null, ulong seed = 42)
    {
        var sim = new GameSimulation(db, world, seed, [
            new CreatureStatusSystem(), new CreatureMovementSystem(), new CreatureSleepSystem(), new RequestedLairAttempt(),
        ]);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    private static void Lair(GameDatabase db, WorldState world, int x, int y)
    {
        ref TileState tile = ref world.Tile(x, y);
        RoomRules.Place(db, ref tile, db.Room(RoomTypeId.Lair), Keeper);
    }

    private static void Lair(GameDatabase db, WorldState world, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Lair(db, world, x, y);
            }
        }
    }

    /// <summary>Claimed floor along row <paramref name="y"/>, leaving lair tiles alone.</summary>
    private static void Corridor(WorldState world, int y, int x0, int x1)
    {
        for (int x = x0; x <= x1; x++)
        {
            ref TileState tile = ref world.Tile(x, y);
            if (tile.TerrainId == Dk2TerrainFixture.LairTerrain)
            {
                continue;
            }

            tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
            tile.OwnerPlayerId = Keeper;
        }
    }

    private static int Index(WorldState world, int x, int y)
    {
        return (y * world.Width) + x;
    }

    private static int IndexOf(IReadOnlyList<SimEvent> events, Func<SimEvent, bool> match)
    {
        for (int i = 0; i < events.Count; i++)
        {
            if (match(events[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static int LastIndexOf(IReadOnlyList<SimEvent> events, Func<SimEvent, bool> match)
    {
        for (int i = events.Count - 1; i >= 0; i--)
        {
            if (match(events[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static TilePos BedOf(WorldState world, GameDatabase db, CreatureState creature)
    {
        int index = LairRules.BedTileIndex(world, db, creature);
        Assert.True(index >= 0, "no bed");
        return new TilePos(index % world.Width, index / world.Width);
    }

    /// <summary>The standard layout: a corridor east from the room to a 3×3 lair at (6..8, 1..3).</summary>
    private static void CorridorToA3x3Lair(GameDatabase db, WorldState world)
    {
        Corridor(world, 2, 4, 5);
        Lair(db, world, 6, 1, 8, 3);
    }

    // ---- no remote acquisition --------------------------------------------

    [Fact]
    public void ABedlessIdleCreatureWalksToTheLairAndBedsDownWhereItArrives()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        GameSimulation sim = Walking(db, world, events);

        // The first tick decides and sets off. Nothing is claimed from here.
        sim.Run(1);
        Assert.Equal(CreatureActivity.SeekingLair, goblin.Activity);
        Assert.False(LairRules.HasBed(world, db, goblin));
        Assert.Empty(world.Objects);
        Assert.True(goblin.HasRoute);

        sim.Run(Second * 15);

        // This seeded room-point draw selects (8,1), where the arriving creature makes its bed.
        Assert.Equal(new TilePos(8, 1), BedOf(world, db, goblin));
        Assert.Equal(new TilePos(8, 1), goblin.Tile);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);

        SimEvent sought = Assert.Single(events.Events, e => e.Kind == "lair_sought");
        Assert.Contains("to=(8,1)", sought.Detail);
        Assert.Contains("preferred", sought.Detail);
        Assert.Single(events.Events, e => e.Kind == "bed_claimed");
    }

    [Fact]
    public void TheIdleDecisionGoesForALairBeforeAnyJob_EvenInsideTheSleepSystemsRetryWait()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        // Hold the genuine sleep-need retry shut; state89's acquisition is independent.
        goblin.SleepDebtTicks = 1;
        goblin.NextSleepTryTick = new GameTick(100);
        var sim = new GameSimulation(db, world, 42, [
            new CreatureMovementSystem(), new CreatureSleepSystem(), new CreatureJobSystem(),
        ]);
        sim.ObserveWith(events);

        // State 89's step 5 (0x004778E0): the idle decision itself tries for the lair, before
        // the dropped job and the chooser, so the very first decision sets off (ADR-0328): 1 hands
        // over to 89 on the first turn, and 89 sets off on the second (ADR-0574).
        sim.Run(2);
        Assert.Equal(CreatureActivity.SeekingLair, goblin.Activity);
        Assert.DoesNotContain(events.Events, e => e.Kind == "job_taken");
        Assert.Contains(events.Events, e => e.Kind == "lair_sought" && e.System == "CreatureJob");

        sim.Run(Second * 15);
        Assert.Equal(new TilePos(8, 1), BedOf(world, db, goblin));
    }

    [Fact]
    public void AnUnhappyCreatureInsideItsChoosersGateStillGoesForALair_AsStateEightyNineIsNotGated()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.Anger[AngerBucket.Lair] = CreatureAngerRules.UnhappyAt(db.CreatureById(GoblinId)) + 1;
        Assert.Equal(CreatureMood.Unhappy, CreatureAngerRules.MoodOf(db.CreatureById(GoblinId), goblin));
        // The unhappy chooser's gate and the genuine sleep-need retry are both shut.
        goblin.LastUnhappyChoiceTick = world.CurrentTick.Value + 1;
        goblin.SleepDebtTicks = 1;
        goblin.NextSleepTryTick = new GameTick(100);
        var sim = new GameSimulation(db, world, 42, [
            new CreatureMovementSystem(), new CreatureSleepSystem(), new CreatureJobSystem(),
        ]);
        sim.ObserveWith(events);

        // 1 hands over to 89 (ADR-0574); 89's lair step, outside any gate, sets off the next turn.
        sim.Run(2);
        Assert.Equal(CreatureActivity.SeekingLair, goblin.Activity);
        Assert.DoesNotContain(events.Events, e => e.Kind == "job_taken");
    }

    [Fact]
    public void ALairItCannotWalkToIsNotALairItCanUse()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        // A lair three tiles into solid rock, with no way through.
        Lair(db, world, 7, 2);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        Walking(db, world, events).Run(Second * 5);

        Assert.False(LairRules.HasBed(world, db, goblin));
        Assert.Empty(world.Objects);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Contains(events.Events, e =>
            e.Kind == "lair_attempt_failed" && e.Detail.Contains("reason=lair_unreachable"));
        Assert.DoesNotContain(events.Events, e => e.Kind == "lair_sought");
    }

    [Fact]
    public void ATiredBedlessCreatureRetriesAFailedNeedEveryFourTurns()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        // No lair at all.
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.SleepDebtTicks = 1;
        goblin.NextSleepTryTick = GameTick.Zero;
        var sim = new GameSimulation(db, world, 42, [new CreatureSleepSystem()]);
        sim.ObserveWith(events);
        sim.Run(120);

        // A genuine sleep need retries at ticks0,4,...116, independently of idle choices.
        Assert.Equal(120 / NeedRules.RetryTurns,
            events.Events.Count(e => e.Kind == "lair_attempt_failed"));
        Assert.All(events.Events.Where(e => e.Kind == "lair_attempt_failed"),
            e => Assert.Contains("reason=no_lair", e.Detail));
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
    }

    // ---- which room ---------------------------------------------------------

    [Fact]
    public void TheNearestReachableLairWithAFreeSlotIsChosenAndAFullOneIsPassedOver()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        // Two one-tile lairs down one corridor. The nearer is full.
        Corridor(world, 2, 4, 8);
        Lair(db, world, 4, 2);
        Lair(db, world, 8, 2);

        CreatureState lodger = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(4, 2));
        LairRules.PlaceBed(world, db, lodger, Index(world, 4, 2));

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        Walking(db, world, events).Run(Second * 15);

        Assert.Equal(new TilePos(8, 2), BedOf(world, db, goblin));

        SimEvent sought = Assert.Single(events.Events, e => e.Kind == "lair_sought");
        Assert.Contains("to=(8,2)", sought.Detail);
        Assert.Contains("candidates=1", sought.Detail);
    }

    /// <summary>The finder asks the creature's own route with its door rules (<c>0x004E04D9</c>, options 0x80): a nearer
    /// Lair behind a locked door is passed over for a farther one.</summary>
    [Theory]
    [InlineData(0, 6)]
    [InlineData(3, 2)]
    public void ALairBehindALockedDoorIsPassedOver(byte lockMode, int x)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Corridor(world, 2, 4, 5);
        Lair(db, world, 6, 2);
        for (int y = 4; y < 8; y++)
        {
            world.Tile(2, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(2, y).OwnerPlayerId = Keeper;
        }

        Lair(db, world, 2, 8);
        world.Tile(5, 2).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(5, 2).OwnerPlayerId = Keeper;
        ThingProjection.Place(world, db, [new DoorThing(new byte[20]) { X = 5, Y = 2, PlayerId = Keeper, DoorId = 1, Unknown_0011 = new byte[3] }]);
        world.Doors[0].LockMode = lockMode;
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 2));
        var events = new ListEventSink();

        Walking(db, world, events).Run(1);

        Assert.Equal(7, goblin.Dk2StateId);
        SimEvent sought = Assert.Single(events.Events, e => e.Kind == "lair_sought");
        Assert.Contains($"to=({x},{(x == 6 ? 2 : 8)})", sought.Detail);
    }

    /// <summary>Of two Lairs at one distance the newer is taken (<c>0x004E0533</c>, a strict comparison down a list that
    /// takes new rooms in front).</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void OfTwoLairsAtOneDistanceTheNewerIsTaken(bool leftLast, bool hatedCompany)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Corridor(world, 2, 4, 8);
        foreach (int x in new[] { 4, 8 })
        {
            Lair(db, world, x, 1, x, 2);
            world.Tile(x, 1).RoomListPosition = world.Tile(x, 2).RoomListPosition = new RoomListPosition(leftLast == (x == 4) ? 2 : 1);
            if (hatedCompany)
            {
                CreatureState hero = world.SpawnCreature(db, HeroId, Keeper, new TilePos(x, 1));
                LairRules.PlaceBed(world, db, hero, Index(world, x, 1));
            }
        }

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(6, 2));
        var events = new ListEventSink();

        Walking(db, world, events).Run(1);

        SimEvent sought = Assert.Single(events.Events, e => e.Kind == "lair_sought" && e.Detail.Contains($"creature={goblin.Id} "));
        Assert.Contains(leftLast ? "to=(4," : "to=(8,", sought.Detail);
    }

    [Fact]
    public void TheLairNearestByItsFirstSlabIsChosenOverTheOneNearestByCentre()
    {
        // Q1824: DK2 ranks Lairs by distance to each room's first slab
        // (004E0470, 0x004E04F7-0x004E0528), not its bounding-box centre. This
        // layout makes the two rankings disagree: room A's centre (6,2) lies
        // 16 square tiles from the creature, while its first slab (4,1) lies
        // 5; room B's centre is its first slab (3,5), 10 square tiles away.
        // The old centre metric chose B; the first-slab metric must choose A.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        Lair(db, world, 4, 1, 8, 3);
        Lair(db, world, 3, 5, 3, 6);
        Corridor(world, 4, 3, 3);

        RoomInstance roomA = RoomIndex.RoomAt(world, db, Index(world, 4, 1))!;
        RoomInstance roomB = RoomIndex.RoomAt(world, db, Index(world, 3, 5))!;

        // Two distinct free Lairs, each with its first slab where the layout says.
        Assert.NotSame(roomA, roomB);
        Assert.Equal(15, roomA.TileCount);
        Assert.Equal(2, roomB.TileCount);
        Assert.True(LairRules.HasFreeSlot(world, db, roomA));
        Assert.True(LairRules.HasFreeSlot(world, db, roomB));
        Assert.Equal(new TilePos(4, 1), world.TilePosition(SlabChain.FirstSlab(world, roomA)));
        Assert.Equal(new TilePos(3, 5), world.TilePosition(SlabChain.FirstSlab(world, roomB)));

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        Walking(db, world, events).Run(Second * 15);

        // The bed must stand in A, on whatever tile the room-point draw picks.
        TilePos bed = BedOf(world, db, goblin);
        Assert.True(roomA.Contains(Index(world, bed.X, bed.Y)));

        SimEvent sought = Assert.Single(events.Events, e => e.Kind == "lair_sought");
        Assert.Contains("preferred", sought.Detail);
    }

    [Fact]
    public void ALairHoldingABedOfTheOtherSideIsPassedOverForAFartherOne()
    {
        // Q151. The near lair has a free tile and a Goblin's bed in it; a hero
        // walks past it to the far one. A Goblin in the same dungeon does not.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        Corridor(world, 2, 4, 8);
        Lair(db, world, 4, 1, 4, 2);
        Lair(db, world, 8, 2);

        CreatureState lodger = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(4, 1));
        LairRules.PlaceBed(world, db, lodger, Index(world, 4, 1));

        CreatureState hero = world.SpawnCreature(db, HeroId, Keeper, new TilePos(2, 2));
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 3));
        Walking(db, world, events).Run(Second * 15);

        Assert.Equal(new TilePos(8, 2), BedOf(world, db, hero));
        Assert.Equal(new TilePos(4, 2), BedOf(world, db, goblin));

        SimEvent heroSought = Assert.Single(events.Events,
            e => e.Kind == "lair_sought" && e.Detail.Contains($"creature={hero.Id} "));
        Assert.Contains("to=(8,2)", heroSought.Detail);
        Assert.Contains("preferred", heroSought.Detail);
        Assert.Contains("candidates=2", heroSought.Detail);
    }

    [Fact]
    public void WithNoBetterLairTheOtherSidesBedIsToleratedRatherThanGoingWithout()
    {
        // The fallback half of Q151: the preference is a preference.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        Corridor(world, 2, 4, 4);
        Lair(db, world, 4, 1, 4, 2);

        CreatureState lodger = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(4, 1));
        LairRules.PlaceBed(world, db, lodger, Index(world, 4, 1));

        CreatureState hero = world.SpawnCreature(db, HeroId, Keeper, new TilePos(2, 2));
        Walking(db, world, events).Run(Second * 10);

        Assert.Equal(new TilePos(4, 2), BedOf(world, db, hero));
        SimEvent sought = Assert.Single(events.Events, e => e.Kind == "lair_sought");
        Assert.Contains("fallback", sought.Detail);
    }

    // ---- which tile: decided on arrival ------------------------------------

    [Fact]
    public void OccupancyIsDecidedOnArrivalAndATileTakenMidWalkSendsItNextDoor()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        GameSimulation sim = Walking(db, world, events);
        sim.Run(1);
        Assert.Equal(CreatureActivity.SeekingLair, goblin.Activity);

        // While it walks, somebody else's bed lands on the very tile it is
        // heading for.
        CreatureState lodger = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(8, 3));
        LairRules.PlaceBed(world, db, lodger, Index(world, 8, 1));

        sim.Run(Second * 15);

        // North-west lies outside the room; west is the first valid free neighbour.
        Assert.Equal(new TilePos(7, 1), BedOf(world, db, goblin));
        SimEvent found = Assert.Single(events.Events, e => e.Kind == "lair_tile_found");
        Assert.Contains("taken=(8,1)", found.Detail);
        Assert.Contains("to=(7,1)", found.Detail);
        Assert.Contains("how=neighbour", found.Detail);
        Assert.Single(events.Events, e => e.Kind == "lair_sought");
    }

    [Fact]
    public void TheNeighbourRingIsWalkedInTheOriginalsOrder()
    {
        // (−1,−1), (−1,0), (−1,+1), (0,+1), (+1,+1), (+1,0), (+1,−1), (0,−1):
        // from the north-west corner down the west side, along the south, up
        // the east, ending due north. Read from the binary's own offset table.
        GameDatabase db = Db;
        WorldState world = World(db);
        Lair(db, world, 6, 1, 8, 3);
        RoomInstance room = RoomIndex.RoomAt(world, db, Index(world, 7, 2))!;
        var rng = new SimRandom(1);

        TilePos[] expected =
        [
            new TilePos(6, 1), new TilePos(6, 2), new TilePos(6, 3), new TilePos(7, 3),
            new TilePos(8, 3), new TilePos(8, 2), new TilePos(8, 1), new TilePos(7, 1),
        ];

        // Take the centre, then each tile as it is found, and watch the order
        // the ring yields them in.
        world.SpawnObject(db, Dk2TerrainFixture.GoblinBedObjectId, Keeper, Index(world, 7, 2));
        foreach (TilePos next in expected)
        {
            Assert.True(LairRules.TryFindFreeTile(
                world, db, room, new TilePos(7, 2), Keeper, rng,
                out int found, out LairRules.TileFound how));
            Assert.Equal(LairRules.TileFound.Neighbour, how);
            Assert.Equal(next, new TilePos(found % world.Width, found / world.Width));
            world.SpawnObject(db, Dk2TerrainFixture.GoblinBedObjectId, Keeper, found);
        }

        // Nine beds on nine tiles: nothing left, and the walk says so.
        Assert.False(LairRules.TryFindFreeTile(
            world, db, room, new TilePos(7, 2), Keeper, rng, out int none, out LairRules.TileFound how2));
        Assert.Equal(-1, none);
        Assert.Equal(LairRules.TileFound.None, how2);
    }

    [Fact]
    public void WhenTheRingIsFullTheRoomWalkStartsAtARandomTileAndTheSameSeedGivesTheSameTile()
    {
        // A 1×7 lair with the middle three taken: nothing underfoot, nothing
        // next door, so the search walks the room from a random start.
        GameDatabase db = Db;
        WorldState world = World(db);
        Lair(db, world, 4, 2, 10, 2);
        RoomInstance room = RoomIndex.RoomAt(world, db, Index(world, 7, 2))!;
        foreach (int x in new[] { 6, 7, 8 })
        {
            world.SpawnObject(db, Dk2TerrainFixture.GoblinBedObjectId, Keeper, Index(world, x, 2));
        }

        Assert.True(LairRules.TryFindFreeTile(
            world, db, room, new TilePos(7, 2), Keeper, new SimRandom(42),
            out int first, out LairRules.TileFound how));
        Assert.True(LairRules.TryFindFreeTile(
            world, db, room, new TilePos(7, 2), Keeper, new SimRandom(42),
            out int again, out _));

        Assert.Equal(LairRules.TileFound.Walk, how);
        Assert.Equal(first, again);
        Assert.Contains(first, new[] { 4, 5, 9, 10 }.Select(x => Index(world, x, 2)));
    }

    [Fact]
    public void TwoCreaturesMayHeadForTheSameRoomAndBothGetBedsOnDifferentTiles()
    {
        // Force the same first slab for both point draws: occupancy is decided on arrival.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState first = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        CreatureState second = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 2));
        var sim = new GameSimulation(db, world, new SimRandom(new FirstSlabRandom()), [
            new CreatureMovementSystem(), new CreatureSleepSystem(), new RequestedLairAttempt(),
        ]);
        sim.ObserveWith(events);
        sim.Run(Second * 20);

        Assert.Equal(new TilePos(6, 1), BedOf(world, db, first));
        Assert.Equal(new TilePos(6, 2), BedOf(world, db, second));
        Assert.Equal(2, events.Events.Count(e => e.Kind == "lair_sought"));
        Assert.Single(events.Events, e => e.Kind == "lair_tile_found");

        // Two beds, two owners, no duplicates and nothing dangling.
        Assert.Equal(2, world.Objects.Count);
        foreach (ObjectState bed in world.Objects)
        {
            Assert.True(LairRules.IsBed(db, bed));
            Assert.NotNull(world.CreatureById(bed.CreatureId));
        }
        Assert.Equal(1, world.Objects.Count(o => o.CreatureId == first.Id));
        Assert.Equal(1, world.Objects.Count(o => o.CreatureId == second.Id));
    }

    // ---- failing on arrival, and what comes after ---------------------------

    [Fact]
    public void ARoomFoundFullOnArrivalFallsThroughAndTheFreedTileIsTakenAtALaterDecision()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        Corridor(world, 2, 4, 6);
        Lair(db, world, 7, 2);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        GameSimulation sim = Walking(db, world, events);
        sim.Run(1);
        Assert.Equal(CreatureActivity.SeekingLair, goblin.Activity);

        // The only tile is taken while it walks.
        CreatureState lodger = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(7, 2));
        LairRules.PlaceBed(world, db, lodger, Index(world, 7, 2));

        sim.Run(Second * 15);

        // Arrived, found nothing, gave up — idle, not stuck in the state and
        // not spinning on it.
        Assert.False(LairRules.HasBed(world, db, goblin));
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Contains(events.Events, e =>
            e.Kind == "lair_attempt_failed" && e.Detail.Contains("reason=lair_full"));
        int attemptsSoFar = events.Events.Count(e => e.Kind == "lair_attempt_failed");
        Assert.Equal(1, attemptsSoFar);

        // The lodger goes; the tile is free again; the next idle decision
        // takes it.
        LairRules.ReleaseBed(world, db, lodger);
        world.RemoveCreature(lodger.Id);
        sim.Systems.OfType<RequestedLairAttempt>().Single().Requested = true;
        sim.Run(Second * 5);

        Assert.Equal(new TilePos(7, 2), BedOf(world, db, goblin));
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
    }

    [Fact]
    public void SellingTheDestinationMidWalkEndsTheAttemptCleanly()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        Corridor(world, 2, 4, 6);
        Lair(db, world, 7, 2);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        GameSimulation sim = Walking(db, world, events);
        sim.Run(1);
        Assert.Equal(CreatureActivity.SeekingLair, goblin.Activity);

        // The lair is sold back to floor while the creature is on its way.
        RoomRules.Unmake(db, ref world.Tile(7, 2));
        sim.Run(Second * 15);

        Assert.False(LairRules.HasBed(world, db, goblin));
        Assert.Empty(world.Objects);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Contains(events.Events, e =>
            e.Kind == "lair_attempt_failed" && e.Detail.Contains("reason=not_in_lair"));
        Assert.DoesNotContain(events.Events, e =>
            e.Kind == "lair_attempt_failed" && e.Detail.Contains("reason=no_lair"));
    }

    [Fact]
    public void ABedLostIsReplacedByTheSameJourneyToASurvivingTile()
    {
        // OWNER (2026-09-04): a creature whose bed tile is sold "needs to find
        // a new free lair tile to place its bed". Same journey, same test.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        Lair(db, world, 6, 2, 7, 2);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(6, 2));
        GameSimulation sim = Walking(db, world, events);
        sim.Run(2);
        Assert.Equal(new TilePos(6, 2), BedOf(world, db, goblin));

        RoomRules.Unmake(db, ref world.Tile(6, 2));
        sim.Systems.OfType<RequestedLairAttempt>().Single().Requested = true;
        sim.Run(Second * 5);

        Assert.Equal(new TilePos(7, 2), BedOf(world, db, goblin));
        Assert.Single(world.Objects);

        int lost = IndexOf(events.Events, e => e.Kind == "bed_lost");
        int sought = LastIndexOf(events.Events, e => e.Kind == "lair_sought");
        int claimed = LastIndexOf(events.Events, e => e.Kind == "bed_claimed");
        Assert.True(lost >= 0 && lost < sought && sought < claimed,
            $"order was lost={lost} sought={sought} claimed={claimed}");
    }

    // ---- after the bed is down ----------------------------------------------

    [Fact]
    public void AHealthyCreatureIsIdleOnceItsBedIsDownAndDoesNotSleep()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        Walking(db, world, events).Run(Second * 30);

        Assert.True(LairRules.HasBed(world, db, goblin));
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.DoesNotContain(events.Events, e => e.Kind == "fell_asleep");
        Assert.DoesNotContain(events.Events, e => e.Kind == "going_to_sleep");
    }

    [Fact]
    public void AWoundedCreatureGoesToBedTheTurnAfterItsBedIsDown()
    {
        // CreatureSleepsWhenBelowPercentHealth (50) is the one thing consulted
        // after the bed is placed; tiredness has its own way in.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.Health = 700;    // under 750
        GameSimulation sim = Walking(db, world, events);

        int waited = 0;
        while (!LairRules.HasBed(world, db, goblin) && waited++ < Second * 20)
        {
            sim.Run(1);
        }

        Assert.True(LairRules.HasBed(world, db, goblin));
        // 80 only sets 81 (0x0046F785-0x0046F7A4); the walk, 82's turn to the bed and 83 each wait their turn.
        Assert.Equal(LairRules.GoingToBedState, goblin.Dk2StateId);
        Assert.DoesNotContain(events.Events, e => e.Kind == "fell_asleep");
        sim.Run(1);
        Assert.Equal((6, LairRules.LyingDownState), (goblin.Dk2StateId, goblin.UtilityNewState));
        sim.Run(Second * 4);
        Assert.Equal(CreatureActivity.Sleeping, goblin.Activity);
        Assert.DoesNotContain(events.Events, e => e.Kind == "going_to_sleep");
    }

    // ---- on DK2's state ids (ADR-0178) --------------------------------------

    /// <summary>State 82 turns toward the bed at the creature's rate (<c>0x0046F96D</c>), and only when it faces it takes the
    /// bed's point and heading and sleeps (<c>0x0046F9DC</c>-<c>0x0046F9F8</c>).</summary>
    [Fact]
    public void LyingDownTurnsToTheBedThenTakesItsPointAndFacing()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CorridorToA3x3Lair(db, world);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(7, 2));
        ObjectState bed = LairRules.PlaceBed(world, db, goblin, world.TileIndex(goblin.Tile));
        bed.Heading = 512;
        bed.PosZ = 77;
        goblin.PosX += 300;
        goblin.PosY -= 200;
        (int x, int y) = (goblin.PosX, goblin.PosY);
        int bearing = DK2.Simulation.Steering.Bearing.Of(CreatureState.CentreOf(7) - x, CreatureState.CentreOf(2) - y);
        goblin.Heading = (bearing + 1024) & 0x7FF;
        goblin.Health = 700;
        goblin.Dk2StateId = LairRules.LyingDownState;
        var sim = new GameSimulation(db, world, 1, [new CreatureSleepSystem()]);
        int turns = (1024 + SimulationTiming.TurnRatePerTick(db.CreatureById(GoblinId)) - 1)
            / SimulationTiming.TurnRatePerTick(db.CreatureById(GoblinId));
        Assert.True(turns > 1);

        sim.Run(turns - 1);
        Assert.Equal(LairRules.LyingDownState, goblin.Dk2StateId);
        Assert.Equal((x, y), (goblin.PosX, goblin.PosY));
        sim.Run(1);
        Assert.Equal(LairRules.SleepingState, goblin.Dk2StateId);
        Assert.Equal((CreatureState.CentreOf(7), CreatureState.CentreOf(2), bed.Heading), (goblin.PosX, goblin.PosY, goblin.Heading));
        Assert.Equal((77, 0), (goblin.PosZ, goblin.SleepTicks));
    }

    /// <summary>A bed in its owner's hand ends 81 in idle, and so does a bed with no way to it (<c>0x0046F810</c>, <c>0x0046F8EC</c>).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GoingToABedItCannotUseEndsInIdle(bool held)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Lair(db, world, 6, 1, 8, 3);
        if (held)
        {
            Corridor(world, 2, 4, 5);
        }

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 2));
        ObjectState bed = LairRules.PlaceBed(world, db, goblin, Index(world, 7, 2));
        if (held)
        {
            world.Player(Keeper).Hand.Add(new HandItem(HandItemKind.Object, bed.Id));
        }

        goblin.Health = 700;
        goblin.Dk2StateId = LairRules.GoingToBedState;
        new GameSimulation(db, world, 1, [new CreatureSleepSystem()]).Run(1);
        Assert.Equal(Idle, goblin.Dk2StateId);
    }

    /// <summary>A creature a tile or more from its bed in 82 goes back to 81 (<c>0x0046F9C5</c>).</summary>
    [Theory]
    [InlineData(4095, LairRules.SleepingState)]
    [InlineData(4096, LairRules.GoingToBedState)]
    public void LyingDownATileFromTheBedWalksAgain(int off, int state)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CorridorToA3x3Lair(db, world);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(7, 2));
        LairRules.PlaceBed(world, db, goblin, world.TileIndex(goblin.Tile));
        goblin.PosX += off;
        goblin.Heading = DK2.Simulation.Steering.Bearing.Of(-off, 0);
        goblin.Health = 700;
        goblin.Dk2StateId = LairRules.LyingDownState;
        new GameSimulation(db, world, 1, [new CreatureSleepSystem()]).Run(1);
        Assert.Equal(state, goblin.Dk2StateId);
    }

    /// <summary>Each change of state id, with the saved caller and the resume slot beside
    /// it. States inside one tick are transient, so the two slots are the evidence of where
    /// a walk came from and where it was going.</summary>
    private static List<(int State, int Saved, int Resume)> StatesSeen(
        GameSimulation sim, CreatureState creature, int ticks)
    {
        var seen = new List<(int State, int Saved, int Resume)>();
        int last = creature.Dk2StateId;
        for (int t = 0; t < ticks; t++)
        {
            sim.Run(1);
            if (creature.Dk2StateId == last)
            {
                continue;
            }

            seen.Add((creature.Dk2StateId, creature.StateBeforeUtilityState, creature.UtilityNewState));
            last = creature.Dk2StateId;
        }

        return seen;
    }

    private const int Idle = CreatureStateMachine.Idle;

    [Fact]
    public void ABedlessCreatureWalksToTheLairInStateSevenAndMakesItsHomeInEighty()
    {
        // The attempt calls the room helper from idle with 80; 80 places the bed, and a
        // healthy creature's 80 then returns failure, which is idle on a later update.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        GameSimulation sim = Walking(db, world, events);

        Assert.Equal(
            [(7, Idle, LairRules.MakingAHomeState), (80, Idle, Idle), (Idle, Idle, Idle)],
            StatesSeen(sim, goblin, Second * 15));
        Assert.Single(events.Events, e => e.Kind == "bed_claimed");
        Assert.DoesNotContain(events.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void PlacingTheBedWipesTheLairGrievanceAndNoOther()
    {
        // State 80 calls 0x00486F80(2) as the bed goes down (ADR-0179): the lair bucket
        // is emptied at once, not cooled.
        GameDatabase db = Db;
        WorldState world = World(db);
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.Anger.Lair = 20_000;
        goblin.Anger.Pay = 9_000;
        GameSimulation sim = Walking(db, world, new ListEventSink());

        sim.Run(Second * 15);

        Assert.True(LairRules.HasBed(world, db, goblin));
        Assert.Equal(0, goblin.Anger.Lair);
        Assert.Equal(9_000, goblin.Anger.Pay);
    }

    [Fact]
    public void ATileTakenMidWalkIsAStateSixWalkThatResumesInEighty()
    {
        // 80 finds the next candidate and walks to it through the position helper, with 80
        // as its own resume - so the second walk's saved caller is 80, not idle.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        GameSimulation sim = Walking(db, world, events);
        List<(int State, int Saved, int Resume)> seen = StatesSeen(sim, goblin, 1);

        CreatureState lodger = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(8, 3));
        LairRules.PlaceBed(world, db, lodger, Index(world, 8, 1));
        seen.AddRange(StatesSeen(sim, goblin, Second * 15));

        Assert.Equal(
            [(7, Idle, LairRules.MakingAHomeState), (80, Idle, Idle),
             (6, LairRules.MakingAHomeState, LairRules.MakingAHomeState),
             (80, LairRules.MakingAHomeState, Idle), (Idle, LairRules.MakingAHomeState, Idle)],
            seen);
        Assert.DoesNotContain(events.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void AWoundedCreatureGoesFromEightyThroughEightyOneToSleepInEightyThree()
    {
        // Hurt, 80 moves to 81, whose walk in 6 arrives in 82; 82 turns to the bed and moves to 83.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.Health = 700;
        GameSimulation sim = Walking(db, world, events);

        List<(int State, int Saved, int Resume)> seen = StatesSeen(sim, goblin, Second * 15);

        Assert.Equal(
            [(7, Idle, LairRules.MakingAHomeState), (80, Idle, Idle), (LairRules.GoingToBedState, Idle, Idle),
             (6, LairRules.GoingToBedState, LairRules.LyingDownState), (LairRules.LyingDownState, LairRules.GoingToBedState, Idle),
             (LairRules.SleepingState, LairRules.GoingToBedState, Idle)],
            seen);
        Assert.Equal(CreatureActivity.Sleeping, goblin.Activity);
        Assert.DoesNotContain(events.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void ATiredCreatureWalksToItsBedInSevenThenSixAndWakesToIdle()
    {
        // The Sleep job's room helper walks in 7 resuming in 81; on the bed's room 81
        // walks on to the bed in 6 resuming in 82, and 82 moves to 83. Waking is 83's
        // failure, which is idle.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        LairRules.PlaceBed(world, db, goblin, Index(world, 8, 3));
        goblin.SleepDebtTicks = SimulationTiming.TicksFromSeconds(db.CreatureById(GoblinId).TimeSleep);
        GameSimulation sim = Walking(db, world, events);

        Assert.Equal(
            [(7, Idle, LairRules.GoingToBedState), (LairRules.GoingToBedState, Idle, Idle),
             (6, LairRules.GoingToBedState, LairRules.LyingDownState), (LairRules.LyingDownState, LairRules.GoingToBedState, Idle),
             (LairRules.SleepingState, LairRules.GoingToBedState, Idle), (Idle, LairRules.GoingToBedState, Idle)],
            StatesSeen(sim, goblin, Second * 40));
        Assert.Contains(events.Events, e => e.Kind == "woke_up");
        Assert.DoesNotContain(events.Events, e => e.Kind == "state_refused");
    }

    /// <summary>The way to bed is two walks: 7 ends on a random tile of the bed's room, one draw (<c>0x00471AE8</c>), and 81
    /// routes again from there. In the room already there is neither walk in 7 nor draw (<c>0x00471AAC</c>).</summary>
    [Theory]
    [InlineData(2, 2, false)]
    [InlineData(6, 1, true)]
    public void TheWayToBedGoesToARandomTileOfItsRoomFirst(int x, int y, bool inside)
    {
        var ends = new HashSet<TilePos>();
        for (ulong seed = 1; seed <= 12; seed++)
        {
            GameDatabase db = Db;
            WorldState world = World(db);
            CorridorToA3x3Lair(db, world);
            CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(x, y));
            LairRules.PlaceBed(world, db, goblin, Index(world, 8, 3));
            goblin.SleepDebtTicks = SimulationTiming.TicksFromSeconds(db.CreatureById(GoblinId).TimeSleep);
            // The sleep system alone first, so that the draw is its own.
            var alone = new GameSimulation(db, world, seed, [new CreatureSleepSystem()]);
            var expected = SimRandom.Restore(alone.Rng.SaveState());
            if (!inside)
            {
                _ = expected.NextInt(9);
            }

            for (int i = 0; goblin.Dk2StateId == Idle && i < Second * 10; i++)
            {
                alone.Run(1);
            }

            Assert.Equal(expected.SaveState(), alone.Rng.SaveState());
            // A need served runs the new state's handler in the same turn (0x004772AA), so 81 has set off already.
            Assert.Equal(inside ? (6, LairRules.LyingDownState) : (7, LairRules.GoingToBedState), (goblin.Dk2StateId, goblin.UtilityNewState));
            if (inside)
            {
                continue;
            }

            GameSimulation sim = Walking(db, world, null, seed);
            for (int i = 0; goblin.Dk2StateId != LairRules.GoingToBedState && i < Second * 20; i++)
            {
                sim.Run(1);
            }

            Assert.Equal(LairRules.GoingToBedState, goblin.Dk2StateId);
            ends.Add(goblin.Tile);
        }

        Assert.Equal(!inside, ends.Count > 2);
    }

    /// <summary>A walk in 7 that ends outside the bed's room ends in idle (<c>0x00471460</c>).</summary>
    [Theory]
    [InlineData(7, 6, LairRules.GoingToBedState)]
    [InlineData(7, 5, Idle)]
    [InlineData(6, 5, LairRules.GoingToBedState)]   // 6 asks no room
    public void TheWalkToTheBedsRoomMustEndInIt(int walk, int x, int state)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CorridorToA3x3Lair(db, world);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(x, 2));
        LairRules.PlaceBed(world, db, goblin, Index(world, 8, 3));
        goblin.Health = 700;
        goblin.Dk2StateId = walk;
        goblin.UtilityNewState = LairRules.GoingToBedState;
        new GameSimulation(db, world, 1, [new CreatureSleepSystem()]).Run(1);
        Assert.Equal(state, goblin.Dk2StateId);
    }

    /// <summary>Every wake writes the bed's point plus the stand-off DK2's shift leaves, -1, 0 or 1 an axis
    /// (<c>0x0046FD59</c>-<c>0x0046FDD9</c>, DK2-130), and every sleeping turn empties the Lair's anger (<c>0x0046FB19</c>).</summary>
    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(512, 0, -1)]
    [InlineData(256, -1, 0)]   // the two that tell -410 from 410
    [InlineData(768, 1, 0)]
    public void AWakingCreatureStandsAtItsBedsPoint(int heading, int dx, int dy)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CorridorToA3x3Lair(db, world);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(7, 2));
        ObjectState bed = LairRules.PlaceBed(world, db, goblin, world.TileIndex(goblin.Tile));
        bed.Heading = heading;
        goblin.PosX += 300;
        goblin.Anger.Lair = 500;
        goblin.Dk2StateId = LairRules.SleepingState;

        new GameSimulation(db, world, 1, [new CreatureSleepSystem()]).Run(1);

        Assert.Equal(Idle, goblin.Dk2StateId);
        Assert.Equal((CreatureState.CentreOf(7) + dx, CreatureState.CentreOf(2) + dy), (goblin.PosX, goblin.PosY));
        Assert.Equal(0, goblin.Anger.Lair);
    }

    [Fact]
    public void ASleepingCreatureKeepsEightyThreeWhileTheOtherSystemsRun()
    {
        // The job and eat systems run beside the sleeper and must leave its state alone.
        GameDatabase db = Db;
        WorldState world = World(db);
        CorridorToA3x3Lair(db, world);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.Health = 700;
        var sim = new GameSimulation(db, world, seed: 42, [
            new CreatureMovementSystem(), new CreatureSleepSystem(),
            new CreatureJobSystem(), new CreatureEatSystem(),
        ]);
        sim.Run(Second * 15);

        Assert.Equal(CreatureActivity.Sleeping, goblin.Activity);
        Assert.Equal(LairRules.SleepingState, goblin.Dk2StateId);
    }

    // ---- the gate -----------------------------------------------------------

    [Fact]
    public void ACreatureWithABedIdButNoSleepNeverGoesForABed()
    {
        // Q104: the Dwarf and the Stone Knight carry the hero bed with a
        // TimeSleep of 0. The gate has two halves and this is the second.
        CreatureDef sleepless = Dk2TerrainFixture.Goblin() with
        {
            Name = "Sleepless", CreatureId = 41, TimeSleep = 0, TimeAwake = 32767,
        };
        Assert.NotEqual(0, sleepless.LairObjectId);
        Assert.False(LairRules.NeedsBed(sleepless));
        Assert.True(LairRules.NeedsBed(Dk2TerrainFixture.Goblin()));

        GameDatabase db = Dk2TerrainFixture.Database(sleepless);
        WorldState world = World(db);
        var events = new ListEventSink();
        Lair(db, world, 2, 2);

        // Standing on a free lair tile, and it still wants nothing.
        world.SpawnCreature(db, 41, Keeper, new TilePos(2, 2));
        Walking(db, world, events).Run(Second * 5);

        Assert.Empty(world.Objects);
        Assert.DoesNotContain(events.Events, e => e.System == "CreatureSleep");
    }

    // ---- determinism ---------------------------------------------------------

    [Fact]
    public void ASnapshotTakenMidJourneyContinuesToTheSameBedAndTheSameHash()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CorridorToA3x3Lair(db, world);

        CreatureState first = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 2));
        GameSimulation live = Walking(db, world);

        live.Run(6);
        Assert.Equal(CreatureActivity.SeekingLair, first.Activity);
        Assert.Empty(world.Objects);

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(live), db, [
            new CreatureMovementSystem(), new CreatureSleepSystem(),
        ]);

        live.Run(Second * 20);
        restored.Run(Second * 20);

        Assert.Equal(2, live.World.Objects.Count);
        Assert.Equal(live.StateHash(), restored.StateHash());
        foreach (CreatureState creature in live.World.Creatures)
        {
            CreatureState twin = restored.World.CreatureById(creature.Id)!;
            Assert.Equal(
                LairRules.BedTileIndex(live.World, db, creature),
                LairRules.BedTileIndex(restored.World, db, twin));
        }
    }

    [Fact]
    public void TheSameSeedPlacesTheSameBeds()
    {
        static ulong Run(ulong seed)
        {
            GameDatabase db = Db;
            WorldState world = World(db);
            CorridorToA3x3Lair(db, world);
            world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
            world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 2));
            world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 2));
            GameSimulation sim = Walking(db, world, seed: seed);
            sim.Run(Second * 25);
            Assert.Equal(3, world.Objects.Count);
            return sim.StateHash();
        }

        Assert.Equal(Run(42), Run(42));
    }
    // Geometry/arrival tests request the public acquisition service explicitly. The real
    // idle1->89 and sleep-need scheduling are covered by BedlessSleepNeedTests.
    private sealed class RequestedLairAttempt : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "LairAcquisitionSetup";
            }
        }

        public bool Requested { get; set; } = true;
        public void Execute(SimulationContext context)
        {
            if (!Requested)
            {
                return;
            }

            Requested = false;
            foreach (CreatureState creature in context.World.Creatures.OrderByDescending(c => c.Id))
            {
                if (creature.Activity == CreatureActivity.Idle)
                {
                    LairSeeker.TryGoForALair(context, Name,
                        creature, context.Database.CreatureById(creature.CreatureTypeId));
                }
            }
        }
    }

    private sealed class FirstSlabRandom : IRandomAlgorithm
    {
        public int NextInt(int exclusiveMax)
        {
            return 0;
        }

        public void HashInto(ref Hash64 hash)
        {
            hash.Add(0);
        }
    }
}
