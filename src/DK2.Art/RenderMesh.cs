// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art.Kmf;

namespace DK2.Art;

/// <summary>
/// One KMF mesh in the renderer's frame, ready to copy into an engine: X east, Y up, Z north,
/// one unit a tile, left-handed. Triangles are grouped by material, one list per
/// <see cref="KmfModel.Materials"/> entry, empty where a material is unused.
/// </summary>
/// <remarks>
/// A DK2 point maps as <c>(x, -z, -y)</c> and DK2's own vertex order is kept (ADR-0411). UVs are
/// as decoded, V counted down from the image's top row, so an engine that counts V up must take
/// the image's rows top first.
/// </remarks>
public sealed class RenderMesh
{
    private RenderMesh(Vector3[] positions, Vector3[] normals, Vector2[] uvs, int[][] triangles,
        KmfBlend[] blends, Dictionary<uint, int> controlPoints, IReadOnlyList<RenderControlPoint> taggedPoints,
        IReadOnlyList<AnimationPoint> staticPoints)
    {
        StaticPoints = staticPoints;
        ControlPoints = controlPoints;
        TaggedPoints = taggedPoints;
        Positions = positions;
        Normals = normals;
        Uvs = uvs;
        Triangles = triangles;
        Blends = blends;
    }

    public IReadOnlyList<Vector3> Positions { get; }

    /// <summary>An animation's tagged points (<see cref="KmfControlPoint"/>) as indices into
    /// <see cref="Positions"/>, by id; a static mesh's are not resolved (empty).</summary>
    public IReadOnlyDictionary<uint, int> ControlPoints { get; }
    /// <summary>Resolved animation CTRL points in file order, including repeated ids.</summary>
    public IReadOnlyList<RenderControlPoint> TaggedPoints { get; }

    /// <summary>A static mesh's tagged points in file order, model-local in this frame: each CTRL entry's vertex index
    /// into the GEOM positions (<c>0x00580E40</c>, STRONGLY INFERRED), repeats kept; empty for an animation.</summary>
    public IReadOnlyList<AnimationPoint> StaticPoints { get; }

    /// <summary>The tagged points with ids <paramref name="first"/> to <paramref name="last"/> as this mesh stands, in file
    /// order with repeats, model-local: an animation frame's resolved points, or a static mesh's
    /// (<see cref="StaticPoints"/>). <paramref name="points"/> is cleared first; nothing is allocated past its capacity.</summary>
    public void CollectPoints(uint first, uint last, List<Vector3> points)
    {
        if (points is null)
        {
            throw new ArgumentNullException(nameof(points));
        }

        points.Clear();
        for (int i = 0; i < TaggedPoints.Count; i++)
        {
            RenderControlPoint control = TaggedPoints[i];
            if (control.Id >= first && control.Id <= last && control.VertexIndex < Positions.Count)
            {
                points.Add(Positions[control.VertexIndex]);
            }
        }

        for (int i = 0; i < StaticPoints.Count; i++)
        {
            AnimationPoint point = StaticPoints[i];
            if (point.Id >= first && point.Id <= last)
            {
                points.Add(point.Local);
            }
        }
    }

    public IReadOnlyList<Vector3> Normals { get; }
    public IReadOnlyList<Vector2> Uvs { get; }

    /// <summary>Vertex indices, three a triangle, per material.</summary>
    public IReadOnlyList<int[]> Triangles { get; }

    /// <summary>Each triangle list's blend, from its material's flags
    /// (<see cref="KmfMaterial.Blend"/>); opaque where the model has no material.</summary>
    public IReadOnlyList<KmfBlend> Blends { get; }

    /// <summary>DK2's frame to the renderer's: <c>(x, -z, -y)</c>.</summary>
    public static Vector3 ToRenderFrame(Vector3 dk2)
    {
        return new Vector3(dk2.X, -dk2.Z, -dk2.Y);
    }

    /// <summary>The model's static mesh, or frame <paramref name="frame"/> of its animation, at
    /// detail level 0 (each primitive's first index list), as <c>GlbWriter</c> takes.</summary>
    public static RenderMesh FromModel(KmfModel model, int frame = 0)
    {
        if (model is null)
        {
            throw new ArgumentNullException(nameof(model));
        }

        if (frame < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frame));
        }

        KmfMesh mesh = model.Animation is { IsComplete: true } animation && frame < animation.Frames.Count
            ? animation.Frames[frame]
            : model.Mesh ?? throw new ArgumentException("A KMF group has no mesh.", nameof(model));

        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>[Math.Max(model.Materials.Count, 1)];
        for (int i = 0; i < triangles.Length; i++)
        {
            triangles[i] = [];
        }

        var firsts = new List<int>(mesh.Primitives.Count);
        foreach (KmfPrimitive primitive in mesh.Primitives)
        {
            int first = positions.Count;
            firsts.Add(first);
            foreach (KmfVertex vertex in primitive.Vertices)
            {
                positions.Add(ToRenderFrame(vertex.Position));
                normals.Add(ToRenderFrame(vertex.Normal));
                uvs.Add(vertex.TextureCoordinate);
            }
            int material = (int)Math.Min(primitive.MaterialIndex, (uint)(triangles.Length - 1));
            if (primitive.IndicesByDetailLevel.Count == 0)
            {
                continue;
            }

            foreach (byte index in primitive.IndicesByDetailLevel[0])
            {
                triangles[material].Add(first + index);
            }
        }
        var blends = new KmfBlend[triangles.Length];
        for (int i = 0; i < blends.Length && i < model.Materials.Count; i++)
        {
            blends[i] = model.Materials[i].Blend;
        }

        var controlPoints = new Dictionary<uint, int>();
        var taggedPoints = new List<RenderControlPoint>();
        if (model.Kind == KmfKind.Animation)
        {
            foreach (KmfControlPoint control in model.ControlPoints)
            {
                int primitive = (int)(control.Vertex & 0xFFFF), vertex = (int)(control.Vertex >> 16);
                if (primitive < mesh.Primitives.Count && vertex < mesh.Primitives[primitive].Vertices.Count)
                {
                    controlPoints.TryAdd(control.Id, firsts[primitive] + vertex);
                    taggedPoints.Add(new RenderControlPoint(control.Id, firsts[primitive] + vertex));
                }
            }
        }

        var staticPoints = new List<AnimationPoint>();
        if (model.Kind == KmfKind.Mesh)
        {
            foreach (KmfControlPoint control in model.ControlPoints)
            {
                if (control.Vertex < model.Geometry.Count)
                {
                    staticPoints.Add(new AnimationPoint(control.Id, ToRenderFrame(model.Geometry[(int)control.Vertex])));
                }
            }
        }

        return new RenderMesh([.. positions], [.. normals], [.. uvs],
            [.. triangles.Select(list => list.ToArray())], blends, controlPoints, taggedPoints, staticPoints);
    }
}

public readonly record struct RenderControlPoint(uint Id, int VertexIndex);
