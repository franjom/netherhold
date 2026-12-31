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
        Assert.Null(HeldCreatureDangle.HeldObject(world, db, Keeper));
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        Assert.Empty(Dangle(new HeldCreatureDangle(), art, world, db, 0).Draws.ToArray());
    }

    /// <summary>Q897: a Chicken on top of the hand hangs its file art 3, the swing, from the pointer (0x0040D816-0x0040D8CD).</summary>
    [InstallFact]
    public void AHeldChickenSwingsFromThePointer()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = PressFixture.Goblin();
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        Assert.True(art.TryResolve(AssetCatalogue.ObjectArt("Chicken", AssetCatalogue.HeldSlot), out ResolvedAsset asset));
        Assert.Contains("Chicken-swing", asset.InstallEntry!, StringComparison.OrdinalIgnoreCase);

        // Over a creature already held: the last thing taken hangs, alone.
        Hold(world, goblin);
        HoldChicken(world, db);
        var dangle = new HeldCreatureDangle();
        HudFrame frame = Dangle(dangle, art, world, db, 0);
        HudDraw[] draws = frame.Draws.ToArray();
        Assert.NotEmpty(draws);
        Assert.All(draws, draw => Assert.Contains("chicken", draw.Image.Path!, StringComparison.OrdinalIgnoreCase));
        Assert.All(draws, draw => Assert.DoesNotContain("unique", draw.Image.Path!, StringComparison.OrdinalIgnoreCase));
        foreach (HudDraw draw in draws)
        {
            foreach (HudVertex vertex in frame.Vertices(draw))
            {
                Assert.InRange(vertex.X, 300, 1300);
                Assert.InRange(vertex.Y, 100, 1100);
            }
        }

        // It swings: half a second on, the mesh stands elsewhere.
        HudFrame later = Dangle(dangle, art, world, db, 500);
        Assert.NotEqual(frame.Vertices(draws[0]).ToArray(), later.Vertices(later.Draws.ToArray()[0]).ToArray());
    }

    /// <summary>Every other thing the hand can take and draws with an art 3 has it catalogued: the Call to Arms flag swings too, and
    /// is white where the row left behind names a texture that does not ship.</summary>
    [InstallFact]
    public void EveryLiftableObjectWithArtInTheHandHangsIt()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = PressFixture.Goblin();
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        using var sources = new InstallHudSources(Dk2InstallGate.Path, art);
        var hung = new List<string>();
        foreach (ObjectDef held in db.Objects.Values.Where(o => o.CanBePickedUp && (o.Flags & ObjectFlags.TypeGold) == 0))
        {
            bool ships = art.Catalogue!.Objects[held.ObjectId][AssetCatalogue.HeldSlot].Name.Length > 0;
            world.Player(Keeper).Hand.Clear();
            Hold(world, db, held);
            var dangle = new HeldCreatureDangle();
            Assert.Equal(ships, Dangle(dangle, art, world, db, 0).Draws.Length > 0);
            if (!ships)
            {
                continue;
            }

            hung.Add(held.Name);
            goblin.IsMercenary = true;
            world.Player(Keeper).Hand.Clear();
            Hold(world, goblin);
            Dangle(dangle, art, world, db, 0);
            Hold(world, db, held);
            foreach (HudDraw draw in Dangle(dangle, art, world, db, 0).Draws.ToArray())
            {
                Assert.StartsWith(UniqueCreatureSkin.Prefix, draw.Image.Path!, StringComparison.Ordinal);
                byte[] pixels = sources.ModelTexture(draw.Image.Path!).Pixels;
                Assert.Equal(held.Name != "Chicken", pixels.All(value => value == byte.MaxValue));
            }
        }

        Assert.Equal(["Call To Arms", "Chicken"], hung.Order(StringComparer.Ordinal));
    }

    /// <summary>A creature and an object of the same id hang from one HUD in turn, each in its own art.</summary>
    [InstallTheory]
    [InlineData("Chicken")]
    [InlineData("Call To Arms")]
    public void ACreatureTypeAndAnObjectWithOneIdKeepTheirOwnArt(string name)
    {
        (GameDatabase db, WorldState world, CreatureState _) = PressFixture.Goblin();
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        ObjectDef held = db.Objects.Values.Single(o => o.Name == name);
        CreatureDef twin = db.CreatureById(held.ObjectId);
        CreatureState creature = world.SpawnCreature(db, twin.CreatureId, Keeper, new TilePos(1, 1));
        string?[] Images(HeldCreatureDangle dangle)
        {
            return [.. Dangle(dangle, art, world, db, 0).Draws.ToArray().Select(d => d.Image.Path)];
        }

        world.Player(Keeper).Hand.Clear();
        Hold(world, db, held);
        string?[] alone = Images(new HeldCreatureDangle());
        Assert.NotEmpty(alone);

        var both = new HeldCreatureDangle();
        world.Player(Keeper).Hand.Clear();
        Hold(world, creature);
        string?[] body = Images(both);
        Assert.NotEmpty(body);
        Assert.NotEqual(alone, body);
        Hold(world, db, held);
        Assert.Equal(alone, Images(both));
    }

    /// <summary>Only a creature writes the texture row of the hand's RenderInfo (0x0040D7EB-0x0040D7F5), so a Chicken keeps the
    /// one the last creature left.</summary>
    [InstallFact]
    public void AChickenWearsTheRowTheLastHeldCreatureLeft()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = PressFixture.Goblin();
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        var dangle = new HeldCreatureDangle();
        goblin.IsMercenary = true;
        Hold(world, goblin);
        Dangle(dangle, art, world, db, 0);
        world.Player(Keeper).Hand.Clear();
        HoldChicken(world, db);
        Assert.All(Dangle(dangle, art, world, db, 0).Draws.ToArray(),
            draw => Assert.StartsWith(UniqueCreatureSkin.Prefix, draw.Image.Path!, StringComparison.Ordinal));

        goblin.IsMercenary = false;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));
        Dangle(dangle, art, world, db, 0);
        world.Player(Keeper).Hand.RemoveAt(1);
        Assert.All(Dangle(dangle, art, world, db, 0).Draws.ToArray(),
            draw => Assert.DoesNotContain("unique", draw.Image.Path!, StringComparison.OrdinalIgnoreCase));
    }

    private static HudFrame Dangle(HeldCreatureDangle dangle, InstallArtProvider art, WorldState world, GameDatabase db, long milliseconds)
    {
        var frame = new HudFrame();
        dangle.Build(art, world, db, Keeper, 800, 600, 1200, 1f, milliseconds, frame);
        return frame;
    }

    private static void Hold(WorldState world, CreatureState creature)
    {
        creature.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(creature));
    }

    private static void HoldChicken(WorldState world, GameDatabase db)
    {
        Hold(world, db, db.Objects.Values.Single(o => o.Name == "Chicken"));
    }

    private static void Hold(WorldState world, GameDatabase db, ObjectDef definition)
    {
        ObjectState thing = world.SpawnObject(db, definition.ObjectId, Keeper, world.TileIndex(new TilePos(1, 1)));
        thing.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(thing));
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
