// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>Q2348: the water with Sine Wave Water off (<c>0x00448D80</c>, <c>0x00449140</c>, <c>0x004482C0</c>).</summary>
public sealed class WaterRippleFieldTests
{
    private const byte Path = 3, Water = 4;
    private const int Side = 48;
    private static readonly TilePos Focus = new TilePos(20, 20);
    private static readonly GameDatabase Database = new GameDatabase(
        [Terrain(Path, default), Terrain(Water, TerrainFlags.Water)], [], [PressFixture.Worker], new GlobalVariables());

    /// <summary>Worked by hand: a height of -1000 gives itself 1000 of motion and each neighbour -250; the heights are then
    /// 0 and trunc(-250 x 0.999) = -249. A step later the motions are 751 and -1, and the diagonal's -124 leaves -123.</summary>
    [Fact]
    public void APushSpreadsToItsFourNeighbours()
    {
        (WorldState world, WaterRippleField field) = Open();
        field.Push(Focus, 1000);
        Assert.Equal(-1000, field.HeightAt(41, 41));

        field.Step();
        Assert.Equal([0, -249, -249, -249, -249, 0], Around(field, 41, 41));
        field.Step();
        Assert.Equal([750, -249, -249, -249, -249, -123], Around(field, 41, 41));
        _ = world;
    }

    /// <summary>A sample is still when any of the four cells that meet at it has no water (<c>0x00448E49</c>-<c>0x00448E73</c>).</summary>
    [Fact]
    public void ASampleBesideDryGroundLiesStill()
    {
        (WorldState _, WaterRippleField field) = Open(dry: new TilePos(21, 20));
        field.Push(Focus, 1000);
        field.Step();
        // Tile 21 has the cells 42 and 43, so samples 42 to 44 touch it, 41 does not.
        Assert.Equal(0, field.HeightAt(42, 41));
        Assert.Equal(-249, field.HeightAt(40, 41));
        Assert.Equal(-249, field.HeightAt(41, 42));

        field.Push(new TilePos(21, 20), 1000);
        field.Step();
        Assert.Equal(0, field.HeightAt(43, 41));
    }

    [Fact]
    public void TheWaterComesToRest()
    {
        (WorldState _, WaterRippleField field) = Open();
        field.Push(Focus, 0x2000);
        for (int i = 0; i < 20_000; i++)
        {
            field.Step();
        }

        int version = field.Version;
        field.Step();
        Assert.Equal(version, field.Version);
    }

    /// <summary>The way a creature went is |x| + |y| + 2|z|, up to 0x2000, set as a depth at the centre of the tile it is
    /// in now; the tile it left must be water (<c>0x0048A5D2</c>-<c>0x0048A664</c>).</summary>
    [Theory]
    [InlineData(300, -200, 10, 520)]
    [InlineData(-4096, 4096, 100, 0x2000)]
    [InlineData(0, 0, 0, 0)]
    public void ACreatureThatMovedInWaterPushesItDown(int dx, int dy, int dz, int depth)
    {
        (WorldState world, WaterRippleField field) = Open();
        CreatureState creature = Creature(world, dx, dy, dz);
        field.Wade(world);
        Assert.Equal(-depth, field.HeightAt(((creature.PosX >> 12) * 2) + 1, ((creature.PosY >> 12) * 2) + 1));
    }

    [Fact]
    public void ACreatureOnDryGroundLeavesTheWaterAlone()
    {
        (WorldState world, WaterRippleField field) = Open(dry: Focus);
        Creature(world, 300, 0, 0);
        field.Wade(world);
        Assert.Equal(0, field.HeightAt(41, 41));

        // Stepping off the dry tile into the water does nothing either: the tile left decides.
        Creature(world, 4096, 0, 0);
        field.Wade(world);
        Assert.Equal(0, field.HeightAt(43, 41));
    }

    /// <summary>A creature that climbs out still pushes, at the dry tile it is in now.</summary>
    [Fact]
    public void ACreatureLeavingTheWaterPushesWhereItNowIs()
    {
        (WorldState world, WaterRippleField field) = Open(dry: new TilePos(21, 20));
        Creature(world, 4096, 0, 0);
        field.Wade(world);
        Assert.Equal(0, field.HeightAt(41, 41));
        Assert.Equal(-4096, field.HeightAt(43, 41));
    }

    /// <summary>The motion stops at 0x1000: from -0x2000 the sample rises to trunc(-0x1000 x 0.999) = -4091.</summary>
    [Fact]
    public void TheMotionIsHeldAtItsLimit()
    {
        (WorldState _, WaterRippleField field) = Open();
        field.Push(Focus, 0x2000);
        field.Step();
        Assert.Equal(-4091, field.HeightAt(41, 41));
    }

    /// <summary>Sample (42, 42) meets tile 21, 21 only by its corner.</summary>
    [Theory]
    [InlineData(21, 21)]
    [InlineData(20, 20)]
    [InlineData(21, 20)]
    [InlineData(20, 21)]
    public void EachOfTheFourCellsCloses(int x, int y)
    {
        (WorldState _, WaterRippleField field) = Open(dry: new TilePos(x, y));
        field.Push(new TilePos(20, 21), 4000);
        field.Push(new TilePos(21, 20), 4000);
        for (int i = 0; i < 3; i++)
        {
            field.Step();
            Assert.Equal(0, field.HeightAt(42, 42));
        }
    }

    /// <summary>The window follows the focus by whole tiles: what stays inside keeps its height, what enters is flat.</summary>
    [Fact]
    public void TheWindowKeepsWhatStaysInsideAndOpensFlat()
    {
        (WorldState world, WaterRippleField field) = Open();
        field.Push(new TilePos(4, 20), 700);    // the window's first tile, 20 - 16
        field.Push(new TilePos(5, 20), 800);
        field.Recentre(world, new TilePos(21, 20));
        Assert.Equal(0, field.HeightAt(73, 41));   // tile 36, which wraps on tile 4's samples
        Assert.Equal(-800, field.HeightAt(11, 41));
    }

    /// <summary>One step a call however late it is, past a 50 ms mark (<c>0x0043BF51</c>) and no sooner than 50 ms after the
    /// step before (<c>0x00448DA4</c>): 1201 is past the mark 1200 but 41 ms after 1160.</summary>
    [Fact]
    public void ItStepsEveryFiftyMilliseconds()
    {
        (WorldState world, WaterRippleField field) = Open();
        bool[] stepped = [.. new long[] { 1000, 1050, 1051, 1160, 1200, 1201, 1251 }.Select(at => field.Advance(world, Focus, at))];
        Assert.Equal([false, false, true, true, false, false, true], stepped);
    }

    /// <summary>z = -0.9 - h/131072 and the normal (west - east, north - south, up 2) with 1/16384 a height unit. A push
    /// lowers the height at once; the normals are those of the last step (<c>0x00449023</c>-<c>0x0044907D</c>). One step after
    /// a push of 0x2000 the sample is at -4091 and its neighbours at trunc(-2048 x 0.999) = -2045.</summary>
    [Fact]
    public void AVertexTakesItsHeightAndItsNormalOfTheLastStep()
    {
        (WorldState _, WaterRippleField field) = Open();
        field.Push(Focus, 0x2000);
        (Vector3 low, Vector3 flat) = LiquidSurfaceWave.RippleVertex(field, new LiquidGridPoint(Focus, 1, 1));
        Assert.Equal(new Vector3(20.5f, 0.9f - 0.0625f, -20.5f), low);
        Assert.Equal(Vector3.UnitY, flat);
        (_, Vector3 still) = LiquidSurfaceWave.RippleVertex(field, new LiquidGridPoint(Focus, 0, 1));
        Assert.Equal(Vector3.UnitY, still);

        field.Step();
        (Vector3 west, Vector3 slope) = LiquidSurfaceWave.RippleVertex(field, new LiquidGridPoint(Focus, 0, 1));
        Assert.Equal(0.9f - (2045 / 131072f), west.Y);
        Assert.Equal(Vector3.Normalize(new Vector3(4091 / 16384f, 2f, 0f)), slope);
        (_, Vector3 north) = LiquidSurfaceWave.RippleVertex(field, new LiquidGridPoint(Focus, 1, 0));
        Assert.Equal(Vector3.Normalize(new Vector3(0f, 2f, -4091 / 16384f)), north);
    }

    [Fact]
    public void ItRunsWithoutAllocating()
    {
        (WorldState world, WaterRippleField field) = Open();
        Creature(world, 300, 0, 0);
        field.Wade(world);
        field.Advance(world, Focus, 0);
        field.Advance(world, new TilePos(21, 20), 51);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 2; i < 20; i++)
        {
            field.Wade(world);
            field.Advance(world, new TilePos(20 + (i & 1), 20), i * 51);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    private static int[] Around(WaterRippleField field, int x, int y)
    {
        return [field.HeightAt(x, y), field.HeightAt(x - 1, y), field.HeightAt(x + 1, y), field.HeightAt(x, y - 1),
            field.HeightAt(x, y + 1), field.HeightAt(x + 1, y + 1)];
    }

    private static CreatureState Creature(WorldState world, int dx, int dy, int dz)
    {
        CreatureState creature = world.SpawnCreature(Database, PressFixture.Worker.CreatureId, PlayerIds.FirstKeeper, Focus);
        (creature.LastPosX, creature.LastPosY, creature.LastPosZ) = (creature.PosX, creature.PosY, creature.PosZ);
        creature.PosX += dx;
        creature.PosY += dy;
        creature.PosZ += dz;
        return creature;
    }

    private static (WorldState World, WaterRippleField Field) Open(TilePos? dry = null)
    {
        var tiles = new MapTile[Side * Side];
        Array.Fill(tiles, new MapTile(Water, 0, 0, 0));
        var world = WorldState.FromMap(Database, new LevelMap(Side, Side, tiles), [1, 2], false);
        if (dry is TilePos tile)
        {
            world.Tile(tile).TerrainId = Path;
        }

        var field = new WaterRippleField(Database);
        field.Recentre(world, Focus);
        return (world, field);
    }

    private static TerrainDef Terrain(byte id, TerrainFlags flags)
    {
        return new TerrainDef()
        {
            Name = "terrain" + id, TerrainId = id, Flags = flags, StartingHealth = 1, MaxHealth = 1, GoldValue = 0, ManaGain = 0,
            MaxManaGain = 0, Damage = 0, MaxHealthTypeTerrainId = id, DestroyedTypeTerrainId = id, Depth = new Fp32(0),
            NameStringId = 0, TooltipStringId = 0,
        };
    }
}
