// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Core;
using DK2.Presentation;
using DK2.Simulation;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace DK2.GodotAdapter;

/// <summary>The ribbons behind swings, casts and hastened creatures (<see cref="PointTrails"/>), one additive quad instance a
/// cell among the blended items. DK2 draws them with its White texture, one colour throughout, so the shader needs none.</summary>
public partial class WorldScene
{
    private readonly PointTrails _trails = new PointTrails();
    private readonly List<LightningControlPoint> _trailPoints = new List<LightningControlPoint>(64);
    private ItemBatch? _trailItems;
    private ShaderMaterial? _trailMaterial;
    private Rid _trailMesh;

    void ISceneFrameHost.DrawTrails(CreatureId creature, in CreatureView pose)
    {
        ModelSlot slot = _drawn!.Slot;
        if (slot.Animation?.Player is not { } player || !_trails.Wants(creature, player.InstallationRevision, pose.Trails))
        {
            return;
        }

        player.CollectLightningPoints(_lightningLocalPoints);
        _trailPoints.Clear();
        foreach (AnimationPoint point in _lightningLocalPoints)
        {
            _trailPoints.Add(new LightningControlPoint(point.Id, slot.ToRender(point.Local)));
        }

        _trails.Draw(creature, _trailPoints);
    }

    private void DrawTrailItems()
    {
        IReadOnlyList<TrailCell> cells = _trails.Cells;
        if (cells.Count == 0)
        {
            return;
        }

        _trailItems ??= MakeTrailItems();
        for (int i = 0; i < cells.Count; i++)
        {
            TrailCell cell = cells[i];
            Vector3 a = ToGodot(RightHandedFrame.Point(cell.A)), b = ToGodot(RightHandedFrame.Point(cell.B));
            Vector3 c = ToGodot(RightHandedFrame.Point(cell.OlderB)), d = ToGodot(RightHandedFrame.Point(cell.OlderA));
            Vector3 centre = (a.Min(b).Min(c).Min(d) + a.Max(b).Max(c).Max(d)) * .5f;
            float radius = Mathf.Sqrt(Mathf.Max(Mathf.Max(centre.DistanceSquaredTo(a), centre.DistanceSquaredTo(b)),
                Mathf.Max(centre.DistanceSquaredTo(c), centre.DistanceSquaredTo(d))));
            AddItem(_trailItems, centre, radius, new Transform3D(new Basis(b, c, d), a), TrailColour(cell.Colour), TrailColour(cell.OlderColour));
        }
    }

    private static Color TrailColour(NVector3 colour)
    {
        return new Color(colour.X, colour.Y, colour.Z);
    }

    private ItemBatch MakeTrailItems()
    {
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        // Z selects the corner among the instance's four columns, X its row: 0 the newer, 1 the older.
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { new Vector3(0, 0, 3), new Vector3(0, 1, 0), new Vector3(1, 1, 1), new Vector3(1, 0, 2) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        _trailMesh = RenderingServer.MeshCreate();
        RenderingServer.MeshAddSurfaceFromArrays(_trailMesh, RenderingServer.PrimitiveType.Triangles, arrays);
        _trailMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/PointTrail.gdshader") };
        return CreateItemBatch(_trailMesh, _trailMaterial.GetRid(), BlendedItemBlend.Additive);
    }

    private void FreeTrails()
    {
        _trailMaterial?.Dispose();
        _trailMaterial = null;
        if (_trailMesh.IsValid)
        {
            RenderingServer.FreeRid(_trailMesh);
        }

        _trailMesh = default;
        _trailItems = null;
    }
}
