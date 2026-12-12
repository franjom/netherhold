// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation;

/// <summary>Player +0x3C..+0x48: inclusive, expanding bounds retained when land is lost.</summary>
public readonly record struct OwnedAreaBounds
{
    public OwnedAreaBounds(TilePos minimum, TilePos maximum)
    {
        Minimum = minimum;
        Maximum = maximum;
    }

    public TilePos Minimum { get; }
    public TilePos Maximum { get; }

    /// <summary>0x004BA720: extend by one tile on a reached edge, clamped to the map interior.</summary>
    public OwnedAreaBounds Expand(TilePos tile, int width, int height)
    {
        int left = Minimum.X, top = Minimum.Y, right = Maximum.X, bottom = Maximum.Y;
        if (left >= tile.X)
        {
            left = Math.Max(1, tile.X - 1);
        }
        else if (right <= tile.X)
        {
            right = Math.Min(width - 2, tile.X + 1);
        }
        if (top >= tile.Y)
        {
            top = Math.Max(1, tile.Y - 1);
        }
        else if (bottom <= tile.Y)
        {
            bottom = Math.Min(height - 2, tile.Y + 1);
        }
        return new OwnedAreaBounds(new TilePos(left, top), new TilePos(right, bottom));
    }
}
