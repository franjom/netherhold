// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>What a set <c>+0x92</c> bit 0 draws on an Electric Chair (<c>Render_MeshEffectPoints</c>, <c>0x005A3AA0</c>,
/// the arm at <c>0x005A406D</c>). Each drawn frame, a run of consecutive mesh control points with an id in 4000 to 4999 is
/// gathered and handed three times to the link pass <c>0x005A1340</c>, the pass an electrified creature's points below
/// 2000 go through once: a lightning bolt at amplitude 256 between pairs of points that are not neighbours in id, a pair
/// drawn when the render generator's <c>Random(8 * i)</c> gives 1 (<see cref="LightningCracklePairs"/>). The chair's
/// <c>Torture_Electric_Chair.kmf</c> carries eight such points (4000, 4002, 4004 to 4009); the <c>G_</c> mesh Torture
/// Details 0 swaps in carries none. The bit is the simulation's <see cref="ObjectState.TortureChairPulse"/>.</summary>
public static class ChairSparks
{
    /// <summary>The first control point id of the pass (the 4000 bucket's lower bound).</summary>
    public const uint FirstPoint = 4000;

    /// <summary>One past the last control point id of the pass.</summary>
    public const uint EndPoint = 5000;

    /// <summary>How many times a run goes through the link pass: the three calls at <c>0x005A4126</c>,
    /// <c>0x005A413E</c> and <c>0x005A4156</c>.</summary>
    public const int Passes = 3;

    /// <summary>Whether the chair's sparks show: its pulse holds, and the "Torture Details" option is 1, since any other
    /// value draws the <c>g_</c> art (<c>0x0049DD60</c>) and that mesh has no points to link.</summary>
    public static bool Shows(bool pulse, uint tortureDetails)
    {
        return pulse && tortureDetails == WorldState.TortureDetailsOn;
    }
}
