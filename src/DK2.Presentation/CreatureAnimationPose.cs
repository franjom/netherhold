// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>A read-only snapshot of an authoritative animation clock, sampled without advancing a renderer clock.</summary>
public readonly record struct CreatureAnimationPose
{
    public CreatureAnimationPose(int previousPhase, int phase, ActionAnimationFlags previousFlags, ActionAnimationFlags flags)
    {
        PreviousPhase = previousPhase;
        Phase = phase;
        PreviousFlags = previousFlags;
        Flags = flags;
    }

    public int PreviousPhase { get; }
    public int Phase { get; }
    public ActionAnimationFlags PreviousFlags { get; }
    public ActionAnimationFlags Flags { get; }

    public FrontEndPreviewPose Sample(float fraction)
    {
        if (!float.IsFinite(fraction))
        {
            throw new ArgumentOutOfRangeException(nameof(fraction));
        }

        FrontEndPreviewSegment segment = SegmentOf(PreviousFlags);
        FrontEndPreviewSegment currentSegment = SegmentOf(Flags);
        int previous = PreviousPhase;
        int phase = Phase;
        if (segment == currentSegment && phase < previous)
        {
            phase += Fp32.One;
        }

        float sample = previous + ((currentSegment - segment) * Fp32.One + phase - previous) * Math.Clamp(fraction, 0, 1);
        if (sample > 2 * Fp32.One) { sample -= 2 * Fp32.One; segment += 2; }
        else if (sample > Fp32.One) { sample -= Fp32.One; segment++; }
        if (segment > currentSegment)
        {
            segment = currentSegment;
        }

        return new FrontEndPreviewPose(segment, Math.Clamp(sample / Fp32.One, 0, 1));
    }

    private static FrontEndPreviewSegment SegmentOf(ActionAnimationFlags flags)
    {
        return (flags & ActionAnimationFlags.InStart) != 0 ? FrontEndPreviewSegment.Start
            : (flags & ActionAnimationFlags.InEnd) != 0 ? FrontEndPreviewSegment.End : FrontEndPreviewSegment.Main;
    }
}
