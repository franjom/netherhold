// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Pathfinding;

namespace DK2.Simulation.Tests;

public class NavMeshLocateCacheTests
{
    private const int U = NavMesh.UnitsPerTile;

    [Fact]
    public void ARestoredLocateCacheAnswersAsTheBuildLeftIt()
    {
        var grid = new Grid();
        NavMesh mesh = NavMesh.Build(grid), fresh = NavMesh.Build(grid);
        int[] built = mesh.CaptureLocateCache();
        int[] saved = (int[])built.Clone();
        for (int y = 0; y < grid.Height; y += 3)
        {
            for (int x = 0; x < grid.Width; x += 3)
            {
                mesh.Locate(x * U, y * U);
            }
        }

        int[] scrambled = mesh.CaptureLocateCache();
        Assert.True(built.Where((value, i) => value != scrambled[i]).Count() > 1);

        Assert.True(mesh.TryTakeLocateCache(built));

        Assert.Equal(built, mesh.CaptureLocateCache());
        foreach ((int x, int y) in new[] { (4, 4), (8, 8), (66, 40), (66, 100), (64, 64), (128, 128) })
        {
            Assert.Equal(fresh.Locate(x * U, y * U), mesh.Locate(x * U, y * U));
        }

        Assert.Equal(saved, built);
    }

    /// <summary>All sixteen or none: a slot that is no live triangle keeps the cache as it was.</summary>
    [Fact]
    public void ACacheWithADeadOrUnknownTriangleIsRefusedWhole()
    {
        var grid = new Grid();
        var mesh = NavMesh.Build(grid);
        grid.Filled = true;
        mesh.Retriangulate(grid, 70, 70, 71, 71);
        grid.Filled = false;
        mesh.Retriangulate(grid, 70, 70, 71, 71);
        int[] built = mesh.CaptureLocateCache();
        int other = Enumerable.Range(0, mesh.TriangleSlots).First(t => mesh.IsTriangleLive(t) && t != built[0]);
        int[] moved = [other, .. built[1..]];
        var bad = new List<int> { -1, mesh.TriangleSlots, int.MaxValue, int.MinValue };
        int dead = Enumerable.Range(0, mesh.TriangleSlots).FirstOrDefault(t => !mesh.IsTriangleLive(t), -1);
        Assert.True(dead >= 0);
        bad.Add(dead);

        foreach (int slot in bad)
        {
            Assert.False(mesh.TryTakeLocateCache([.. moved[..15], slot]));
            Assert.Equal(built, mesh.CaptureLocateCache());
        }

        Assert.False(mesh.TryTakeLocateCache(moved[..15]));
        Assert.False(mesh.TryTakeLocateCache([.. moved, other]));
        Assert.Equal(built, mesh.CaptureLocateCache());
        Assert.True(mesh.TryTakeLocateCache(moved));
        Assert.Equal(moved, mesh.CaptureLocateCache());
    }

    private sealed class Grid : INavByteGrid
    {
        public bool Filled { get; set; }

        public int Width
        {
            get
            {
                return 132;
            }
        }

        public int Height
        {
            get
            {
                return 132;
            }
        }

        public byte NavByte(int x, int y)
        {
            return (x >= 4 && x < 8 && y >= 4 && y < 8) || (x == 66 && y >= 40 && y < 100) || (Filled && x == 70 && y == 70)
                ? NavBytes.Solid : NavBytes.Floor;
        }
    }
}
