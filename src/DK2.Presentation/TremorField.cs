// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using System.Collections.Generic;
using System.Numerics;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>
/// The shaking of the walls and floor inside a Tremor (terrain-lattice.md section 8): DK2's second lattice, whose cells
/// hold a fresh random jitter every frame (<c>0x005A3310</c>, freed by <c>0x00576010</c>) over the identity grid, laid on
/// what the first lattice already bent (<c>0x0057B1F4</c>-<c>0x0057B2FE</c>). This holds the jitters, zero where no Tremor
/// is; the renderer blends the eight around a vertex as <c>0x0058F030</c> does.
/// </summary>
/// <remarks>Offsets are in DK2's frame: X east, Y south, Z down, one unit a tile. Points cover the tiles one beyond each
/// edge of the map. DK2 draws its cells in the order it lists the visible tiles, ours by row: the numbers differ, not
/// their spread.</remarks>
public sealed class TremorField
{
    /// <summary>The levels that shake; the lowest and the highest of the five keep their rest.</summary>
    public const int Levels = 3;
    private const int Border = 2;
    private const uint Range = 0x4000;
    private const float K17 = 1f / 131072f;

    private readonly int _mapWidth, _mapHeight;
    private readonly Vector3[] _offsets;
    private uint _seed;

    public TremorField(int mapWidth, int mapHeight)
    {
        _mapWidth = mapWidth;
        _mapHeight = mapHeight;
        Width = (2 * mapWidth) + (2 * Border);
        Height = ((2 * mapHeight) + (2 * Border)) * Levels;
        _offsets = new Vector3[Width * Height];
    }

    /// <summary>The offsets' columns: half-tile columns from two west of the map.</summary>
    public int Width { get; }

    /// <summary>The offsets' rows: for each half-tile row from two north of the map, its levels from the highest.</summary>
    public int Height { get; }

    /// <summary>The offsets, row by row (<see cref="Width"/> each).</summary>
    public ReadOnlySpan<Vector3> Offsets
    {
        get
        {
            return _offsets;
        }
    }

    /// <summary>The half-tile columns and rows that hold a shaking point, first and last, counted from the map's corner;
    /// the last before the first when none does.</summary>
    public (int West, int North, int East, int South) Bounds { get; private set; } = None;

    public bool Shaking
    {
        get
        {
            return Bounds.East >= Bounds.West;
        }
    }

    private static readonly (int, int, int, int) None = (0, 0, -1, -1);

    /// <summary>One frame: new jitters for the tiles inside a Tremor, none elsewhere.</summary>
    public void Advance(IReadOnlyList<TremorState> tremors)
    {
        if (Shaking)
        {
            Array.Clear(_offsets);
            Bounds = None;
        }

        (int west, int north, int east, int south) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        for (int i = 0; i < tremors.Count; i++)
        {
            if (tremors[i].Radius == 0)
            {
                continue;
            }

            west = Math.Min(west, (tremors[i].WorldX - tremors[i].Radius) >> 12);
            north = Math.Min(north, (tremors[i].WorldY - tremors[i].Radius) >> 12);
            east = Math.Max(east, (tremors[i].WorldX + tremors[i].Radius) >> 12);
            south = Math.Max(south, (tremors[i].WorldY + tremors[i].Radius) >> 12);
        }

        for (int y = Math.Max(north, -1); y <= Math.Min(south, _mapHeight); y++)
        {
            for (int x = Math.Max(west, -1); x <= Math.Min(east, _mapWidth); x++)
            {
                if (Covers(tremors, x, y))
                {
                    Jitter(x, y);
                }
            }
        }
    }

    /// <summary>The jitter of the point at half-tile column and row (<paramref name="column"/>, <paramref name="row"/>)
    /// and level 1 to 3, from the top.</summary>
    public Vector3 At(int column, int row, int level)
    {
        return _offsets[IndexOf(column, row, level)];
    }

    /// <summary>Whether the tile's centre lies inside a Tremor (<c>0x00441420</c>): the greater distance along an axis plus
    /// half the smaller, below the radius.</summary>
    public static bool Covers(IReadOnlyList<TremorState> tremors, int x, int y)
    {
        int centreX = (x << 12) + 0x800, centreY = (y << 12) + 0x800;
        for (int i = 0; i < tremors.Count; i++)
        {
            TremorState tremor = tremors[i];
            int dx = Math.Abs(centreX - tremor.WorldX), dy = Math.Abs(centreY - tremor.WorldY);
            if (tremor.Radius != 0 && Math.Max(dx, dy) + (Math.Min(dx, dy) >> 1) < tremor.Radius)
            {
                return true;
            }
        }

        return false;
    }

    // One tile's twelve points (0x005A3396-0x005A3569): two ranges, then down, south and east from the last point back.
    private void Jitter(int x, int y)
    {
        _seed = unchecked(_seed + 1);
        uint across = TerrainLattice.Rand(ref _seed, Range) + 1, down = TerrainLattice.Rand(ref _seed, Range) + 1;
        int middle = (int)across / 2;
        for (int i = 1; i >= 0; i--)
        {
            for (int j = 1; j >= 0; j--)
            {
                for (int level = Levels; level >= 1; level--)
                {
                    float dz = TerrainLattice.Rand(ref _seed, down) * K17;
                    float dy = ((int)TerrainLattice.Rand(ref _seed, across) - middle) * K17;
                    float dx = ((int)TerrainLattice.Rand(ref _seed, across) - middle) * K17;
                    _offsets[IndexOf((2 * x) + i, (2 * y) + j, level)] = new Vector3(dx, dy, dz);
                }
            }
        }

        (int west, int north, int east, int south) = Bounds;
        Bounds = east < west ? (2 * x, 2 * y, (2 * x) + 1, (2 * y) + 1)
            : (Math.Min(west, 2 * x), Math.Min(north, 2 * y), Math.Max(east, (2 * x) + 1), Math.Max(south, (2 * y) + 1));
    }

    private int IndexOf(int column, int row, int level)
    {
        return ((((row + Border) * Levels) + level - 1) * Width) + column + Border;
    }
}
