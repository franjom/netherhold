// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Kmf;
using DK2.Assets;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The creature on top of the hand, drawn hanging from the pointer (<c>0x0040D670</c>, drawn by
/// <c>0x0059B0C0</c>'s animated arm): its picked-up swing, art slot 11, as a screen mesh at the pointer.
/// The mesh is turned about its own Z and then X, scaled with the hand sprite (<see cref="Scale"/>) and looped once a
/// second of wall clock. The hand is drawn over it (HYPOTHESIS): DK2's hand is a save-under software cursor
/// (<c>0x005DC120</c>) drawn by <c>0x005DBB10</c> on events 0 and 2 of <c>0x005DBCD0</c> and restored on 1 and 3, taken to
/// be before and after the present; what raises those events, and so whether the mesh list is flushed first, is not traced. DK2 computes a depth for each vertex; whether and how it is tested is unread. Ours
/// sorts the triangles far to near, taking the smaller depth as nearer (HYPOTHESIS). Not drawn: a held object's art, and the
/// unique creature's texture variant.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hand-cursor-rendering.md")]
public sealed class HeldCreatureDangle
{
    /// <summary>The animation key of art slot 11, the shipped <c>-Swing</c> clips (the Imp's is <c>Imp_Swing(Picked_Up)</c>).</summary>
    public const string Animation = "held_in_hand";

    /// <summary>The turn about X (RenderInfo <c>+0x20</c>) and about Z (<c>+0x22</c>), 2048 to the turn.</summary>
    public const int AngleX = 0x700, AngleZ = 0x100;

    private readonly Dictionary<byte, Clip?> _clips = new Dictionary<byte, Clip?>();
    private float[] _depths = [];
    private int[] _order = [];
    private HudVertex[] _run = [];

    /// <summary>Screen pixels to the model unit. DK2 stores screen width x 200 / 640 in whole pixels
    /// (<c>0x0040D7B2..0x0040D7CC</c>) and scales the hand sprite by width / 640 across and height / 480 down
    /// (<c>0x0040C710</c>): 200 mesh pixels per hand pixel across, and on a 16:9 screen about 267 per hand pixel down. Ours
    /// scales the hand uniformly by height / 480 and the HUD factor about the pointer (ART_DIRECTION section 13,
    /// <see cref="HandCursorHud"/>), and the creature by 200 per hand pixel: DK2's ratio across, on any screen, and both
    /// ways at 4:3. Width x 200 / 640 against our uniform hand would make the creature a third too big at 16:9. The
    /// integer truncation is dropped.</summary>
    public static float Scale(int screenHeight, float hudFactor)
    {
        return screenHeight * 200f / 480f * hudFactor;
    }

    /// <summary>The swing's place in its loop: the millisecond clock in 4096ths of a second, wrapped to
    /// one second. The shift is 32-bit as DK2's is, so the loop skips once every 2^20 ms.</summary>
    public static float Phase(long milliseconds)
    {
        uint seconds = (unchecked((uint)milliseconds) << 12) / 1000;
        return (seconds & 0xFFF) / 4096f;
    }

    /// <summary>The creature type the hand shows hanging: the last thing picked up, when it is a
    /// creature. Gold and other objects answer null.</summary>
    public static CreatureDef? Held(WorldState world, GameDatabase database, PlayerId player)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        List<HandItem> hand = world.Player(player).Hand;
        if (hand.Count == 0 || hand[^1].IsObject || world.CreatureById(hand[^1].Id) is not CreatureState creature)
        {
            return null;
        }

        return database.CreatureById(creature.CreatureTypeId);
    }

    /// <summary>A model point in the renderer's frame to screen pixels and a depth: turned about DK2's Z,
    /// then about X, as row vectors, then scaled by <paramref name="scale"/> pixels to the unit from the pointer. Depth is
    /// in model units.</summary>
    public static Vector3 Project(Vector3 render, float pointerX, float pointerY, float scale)
    {
        // The renderer's frame is DK2's (x, -z, -y); back to DK2's, where z points down.
        float x = render.X, y = -render.Z, z = -render.Y;
        (float sinZ, float cosZ) = MathF.SinCos(AngleZ * MathF.PI / -1024f);
        (float sinX, float cosX) = MathF.SinCos(AngleX * MathF.PI / -1024f);
        float turnedX = x * cosZ + y * sinZ, turnedY = y * cosZ - x * sinZ;
        return new Vector3(pointerX + turnedX * scale, pointerY + (turnedY * cosX + z * sinX) * scale, z * cosX - turnedY * sinX);
    }

    /// <summary>Adds the held creature's triangles to <paramref name="frame"/>; nothing when the hand's
    /// top is no creature or its swing art is missing. <paramref name="screenHeight"/> and <paramref name="hudFactor"/> are
    /// the hand cursor's (<see cref="Scale"/>).</summary>
    public void Build(InstallArtProvider art, WorldState world, GameDatabase database, PlayerId player, float pointerX,
        float pointerY, int screenHeight, float hudFactor, long milliseconds, HudFrame frame)
    {
        if (art is null)
        {
            throw new ArgumentNullException(nameof(art));
        }

        if (frame is null)
        {
            throw new ArgumentNullException(nameof(frame));
        }

        if (Held(world, database, player) is not CreatureDef definition)
        {
            return;
        }

        if (!_clips.TryGetValue(definition.CreatureId, out Clip? clip))
        {
            clip = art.TryResolve(AssetRef.ForCreature(definition.Name, AssetKind.Animation, Animation), out ResolvedAsset asset)
                && art.TryLoadModel(asset, out KmfModel model) && model.Animation is { IsComplete: true } ? new Clip(model) : null;
            _clips.Add(definition.CreatureId, clip);
        }

        if (clip == null)
        {
            return;
        }

        clip.Animation.Sample(Phase(milliseconds), loop: false, clip.Positions);
        float scale = Scale(screenHeight, hudFactor);
        for (int i = 0; i < clip.Positions.Length; i++)
        {
            clip.Positions[i] = Project(clip.Positions[i], pointerX, pointerY, scale);
        }

        int count = Order(clip);
        IReadOnlyList<int[]> triangles = clip.Animation.Mesh.Triangles;
        int start = 0;
        while (start < count)
        {
            // One draw for each run of triangles that share a material, kept in depth order.
            int material = _order[start] >> 24, end = start;
            while (end < count && _order[end] >> 24 == material)
            {
                end++;
            }

            if (clip.Model.Materials[material].TextureNames.Count > 0)
            {
                Emit(clip, triangles[material], start, end, clip.Model.Materials[material], frame);
            }

            start = end;
        }
    }

    // Every triangle as (material << 24 | first index), sorted far to near by its summed depth.
    private int Order(Clip clip)
    {
        IReadOnlyList<int[]> triangles = clip.Animation.Mesh.Triangles;
        int total = 0;
        for (int material = 0; material < triangles.Count; material++)
        {
            total += triangles[material].Length / 3;
        }

        if (_order.Length < total)
        {
            _order = new int[total];
            _depths = new float[total];
            _run = new HudVertex[total * 3];
        }

        int count = 0;
        for (int material = 0; material < triangles.Count; material++)
        {
            int[] indices = triangles[material];
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                _order[count] = material << 24 | i;
                _depths[count++] = -(clip.Positions[indices[i]].Z + clip.Positions[indices[i + 1]].Z + clip.Positions[indices[i + 2]].Z);
            }
        }

        Array.Sort(_depths, _order, 0, count);
        return count;
    }

    private void Emit(Clip clip, int[] indices, int start, int end, KmfMaterial material, HudFrame frame)
    {
        IReadOnlyList<Vector2> uvs = clip.Animation.Mesh.Uvs;
        int vertices = 0;
        for (int t = start; t < end; t++)
        {
            int first = _order[t] & 0xFFFFFF;
            for (int corner = 0; corner < 3; corner++)
            {
                int index = indices[first + corner];
                Vector3 at = clip.Positions[index];
                Vector2 uv = uvs[index];
                _run[vertices++] = new HudVertex(at.X, at.Y, uv.X, uv.Y);
            }
        }

        frame.AddTriangles(new HudImage(material.TextureNames[0]), _run.AsSpan(0, vertices), new HudColor(255, 255, 255, 255),
            material.Blend == KmfBlend.Additive ? HudBlend.Additive : HudBlend.Alpha);
    }

    private sealed class Clip
    {
        public Clip(KmfModel model)
        {
            Model = model;
            Animation = new RenderAnimation(model);
            Positions = new Vector3[Animation.Mesh.Positions.Count];
        }

        public KmfModel Model { get; }
        public RenderAnimation Animation { get; }
        public Vector3[] Positions { get; }
    }
}
