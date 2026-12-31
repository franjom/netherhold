// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Kmf;
using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class HeroWallMaterialTests
{
    [Theory]
    [InlineData(1, 204)]
    [InlineData(5, 1024)]
    [InlineData(6, 1228)]
    [InlineData(7, 1433)]
    [InlineData(20, 0)]
    [InlineData(24, 819)]
    [InlineData(26, 1228)]
    [InlineData(0, 0)]
    [InlineData(255, 3072)]
    public void TheCampaignPhaseUsesTheProfileSlot(byte launchedSlot, int expectedRaw)
    {
        var profile = new CampaignProfile { LevelNumber = launchedSlot };
        Assert.Equal(new Fp32(expectedRaw), HeroWallMaterial.CampaignPhase(profile));
    }

    [Fact]
    public void EachMaterialUsesItsOwnFrameCountAtTheLevelFivePhase()
    {
        KmfVertex[] vertices =
        [
            new KmfVertex(Vector3.Zero, Vector3.UnitZ, Vector2.Zero),
            new KmfVertex(Vector3.UnitX, Vector3.UnitZ, Vector2.UnitX),
            new KmfVertex(Vector3.UnitY, Vector3.UnitZ, Vector2.UnitY),
        ];
        var model = new KmfModel(1, KmfKind.Mesh,
        [
            new KmfMaterial("brick", ["decayed", "intact"], 0, 0, 0, ""),
            new KmfMaterial("hero", Enumerable.Range(0, 20).Select(i => "hero" + i).ToArray(), 0, 0, 0, ""),
            new KmfMaterial("single", ["single"], 0, 0, 0, ""),
            new KmfMaterial("environment", [], 0, 0, 0, "env"),
        ], new KmfMesh("wall", Vector3.Zero, 1,
        [
            new KmfPrimitive(0, 1, vertices, [new byte[] { 0, 1, 2 }]),
            new KmfPrimitive(1, 1, vertices, [new byte[] { 0, 1, 2 }]),
            new KmfPrimitive(2, 1, vertices, [new byte[] { 0, 1, 2 }]),
            new KmfPrimitive(3, 1, vertices, [new byte[] { 0, 1, 2 }]),
        ]));

        var piece = TerrainPiece.FromModel(model, new Fp32(1024));

        Assert.Equal(new[] { "decayed", "hero5", "single", "env" }, piece.Recipes.Select(r => r.Texture));

        // Outside the campaign the phase is 1.0 or more, held to each material's last frame (0x0058637E).
        var other = TerrainPiece.FromModel(model, HeroWallMaterial.OtherModesPhase);
        Assert.Equal(new[] { "intact", "hero19", "single", "env" }, other.Recipes.Select(r => r.Texture));
        Assert.Equal(4, piece.Triangles.Count);
    }

    [InstallFact]
    public void TheShippedPartSixSelectsItsLevelFiveHeroMaterialAndCachesThePhaseSeparately()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.Load(install);
        TerrainDef terrain = database.Terrain.Values.First(t => (t.Flags & TerrainFlags.PlayerColouredWall) != 0);
        AssetRef key = AssetCatalogue.HeroWallPiece(terrain.Name, 6);
        var art = InstallArtProvider.Open(install, database);
        Assert.True(art.TryResolve(key, out ResolvedAsset asset));
        Assert.True(art.TryLoadModel(asset, out KmfModel model));
        int materialIndex = Enumerable.Range(0, model.Materials.Count).First(i => model.Materials[i].TextureNames.Count == 20);
        var source = new InstallTerrainPieces(art);
        var phase = new Fp32(1024);

        TerrainPiece? selected = source.Piece(key, phase);

        Assert.NotNull(selected);
        Assert.Equal(model.Materials[materialIndex].TextureNames[5], selected.Recipes[materialIndex].Texture);
        Assert.Same(selected, source.Piece(key, phase));
        TerrainPiece? first = source.Piece(key, default(Fp32));
        Assert.NotNull(first);
        Assert.Equal(model.Materials[materialIndex].TextureNames[0], first.Recipes[materialIndex].Texture);
        Assert.NotSame(first, selected);
        source.Clear();
        Assert.NotSame(selected, source.Piece(key, phase));
    }

    [Theory]
    [InlineData(1000, 3)]
    [InlineData(250, 1)]
    public void WholeAndHalfHeroFacesKeepTheCampaignPhaseWhenTileHealthChanges(int healthPermille, int ordinaryFrame)
    {
        var keys = new TerrainPieceKeys("Reinforced Wall");
        var pieces = new TerrainTileBuilderTests.FakePieces();
        var phase = new Fp32(1024);
        var tile = new TileView(new TilePos(0, 0), default, default, PlayerIds.Good, false, true, 0, healthPermille,
            walls: default(RoomWalls).WithWholePiece(0, 8, 0).WithHalves(1, false, false),
            pieces: default(TerrainPieces).WithFace(2), pieceKeys: keys, faceTexture: ordinaryFrame);
        var scheduler = new TerrainChunkScheduler(pieces, 1, 1, null, stateTexture: false, heroWallTexturePhase: phase);
        var geometry = new TerrainTileGeometry();

        scheduler.Builder.Prepare(0, 0, [tile], geometry);

        Assert.Equal(3, pieces.PhaseReads.Count);
        Assert.Equal(phase, pieces.PhaseReads[keys.HeroFace(8)]);
        Assert.Equal(phase, pieces.PhaseReads[keys.HeroFace(5)]);
        Assert.Equal(phase, pieces.PhaseReads[keys.HeroFace(4)]);
        Assert.DoesNotContain(keys.Side, pieces.PhaseReads.Keys);
        Assert.Contains(geometry.Pieces, p => p.Piece == pieces.Piece(keys.Side, ordinaryFrame));
    }
}
