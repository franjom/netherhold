// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Presentation;

public readonly record struct MinimapRasterPoint(int X, int Y);

public static class MinimapControlLayout
{
    /// <summary>The map's widget, [60,1504,416,1860) virtual; a corner over it comes first in the menu's list.</summary>
    public static bool IsMap(System.Numerics.Vector2 point)
    {
        return point.X >= 24 && point.X < 166.4f && point.Y >= 601.6f && point.Y < 744
            && ClassicHudControlLayout.ActionAt(point, false) == ClassicHudAction.None;
    }

    public static bool IsMagnifier(System.Numerics.Vector2 point)
    {
        return point.X >= 153.6f && point.X < ClassicHudControlLayout.Right && point.Y >= 729.6f && point.Y < 768;
    }
}

public readonly record struct MinimapZoom
{
    public int Level { get; }
    public bool IsWholeMap
    {
        get
        {
            return Level == -1;
        }
    }

    public int PixelsPerTile
    {
        get
        {
            return IsWholeMap ? 0 : 1 << Level;
        }
    }

    public static MinimapZoom WholeMap
    {
        get
        {
            return new MinimapZoom(-1);
        }
    }

    public MinimapZoom(int level)
    {
        if (level < -1 || level > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }

        Level = level;
    }
    public MinimapZoom ZoomIn()
    {
        return new MinimapZoom(Math.Min(Level + 1, 4));
    }

    public MinimapZoom ZoomOut()
    {
        return new MinimapZoom(Math.Max(Level - 1, -1));
    }

    public MinimapRasterPoint RasterOrigin(FpPosition3 focus)
    {
        if (IsWholeMap)
        {
            throw new InvalidOperationException("The whole map uses the fitted map bounds.");
        }

        return new MinimapRasterPoint(unchecked(0x400000 - (focus.X.Raw << (Level + 4))) >> 16,
            unchecked(0x400000 - (focus.Y.Raw << (Level + 4))) >> 16);
    }
    /// <summary>Where the 128-unit rock starts under raster point 0 (<c>0x0041AB36</c>-<c>0x0041AB39</c>): the focus in whole
    /// raster units, so the rock moves with the map. The whole map leaves it still (<c>0x0041ADA0</c>).</summary>
    public MinimapRasterPoint RockOffset(FpPosition3 focus)
    {
        return IsWholeMap ? default : new MinimapRasterPoint((focus.X.Raw >> (12 - Level)) & 127, (focus.Y.Raw >> (12 - Level)) & 127);
    }

    public MinimapRasterPoint Project(FpPosition3 position, FpPosition3 focus)
    {
        if (IsWholeMap)
        {
            throw new InvalidOperationException("The whole map uses the fitted map bounds.");
        }

        return new MinimapRasterPoint(64 + (position.X.Raw >> (12 - Level)) - (focus.X.Raw >> (12 - Level)),
            64 + (position.Y.Raw >> (12 - Level)) - (focus.Y.Raw >> (12 - Level)));
    }
}
