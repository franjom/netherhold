// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Kmf;
using DK2.Assets;
using DK2.Data;
using DK2.Data.Model;
using DK2.Data.Wad;
using DK2.TestSupport;

namespace DK2.Convert.Tests;

/// <summary>The renderer frame of ADR-0408's classic look: X east, Y up, Z north, left-handed.</summary>
public sealed class RenderMeshTests
{
    [Fact]
    public void LightningControlPointsRetainCtrlOrderAndRepeatedIds()
    {
        var primitive = new KmfPrimitive(0, 0,
            [new KmfVertex(Vector3.Zero, Vector3.UnitZ, Vector2.Zero),
                new KmfVertex(Vector3.UnitX, Vector3.UnitZ, Vector2.Zero)], []);
        var mesh = new KmfMesh("test", Vector3.Zero, 1, [primitive]);
        var model = new KmfModel(1, KmfKind.Animation, [], mesh, new KmfAnimation(1, [mesh]))
        {
            ControlPoints = [new KmfControlPoint(0x10000, 1001), new KmfControlPoint(0, 1000), new KmfControlPoint(0, 1001)],
        };
        var rendered = RenderMesh.FromModel(model);
        Assert.Equal(new uint[] { 1001, 1000, 1001 }, rendered.TaggedPoints.Select(p => p.Id));
        Assert.Equal(new[] { 1, 0, 0 }, rendered.TaggedPoints.Select(p => p.VertexIndex));
        Assert.Equal(1, rendered.ControlPoints[1001]);
    }

    /// <summary>A static mesh's CTRL entry is an index into its GEOM positions (<c>0x00580E40</c>); the point is that
    /// position in the renderer's frame, in file order, repeats kept. An animation resolves none this way.</summary>
    [Fact]
    public void AStaticMeshsControlPointsAreItsGeometryPositionsInRenderFrame()
    {
        var primitive = new KmfPrimitive(0, 0, [new KmfVertex(Vector3.Zero, Vector3.UnitZ, Vector2.Zero)], []);
        var mesh = new KmfMesh("test", Vector3.Zero, 1, [primitive]);
        var model = new KmfModel(1, KmfKind.Mesh, [], mesh)
        {
            ControlPoints = [new KmfControlPoint(1, 4002), new KmfControlPoint(0, 4000), new KmfControlPoint(1, 4002),
                new KmfControlPoint(9, 4003)],
            Geometry = [new Vector3(1, 2, 3), new Vector3(4, 5, 6)],
        };
        var rendered = RenderMesh.FromModel(model);
        Assert.Equal(new[] { new AnimationPoint(4002, new Vector3(4, -6, -5)), new AnimationPoint(4000, new Vector3(1, -3, -2)),
            new AnimationPoint(4002, new Vector3(4, -6, -5)) }, rendered.StaticPoints);
    }

    /// <summary>A range of tagged points as the mesh stands: an animation frame's resolved vertices or a static mesh's
    /// geometry points, in file order with repeats, ids outside the range left out.</summary>
    [Fact]
    public void CollectPointsTakesTheRangeFromAFramesTaggedPointsOrAStaticMeshsPoints()
    {
        var primitive = new KmfPrimitive(0, 0,
            [new KmfVertex(new Vector3(1, 2, 3), Vector3.UnitZ, Vector2.Zero),
                new KmfVertex(new Vector3(4, 5, 6), Vector3.UnitZ, Vector2.Zero)], []);
        var mesh = new KmfMesh("test", Vector3.Zero, 1, [primitive]);
        var animated = RenderMesh.FromModel(new KmfModel(1, KmfKind.Animation, [], mesh, new KmfAnimation(1, [mesh]))
        {
            ControlPoints = [new KmfControlPoint(0x10000, 2001), new KmfControlPoint(0, 1000), new KmfControlPoint(0, 2000),
                new KmfControlPoint(0x10000, 3000)],
        });
        var points = new List<Vector3>();
        animated.CollectPoints(2000, 2999, points);
        Assert.Equal(new[] { new Vector3(4, -6, -5), new Vector3(1, -3, -2) }, points);

        var still = RenderMesh.FromModel(new KmfModel(1, KmfKind.Mesh, [], mesh)
        {
            ControlPoints = [new KmfControlPoint(1, 2002), new KmfControlPoint(0, 6000)],
            Geometry = [new Vector3(1, 2, 3), new Vector3(4, 5, 6)],
        });
        still.CollectPoints(2000, 2999, points);
        Assert.Equal(new[] { new Vector3(4, -6, -5) }, points);
    }

    /// <summary>The rolling Boulder's mesh carries the fire points 2000-2018 (the presentation's FireyHead,
    /// <c>0x005A3AA0</c>), resolved on the still frame its unplayed clip shows.</summary>
    [InstallFact]
    public void TheRollingBoulderCarriesNineteenFirePoints()
    {
        string install = Dk2InstallGate.Path;
        using var wad = WadArchive.Open(Path.Combine(install, "Data", "Meshes.WAD"));
        var boulder = RenderMesh.FromModel(KmfReader.Read(wad.Extract("TRAP_BOULDER(Rolling).kmf")));
        var points = new List<Vector3>();
        boulder.CollectPoints(2000, 2999, points);
        Assert.Equal(19, points.Count);
    }

    /// <summary>The Electric Chair's mesh carries eight points, all in the 4000 range that its pulse's sparks link
    /// (<c>Render_MeshEffectPoints</c>, <c>0x005A3AA0</c>); the <c>G_</c> mesh Torture Details 0 draws carries none.</summary>
    [InstallFact]
    public void TheElectricChairMeshHasEightSparkPointsAndItsGMeshNone()
    {
        string install = Dk2InstallGate.Path;
        using var wad = WadArchive.Open(Path.Combine(install, "Data", "Meshes.WAD"));
        var chair = RenderMesh.FromModel(KmfReader.Read(wad.Extract("Torture_Electric_Chair.kmf")));
        Assert.Equal(new uint[] { 4000, 4002, 4004, 4005, 4006, 4007, 4008, 4009 }, chair.StaticPoints.Select(p => p.Id));
        Assert.Empty(RenderMesh.FromModel(KmfReader.Read(wad.Extract("G_Torture_Electric_Chair.kmf"))).StaticPoints);
    }

    /// <summary>Pins the formula; the owner's Level 1 comparison found the layout it gives
    /// unmirrored (ADR-0411).</summary>
    [Fact]
    public void TheMappingIsXMinusZMinusY()
    {
        Assert.Equal(new Vector3(1, -3, -2), RenderMesh.ToRenderFrame(new Vector3(1, 2, 3)));
    }

    /// <summary>A gold pile stands on the floor, and the straight Lair wall (DK2 Y = -0.5) lands
    /// one to two tiles up on the tile's north edge (DK2's Y runs south, ADR-0411).</summary>
    [InstallFact]
    public void PiecesLandOnTheNorthEdge()
    {
        using InstallArtProvider provider = OpenInstall(out GameDatabase _);

        RenderMesh gold = Load(provider, AssetRef.ForObject("Gold", AssetKind.Mesh), out _);
        Assert.All(gold.Positions, position => Assert.True(position.Y >= 0f, $"gold below the floor at {position}"));

        RenderMesh wall = Load(provider, AssetCatalogue.WallPiece("Lair", 7), out _);
        Assert.All(wall.Positions, position =>
        {
            Assert.Equal(0.5f, position.Z, 3);
            Assert.InRange(position.Y, 0.999f, 2.001f);
        });
    }

    /// <summary>
    /// The winding pin: for nearly every triangle, the face normal from its vertex order points
    /// the way the KMF's own vertex normals do. Unity draws the side that normal points to, so a
    /// mapping that kept the frame but got the order wrong would show every piece inside out.
    /// </summary>
    [InstallFact]
    public void TriangleOrderAgreesWithTheStoredNormals()
    {
        using InstallArtProvider provider = OpenInstall(out GameDatabase _);
        AssetRef[] keys =
        [
            AssetRef.ForObject("Gold", AssetKind.Mesh),
            AssetRef.ForTerrain("Rock", AssetKind.Mesh),
            .. Enumerable.Range(AssetCatalogue.FirstWallPiece,
                AssetCatalogue.LastWallPiece - AssetCatalogue.FirstWallPiece + 1)
                .Select(piece => AssetCatalogue.WallPiece("Lair", piece)),
        ];

        int agree = 0, total = 0;
        foreach (AssetRef key in keys)
        {
            RenderMesh mesh = Load(provider, key, out _);
            foreach (int[] list in mesh.Triangles)
            {
                for (int i = 0; i < list.Length; i += 3)
                {
                    Vector3 a = mesh.Positions[list[i]], b = mesh.Positions[list[i + 1]], c = mesh.Positions[list[i + 2]];
                    var face = Vector3.Cross(b - a, c - a);
                    if (face.LengthSquared() < 1e-12f)
                    {
                        continue;
                    }

                    Vector3 stored = mesh.Normals[list[i]] + mesh.Normals[list[i + 1]] + mesh.Normals[list[i + 2]];
                    total++;
                    if (Vector3.Dot(face, stored) > 0f)
                    {
                        agree++;
                    }
                }
            }
        }
        Assert.True(total > 50, $"only {total} triangles");
        Assert.True(agree >= total * 0.95, $"{agree} of {total} triangles face their stored normals");
    }

    private static InstallArtProvider OpenInstall(out GameDatabase database)
    {
        string install = Dk2InstallGate.Path;
        database = GameDatabaseLoader.Load(install);
        return InstallArtProvider.Open(install, database);
    }

    private static RenderMesh Load(InstallArtProvider provider, AssetRef key, out KmfModel model)
    {
        Assert.True(provider.TryResolve(key, out ResolvedAsset asset), key.ToString());
        Assert.True(provider.TryLoadModel(asset, out model), asset.InstallEntry);
        return RenderMesh.FromModel(model);
    }
}
