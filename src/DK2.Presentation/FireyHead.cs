// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The fire on a burning thing's 2000-range mesh points: the bucket-3 arm of <c>Render_MeshEffectPoints</c>
/// (<c>0x005A3AA0</c>, 0x005A3C8F-0x005A3DBA), run after each draw of a thing whose <c>+0x91</c> bit <c>0x20</c> is set: effect
/// 262, "firey head effect", at every point of the run, last first. The arm tests no thing kind. DK2's graphics-detail gate
/// (at least 4) is taken as passed; the pace is the 50 ms quantum, as <see cref="HornyFireFeet"/>'s. Which meshes carry
/// such points and who sets the bit: the records 005A3AA0, 0048BE50 and 004A10E0.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/005A3AA0.md")]
public static class FireyHead
{
    public const uint FirstPoint = 2000;
    public const uint LastPoint = 2999;

    /// <summary>Effect 0x106, "firey head effect" (push at 0x005A3D9F).</summary>
    public const ushort Effect = 262;

    /// <summary>Whether <paramref name="creature"/>'s draw gives off the fire: it burns and is not a corpse (DK2's body is a
    /// new thing, <c>0x004B0F20</c>). DK2 copies "burning" into the bit only at an art install (<c>0x0048BE50</c>,
    /// 0x0048C6B2-0x0048C6C6); ours follows the fire timer live, so DK2's fire may lag it by up to one install.</summary>
    [Dk2Behavior(Confidence.Hypothesis, "docs/research/functions/0048BE50.md")]
    public static bool CreatureBurns(CreatureState creature)
    {
        return creature is not null && creature.BurningTicks != 0 && !CreatureDeathRules.IsCorpse(creature);
    }

    /// <summary>Whether <paramref name="thing"/> is the rolling Boulder over lava: <c>Boulder_TerrainWear</c> clears the bit
    /// each tick (0x004A10EF) and its lava arm (terrain flag <c>0x100</c> on the tile holding its position) sets it (0x004A122D).</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004A10E0.md")]
    public static bool BoulderBurns(WorldState world, GameDatabase database, ObjectState thing)
    {
        if (world is null || database is null || thing is null || thing.ObjectTypeId != BoulderRules.ObjectId
            || thing.ProcessState != BoulderRules.ProcessState)
        {
            return false;
        }

        TilePos tile = CreatureState.TileOf(thing.PosX, thing.PosY);
        return world.Contains(tile) && database.TerrainById(world.Tile(tile).TerrainId).IsLava;
    }

    /// <summary>One draw's effects: 262 at every point of <paramref name="render"/> (the run's points in the renderers'
    /// frame, in point order), last first.</summary>
    public static void Request(ISceneFrameHost host, List<Vector3> render)
    {
        for (int i = render.Count - 1; i >= 0; i--)
        {
            host.RequestMeshPointEffect(Effect, RenderWorld.ToNative(render[i]));
        }
    }
}
