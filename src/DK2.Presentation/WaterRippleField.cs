// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The water's height field while Sine Wave Water is off (<c>0x00448C20</c>, <c>0x00449140</c>,
/// <c>0x00448D80</c>): 64x64 samples, two a tile, wrapping over the map and kept around the camera's focus. It lies flat
/// until a creature moving in water pushes it down (<see cref="Wade"/>).</summary>
/// <remarks>DK2 looks a sample up by its wrapped place alone, so a push or a tile more than 16 tiles from the focus
/// shares the sample of one inside the window. Ours keeps that.</remarks>
public sealed class WaterRippleField
{
    public const int Size = 64, SamplesPerTile = 2, StepMilliseconds = 50;
    private const int Mask = Size - 1, Limit = 0x1000, DeepestPush = 0x2000;

    /// <summary>What each step leaves of a height, times 65536 (the double at <c>0x0066D188</c>).</summary>
    private const double Damping = 65470.464;

    private readonly GameDatabase _database;
    private readonly short[] _heights = new short[Size * Size], _motion = new short[Size * Size];
    private readonly int[] _slopeX = new int[Size * Size], _slopeY = new int[Size * Size];
    private readonly bool[] _closed = new bool[Size * Size];
    private int _centreX, _centreY;
    private long _mark, _steppedAt;
    private bool _started;

    public WaterRippleField(GameDatabase database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    /// <summary>Moves with every change of a height: a renderer's copy is stale when it does.</summary>
    public int Version { get; private set; }

    /// <summary>The raw height at a half-tile sample of the map, up positive, 131072 a tile.</summary>
    public int HeightAt(int sampleX, int sampleY)
    {
        return _heights[Index(sampleX, sampleY)];
    }

    /// <summary>The height above the rest and the ground-plane slope at a sample as the draw takes them
    /// (<c>0x005A297E</c>-<c>0x005A29F9</c>): the normal is (X, Y, 2 up) before it is normalised. The slope is the last
    /// step's: a push lowers the height at once and tilts the water with the next step.</summary>
    public Vector3 Sample(int sampleX, int sampleY)
    {
        int index = Index(sampleX, sampleY);
        return new Vector3(_slopeX[index] / 65536f, _slopeY[index] / 65536f, _heights[index] / 131072f);
    }

    /// <summary>Recentres the field when a 50 ms mark has been passed (<c>0x0043BF42</c>-<c>0x0043BFB7</c>) and then steps
    /// it, unless the last step was less than 50 ms ago (<c>0x00448D94</c>-<c>0x00448DAD</c>): the marks do not move with
    /// a late frame and the step's own clock does, so a short frame after a long one drops a step. True when it
    /// stepped.</summary>
    public bool Advance(WorldState world, TilePos focus, long milliseconds)
    {
        if (!_started)
        {
            _started = true;
            _mark = _steppedAt = milliseconds;
        }

        if (milliseconds <= _mark + StepMilliseconds)
        {
            return false;
        }

        _mark += (milliseconds - _mark) / StepMilliseconds * StepMilliseconds;
        Recentre(world, focus);
        if (milliseconds - _steppedAt < StepMilliseconds)
        {
            return false;
        }

        _steppedAt = milliseconds;
        Step();
        return true;
    }

    /// <summary>One turn's creatures (<c>0x0048A5AA</c>-<c>0x0048A670</c>): each that moved from a Water tile sets the
    /// sample at its tile's centre to minus the way it went, |x| + |y| + 2|z|, 0x2000 at most (<c>0x004482C0</c>).</summary>
    public void Wade(WorldState world)
    {
        foreach (CreatureState creature in world.Creatures)
        {
            int way = Math.Abs(creature.PosX - creature.LastPosX) + Math.Abs(creature.PosY - creature.LastPosY)
                + (2 * Math.Abs(creature.PosZ - creature.LastPosZ));
            if (way != 0 && IsWater(world, new TilePos(creature.LastPosX >> 12, creature.LastPosY >> 12)))
            {
                Push(new TilePos(creature.PosX >> 12, creature.PosY >> 12), way);
            }
        }
    }

    internal void Push(TilePos tile, int way)
    {
        _heights[Index((tile.X * SamplesPerTile) + (SamplesPerTile / 2), (tile.Y * SamplesPerTile) + (SamplesPerTile / 2))]
            = (short)-Math.Min(way, DeepestPush);
        Version++;
    }

    /// <summary>Moves the window to <paramref name="focus"/> (<c>0x00449140</c>): samples that enter it start flat, and
    /// which samples are closed (off the map or no Water) is read again. Nothing is read while the focus tile stays.</summary>
    internal void Recentre(WorldState world, TilePos focus)
    {
        int x = focus.X * SamplesPerTile, y = focus.Y * SamplesPerTile;
        if (x == _centreX && y == _centreY)
        {
            return;
        }

        for (int j = -Size / 2; j < Size / 2; j++)
        {
            for (int i = -Size / 2; i < Size / 2; i++)
            {
                int sampleX = x + i, sampleY = y + j, index = Index(sampleX, sampleY);
                _closed[index] = !IsWater(world, new TilePos(sampleX >> 1, sampleY >> 1));
                if (!InWindow(sampleX - _centreX) || !InWindow(sampleY - _centreY))
                {
                    _heights[index] = _motion[index] = 0;
                }
            }
        }

        _centreX = x;
        _centreY = y;
    }

    /// <summary>One step (<c>0x00448DB2</c>-<c>0x00448FCB</c>), from the last sample to the first: a sample whose four
    /// cells are all water takes the mean of its neighbours less its height into its motion, another lies still; then
    /// each height takes its motion and loses a thousandth, and the slopes are taken (<c>0x00448FD8</c>-<c>0x0044909C</c>).</summary>
    internal void Step()
    {
        bool moved = false;
        for (int y = Size - 1; y >= 0; y--)
        {
            int row = y * Size, below = ((y + 1) & Mask) * Size, above = ((y - 1) & Mask) * Size;
            for (int x = Size - 1; x >= 0; x--)
            {
                int left = (x - 1) & Mask, right = (x + 1) & Mask, index = row + x;
                if (_closed[index] || _closed[row + left] || _closed[above + x] || _closed[above + left])
                {
                    moved |= _heights[index] != 0;
                    _heights[index] = _motion[index] = 0;
                    continue;
                }

                int mean = (_heights[row + right] + _heights[above + x] + _heights[below + x] + _heights[row + left]) / 4;
                _motion[index] = (short)Math.Clamp(mean - _heights[index] + _motion[index], -Limit, Limit);
            }
        }

        for (int i = 0; i < _heights.Length; i++)
        {
            int sum = Math.Clamp(_heights[i] + _motion[i], short.MinValue, short.MaxValue);
            short height = (short)((int)(sum * Damping) / 65536);
            moved |= height != _heights[i];
            _heights[i] = height;
        }

        for (int y = 0; y < Size; y++)
        {
            int row = y * Size, below = ((y + 1) & Mask) * Size, above = ((y - 1) & Mask) * Size;
            for (int x = 0; x < Size; x++)
            {
                int slopeX = (_heights[row + ((x - 1) & Mask)] - _heights[row + ((x + 1) & Mask)]) * 4;
                int slopeY = (_heights[above + x] - _heights[below + x]) * 4;
                moved |= slopeX != _slopeX[row + x] || slopeY != _slopeY[row + x];
                _slopeX[row + x] = slopeX;
                _slopeY[row + x] = slopeY;
            }
        }

        if (moved)
        {
            Version++;
        }
    }

    private bool IsWater(WorldState world, TilePos tile)
    {
        return world.Contains(tile) && (_database.TerrainById(world.Tile(tile).TerrainId).Flags & TerrainFlags.Water) != 0;
    }

    private static bool InWindow(int offset)
    {
        return offset >= -Size / 2 && offset < Size / 2;
    }

    private static int Index(int sampleX, int sampleY)
    {
        return ((sampleY & Mask) * Size) + (sampleX & Mask);
    }
}
