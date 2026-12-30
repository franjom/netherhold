// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Media;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The wall torch's fire in a possessed view (<c>0x0043BA61</c>-<c>0x0043BC06</c>): each frame DK2 asks group <c>0xFB</c> at the
/// nearest torch of the nine tiles around the camera's point and sets its parameter 0x0F by the distance; with no torch
/// there, or in an ordinary view, the sound stops. The full map (mode 7, <c>0x0043B90F</c>) leaves it as it is, and nothing asks
/// for camera mode 10, whose arm is this one too (<c>0x0043B8FE</c>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/0043B220.md")]
public static class TorchSound
{
    public const byte ParameterId = 0x0F;
    public static SoundVoiceId Voice { get; } = new SoundVoiceId(0x7F000005);
    private static readonly SoundCategory Category = new SoundCategory("object_torch");

    /// <summary>The torch to sound and its parameter; false when the nine tiles hold none. Columns run first and the first of
    /// two equally near wins (<c>0x0043BB43</c>).</summary>
    public static bool Nearest(WorldState world, TorchLayout torches, FpPosition3 focus, out TorchView torch, out byte parameter)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(torches);
        torch = default;
        int tileX = focus.X.Raw >> 12, tileY = focus.Y.Raw >> 12;
        uint best = uint.MaxValue;
        for (int x = tileX - 1; x <= tileX + 1; x++)
        {
            for (int y = tileY - 1; y <= tileY + 1; y++)
            {
                if (!world.Contains(new TilePos(x, y)) || torches.At((y * world.Width) + x) is not TorchView here)
                {
                    continue;
                }

                uint squared = Squared(here.PosX - focus.X.Raw) + Squared(here.PosY - focus.Y.Raw);
                if (squared < best)
                {
                    best = squared;
                    torch = here;
                }
            }
        }

        parameter = best == uint.MaxValue ? (byte)0 : ParameterAt(best);
        return best != uint.MaxValue;
    }

    /// <summary>100 less 25 for each square tile of <paramref name="squared"/> (in 1/4096), kept as a byte (<c>0x0060C75B</c>): past two
    /// tiles it wraps instead of ending at 0, and the torch is loud again or keeps its last volume. A suspected DK2 defect.</summary>
    public static byte ParameterAt(uint squared)
    {
        return unchecked((byte)(100u - (squared * 100u >> 14)));
    }

    /// <summary>The request at <paramref name="torch"/>. DK2 places a sound once, relative to the camera, and never moves this one.</summary>
    public static SoundRequest Request(in TorchView torch)
    {
        return new SoundRequest(Category, new SoundId(0xFB), new Vector3(torch.PosX / 4096f, torch.Height / 4096f, -torch.PosY / 4096f), Voice,
            HoldsOffset: true);
    }

    /// <summary>The light distance's part for one axis (<c>0x0043C260</c>).</summary>
    private static uint Squared(int distance)
    {
        return (uint)((long)distance * distance >> 12);
    }
}
