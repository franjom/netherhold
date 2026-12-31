// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;

namespace DK2.Presentation;

/// <summary>The pitch of a possessed Chicken's view (<c>0x0044C5F0</c>-<c>0x0044C691</c>): level, with a peck now and then
/// that nods the view an eighth of a turn and back over sixteen frames.</summary>
/// <remarks>DK2 steps it once a drawn frame. Remake choice (ADR-0828): once a
/// <see cref="ClassicCameraControls.NativeFramePeriod"/>, so a fast screen does not hurry the bird.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/possession-client.md")]
internal struct ChickenEye
{
    private const int Whole = 0x200, Bottom = 0x100, Step = 0x20, Odds = 0x14;

    private long _due;
    private int _peck;

    public int Pitch { get; private set; }

    public void Start(long clockMilliseconds)
    {
        _due = clockMilliseconds;
        _peck = 0;
        Pitch = PossessionView.Horizon;
    }

    /// <summary>The frames due by now, for a bird drawn at this point. Whether it pecks is worked out from the point
    /// alone, so a bird standing still either keeps pecking or never does.</summary>
    public void Advance(int x, int y, long clockMilliseconds)
    {
        for (; _due <= clockMilliseconds; _due += (long)ClassicCameraControls.NativeFramePeriod.TotalMilliseconds)
        {
            if (_peck != 0)
            {
                Pitch = _peck > Bottom ? _peck : Whole - _peck;
                _peck -= Step;
                continue;
            }

            Pitch = PossessionView.Horizon;
            if (Draw(Draw((uint)y, 0x2286) ^ Draw((uint)x, 0x16F2), Odds) == 0)
            {
                _peck = Whole;
            }
        }
    }

    // 0x005558D0 on a seed of its own.
    private static uint Draw(uint seed, uint count)
    {
        return BitOperations.RotateRight(unchecked(seed * 0x19660D + 0x3C6EF35F), 13) % count;
    }
}
