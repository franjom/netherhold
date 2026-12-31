// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public sealed class WorkshopTabProgressTests
{
    private const float Width = 1920f * 16 / 9;
    private const string TabImage = "GUI\\Tabs\\t-workshop";
    private static readonly HudRect Tab = BottomPanelLayout.Tab((int)BottomPanelCategory.Workshop);

    private sealed class Art : IBottomPanelArt
    {
        public string? Icon(BottomPanelChoiceKey key)
        {
            return "item " + key.Value;
        }
        public string Text(uint id)
        {
            return "text " + id;
        }
    }

    private static (WorldState World, BottomPanelView View, BottomPanelHud Hud) Fixture(int points)
    {
        GameDatabase db = PressFixture.Database([], [], [PressFixture.Trap(1, 0), PressFixture.Trap(2, 0)]);
        WorldState world = PressFixture.World(db);
        ref PlayerState player = ref world.Player(PressFixture.Keeper);
        player.Availabilities.Add(new AvailabilityState(AvailabilityKind.Trap, 1, 3));
        ManufactureRules.Enqueue(ref player, new ManufactureOrder(ManufactureRules.TrapKind, 2, 200, default));
        player.ManufacturePoints = points;
        BottomPanelView view = PressFixture.Panel(db);
        view.Capture(world);
        return (world, view, new BottomPanelHud(new Art(), view));
    }

    private static HudDraw[] Draw(BottomPanelHud hud, long now = 0)
    {
        var frame = new HudFrame();
        hud.Build(Width, now, frame);
        return frame.Draws.ToArray();
    }

    private static bool IsProgress(HudDraw draw)
    {
        return draw.Image.Path == TabImage && draw.Kind == HudDrawKind.Sector;
    }

    [Theory]
    [InlineData(50, 25)]
    [InlineData(100, 50)]
    [InlineData(150, 75)]
    public void ClosedWorkshopShowsWorkProgressEvenWhenTheHeadItemIsHidden(int points, int percent)
    {
        (WorldState _, BottomPanelView view, BottomPanelHud hud) = Fixture(points);
        Assert.False(hud.OpenPanel.Contains(BottomPanelCategory.Workshop));
        Assert.False(view.Choice(new BottomPanelChoiceKey(BottomPanelChoiceKind.Trap, 2))!.Visible);
        Assert.True(view.TabVisible(BottomPanelCategory.Workshop));
        Assert.Equal(percent, view.WorkshopProgressPercent);
        HudDraw[] draws = Draw(hud);
        HudDraw sector = Assert.Single(draws, IsProgress);
        Assert.Equal(Tab, sector.Rect);
        Assert.Equal(percent, sector.Percent);
        Assert.Equal(HudColor.White, sector.Tint);
        HudDraw background = Assert.Single(draws, d => d.Image.Path == TabImage && d.Kind == HudDrawKind.Quad);
        Assert.Equal(new HudColor(120, 0, 120), background.Tint);
        Assert.True(Array.IndexOf(draws, background) < Array.IndexOf(draws, sector));
    }

    [Fact]
    public void ProgressChangesWithManufacturePointsRatherThanRenderTimeAndUsesSlotZeroCost()
    {
        (WorldState world, BottomPanelView view, BottomPanelHud hud) = Fixture(50);
        ref PlayerState player = ref world.Player(PressFixture.Keeper);
        ManufactureRules.Enqueue(ref player, new ManufactureOrder(ManufactureRules.TrapKind, 1, 100, default));
        player.ManufactureQueue.RemoveAt(0);
        view.Capture(world);
        Assert.Equal(25, Assert.Single(Draw(hud), IsProgress).Percent);
        Assert.Equal(25, Assert.Single(Draw(hud, 100_000), IsProgress).Percent);
        player.ManufacturePoints = 100;
        view.Capture(world);
        Assert.Equal(50, Assert.Single(Draw(hud), IsProgress).Percent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmptyQueueOrRoundedZeroRemovesTheSectorAndRestoresTheNormalTint(bool emptyQueue)
    {
        (WorldState world, BottomPanelView view, BottomPanelHud hud) = Fixture(50);
        Assert.Single(Draw(hud), IsProgress);
        if (emptyQueue)
        {
            world.Player(PressFixture.Keeper).ManufactureQueue.Clear();
        }
        else
        {
            world.Player(PressFixture.Keeper).ManufacturePoints = 1;
        }
        view.Capture(world);
        HudDraw[] draws = Draw(hud);
        Assert.DoesNotContain(draws, IsProgress);
        Assert.Equal(HudColor.Grey(128), Assert.Single(draws, d => d.Image.Path == TabImage).Tint);
    }

    [Fact]
    public void PressHidesTheSectorAndReleaseRestoresItBelowTheSelectedOverlay()
    {
        (WorldState _, BottomPanelView _, BottomPanelHud hud) = Fixture(50);
        Draw(hud);
        Assert.True(hud.PointerDown(Tab.X + 10, Tab.Y + 10, 0));
        HudDraw[] pressed = Draw(hud);
        Assert.DoesNotContain(pressed, IsProgress);
        Assert.Equal(HudColor.Grey(128), Assert.Single(pressed, d => d.Image.Path == TabImage).Tint);
        Assert.True(hud.PointerUp(Tab.X + 10, Tab.Y + 10, 0, false, false, false));
        HudDraw[] released = Draw(hud);
        HudDraw sector = Assert.Single(released, IsProgress);
        HudDraw selected = Assert.Single(released, d => d.Image.Path == "GUI\\Icons\\selected-workshop");
        Assert.True(Array.IndexOf(released, sector) < Array.IndexOf(released, selected));
    }

    [Fact]
    public void CollapsingMovesTheProgressWithItsTab()
    {
        (WorldState _, BottomPanelView _, BottomPanelHud hud) = Fixture(50);
        Draw(hud);
        var resize = new HudRect(472 + 544, 1460, 128, 128);
        Assert.True(hud.PointerDown(resize.X + 10, resize.Y + 10, 0));
        Assert.True(hud.PointerUp(resize.X + 10, resize.Y + 10, 0, false, false, false));
        HudDraw sector = Assert.Single(Draw(hud), IsProgress);
        Assert.Equal(Tab with { Y = Tab.Y + ClassicCamera.CollapsedPanelTop - ClassicCamera.ExpandedPanelTop }, sector.Rect);
    }

    [Fact]
    public void SpellCooldownIsDrawnOnItsSlotAndNeverOnTheMainSpellsTab()
    {
        GameDatabase db = PressFixture.Database(PressFixture.Spell(1, 0) with { CooldownRaw = 60 * DK2.Core.Fp32.One });
        WorldState world = PressFixture.World(db);
        world.Player(PressFixture.Keeper).Availabilities.RemoveAll(r => r.Kind == AvailabilityKind.Spell && r.TypeId == 1);
        world.Player(PressFixture.Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Spell, 1, 3, LastCastTick: -120));
        BottomPanelView view = PressFixture.Panel(db);
        view.Capture(world);
        var hud = new BottomPanelHud(new Art(), view);
        hud.SelectCategory(BottomPanelCategory.Spells);
        HudDraw[] draws = Draw(hud);
        Assert.Single(draws, d => d.Kind == HudDrawKind.Sector && d.Image.Path == "item 1");
        HudDraw spellTab = Assert.Single(draws, d => d.Image.Path == "GUI\\Tabs\\t-spells");
        Assert.Equal(HudDrawKind.Quad, spellTab.Kind);
        Assert.Equal(HudColor.White, spellTab.Tint);
    }
}
