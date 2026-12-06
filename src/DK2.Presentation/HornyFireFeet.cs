// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>What a drawn creature's 6000-range mesh points give off (<see cref="CreatureView.FireFeet"/>).</summary>
public enum FireFeetKind : byte
{
    None,
    /// <summary>Effect 268 at every point, and effect 292 (a footprint) at each point on the floor.</summary>
    Fire,
    /// <summary>On a Water tile: effect 282 at every point and no footprint.</summary>
    Steam,
}

/// <summary>The Horned Reaper's burning feet: the bucket-5 arm of <c>Render_MeshEffectPoints</c> (<c>0x005A3AA0</c>, read
/// 0x005A3DC3-0x005A405D), run after each draw of a thing whose <c>+0x91</c> bit <c>0x80</c> is set. It collects the mesh's
/// points with ids 6000-6999. On a tile whose terrain has <c>+0x17B</c> bit <c>0x80</c> (Water) the effect is 282, "Horney's
/// steaming feet"; otherwise it is 268, "Horny's firey feet", and first every point within 0.01 of a tile of the floor
/// height (<c>0x004545C0</c>) gets effect 292, "Horney persistent fire step", whose <c>ktorch</c> flame outlives the step.
/// Then every collected point, last first, gets the 268 or 282. Every Reaper mesh in the install (REA3_*, Rea3-poseframe)
/// carries points 6000-6005.</summary>
/// <remarks>What sets <c>+0x91</c> bit <c>0x80</c> is unread (no direct store in the binary's text; Q907): ours gives it to every
/// living, shown creature with <see cref="CreatureFlags.IsHorny"/>, which only the Reaper has. The pace is the remake's 50 ms
/// quantum (<see cref="GemSparkleGate"/>, ADR-0494) in place of DK2's unknown frame rate.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/005A3AA0.md")]
public static class HornyFireFeet
{
    public const uint FirstPoint = 6000;
    public const uint LastPoint = 6999;
    public const ushort FireStepEffect = 292;
    public const ushort FieryFeetEffect = 268;
    public const ushort SteamingFeetEffect = 282;

    /// <summary>The double at <c>0x006707F0</c>: how close to the floor, in tiles, a point leaves a footprint.</summary>
    public const float FloorTolerance = 0.01f;

    /// <summary>The creature's fire-feet kind on <paramref name="terrain"/>, its tile's terrain.</summary>
    public static FireFeetKind KindOf(CreatureState creature, CreatureDef definition, TerrainDef terrain)
    {
        if (creature is null || definition is null || terrain is null
            || (definition.Flags & CreatureFlags.IsHorny) != CreatureFlags.IsHorny
            || creature.Activity == CreatureActivity.Dead || creature.ReaperHidden)
        {
            return FireFeetKind.None;
        }

        return terrain.IsWater ? FireFeetKind.Steam : FireFeetKind.Fire;
    }

    /// <summary>One draw's effects for <paramref name="creature"/>; <paramref name="points"/> is scratch.</summary>
    public static void Emit(ISceneFrameHost host, CreatureId creature, in CreatureView pose, List<Vector3> points)
    {
        if (pose.FireFeet == FireFeetKind.None)
        {
            return;
        }

        host.CollectControlPoints(creature, FirstPoint, LastPoint, points);
        if (pose.FireFeet == FireFeetKind.Fire)
        {
            float floor = pose.FloorHeight / (float)Fp32.One;
            for (int i = 0; i < points.Count; i++)
            {
                if (MathF.Abs(points[i].Y - floor) < FloorTolerance)
                {
                    host.RequestMeshPointEffect(FireStepEffect, RenderWorld.ToNative(points[i]));
                }
            }
        }

        ushort feet = pose.FireFeet == FireFeetKind.Steam ? SteamingFeetEffect : FieryFeetEffect;
        for (int i = points.Count - 1; i >= 0; i--)
        {
            host.RequestMeshPointEffect(feet, RenderWorld.ToNative(points[i]));
        }
    }
}
