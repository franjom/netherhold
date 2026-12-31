// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Kmf;

namespace DK2.Presentation;

/// <summary>An animated model drawn flat on the screen (<c>0x00579A10</c>, drawn by <c>0x00577F10</c>): the caller samples
/// it, moves <see cref="Positions"/> to screen pixels with a depth, and draws. DK2 computes a depth for each vertex;
/// whether and how it is tested is unread. Ours sorts the triangles far to near, taking the smaller depth as nearer
/// (HYPOTHESIS). Allocates nothing after construction.</summary>
public sealed class ScreenClip
{
    private readonly float[] _depths;
    private readonly int[] _order;
    private readonly HudVertex[] _run;
    private readonly RenderAnimation _animation;
    private readonly KmfModel _model;

    public ScreenClip(KmfModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _animation = new RenderAnimation(model);
        Positions = new Vector3[_animation.Mesh.Positions.Count];
        int total = 0;
        foreach (int[] indices in _animation.Mesh.Triangles)
        {
            total += indices.Length / 3;
        }

        _order = new int[total];
        _depths = new float[total];
        _run = new HudVertex[total * 3];
    }

    /// <summary>The sampled pose, in the renderer's frame until the caller projects it.</summary>
    public Vector3[] Positions { get; }

    public void Sample(float phase, bool loop)
    {
        _animation.Sample(phase, loop, Positions);
    }

    /// <summary>A sampled point in DK2's own frame, where z points down; the renderer's is DK2's (x, -z, -y).</summary>
    public static Vector3 ToDk2(Vector3 render)
    {
        return new Vector3(render.X, -render.Z, -render.Y);
    }

    /// <summary>DK2's triangle sink (<c>0x0058BA0E</c>-<c>0x0058BA43</c>, a clipped triangle's pieces too) drops one whose screen
    /// cross product is negative, y down.</summary>
    public static bool Faces(in HudVertex a, in HudVertex b, in HudVertex c)
    {
        return ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X)) >= 0;
    }

    /// <summary>Adds the projected triangles that face the viewer, one draw for each run that shares a material, in depth order;
    /// <paramref name="uniqueSkin"/> draws them in the unique skin (<see cref="UniqueCreatureSkin"/>).</summary>
    public void Draw(HudFrame frame, bool uniqueSkin = false)
    {
        if (frame is null)
        {
            throw new ArgumentNullException(nameof(frame));
        }

        IReadOnlyList<int[]> triangles = _animation.Mesh.Triangles;
        int count = Order(triangles);
        int start = 0;
        while (start < count)
        {
            int material = _order[start] >> 24, end = start;
            while (end < count && _order[end] >> 24 == material)
            {
                end++;
            }

            if (_model.Materials[material].TextureNames.Count > 0)
            {
                Emit(triangles[material], start, end, _model.Materials[material], uniqueSkin, frame);
            }

            start = end;
        }
    }

    // Every triangle as (material << 24 | first index), sorted far to near by its summed depth.
    private int Order(IReadOnlyList<int[]> triangles)
    {
        int count = 0;
        for (int material = 0; material < triangles.Count; material++)
        {
            int[] indices = triangles[material];
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                _order[count] = material << 24 | i;
                _depths[count++] = -(Positions[indices[i]].Z + Positions[indices[i + 1]].Z + Positions[indices[i + 2]].Z);
            }
        }

        Array.Sort(_depths, _order, 0, count);
        return count;
    }

    private void Emit(int[] indices, int start, int end, KmfMaterial material, bool uniqueSkin, HudFrame frame)
    {
        IReadOnlyList<Vector2> uvs = _animation.Mesh.Uvs;
        int vertices = 0;
        for (int t = start; t < end; t++)
        {
            int first = _order[t] & 0xFFFFFF;
            for (int corner = 0; corner < 3; corner++)
            {
                int index = indices[first + corner];
                Vector3 at = Positions[index];
                Vector2 uv = uvs[index];
                _run[vertices + corner] = new HudVertex(at.X, at.Y, uv.X, uv.Y);
            }

            if (Faces(_run[vertices], _run[vertices + 1], _run[vertices + 2]))
            {
                vertices += 3;
            }
        }

        if (vertices == 0)
        {
            return;
        }

        string texture = material.TextureNames[0];
        frame.AddTriangles(new HudImage(uniqueSkin ? UniqueCreatureSkin.TextureName(texture) : texture), _run.AsSpan(0, vertices), new HudColor(255, 255, 255, 255),
            material.Blend == KmfBlend.Additive ? HudBlend.Additive : HudBlend.Alpha);
    }
}
