// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class PossessionForegroundTests
{
    [InstallFact]
    public void MeleeAlternationStartsWithTheSecondResourceAndReadinessRejectsARestart()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef definition = database.CreatureById(8) with
        { FirstPersonMelee1 = PossessionForegroundKind.LeftPunch, FirstPersonMelee2 = PossessionForegroundKind.RightPunch };
        var creature = new CreatureState { CreatureTypeId = 8, TimeLastUsedMelee = CreatureState.NeverUsed };
        var controls = new PossessionControls();
        var foreground = new PossessionForeground();
        foreground.Fire(database, creature, definition, controls, 0, 100);
        Assert.Equal("R-Punch", foreground.Sample(0).Resource);
        creature.TimeLastUsedMelee = 100;
        foreground.Fire(database, creature, definition, controls, 1, 100);
        Assert.Equal("R-Punch", foreground.Sample(1).Resource);
        foreground.Fire(database, creature, definition, controls, 2, 10000);
        Assert.Equal("L-Punch", foreground.Sample(2).Resource);
        controls.SelectFollowers();
        foreground.Begin(PossessionForegroundKind.None, 0, 3);
        foreground.Fire(database, creature, definition, controls, 3, 10000);
        Assert.Null(foreground.Sample(3).Resource);
    }

    /// <summary>Q2241: with the throw selected every Fire plays the creature's primary clip (<c>0x00410382</c>).</summary>
    [InstallFact]
    public void AReadiedThrowPlaysThePrimaryClip()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef definition = database.Creatures.Values.First(d => d.PrimaryAbility == PossessionAbilityKind.Carry) with
        { FirstPersonPrimary = PossessionForegroundKind.ClubSmash };
        var creature = new CreatureState { CreatureTypeId = definition.CreatureId, TimeLastUsedMelee = 100 };
        var controls = new PossessionControls();
        var foreground = new PossessionForeground();
        controls.SelectPrimary(definition);
        foreground.Fire(database, creature, definition, controls, 0, 100);
        foreground.Begin(PossessionForegroundKind.None, 0, 0);
        Assert.Null(foreground.Sample(0).Resource);
        foreground.Fire(database, creature, definition, controls, 1, 100);
        Assert.NotNull(foreground.Sample(1).Resource);
    }

    /// <summary>The alternation is the interface's (+0x13D3) and outlives the creature, but a creature with no second swing
    /// (+0x680 zero) always draws its first and leaves the word alone (0x00410238-0x0041023F, Q2240).</summary>
    [InstallFact]
    public void ACreatureWithOneSwingShowsItAfterATwoSwingCreatureLeftTheAlternationSet()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef two = database.CreatureById(8) with
        { FirstPersonMelee1 = PossessionForegroundKind.LeftPunch, FirstPersonMelee2 = PossessionForegroundKind.RightPunch };
        CreatureDef one = two with { FirstPersonMelee1 = PossessionForegroundKind.ClubSmash, FirstPersonMelee2 = PossessionForegroundKind.None };
        var creature = new CreatureState { CreatureTypeId = 8, TimeLastUsedMelee = CreatureState.NeverUsed };
        var controls = new PossessionControls();
        var foreground = new PossessionForeground();
        string? Swing(CreatureDef definition, long at)
        {
            foreground.Fire(database, creature, definition, controls, at, 10000);
            return foreground.Sample(at).Resource;
        }

        Assert.Equal("R-Punch", Swing(two, 0));
        Assert.Equal("Club_Smash", Swing(one, 1));
        Assert.Equal("Club_Smash", Swing(one, 2));
        Assert.Equal("L-Punch", Swing(two, 3));
    }

    [InstallFact]
    public void MeshFadeUsesRgbOnceRatherThanSquaringItThroughCanvasAlpha()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, database);
        var foreground = new PossessionForeground();
        foreground.Begin(PossessionForegroundKind.SwordSlash, 22, 0);
        foreground.Sample(1001);
        var frame = new HudFrame();
        foreground.Build(art, 1600, 1200, 1251, frame);
        Assert.NotEmpty(frame.Draws.ToArray());
        Assert.All(frame.Draws.ToArray(), draw => Assert.Equal(new HudColor(128, 128, 128, 255), draw.Tint));
    }

    [InstallFact]
    public void ShippedCreatureResourcesMatchTheObservedClawAndBladeFamilies()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        foreach ((string? name, PossessionForegroundKind kind) in new[] { ("Vampire", PossessionForegroundKind.ClawSlash),
            ("Skeleton", PossessionForegroundKind.SwordSlash), ("Mistress", PossessionForegroundKind.MistressSlash),
            ("Black Knight", PossessionForegroundKind.SwordSlash) })
        {
            CreatureDef definition = database.Creatures.Values.First(c => c.Name == name);
            Assert.Equal(kind, definition.FirstPersonMelee1);
            Assert.True(definition.FirstPersonFramesPerSecond > 0);
        }
    }

    [Fact]
    public void FullScreenVisorIsDrawnBeforeThePortraitAndHealthPanel()
    {
        var frame = new HudFrame();
        new PossessionHud().Build(new HudScreen(1600, 1200),
            new PossessionHudSnapshot("portrait", 100, new Core.GoldAmount(0), [], []) { Overlays = ["GUI\\Filters\\F-Black_Knight"] }, frame);
        HudDraw[] draws = frame.Draws.ToArray();
        Assert.True(Array.FindIndex(draws, d => d.Image.Path == "GUI\\Filters\\F-Black_Knight")
            < Array.FindIndex(draws, d => d.Image.Path == "portrait"));
    }

    [Fact]
    public void NativeHoldDeadlineIsStrictAndFadeStartsOnTheNextPresentedFrame()
    {
        var foreground = new PossessionForeground();
        foreground.Begin(PossessionForegroundKind.SwordSlash, 22, 100);
        Assert.Equal("Sword_Slash", foreground.Sample(1100).Resource);
        Assert.Equal((byte)255, foreground.Sample(1100).Brightness);
        Assert.Equal((byte)255, foreground.Sample(1101).Brightness);
        Assert.Equal((byte)128, foreground.Sample(1351).Brightness);
        Assert.Null(foreground.Sample(1602).Resource);
    }

    [Fact]
    public void ScreenMeshUsesAuthoredXyAtTheScreenCentreWithWidthDerivedScale()
    {
        Assert.Equal(new Vector2(1050, 1100), PossessionForeground.Project(new Vector3(.1f, 0, -.2f), 1600, 1200));
        Assert.Equal(new Vector2(1260, 1140), PossessionForeground.Project(new Vector3(.1f, 0, -.2f), 1920, 1080));
    }

    /// <summary>Q2416: x and y are divided by one and the model's z (<c>0x005787A7</c>), which is the render frame's -y.</summary>
    [Theory]
    [InlineData(.5f, 1300, 1600)] // half as near: twice as far out
    [InlineData(-1f, 925, 850)]
    public void AStreakNearerTheEyeIsLargerOnTheScreen(float up, float x, float y)
    {
        Assert.Equal(new Vector2(x, y), PossessionForeground.Project(new Vector3(.1f, up, -.2f), 1600, 1200));
    }

    /// <summary>Q2417: three clips author every face twice, once each way round, and add their colour; DK2 drops the one that
    /// turns away (<c>0x0058BA43</c>).</summary>
    [InstallTheory]
    [InlineData(PossessionForegroundKind.ClawSlash)]
    [InlineData(PossessionForegroundKind.MistressSlash)]
    [InlineData(PossessionForegroundKind.Hypnotise)]
    [InlineData(PossessionForegroundKind.SwordSlash)]
    public void NoFaceOfAStreakIsDrawnTwice(PossessionForegroundKind kind)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, database);
        for (int at = 0; at <= 1000; at += 100)
        {
            var foreground = new PossessionForeground();
            foreground.Begin(kind, 22, 0);
            foreground.Sample(at);
            var frame = new HudFrame();
            foreground.Build(art, 640, 480, at, frame);
            var faces = new HashSet<string>();
            foreach (HudDraw draw in frame.Draws.ToArray().Where(d => d.Kind == HudDrawKind.Triangles))
            {
                HudVertex[] corners = frame.Vertices(draw).ToArray();
                Assert.NotEmpty(corners);
                for (int i = 0; i < corners.Length; i += 3)
                {
                    HudVertex a = corners[i], b = corners[i + 1], c = corners[i + 2];
                    float cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                    Assert.True(cross >= 0);
                    string face = draw.Image.Path + string.Join(";", new[] { a, b, c }.Select(v => $"{v.X},{v.Y}").Order());
                    Assert.True(cross == 0 || faces.Add(face), $"{kind} at {at}: {face}");
                }
            }
        }
    }

    [Fact]
    public void ZeroResourceClearsAndUnknownResourcesAreNotInvented()
    {
        var foreground = new PossessionForeground();
        foreground.Begin(PossessionForegroundKind.ClawSlash, 22, 0);
        Assert.Equal("Claw_Slash", foreground.Sample(100).Resource);
        foreground.Begin(PossessionForegroundKind.None, 0, 100);
        Assert.Null(foreground.Sample(100).Resource);
        Assert.Null(PossessionForeground.Resource((PossessionForegroundKind)255));
    }
}
