// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A Graveyard's bats, <c>0x004BA0D0-0x004BA221</c> (Q1884).</summary>
public class BatTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const int Most = 16;

    private static readonly GameDatabase Db = Database();

    private static GameDatabase Database()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        ObjectDef shape = basis.Objects.Values.First();
        ObjectDef[] animals =
        [
            shape with { Name = "Rat", ObjectId = 11, StartState = 11, Hp = 300, Flags = (ObjectFlags)0x210601, Speed = new Fp32(819) },
            shape with { Name = "Bat", ObjectId = 12, StartState = 11, Hp = 300, Flags = (ObjectFlags)0x210601, Speed = new Fp32(0x3000) },
        ];
        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, basis.Variables,
            objects: basis.Objects.Values.Where(o => o.ObjectId is not (11 or 12)).Concat(animals));
    }

    private static WorldState World()
    {
        return WorldState.FromMap(Db, Dk2TerrainFixture.Map(20, 20), [0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
    }

    private static void Paint(WorldState world, RoomTypeId type, int x0, int y0, int width, int height, byte owner = Keeper)
    {
        for (int i = 0; i < width * height; i++)
        {
            RoomRules.Place(Db, ref world.Tile(x0 + (i % width), y0 + (i / width)), Db.Room(type), owner);
        }
    }

    private static int Bats(WorldState world)
    {
        return world.Objects.Count(o => o.ObjectTypeId == BatRules.BatObjectId);
    }

    [Theory]
    [InlineData(4, 2, 0)]     // 8 tiles
    [InlineData(3, 3, 1)]
    [InlineData(17, 1, 1)]
    [InlineData(6, 3, 2)]
    [InlineData(18, 18, Most)]
    public void AGraveyardKeepsOneBatToNineTilesAndSixteenAtMost(int width, int height, int bats)
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Graveyard, 1, 1, width, height);
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(Db, world, 42, [new RatSpawnSystem()]);
        simulation.Run(1500);

        Assert.Equal(bats, Bats(world));
        Assert.All(world.Objects, bat =>
        {
            Assert.Equal((BatRules.BatObjectId, Keeper, 0x1C00, (byte)11), (bat.ObjectTypeId, bat.OwnerPlayerId, bat.PosZ, bat.ProcessState));
            Assert.Equal(RoomTypeId.Graveyard, RoomIndex.RoomAt(world, Db, bat.TileIndex)!.Definition.TypeId);
        });
    }

    [Fact]
    public void EachKeepersBatsAreCountedApart()
    {
        const byte rival = Keeper + 1;
        var world = WorldState.FromMap(Db, Dk2TerrainFixture.Map(20, 20), [0, PlayerIds.Good, PlayerIds.Neutral, Keeper, rival]);
        Paint(world, RoomTypeId.Graveyard, 1, 1, 3, 3);
        Paint(world, RoomTypeId.Graveyard, 8, 8, 3, 3, rival);
        Dk2TerrainFixture.HandFurnished(Db, world, 42, [new RatSpawnSystem()]).Run(1000);
        Assert.Equal([Keeper, rival], world.Objects.Select(o => o.OwnerPlayerId).Order());
    }

    [Theory]
    [InlineData(PlayerIds.Neutral)]
    [InlineData(PlayerIds.Good)]
    public void OnlyAKeepersGraveyardHasBats(byte owner)
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Graveyard, 1, 1, 6, 6, owner);
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(Db, world, 42, [new RatSpawnSystem()]);
        simulation.Run(500);
        Assert.Equal(0, Bats(world));
        Assert.Equal(new SimRandom(42).SaveState(), simulation.Rng.SaveState());
    }

    /// <summary>The draws of a turn, the bat's before the rat's: random(100), and from 95 the Graveyard along the keeper's
    /// list, newest first, then the slab along its chain; then the rat's random(100).</summary>
    [Fact]
    public void TheBatsDrawsComeBeforeTheRatsAndPickRoomThenSlab()
    {
        int made = 0;
        for (ulong seed = 1; seed < 400; seed++)
        {
            WorldState world = World();
            Paint(world, RoomTypeId.Graveyard, 1, 1, 3, 3);
            Paint(world, RoomTypeId.Graveyard, 8, 8, 4, 3);    // later in the map, so first in the list
            Paint(world, RoomTypeId.TortureChamber, 1, 14, 3, 3);   // a rat's chance, and no Prison to put it in
            var expected = new SimRandom(seed);
            int chance = expected.NextInt(100);
            TilePos? at = null;
            if (chance >= 95)
            {
                bool later = expected.NextInt(2) == 0;
                int slab = expected.NextInt(later ? 12 : 9);
                at = later ? new TilePos(8 + (slab % 4), 8 + (slab / 4)) : new TilePos(1 + (slab % 3), 1 + (slab / 3));
                made++;
            }

            expected.NextInt(100);
            GameSimulation simulation = Dk2TerrainFixture.HandFurnished(Db, world, seed, [new RatSpawnSystem()]);
            simulation.Tick();

            Assert.Equal(expected.SaveState(), simulation.Rng.SaveState());
            Assert.Equal(at, world.Objects.Count == 0 ? null : world.TilePosition(world.Objects[0].TileIndex));
        }

        Assert.InRange(made, 8, 40);
    }

    /// <summary>Gravity takes 240 x 256 a turn, a sixteenth of it 0xF00: more than the 0xC00 it starts above the floor.</summary>
    [Fact]
    public void ANewBatDropsToTheFloorInItsFirstUpdateAndStaysThere()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Graveyard, 1, 1, 6, 6);
        ObjectState bat = world.SpawnObject(Db, BatRules.BatObjectId, Keeper, world.TileIndex(new TilePos(3, 3)));
        bat.PosZ = 0x1C00;
        Assert.Equal(240, Db[VariableTypeId.GravityConstant]);
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(Db, world, 3, [new ObjectMovementSystem()]);
        for (int t = 0; t < 20; t++)
        {
            simulation.Tick();
            Assert.Equal((0xF00, 0), (bat.PosZ, bat.PhysicalVelocityZ));   // a Graveyard's floor
        }
    }

    /// <summary>A Graveyard's floor is lower than the ground beside it, 0x1000: a step's height 0 is raised to the floor
    /// under it, and what stands above a lower floor falls to it. The Rat the same.</summary>
    [Theory]
    [InlineData(BatRules.BatObjectId)]
    [InlineData(RatRules.RatObjectId)]
    public void ItsHeightFollowsTheFloorItCrosses(byte animal)
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Graveyard, 1, 1, 3, 3);
        for (int i = 0; i < 9; i++)
        {
            world.Tile(4 + (i % 3), 1 + (i / 3)).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(4 + (i % 3), 1 + (i / 3)).OwnerPlayerId = Keeper;
        }

        ObjectState thing = world.SpawnObject(Db, animal, Keeper, world.TileIndex(new TilePos(3, 2)));
        thing.PosZ = 0x1000;
        var simulation = new GameSimulation(Db, world, 5, [new ObjectMovementSystem()]);
        var heights = new HashSet<int>();
        for (int t = 0; t < 250; t++)
        {
            simulation.Tick();
            Assert.Equal(FloorHeightRules.At(world, Db, thing.PosX, thing.PosY), thing.PosZ);
            heights.Add(thing.PosZ);
        }

        Assert.Contains(0x1000, heights);
        Assert.Contains(heights, z => z < 0x1000);
    }

    /// <summary>Process 11 as the Rat's, at the Bat's own speed, 0x3000 a second, and 300 turns of life.</summary>
    [Fact]
    public void ABatWandersItsKeepersGroundAtItsOwnSpeedAndDiesAfterThreeHundredTurns()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Graveyard, 1, 1, 12, 12);
        ObjectState bat = world.SpawnObject(Db, BatRules.BatObjectId, Keeper, world.TileIndex(new TilePos(6, 6)));
        Assert.Equal((CreatureState.CentreOf(6), CreatureState.CentreOf(6)), (bat.PosX, bat.PosY));
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(Db, world, 3, [new ObjectMovementSystem()]);
        var tiles = new HashSet<int>();
        int fastest = 0;
        for (int t = 0; t < 299; t++)
        {
            (int x, int y) = (bat.PosX, bat.PosY);
            simulation.Tick();
            fastest = Math.Max(fastest, Math.Max(Math.Abs(bat.PosX - x), Math.Abs(bat.PosY - y)));
            tiles.Add(bat.TileIndex);
            // The point is on the keeper's ground; a point nearer than a step is overshot first (0x0049F9E3).
            var point = new TilePos(bat.MoveDestinationX >> 12, bat.MoveDestinationY >> 12);
            Assert.Equal(Keeper, world.Tile(point).OwnerPlayerId);
        }

        Assert.True(tiles.Count > 10, $"{tiles.Count} tiles");
        Assert.InRange(fastest, 0x800, 0x1000);   // 0xC00 a turn, and a last step to the point
        Assert.Equal(1, Bats(world));
        simulation.Tick();
        Assert.Equal(0, Bats(world));
    }
}
