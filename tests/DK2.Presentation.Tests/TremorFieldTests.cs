// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>Q2281: the shaking inside a Tremor (<c>0x005A3310</c>, <c>0x00441420</c>).</summary>
public sealed class TremorFieldTests
{
    private const float K17 = 1f / 131072f;
    private const int Side = 24;

    /// <summary>The first cell drawn, worked with the LCG apart from the code (seed 1): the ranges are 9283 and 13381 and the
    /// draws go from the last point back, down, south, then east.</summary>
    [Fact]
    public void ACellsPointsAreDrawnFromTheLastBack()
    {
        var field = new TremorField(Side, Side);
        field.Advance([At(10, 12, 0x400)]);
        uint seed = 1;
        uint across = Next(ref seed, 0x4000) + 1, down = Next(ref seed, 0x4000) + 1;
        Assert.Equal((9283u, 13381u), (across, down));
        Assert.Equal((20, 24, 21, 25), field.Bounds);
        foreach ((int column, int row) in new[] { (21, 25), (21, 24), (20, 25), (20, 24) })
        {
            for (int level = 3; level >= 1; level--)
            {
                float z = Next(ref seed, down) * K17;
                float y = ((int)Next(ref seed, across) - (int)(across / 2)) * K17;
                float x = ((int)Next(ref seed, across) - (int)(across / 2)) * K17;
                Assert.Equal(new Vector3(x, y, z), field.At(column, row, level));
            }
        }
    }

    /// <summary>A tile shakes when its centre is nearer than the radius: the longer way plus half the shorter.</summary>
    [Fact]
    public void ATremorShakesTheTilesWhoseCentresItReaches()
    {
        TremorState[] tremors = [At(10, 10, 0x2800)];
        Assert.True(TremorField.Covers(tremors, 12, 10));
        Assert.False(TremorField.Covers(tremors, 13, 10));
        // 2 + 1/2 tiles is the radius itself, which is not inside.
        Assert.False(TremorField.Covers(tremors, 12, 11));
        Assert.True(TremorField.Covers(tremors, 11, 11));
        Assert.False(TremorField.Covers([At(10, 10, 0)], 10, 10));

        var field = new TremorField(Side, Side);
        field.Advance(tremors);
        Assert.NotEqual(Vector3.Zero, field.At(24, 20, 2));
        Assert.Equal(Vector3.Zero, field.At(26, 20, 2));
        Assert.Equal(Vector3.Zero, field.At(24, 22, 2));
        Assert.Equal((16, 16, 25, 25), field.Bounds);
    }

    [Fact]
    public void ItChangesEveryFrameAndLiesStillAfterTheLastTremor()
    {
        var field = new TremorField(Side, Side);
        Assert.False(field.Shaking);
        TremorState[] tremors = [At(10, 10, 0x1000), default];
        field.Advance(tremors);
        Vector3 first = field.At(20, 20, 1);
        field.Advance(tremors);
        Assert.NotEqual(first, field.At(20, 20, 1));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
        {
            field.Advance(tremors);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        tremors[0].Radius = 0;
        field.Advance(tremors);
        Assert.False(field.Shaking);
        Assert.True(field.Offsets.IndexOfAnyExcept(Vector3.Zero) < 0);
    }

    /// <summary>The window reaches one tile past the map, no further.</summary>
    [Fact]
    public void ATremorInTheCornerStaysInTheField()
    {
        var field = new TremorField(Side, Side);
        field.Advance([At(0, 0, 0x5000), At(Side - 1, Side - 1, 0x5000)]);
        Assert.Equal((-2, -2, (2 * Side) + 1, (2 * Side) + 1), field.Bounds);
        Assert.NotEqual(Vector3.Zero, field.At(-2, -2, 1));
        Assert.NotEqual(Vector3.Zero, field.At((2 * Side) + 1, (2 * Side) + 1, 3));
    }

    private static TremorState At(int x, int y, ushort radius)
    {
        return new TremorState { WorldX = (x << 12) + 0x800, WorldY = (y << 12) + 0x800, Radius = radius };
    }

    private static uint Next(ref uint seed, uint range)
    {
        seed = unchecked((seed * 1664525) + 1013904223);
        return BitOperations.RotateRight(seed, 13) % range;
    }
}
