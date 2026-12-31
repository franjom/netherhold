// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The terrain ambience grid of <c>EffectGrid_UpdateAroundListener</c> (<c>0x0044E2A0</c>): an 11-by-11 grid of the tiles around the
/// listener, each cell the sound category of the tile's terrain (<c>+0x195</c>; the first-person <c>+0x19D</c> and the Temple's waterless <c>+0x199</c> below) when
/// the tile is explored, else none; the service's ambient pass (<c>0x00609480</c>, <c>0x00609A30</c>) plays group <c>0x2EA</c> in each category present
/// whose map has that group, at a point it derives from the cells. Docs: sound-effects-continuous.md section 4.</summary>
public sealed class AmbienceGridTests
{
    private static readonly PlayerId Viewer = new PlayerId(PlayerIds.FirstKeeper);

    [InstallFact]
    public void TheGridIsElevenBySquareOfTheExploredTilesCategoriesAroundTheListener()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.Load(install);
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(install, "Level1")!, [0, 1]);
        byte water = database.WaterTerrain!.TerrainId;
        var listener = new TilePos(20, 20);
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                world.Tile(x, y).ClearExploredBy(Viewer);
            }
        }

        world.Tile(20, 20).TerrainId = water;
        world.Tile(20, 20).SetExploredBy(Viewer);
        world.Tile(25, 25).TerrainId = water;     // the corner of the window
        world.Tile(25, 25).SetExploredBy(Viewer);
        world.Tile(26, 20).TerrainId = water;     // one outside it
        world.Tile(26, 20).SetExploredBy(Viewer);
        world.Tile(21, 20).TerrainId = water;     // inside, but not explored
        world.Tile(21, 20).ClearExploredBy(Viewer);

        string[] cells = AmbienceGrid.Cells(world, database, Viewer, listener);

        Assert.Equal(AmbienceGrid.Side * AmbienceGrid.Side, cells.Length);
        string category = database.TerrainById(water).SoundCategory;
        Assert.Equal("TERRAIN_WATER", category);
        Assert.Equal(category, cells[(5 * AmbienceGrid.Side) + 5]);                       // the listener's own tile
        Assert.Equal(category, cells[(10 * AmbienceGrid.Side) + 10]);                     // (25, 25)
        Assert.Equal(2, cells.Count(c => c == category));
        Assert.Equal(AmbienceGrid.Side * AmbienceGrid.Side - 2, cells.Count(c => c.Length == 0 || c != category));
    }

    /// <summary>Q2331: water and lava have a first-person category; every other terrain keeps its own.</summary>
    [InstallFact]
    public void InFirstPersonWaterAndLavaSoundDifferent()
    {
        (GameDatabase database, WorldState world) = Explored();
        world.Tile(20, 20).TerrainId = database.WaterTerrain!.TerrainId;
        world.Tile(21, 20).TerrainId = database.Terrain.Values.First(terrain => terrain.SoundCategory == "TERRAIN_LAVA").TerrainId;
        Lay(world, database, 18, 22, 2);

        Assert.Equal(("TERRAIN_WATER_1ST_PERSON", "TERRAIN_LAVA_1ST_PERSON", "ROOM_TEMPLE"), Heard(firstPerson: true));
        Assert.Equal(("TERRAIN_WATER", "TERRAIN_LAVA", "ROOM_TEMPLE_WATERLESS"), Heard(firstPerson: false));

        (string Water, string Lava, string Temple) Heard(bool firstPerson)
        {
            string[] cells = AmbienceGrid.Cells(world, database, Viewer, new TilePos(20, 20), firstPerson);
            return (cells[(5 * 11) + 5], cells[(5 * 11) + 6], cells[(7 * 11) + 3]);
        }
    }

    /// <summary>Q2331: a Temple has its pool, and its sound, from the first tile with all eight neighbours in the room.</summary>
    [InstallTheory]
    [InlineData(2, "ROOM_TEMPLE_WATERLESS")]
    [InlineData(3, "ROOM_TEMPLE")]
    public void ATempleTooThinForAPoolSoundsWaterless(int side, string category)
    {
        (GameDatabase database, WorldState world) = Explored();
        Lay(world, database, 20, 20, side);

        string[] cells = AmbienceGrid.Cells(world, database, Viewer, new TilePos(20, 20));

        Assert.Equal(category, cells[(5 * 11) + 5]);
        Assert.Equal(side * side, cells.Count(cell => cell == category));
    }

    private static (GameDatabase Database, WorldState World) Explored()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        byte rock = database.Terrain.Values.First(terrain => terrain.SoundCategory == "TERRAIN_ROCK").TerrainId;
        var world = WorldState.FromMap(database, new LevelMap(40, 40,
            [.. Enumerable.Repeat(new MapTile(rock, 0, 0, 0), 1600)]), [0, Viewer.Value]);
        for (int index = 0; index < world.TileCount; index++)
        {
            world.TileAtIndex(index).SetExploredBy(Viewer);
        }

        return (database, world);
    }

    private static void Lay(WorldState world, GameDatabase database, int x, int y, int side)
    {
        for (int index = 0; index < side * side; index++)
        {
            RoomRules.Place(database, ref world.Tile(x + (index % side), y + (index / side)), database.Room(RoomTypeId.Temple), Viewer);
        }
    }

    [Fact]
    public void ACategoryWithAnAmbientGroupGetsOneEmitterAtTheCentreOfItsCellsInViewSpace()
    {
        string[] cells = new string[AmbienceGrid.Side * AmbienceGrid.Side];
        Array.Fill(cells, "");
        cells[(5 * AmbienceGrid.Side) + 3] = "TERRAIN_WATER";    // two cells left of the listener's column
        cells[(5 * AmbienceGrid.Side) + 5] = "TERRAIN_WATER";    // the listener's own
        cells[(2 * AmbienceGrid.Side) + 8] = "TERRAIN_DIRT_PATH";  // no ambient group: no emitter

        List<AmbienceGrid.Emitter> emitters = AmbienceGrid.Emitters(cells, new TilePos(20, 30), category => category == "TERRAIN_WATER");

        AmbienceGrid.Emitter water = Assert.Single(emitters);
        Assert.Equal("TERRAIN_WATER", water.Category);
        // Cells (18, 30) and (20, 30): their centres' mean, (19.5 + 0.5 .. ) = 19.5, y 30.5; view space (x, 0, -y).
        Assert.Equal(new Vector3(19.5f, 0f, -30.5f), water.Position);
    }

    [Fact]
    public void OnlyTheTwoCategoriesWithTheMostCellsKeepAnEmitter_TheHeapOrderAndTheTieBreakAreInferred()
    {
        string[] cells = new string[AmbienceGrid.Side * AmbienceGrid.Side];
        Array.Fill(cells, "");
        void Put(string category, int count, int from) { for (int i = 0; i < count; i++) { cells[from + i] = category; } }
        Put("TERRAIN_LAVA", 3, 0);
        Put("TERRAIN_WATER", 5, 10);
        Put("ROOM_GRAVEYARD", 3, 30);   // ties LAVA on cells and came later: the first seen is kept (an inference)
        Put("ROOM_TORTURE", 1, 50);

        List<AmbienceGrid.Emitter> emitters = AmbienceGrid.Emitters(cells, new TilePos(20, 20), _ => true);

        Assert.Equal(["TERRAIN_WATER", "TERRAIN_LAVA"], emitters.Select(e => e.Category));
        // A heavier category without an ambient group does not take a slot from one that has it.
        Assert.Equal(["TERRAIN_LAVA", "ROOM_GRAVEYARD"],
            AmbienceGrid.Emitters(cells, new TilePos(20, 20), c => c is "TERRAIN_LAVA" or "ROOM_GRAVEYARD" or "ROOM_TORTURE").Select(e => e.Category));
    }

    [Fact]
    public void AnEmptyGridHasNoEmitters()
    {
        string[] cells = new string[AmbienceGrid.Side * AmbienceGrid.Side];
        Array.Fill(cells, "");
        Assert.Empty(AmbienceGrid.Emitters(cells, new TilePos(5, 5), _ => true));
    }

    [Fact]
    public void TheReusedListIsClearedAndRefilledWithoutAllocating()
    {
        string[] cells = new string[AmbienceGrid.Side * AmbienceGrid.Side];
        Array.Fill(cells, "");
        for (int i = 0; i < 30; i++)
        {
            cells[i] = "TERRAIN_LAVA";
        }

        for (int i = 30; i < 40; i++)
        {
            cells[i] = "ROOM_GRAVEYARD";
        }

        for (int i = 40; i < 70; i++)
        {
            cells[i] = "TERRAIN_WATER";
        }

        Func<string, bool> any = _ => true;
        var into = new List<AmbienceGrid.Emitter> { new AmbienceGrid.Emitter("STALE", Vector3.Zero) };
        AmbienceGrid.Emitters(cells, new TilePos(20, 20), any, into);

        long before = GC.GetAllocatedBytesForCurrentThread();
        AmbienceGrid.Emitters(cells, new TilePos(20, 20), any, into);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(["TERRAIN_LAVA", "TERRAIN_WATER"], into.Select(e => e.Category));
        Assert.Equal(AmbienceGrid.Emitters(cells, new TilePos(20, 20), any), into);
    }
}
