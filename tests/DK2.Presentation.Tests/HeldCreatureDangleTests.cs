// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Assets;
using DK2.Art.Kmf;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class HeldCreatureDangleTests
{
    private static readonly PlayerId Keeper = PressFixture.Keeper;

    [Fact]
    public void TheSwingLoopsOnceASecondOfWallClock()
    {
        Assert.Equal(0f, HeldCreatureDangle.Phase(0));
        Assert.Equal(1024 / 4096f, HeldCreatureDangle.Phase(250));
        Assert.Equal(2048 / 4096f, HeldCreatureDangle.Phase(1500));
        Assert.Equal(0f, HeldCreatureDangle.Phase(3000));
        // The clock is shifted in 32 bits (0x0040D6E5), so the loop restarts when the shift overflows.
        Assert.Equal(0f, HeldCreatureDangle.Phase(1 << 20));
        Assert.Equal(HeldCreatureDangle.Phase(250), HeldCreatureDangle.Phase((1 << 20) + 250));
    }

    [Theory]
    [InlineData(480, 1f, 200f)]
    [InlineData(768, 1f, 320f)]
    [InlineData(1080, 1f, 450f)]
    [InlineData(1080, 1.5f, 675f)]
    public void TheScaleIsTwoHundredPixelsForEachPixelTheHandIsScaledBy(int height, float hudFactor, float expected)
    {
        Assert.Equal(expected, HeldCreatureDangle.Scale(height, hudFactor), 3);
    }

    [Theory]
    [InlineData(1920, 1080, 100)]
    [InlineData(1024, 768, 100)]
    [InlineData(2560, 1440, 150)]
    public void TheCreatureIsTwoHundredPixelsPerHandPixelOnAnyScreenAsDk2sIsAcross(int width, int height, int uiScale)
    {
        // DK2 scales the mesh by width x 200 / 640 (0x0040D7B2) and the hand by width / 640 across and height / 480 down
        // (0x0040C710): 200 mesh pixels per hand pixel across, more down on a wide screen. Ours scales the hand uniformly
        // by height / 480 and the HUD factor, and the mesh keeps DK2's across ratio to it on any screen.
        float hudFactor = new HudScaleLayout(width, height, uiScale).Factor;
        HandCursorPlacement hand = HandCursor.Place(HandCursorKind.HoldThing, 0, Vector2.Zero, height);
        float handPixel = hand.Size.X * hudFactor / HandCursor.Sprite(HandCursorKind.HoldThing).FrameSize.X;
        Assert.Equal(200f, HeldCreatureDangle.Scale(height, hudFactor) / handPixel, 3);
    }

    [Fact]
    public void TheMeshIsTurnedAboutItsHeightThenTippedFromThePointerWithUpTakenAsNearerByHypothesis()
    {
        float half = MathF.Sqrt(.5f);
        // The origin stays on the pointer.
        Near(new Vector3(300, 200, 0), HeldCreatureDangle.Project(Vector3.Zero, 300, 200, 200));
        // One unit up (the renderer's +Y, DK2's -z) rises on the screen and comes nearer.
        Near(new Vector3(300, 200 - 200 * half, -half), HeldCreatureDangle.Project(Vector3.UnitY, 300, 200, 200));
        // DK2's +x goes right and down an eighth of a turn, then the tip halves its drop.
        Near(new Vector3(300 + 200 * half, 200 + 100, -.5f), HeldCreatureDangle.Project(Vector3.UnitX, 300, 200, 200));
        // DK2's +y (the renderer's -Z).
        Near(new Vector3(300 - 200 * half, 200 + 100, -.5f), HeldCreatureDangle.Project(-Vector3.UnitZ, 300, 200, 200));
    }

    [InstallFact]
    public void OnlyACreatureOnTopOfTheHandHangs()
    {
        (GameDatabase? db, WorldState? world, CreatureState? goblin) = PressFixture.Goblin();
        Assert.Null(HeldCreatureDangle.Held(world, db, Keeper));

        goblin.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));
        Assert.Equal(goblin.CreatureTypeId, HeldCreatureDangle.Held(world, db, Keeper)!.CreatureId);

        // Gold picked up last covers the creature: 0x0040D670 reads the last slot only and installs no art for gold.
        ObjectState gold = world.SpawnObject(db, FloorGold.FloorGoldObjectId, Keeper, world.TileIndex(new TilePos(1, 1)));
        gold.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(gold));
        Assert.Null(HeldCreatureDangle.Held(world, db, Keeper));
    }

    [InstallFact]
    public void TheHeldArtIsTheCreaturesSwingArtSlotEleven()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        foreach (string name in new[] { "Imp", "Goblin", "Wizard" })
        {
            Assert.True(art.TryResolve(AssetRef.ForCreature(name, AssetKind.Animation, HeldCreatureDangle.Animation), out ResolvedAsset asset));
            Assert.Contains("Swing", asset.InstallEntry!, StringComparison.OrdinalIgnoreCase);
        }
    }

    [InstallFact]
    public void TheHeldCreatureIsDrawnAsTrianglesAroundThePointerAndNothingForAnEmptyHand()
    {
        (GameDatabase? db, WorldState? world, CreatureState? goblin) = PressFixture.Goblin();
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        var dangle = new HeldCreatureDangle();
        var frame = new HudFrame();
        dangle.Build(art, world, db, Keeper, 800, 600, 1200, 1f, 0, frame);
        Assert.Empty(frame.Draws.ToArray());

        goblin.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));
        dangle.Build(art, world, db, Keeper, 800, 600, 1200, 1f, 0, frame);
        HudDraw[] draws = frame.Draws.ToArray();
        Assert.NotEmpty(draws);
        float left = float.MaxValue, right = float.MinValue, top = float.MaxValue, bottom = float.MinValue;
        foreach (HudDraw draw in draws)
        {
            Assert.Equal(new HudColor(255, 255, 255, 255), draw.Tint);
            foreach (HudVertex vertex in frame.Vertices(draw))
            {
                left = Math.Min(left, vertex.X); right = Math.Max(right, vertex.X);
                top = Math.Min(top, vertex.Y); bottom = Math.Max(bottom, vertex.Y);
            }
        }

        // A goblin is under a tile across: within one scale unit (500 px here) of the pointer, and it has a size.
        Assert.InRange(left, 300, 800);
        Assert.InRange(right, 800, 1300);
        Assert.InRange(top, 100, 1100);
        Assert.True(bottom - top > 50);

        // Another moment of the loop moves the mesh.
        var later = new HudFrame();
        dangle.Build(art, world, db, Keeper, 800, 600, 1200, 1f, 500, later);
        Assert.NotEqual(frame.Vertices(draws[0]).ToArray(), later.Vertices(later.Draws.ToArray()[0]).ToArray());
    }

    [InstallFact]
    public void NoFaceTurnedAwayIsDrawn()
    {
        (GameDatabase? db, WorldState? world, CreatureState? goblin) = PressFixture.Goblin();
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        goblin.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));
        var frame = new HudFrame();
        new HeldCreatureDangle().Build(art, world, db, Keeper, 800, 600, 1200, 1f, 0, frame);
        int faces = 0;
        foreach (HudDraw draw in frame.Draws)
        {
            ReadOnlySpan<HudVertex> corners = frame.Vertices(draw);
            for (int i = 0; i < corners.Length; i += 3, faces++)
            {
                HudVertex a = corners[i], b = corners[i + 1], c = corners[i + 2];
                Assert.True(((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X)) >= 0);
            }
        }

        // The side towards the eye is there: about half the mesh.
        Assert.True(art.TryResolve(AssetRef.ForCreature("Goblin", AssetKind.Animation, HeldCreatureDangle.Animation), out ResolvedAsset asset));
        Assert.True(art.TryLoadModel(asset, out KmfModel model));
        int all = new RenderAnimation(model).Mesh.Triangles.Sum(indices => indices.Length / 3);
        Assert.InRange(faces, all / 3, all * 2 / 3);
    }

    [InstallFact]
    public void TheImpHangsFromThePointerWithItsBodyBelowThePinch()
    {
        // Imp_Swing's origin is where it is gripped: the pointer, which is HoldThing's pinch (hotspot 8,42). The mesh
        // has no other anchor (0x00577F10 adds only the screen origin), so its body hangs below the pointer and its
        // head and shoulders rise a little above it, where the hand drawn over them grips.
        (GameDatabase? db, WorldState? world, _) = PressFixture.Goblin();
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        CreatureState imp = world.SpawnCreature(db, db.CreatureByName("Imp")!.CreatureId, Keeper, new TilePos(1, 1));
        imp.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(imp));
        var dangle = new HeldCreatureDangle();
        foreach (long milliseconds in new long[] { 0, 250, 500, 750 })
        {
            var frame = new HudFrame();
            dangle.Build(art, world, db, Keeper, 400, 300, 480, 1f, milliseconds, frame);
            float left = float.MaxValue, right = float.MinValue, top = float.MaxValue, bottom = float.MinValue;
            foreach (HudDraw draw in frame.Draws.ToArray())
            {
                foreach (HudVertex vertex in frame.Vertices(draw))
                {
                    left = Math.Min(left, vertex.X); right = Math.Max(right, vertex.X);
                    top = Math.Min(top, vertex.Y); bottom = Math.Max(bottom, vertex.Y);
                }
            }

            // 200 pixels to the unit at 480 rows: the Imp is about 80 pixels tall, 50 of them below the pinch.
            Assert.InRange(bottom - 300, 45, 65);
            Assert.InRange(300 - top, 10, 30);
            Assert.True(left < 400 && right > 400, $"the pinch is inside the Imp's width at {milliseconds} ms");
        }
    }

    private static void Near(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");
    }
}
