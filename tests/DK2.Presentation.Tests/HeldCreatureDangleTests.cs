// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Assets;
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
    [InlineData(640, 200)]
    [InlineData(1024, 320)]
    [InlineData(1600, 500)]
    [InlineData(1000, 312)]
    public void TheScaleIsTwoHundredPixelsOnASixFortyWideScreenInWholePixels(int width, int expected)
    {
        Assert.Equal(expected, HeldCreatureDangle.Scale(width));
    }

    [Fact]
    public void TheMeshIsTurnedAboutItsHeightThenTippedFromThePointerWithUpTakenAsNearerByHypothesis()
    {
        float half = MathF.Sqrt(.5f);
        // The origin stays on the pointer.
        Near(new Vector3(300, 200, 0), HeldCreatureDangle.Project(Vector3.Zero, 300, 200, 640));
        // One unit up (the renderer's +Y, DK2's -z) rises on the screen and comes nearer.
        Near(new Vector3(300, 200 - 200 * half, -half), HeldCreatureDangle.Project(Vector3.UnitY, 300, 200, 640));
        // DK2's +x goes right and down an eighth of a turn, then the tip halves its drop.
        Near(new Vector3(300 + 200 * half, 200 + 100, -.5f), HeldCreatureDangle.Project(Vector3.UnitX, 300, 200, 640));
        // DK2's +y (the renderer's -Z).
        Near(new Vector3(300 - 200 * half, 200 + 100, -.5f), HeldCreatureDangle.Project(-Vector3.UnitZ, 300, 200, 640));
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
        dangle.Build(art, world, db, Keeper, 800, 600, 1600, 0, frame);
        Assert.Empty(frame.Draws.ToArray());

        goblin.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));
        dangle.Build(art, world, db, Keeper, 800, 600, 1600, 0, frame);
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
        dangle.Build(art, world, db, Keeper, 800, 600, 1600, 500, later);
        Assert.NotEqual(frame.Vertices(draws[0]).ToArray(), later.Vertices(later.Draws.ToArray()[0]).ToArray());
    }

    private static void Near(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");
    }
}
