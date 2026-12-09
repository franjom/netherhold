// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Kmf;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Data.Wad;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The one-shot placement (<see cref="EffectPlacement"/>): DK2 looks a mesh point up once as it creates an effect and leaves the
/// effect where it lands (the blood pool, <c>0x00487F9D</c>; the melee strike, <c>0x00498F08</c>; the bucket's spill, <c>0x004709A5</c>; the
/// finale's beam, <c>0x004746CC</c>). <see cref="RoomConstructionParticles.Request"/> resolves it through the host's
/// <see cref="EffectPointResolver"/>; the point id 0 is expressible. All four placements rest on world slot <c>+0x10C</c> (<c>0x0059D380</c>) being
/// the object the callers' <c>[[world+4]+0x10]</c> reaches: HYPOTHESIS in KB 0059D380, which the "LinkIsHypothesis" tests carry.</summary>
public sealed class EffectPlacementTests
{
    private const ushort Effect = 140;
    private const int Tile = Fp32.One;

    private static GameDatabase Database()
    {
        var art = new KwdArtResource("Sparkle-03g", 0, new byte[12], 3, 0, 0, 0);
        var element = new EffectElementDef([])
        {
            Name = "sparkle", EffectElementId = 20, ArtResource = art, MinHp = 2, MaxHp = 2, MinScale = 1024, MaxScale = 1024,
        };
        var effect = new EffectDef([])
        {
            Name = "pool", EffectId = Effect, ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0), GenerateIds = [20], Flags = 0x80, GenerationType = 4, ElementsPerTurn = 1, MinHp = 1, MaxHp = 1,
        };
        return new GameDatabase([], [], [], new GlobalVariables(), effects: [effect], effectElements: [element]);
    }

    private static FpPosition3 At(int x, int y, int z)
    {
        return new FpPosition3(new Fp32(x), new Fp32(y), new Fp32(z));
    }

    private static (RoomConstructionParticles Model, List<ViewEffectRequest> Created, List<EffectPlacement> Asked) Open(
        EffectPointResolver? resolver, Func<FpPosition3, Fp32>? floor = null)
    {
        var created = new List<ViewEffectRequest>();
        var asked = new List<EffectPlacement>();
        EffectPointResolver? spy = resolver == null ? null : (in EffectPlacement placement, out FpPosition3 point) =>
        {
            asked.Add(placement);
            return resolver(in placement, out point);
        };
        var model = new RoomConstructionParticles(Database(), 7, () => new EffectTime(0), floorHeight: floor ?? (_ => new Fp32(0)), placement: spy)
        {
            EffectCreated = created.Add,
        };
        return (model, created, asked);
    }

    private static ViewEffectRequest Pool(EffectPlacement placement, Dk2Angle heading = default)
    {
        return new ViewEffectRequest(new EffectId(Effect), PlayerIds.FirstKeeper, At(3 * Tile, 5 * Tile, 777), heading) { Placement = placement };
    }

    [Fact]
    public void AFoundPointMovesTheEffectOnceAndPointZeroIsExpressible_SlotLinkIsHypothesis()
    {
        FpPosition3 head = At((7 * Tile) + 100, (9 * Tile) + 200, 3 * Tile);
        (RoomConstructionParticles model, List<ViewEffectRequest> created, List<EffectPlacement> asked) = Open(
            (in EffectPlacement placement, out FpPosition3 point) =>
            {
                point = head;
                return placement is { Kind: EffectPlacementKind.CreaturePoint, ThingId: 42, Point: 0 };
            });

        model.Request(Pool(EffectPlacement.OnCreature(42, EffectPlacement.StrikePoint), new Dk2Angle(0x123)));

        ViewEffectRequest request = Assert.Single(created);
        Assert.Equal(head, request.Position);
        Assert.Equal(new Dk2Angle(0x123), request.Heading);
        Assert.Equal(EffectPlacementKind.None, request.Placement.Kind);
        Assert.Single(asked);
        // Nothing follows the point: later updates leave the emitter where it was placed.
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        Assert.Single(asked);
        Assert.NotEmpty(model.Particles);
        Assert.All(model.Particles, p => Assert.InRange(p.XRaw, head.X.Raw - 2 * Tile, head.X.Raw + 2 * Tile));
    }

    [Fact]
    public void FloorUnderPointKeepsThePointsXAndYAndTakesTheFloorsHeight()
    {
        (RoomConstructionParticles model, List<ViewEffectRequest> created, _) = Open(
            (in EffectPlacement _, out FpPosition3 point) =>
            {
                point = At(7 * Tile, 9 * Tile, 5 * Tile);
                return true;
            },
            floor: p => new Fp32(p.X.Raw == 7 * Tile && p.Y.Raw == 9 * Tile ? 0xE00 : 123));

        model.Request(Pool(EffectPlacement.OnCreature(1, EffectPlacement.HeadPoint, EffectPlacementFlags.FloorUnderPoint)));

        Assert.Equal(At(7 * Tile, 9 * Tile, 0xE00), Assert.Single(created).Position);
    }

    [Fact]
    public void HeadingFromPositionIsTheBearingFromTheRequestsPositionToThePoint()
    {
        // +x is 0x200 and +y 0x400 (Bearing.Of, DK2's table arctangent 0x0065FB54): the spill heads along the point - the bucket.
        (RoomConstructionParticles model, List<ViewEffectRequest> created, _) = Open(
            (in EffectPlacement _, out FpPosition3 point) =>
            {
                point = At((3 * Tile) + 500, 5 * Tile, 2 * Tile);
                return true;
            });

        model.Request(Pool(EffectPlacement.OnObject(9, EffectPlacement.BucketSpillPoint, EffectPlacementFlags.HeadingFromPosition), new Dk2Angle(7)));

        Assert.Equal(new Dk2Angle(0x200), Assert.Single(created).Heading);
    }

    [Fact]
    public void AMissingPointKeepsTheSimulationsPositionUnlessThePointIsRequired_SlotLinkIsHypothesis()
    {
        (RoomConstructionParticles model, List<ViewEffectRequest> created, _) = Open(
            (in EffectPlacement _, out FpPosition3 point) =>
            {
                point = default;
                return false;
            });

        model.Request(Pool(EffectPlacement.OnCreature(1, EffectPlacement.HeadPoint, EffectPlacementFlags.FloorUnderPoint)));
        model.Request(Pool(EffectPlacement.OnObject(1, EffectPlacement.BucketSpillPoint, EffectPlacementFlags.RequirePoint)));
        model.Request(Pool(EffectPlacement.OnCreature(1, EffectPlacement.HeldGemPoint, EffectPlacementFlags.RequirePoint)));

        ViewEffectRequest kept = Assert.Single(created);
        Assert.Equal(At(3 * Tile, 5 * Tile, 777), kept.Position);
        Assert.Equal(EffectPlacementKind.None, kept.Placement.Kind);
    }

    [Fact]
    public void WithNoResolverARequiredPointDropsTheEffectAndAnOptionalOneStaysPut()
    {
        (RoomConstructionParticles model, List<ViewEffectRequest> created, _) = Open(null);

        model.Request(Pool(EffectPlacement.OnObject(1, EffectPlacement.BucketSpillPoint, EffectPlacementFlags.RequirePoint)));
        model.Request(Pool(EffectPlacement.OnCreature(1, EffectPlacement.StrikePoint)));
        model.Request(Pool(default));

        Assert.Equal(2, created.Count);
        Assert.All(created, r => Assert.Equal(At(3 * Tile, 5 * Tile, 777), r.Position));
    }

    [Fact]
    public void ARequestWithNoPlacementNeverAsksTheResolver()
    {
        (RoomConstructionParticles model, _, List<EffectPlacement> asked) = Open((in EffectPlacement _, out FpPosition3 point) =>
        {
            point = default;
            return true;
        });

        model.Request(Pool(default));

        Assert.Empty(asked);
    }

    /// <summary>The bucket's spill point (id 10002, <c>0x004709A5</c>, <c>0x004F4D37</c>) is vertex 18 of the static mesh <c>WorkShop Steel Bucket.kmf</c>
    /// (<c>0x00580E40</c>): the path the Godot object resolver takes (<see cref="RenderMesh.CollectPoints"/>, the slot's placement, then
    /// <see cref="RenderWorld.ToNative"/>), with a pure translation standing for <c>ModelSlot.ToRender</c>.</summary>
    [InstallFact]
    public void TheSteelBucketsStaticMeshYieldsPoint10002AsVertex18ThroughTheObjectResolversPath_SlotLinkIsHypothesis()
    {
        using var wad = WadArchive.Open(Path.Combine(Dk2InstallGate.Path, "Data", "Meshes.WAD"));
        KmfModel model = KmfReader.Read(wad.Extract("WorkShop Steel Bucket.kmf"));
        var bucket = RenderMesh.FromModel(model);
        Assert.Equal(new uint[] { 10002 }, bucket.StaticPoints.Select(p => p.Id));
        var points = new List<Vector3>();
        bucket.CollectPoints(EffectPlacement.BucketSpillPoint, EffectPlacement.BucketSpillPoint, points);
        Vector3 local = Assert.Single(points);
        Assert.Equal(RenderMesh.ToRenderFrame(model.Geometry[18]), local);

        // The object stands at render (3.5, 1, -5.5) with no turn and unit scale: ToRender is RenderPosition + local.
        Vector3 placed = new Vector3(3.5f, 1f, -5.5f) + local;
        FpPosition3 native = RenderWorld.ToNative(placed);
        Assert.Equal((int)(placed.X * Fp32.One), native.X.Raw);
        Assert.Equal((int)(-placed.Z * Fp32.One), native.Y.Raw);
        Assert.Equal((int)(placed.Y * Fp32.One), native.Z.Raw);
        // Every other Workshop machine lacks the point, so a lookup on it fails and the spill is skipped (0x004F4D3D).
        foreach (string name in new[] { "WorkShop Anvil.kmf", "Workshop_Pillar.kmf" })
        {
            Assert.Empty(RenderMesh.FromModel(KmfReader.Read(wad.Extract(name))).StaticPoints);
        }
    }
}
