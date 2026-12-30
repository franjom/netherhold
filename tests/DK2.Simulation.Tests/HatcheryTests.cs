// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The Hatchery — coops, and the egg that appears on one. Every number
/// here is read from <c>DKII.EXE</c>, which is why they are odd: six tiles per
/// coop, a cap of 36, and a spacing rule that reads as "not adjacent, not even
/// diagonally" (docs/research/hatchery.md). These tests drive the room by hand;
/// its clock has its own file, <see cref="HatcheryClockTests"/>.</summary>
public class HatcheryTests
{
    private const byte Keeper = 3;
    private const byte Rival = 4;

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
        db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
    }

    /// <summary>Paints a w×h block of hatchery from (x, y) and returns the room.</summary>
    private static RoomInstance Hatchery(
        GameDatabase db, WorldState world, int x, int y, int w, int h)
    {
        for (int dy = 0; dy < h; dy++)
        {
            for (int dx = 0; dx < w; dx++)
            {
                ref TileState tile = ref world.Tile(x + dx, y + dy);
                RoomRules.Place(db, ref tile, db.Room(RoomTypeId.Hatchery), Keeper);
            }
        }

        foreach (RoomInstance room in RoomIndex.Build(world, db))
        {
            if (room.Definition.RoomId == (byte)RoomTypeId.Hatchery)
            {
                return room;
            }
        }

        throw new InvalidOperationException("the painted hatchery was not found");
    }

    // ---- how many coops -----------------------------------------------------

    [Theory]
    [InlineData(3, 3, 1)]     // 9 tiles, the smallest room there is
    [InlineData(4, 3, 2)]     // 12
    [InlineData(4, 4, 2)]     // 16
    [InlineData(5, 5, 4)]     // 25
    [InlineData(6, 6, 6)]     // 36
    public void ACoopForEverySixTiles(int w, int h, int expected)
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        // Integer division, and the remainder is simply lost: 16 tiles buys two
        // coops, not two and a bit.
        Assert.Equal(expected, HatcheryRules.CoopCount(Hatchery(db, world, 2, 2, w, h)));
    }

    [Fact]
    public void TheCoopCapIsThirtySix()
    {
        // Unreachable on any shipped map -- 216 tiles -- so this pins the
        // constant rather than a behaviour. Worth pinning anyway: a cap nobody
        // asserts is a cap somebody later "simplifies" away.
        Assert.Equal(36, HatcheryRules.MaxCoops);
        Assert.Equal(6, HatcheryRules.TilesPerCoop);
    }

    // ---- where they stand ---------------------------------------------------

    [Fact]
    public void CoopsAreNeverAdjacent()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);

        var tiles = new List<int>();
        HatcheryRules.CoopTiles(world, room, tiles);

        // Owed six, but only the 4×4 interior holds them, and it fits four.
        Assert.Equal(4, tiles.Count);

        // The whole spacing rule, stated as the geometry rather than as the
        // fixed-point comparison it comes from: no two coops within a squared
        // tile distance of 3, so not the same tile, not orthogonally adjacent,
        // and not diagonally adjacent either.
        for (int i = 0; i < tiles.Count; i++)
        {
            for (int j = i + 1; j < tiles.Count; j++)
            {
                int dx = (tiles[i] % world.Width) - (tiles[j] % world.Width);
                int dy = (tiles[i] / world.Width) - (tiles[j] / world.Width);
                Assert.True(
                    (dx * dx) + (dy * dy) >= HatcheryRules.MinCoopSeparationSquared,
                    $"coops at {tiles[i]} and {tiles[j]} are too close");
            }
        }
    }

    /// <summary>12 tiles in one row are owed two coops, but a coop stands only on an
    /// interior tile (<c>0x004DE220</c> asks <c>Room_IsFloorSlot</c>), and a row has none.</summary>
    [Fact]
    public void ASingleFileHatcheryHasNoInteriorAndSoNoCoops()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 12, 1);
        Assert.Equal(2, HatcheryRules.CoopCount(room));

        var tiles = new List<int>();
        HatcheryRules.CoopTiles(world, room, tiles);
        Assert.Empty(tiles);
    }

    /// <summary>A coop the room did not place (a level's own) is passed over: its tile is not
    /// taken and it does not count in the spacing (<c>0x004DE220</c> checks only this pass's
    /// coops), so the walk takes the next interior tile, right beside it. Chain order here is
    /// row-major, the order of a painted room; a dragged room's wave order is not pinned.</summary>
    [Fact]
    public void ACoopTheRoomDidNotPlaceIsSkippedAndNotSpacedFrom()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 5, 5);
        world.SpawnObject(db, HatcheryRules.CoopObjectId, Keeper, (3 * world.Width) + 3);

        var tiles = new List<int>();
        HatcheryRules.CoopTiles(world, room, tiles);
        Assert.Equal((3 * world.Width) + 4, tiles[0]);
    }

    /// <summary>The owner's observation (2026-10-09): a 5×5 hatchery's four coops stand on a
    /// 2×2 grid inside the rim, the interior walked in chain order with the √3 spacing.</summary>
    [Fact]
    public void AFiveByFiveHatcherysCoopsStandOnATwoByTwoGridInsideTheRim()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 5, 5);

        var tiles = new List<int>();
        HatcheryRules.CoopTiles(world, room, tiles);
        Assert.Equal(
            new[] { (3, 3), (5, 3), (3, 5), (5, 5) },
            tiles.Select(t => (t % world.Width, t / world.Width)));
    }

    [Fact]
    public void CoopPlacementIsDeterministicAndTakesTheEarliestTilesItCan()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);

        var first = new List<int>();
        var second = new List<int>();
        HatcheryRules.CoopTiles(world, room, first);
        HatcheryRules.CoopTiles(world, room, second);

        // No RNG in this, and the original has none either -- it walks the
        // room's tiles. Asserted because a room instance is rebuilt from the
        // tiles every time it is asked for, so anything unstable here would
        // move coops around under a running game.
        Assert.Equal(first, second);

        // And the first tile taken is the first interior tile, since nothing can
        // be too close to an empty set.
        Assert.Equal((3 * world.Width) + 3, first[0]);
    }

    // ---- placing them as objects -------------------------------------------

    [Fact]
    public void PlacingCoopsPutsRealObjectsOnTheseTiles()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);

        Assert.Equal(4, HatcheryRules.PlaceCoops(world, db, room));
        Assert.Equal(4, world.Objects.Count);

        var tiles = new List<int>();
        HatcheryRules.CoopTiles(world, room, tiles);
        foreach (int index in tiles)
        {
            Assert.True(HatcheryRules.HasCoop(world, index), $"no coop on tile {index}");
        }

        foreach (ObjectState coop in world.Objects)
        {
            Assert.Equal(HatcheryRules.CoopObjectId, coop.ObjectTypeId);
            Assert.Equal(Keeper, coop.OwnerPlayerId);

            // A coop is nobody's bed, so the union's Lair field stays zero --
            // the discipline that makes hashing every field unconditionally
            // safe.
            Assert.Equal(0, coop.CreatureId);
        }
    }

    [Fact]
    public void PlacingCoopsTwiceAddsNothingTheSecondTime()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);

        Assert.Equal(4, HatcheryRules.PlaceCoops(world, db, room));
        Assert.Equal(0, HatcheryRules.PlaceCoops(world, db, room));
        Assert.Equal(4, world.Objects.Count);
    }

    [Fact]
    public void ARoomTooSmallForACoopGetsNone()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        // Five tiles is under the six a coop costs. DK2 still lets such a room
        // lay -- on the floor -- which the egg test below covers.
        RoomInstance room = Hatchery(db, world, 2, 2, 5, 1);
        Assert.Equal(0, HatcheryRules.CoopCount(room));
        Assert.Equal(0, HatcheryRules.PlaceCoops(world, db, room));
        Assert.Empty(world.Objects);
    }

    // ---- the egg ------------------------------------------------------------

    [Fact]
    public void AHatcheryLaysAnEggAndNotAChicken()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);
        HatcheryRules.PlaceCoops(world, db, room);

        ObjectState? egg = HatcheryRules.TryLayEgg(world, db, room, new SimRandom(42));

        // The correction this whole file exists to record: the room produces
        // object 47, the Egg, and the Egg is NOT food. Only the Chicken carries
        // TypeFood and only the Chicken has HpFromChicken against it, so
        // something turns one into the other and we have not found what (Q133).
        Assert.NotNull(egg);
        Assert.Equal(HatcheryRules.EggObjectId, egg.ObjectTypeId);
        Assert.NotEqual(HatcheryRules.ChickenObjectId, egg.ObjectTypeId);

        ObjectDef definition = Assert.IsType<ObjectDef>(db.ObjectById(egg.ObjectTypeId));
        Assert.False(definition.IsFood, "an egg must not be edible, or Q133 is not a question");
        Assert.True(Assert.IsType<ObjectDef>(
            db.ObjectById(HatcheryRules.ChickenObjectId)).IsFood);
    }

    [Fact]
    public void EggsUseTheRoomFloorAndSubTileOffsetsInsteadOfStackingAtTheCoop()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);
        HatcheryRules.PlaceCoops(world, db, room);

        var coops = new List<ObjectState>();
        HatcheryRules.Coops(world, room, coops);
        var coopTiles = coops.Select(c => c.TileIndex).ToHashSet();

        var rng = new SimRandom(42);
        var positions = new HashSet<(int X, int Y)>();
        var tiles = new HashSet<int>();
        for (int i = 0; i < 20; i++)
        {
            ObjectState? egg = HatcheryRules.TryLayEgg(world, db, room, rng);
            Assert.NotNull(egg);
            tiles.Add(egg.TileIndex);
            int x = CreatureState.CentreOf(egg.TileIndex % world.Width);
            int y = CreatureState.CentreOf(egg.TileIndex / world.Width);
            Assert.InRange(egg.PosX, x - 0x400, x + 0x3FF);
            Assert.InRange(egg.PosY, y - 0x400, y + 0x3FF);
            Assert.True(positions.Add((egg.PosX, egg.PosY)), "eggs must retain their individual drawn positions");
            ObjectState chicken = HatcheryRules.Hatch(world, db, egg);
            Assert.Equal((egg.PosX, egg.PosY), (chicken.PosX, chicken.PosY));
        }
        Assert.True(tiles.Except(coopTiles).Any(), "the entire flock stayed beneath coops");
    }

    // ---- the ownership gate of the hatch (0x004A1CF0, 0x004A1D62-0x004A1F26) ------

    private static ObjectState EggAt(GameDatabase db, WorldState world, int x, int y, byte tileOwner)
    {
        world.Tile(x, y).OwnerPlayerId = tileOwner;
        return world.SpawnObject(db, HatcheryRules.EggObjectId, new PlayerId(Keeper), world.TileIndex(new TilePos(x, y)));
    }

    [Fact]
    public void AnEggOnItsKeepersOpenLandHatchesAChicken()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        ObjectState egg = EggAt(db, world, 2, 2, Keeper);

        ObjectState? chicken = HatcheryRules.TryHatch(world, db, egg);

        Assert.NotNull(chicken);
        Assert.Equal(Keeper, chicken.OwnerPlayerId);
        Assert.Single(world.Objects);
    }

    [Theory]
    [InlineData(PlayerIds.Neutral)]
    [InlineData(Rival)]
    public void AnEggOnLandItsKeeperDoesNotOwnLeavesNeitherEggNorChicken(byte tileOwner)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        ObjectState egg = EggAt(db, world, 2, 2, tileOwner);

        Assert.Null(HatcheryRules.TryHatch(world, db, egg));

        Assert.Empty(world.Objects);
    }

    [Fact]
    public void AnEggOnSolidGroundLeavesNeitherEggNorChicken()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        ObjectState egg = EggAt(db, world, 2, 2, Keeper);
        world.Tile(2, 2).TerrainId = db.Terrain.Values.First(t => t.IsSolid).TerrainId;

        Assert.Null(HatcheryRules.TryHatch(world, db, egg));

        Assert.Empty(world.Objects);
    }

    [Fact]
    public void WithNoCoopsTheEggGoesOnTheFloorInstead()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        // Under six tiles, so the room earns no coop at all -- and DK2 still
        // lays, picking an empty tile of the room. A hatchery that produced
        // nothing until it was six tiles wide would be a different game.
        RoomInstance room = Hatchery(db, world, 2, 2, 5, 1);
        Assert.Empty(world.Objects);

        ObjectState? egg = HatcheryRules.TryLayEgg(world, db, room, new SimRandom(7));

        Assert.NotNull(egg);
        Assert.Equal(HatcheryRules.EggObjectId, egg.ObjectTypeId);
        Assert.Contains(egg.TileIndex, room.TileIndices);
    }

    [Fact]
    public void TheFloorCanHoldMoreEggsThanItsChickenCapacity()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 5, 1);

        var rng = new SimRandom(7);
        for (int i = 0; i < 5; i++)
        {
            Assert.NotNull(HatcheryRules.TryLayEgg(world, db, room, rng));
        }

        Assert.NotNull(HatcheryRules.TryLayEgg(world, db, room, rng));
        Assert.Equal(6, world.Objects.Count);
    }

    [Fact]
    public void TwoRunsFromOneSeedLayInTheSamePlaces()
    {
        // The draw is behaviour: two hatcheries of one size lay in the same
        // rhythm but not the same places, which is the first mechanic in this
        // simulation where a generator's position is observable (Q3). Ours is
        // not DK2's generator and is not trying to be -- what the determinism
        // gate needs is that the same seed gives the same answer.
        static List<int> Run()
        {
            GameDatabase db = Db;
            WorldState world = World(db);
            RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);
            HatcheryRules.PlaceCoops(world, db, room);

            var rng = new SimRandom(1234);
            var where = new List<int>();
            for (int i = 0; i < 10; i++)
            {
                where.Add(HatcheryRules.TryLayEgg(world, db, room, rng)!.TileIndex);
            }

            return where;
        }

        List<int> first = Run();
        Assert.Equal(first, Run());

        // And it really is choosing, rather than always taking the same coop.
        Assert.True(first.Distinct().Count() > 1, "every egg went to the same coop");
    }

    // ---- the egg becomes a chicken ------------------------------------------

    [Fact]
    public void AnEggHatchesIntoAChickenOnTheSameTile()
    {
        // CONFIRMED by the owner on 2026-09-05, watching one: "it produces eggs
        // that hatch... after that a chicken appears and roams around the
        // hatchery". The data had only implied the step -- the room lays 47 and
        // a creature eats 9 -- and now it is a fact.
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);
        HatcheryRules.PlaceCoops(world, db, room);

        ObjectState egg = HatcheryRules.TryLayEgg(world, db, room, new SimRandom(42))!;
        int tile = egg.TileIndex;
        int eggId = egg.Id;

        ObjectState chicken = HatcheryRules.Hatch(world, db, egg);

        Assert.Equal(HatcheryRules.ChickenObjectId, chicken.ObjectTypeId);
        Assert.Equal(tile, chicken.TileIndex);
        Assert.Equal(Keeper, chicken.OwnerPlayerId);

        // The egg is gone, and gone properly: not left standing under the
        // chicken, and not reusing its id.
        Assert.Null(world.ObjectById(eggId));
        Assert.NotEqual(eggId, chicken.Id);

        // And the thing that appears IS food, which the egg was not.
        Assert.True(Assert.IsType<ObjectDef>(db.ObjectById(chicken.ObjectTypeId)).IsFood);
    }

    [Fact]
    public void HatchingRefusesAnythingThatIsNotAnEgg()
    {
        // A coop is the nearest thing to hand and hatching one would be absurd,
        // which is the point: this throws rather than quietly turning furniture
        // into poultry.
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 6, 6);
        HatcheryRules.PlaceCoops(world, db, room);

        ObjectState coop = world.Objects[0];
        Assert.Throws<ArgumentException>(() => HatcheryRules.Hatch(world, db, coop));
        Assert.Equal(HatcheryRules.CoopObjectId, world.Objects[0].ObjectTypeId);
    }

    [Fact]
    public void TheHatchDelayIsTwoSeconds()
    {
        // Timed from an animation rather than from a counter, and recorded as
        // such. Nothing advances a clock towards it yet -- laying has no clock
        // either (Q132) -- so this pins the number, not a mechanic.
        Assert.Equal(2, HatcheryRules.EggHatchSeconds);
    }

    // ---- how big the flock gets ---------------------------------------------

    [Theory]
    [InlineData(3, 3, 9)]     // the owner counted this one
    [InlineData(5, 5, 25)]    // and reported "more than 20" for this one
    [InlineData(4, 4, 16)]
    public void AHatcheryHoldsOneChickenPerTile(int w, int h, int expected)
    {
        // MEASURED BY THE OWNER (2026-09-05): a 3x3 settles at nine and a 5x5 at
        // more than twenty — one per tile on both counts. The Chicken's
        // RoomCapacity is 1, a field meaning "how many of it a room tile holds",
        // so the nine is not a constant in our code: it comes from the definition.
        GameDatabase db = Db;
        WorldState world = World(db);

        Assert.Equal(expected, HatcheryRules.FlockCapacity(db, Hatchery(db, world, 2, 2, w, h)));
    }

    [Fact]
    public void AThreeByThreeHatcherySettlesAtExactlyNineChickens()
    {
        // The owner's measurement, run as a simulation: lay, hatch, repeat, far
        // more times than nine. It has to STOP at nine.
        //
        // This is the test that would have caught the wrong reading. Had the
        // free-range cap of 12 been the limit, this would settle at twelve; had
        // there been no limit at all it would run to a hundred.
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 3, 3);
        HatcheryRules.PlaceCoops(world, db, room);

        var rng = new SimRandom(99);
        for (int i = 0; i < 9; i++)
        {
            ObjectState? egg = HatcheryRules.TryLayEgg(world, db, room, rng);
            // The bird joins the room's list in its first update (Room_AddObject); here, at once.
            if (egg is not null)
            {
                Admit(HatcheryRules.Hatch(world, db, egg), room);
            }
        }

        Assert.Equal(9, HatcheryRules.Flock(world, room));
        Assert.True(HatcheryRules.FlockIsFull(world, db, room));
        Assert.Equal((byte)24, Assert.IsType<ObjectState>(HatcheryRules.TryLayEgg(world, db, room, rng)).ProcessState);

        // The coop is still there and was never counted as a bird.
        Assert.Equal(1, world.Objects.Count(o => o.ObjectTypeId == HatcheryRules.CoopObjectId));
    }

    [Fact]
    public void EggsDoNotConsumeTheHatcheryChickenCapacity()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 3, 3);
        HatcheryRules.PlaceCoops(world, db, room);

        var rng = new SimRandom(5);
        for (int i = 0; i < 9; i++)
        {
            Assert.NotNull(HatcheryRules.TryLayEgg(world, db, room, rng));
        }

        Assert.Equal(0, HatcheryRules.Flock(world, room));
        Assert.Equal(9, HatcheryRules.Birds(world, room));
        Assert.False(HatcheryRules.FlockIsFull(world, db, room));
        Assert.Equal((byte)32, Assert.IsType<ObjectState>(HatcheryRules.TryLayEgg(world, db, room, rng)).ProcessState);
    }

    /// <summary>What Room_AddObject (0x004E5FF0) leaves on an admitted bird: in the room's list, no longer free-range.</summary>
    private static void Admit(ObjectState bird, RoomInstance room)
    {
        bird.HatcheryRoomAnchorTileIndex = room.TileIndices[0];
        bird.ChickenCanEscape = false;
    }

    // Room_HasCapacity (0x004E53B0) reads the room's used capacity, which only a bird in the room's list adds to:
    // a free-range bird crossing a Hatchery tile does not fill it (Level 5 seed 1, turn 2007, Q797).
    [Fact]
    public void AFreeRangeBirdStandingInTheRoomDoesNotFillIt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 3, 3);
        HatcheryRules.PlaceCoops(world, db, room);
        foreach (int tile in room.TileIndices.Skip(1))
        {
            ObjectState member = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, tile);
            member.ChickenCanEscape = false;
            member.HatcheryRoomAnchorTileIndex = room.TileIndices[0];
        }
        ObjectState visitor = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, room.TileIndices[0]);
        visitor.ChickenCanEscape = true;

        Assert.Equal(8, HatcheryRules.Flock(world, room));
        Assert.False(HatcheryRules.FlockIsFull(world, db, room));
        Assert.Equal((byte)32, Assert.IsType<ObjectState>(HatcheryRules.TryLayEgg(world, db, room, new SimRandom(3))).ProcessState);
    }

    [Fact]
    public void EatingOneMakesRoomForAnother()
    {
        // The other half of an equilibrium: the room resumes the moment
        // something takes a bird out of it. Nothing eats yet, so this stands in
        // for it by removing the object -- which is what eating will do.
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomInstance room = Hatchery(db, world, 2, 2, 3, 3);
        HatcheryRules.PlaceCoops(world, db, room);

        var rng = new SimRandom(11);
        for (int i = 0; i < 9; i++)
        {
            ObjectState? laid = HatcheryRules.TryLayEgg(world, db, room, rng);
            // The bird joins the room's list in its first update (Room_AddObject); here, at once.
            if (laid is not null)
            {
                Admit(HatcheryRules.Hatch(world, db, laid), room);
            }
        }
        Assert.Equal(9, HatcheryRules.Flock(world, room));
        Assert.Equal((byte)24, Assert.IsType<ObjectState>(HatcheryRules.TryLayEgg(world, db, room, rng)).ProcessState);

        ObjectState eaten = world.Objects.First(
            o => o.ObjectTypeId == HatcheryRules.ChickenObjectId);
        Assert.True(world.RemoveObject(eaten.Id));

        Assert.Equal((byte)32, Assert.IsType<ObjectState>(HatcheryRules.TryLayEgg(world, db, room, rng)).ProcessState);
    }

    // ---- the cap we know about and do not apply -----------------------------

    [Fact]
    public void TheFreeRangeCapIsReadableAndIsTwelve()
    {
        // DK2 checks a per-player counter against this before laying at a coop.
        // We expose the number and do NOT enforce it, because what that counter
        // counts -- loose chickens only, or everything a hatchery ever made --
        // is UNKNOWN, and a wrong guess silently throttles a room. The value is
        // asserted so that when the answer arrives, the number is already right.
        Assert.Equal(12, HatcheryRules.FreeRangeCap(Db));
    }

    // ---- the birds-laid count when the room's lowest tile changes (Q1346) ----

    /// <summary>The command-driven world of the builds below, after <c>SlabChainTests</c>:
    /// claimed ground, a deep pocket and the systems a build needs.</summary>
    private static (GameDatabase, WorldState, GameSimulation) CommandWorld()
    {
        GameDatabase db = Db;
        WorldState world = Dk2TerrainFixture.Sellable(
            WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, Keeper]));
        for (int y = 1; y <= 10; y++)
        {
            for (int x = 1; x <= 14; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        world.Tile(14, 10).GoldHeld = 1_000_000;
        return (db, world, new GameSimulation(db, world, 1,
            [new RoomBuildSystem(), new RoomSellSystem(), new RoomBuildWaveSystem()]));
    }

    private static void ClickHatcheryTiles(GameSimulation sim, params TilePos[] tiles)
    {
        foreach (TilePos tile in tiles)
        {
            sim.Tick(new InputFrame([BuildRoomCommand.At(Keeper, RoomTypeId.Hatchery, tile)]));
        }
    }

    private static RoomInstance RoomAt(GameDatabase db, WorldState world, TilePos at)
    {
        return RoomIndex.RoomAt(world, db, world.TileIndex(at))!;
    }

    /// <summary>Lays <paramref name="eggs"/> through the public entry the room tick uses
    /// (<see cref="HatcherySystem.LayRoom"/>'s <see cref="HatcheryRules.TryLayEgg"/>), so the
    /// room's birds-laid count is nonzero before its lowest tile changes.</summary>
    private static void LayEggs(GameDatabase db, WorldState world, RoomInstance room, int eggs)
    {
        var rng = new SimRandom(1346);
        for (int i = 0; i < eggs; i++)
        {
            Assert.NotNull(HatcheryRules.TryLayEgg(world, db, room, rng));
        }
    }

    /// <summary>A tile laid on the room's north edge becomes its lowest tile; DK2 keeps the
    /// birds-laid count on the room (room+0x51), so the count must survive (0x004ECB70 keeps
    /// the surviving room's overlay; HYPOTHESIS, docs/research/functions/004ECB70.md).</summary>
    [Fact]
    public void ATileLaidNorthOfALaidHatcheryKeepsTheHatcherysBirdsLaidCount_HYPOTHESIS()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = CommandWorld();
        ClickHatcheryTiles(sim,
            new TilePos(4, 4), new TilePos(5, 4), new TilePos(6, 4),
            new TilePos(4, 5), new TilePos(5, 5), new TilePos(6, 5),
            new TilePos(4, 6), new TilePos(5, 6), new TilePos(6, 6));
        RoomInstance room = RoomAt(db, world, new TilePos(5, 5));
        LayEggs(db, world, room, 2);
        Assert.Equal(2, HatcheryRules.ChickensGenerated(world, room));

        ClickHatcheryTiles(sim, new TilePos(5, 3));
        RoomInstance grown = RoomAt(db, world, new TilePos(5, 3));
        Assert.Equal(10, grown.TileCount);

        Assert.Equal(2, HatcheryRules.ChickensGenerated(world, grown));
    }

    /// <summary>A bridge tile joins its first N/E/S/W room and merges every later one in behind
    /// it. When the absorbed room holds the merged room's lowest tile, DK2's merged room still
    /// reports the joined room's birds-laid count: 0x004ECB70 writes no overlay field
    /// (+0x49..+0x66), so the survivor keeps its own ChickensGenerated (room+0x51) and the
    /// absorbed room's overlay is dropped with its record (HYPOTHESIS,
    /// docs/research/functions/004ECB70.md).</summary>
    [Fact]
    public void AMergeWhoseAbsorbedHatcheryHoldsTheMergedLowestTileKeepsTheJoinedHatcherysLaidCount_HYPOTHESIS()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = CommandWorld();

        // The joined room, the bridge's north neighbour: 3x3 at (5,2)..(7,4).
        ClickHatcheryTiles(sim,
            new TilePos(5, 2), new TilePos(6, 2), new TilePos(7, 2),
            new TilePos(5, 3), new TilePos(6, 3), new TilePos(7, 3),
            new TilePos(5, 4), new TilePos(6, 4), new TilePos(7, 4));
        RoomInstance joined = RoomAt(db, world, new TilePos(6, 3));
        LayEggs(db, world, joined, 2);

        // The absorbed room, the bridge's west neighbour: 3x3 at (1,3)..(3,5) with a tail,
        // whose lowest tile (3,2) is west of, and so lower-indexed than, the joined room's lowest (5,2).
        ClickHatcheryTiles(sim,
            new TilePos(1, 3), new TilePos(2, 3), new TilePos(3, 3),
            new TilePos(1, 4), new TilePos(2, 4), new TilePos(3, 4),
            new TilePos(1, 5), new TilePos(2, 5), new TilePos(3, 5),
            new TilePos(3, 2), new TilePos(4, 5));
        RoomInstance absorbed = RoomAt(db, world, new TilePos(2, 4));
        LayEggs(db, world, absorbed, 3);

        // The distinct nonzero counts are what tell the two rooms apart after the merge.
        Assert.True(world.TileIndex(new TilePos(3, 2)) < world.TileIndex(new TilePos(5, 2)),
            "the absorbed room must hold the lowest tile of the merge");
        Assert.Equal(2, HatcheryRules.ChickensGenerated(world, joined));
        Assert.Equal(3, HatcheryRules.ChickensGenerated(world, absorbed));

        ClickHatcheryTiles(sim, new TilePos(5, 5));
        RoomInstance merged = RoomAt(db, world, new TilePos(5, 5));
        Assert.Equal(21, merged.TileCount);

        Assert.Equal(2, HatcheryRules.ChickensGenerated(world, merged));
    }
}
