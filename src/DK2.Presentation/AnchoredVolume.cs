// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;

namespace DK2.Presentation;

/// <summary>The volume parameter <c>Casino_RoomUpdate</c> gives its party music (<c>0x004D63DE</c> to <c>0x004D645F</c>): the larger of the
/// two axis distances between the camera's point and the room's tile, capped at <c>0x2D000</c> (45 tiles), scales the music setting
/// (<c>0x0075AD17</c>) down linearly to zero. DK2 gives 1 when the tile is not explored, which ours does not test.</summary>
public static class AnchoredVolume
{
    /// <summary>The parameter's id, pushed at <c>0x004D645C</c>.</summary>
    public const byte ParameterId = 0x0E;
    private const int Reach = 0x2D000;

    /// <param name="anchor">The tile's point in the view's space.</param>
    /// <param name="focus">The camera's point in the same space, or none, which gives the whole setting.</param>
    /// <param name="setting">The music volume setting, 0 to 100.</param>
    public static byte Of(Vector3 anchor, Vector3? focus, int setting)
    {
        if (focus is not { } at)
        {
            return (byte)setting;
        }

        float tiles = Math.Max(Math.Abs(anchor.X - at.X), Math.Abs(anchor.Z - at.Z));
        int distance = tiles >= Reach / 4096f ? Reach : (int)(tiles * 4096f);
        return (byte)(setting - (setting * distance / Reach));
    }
}
