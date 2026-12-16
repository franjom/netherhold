// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation.Tests;

public sealed class MultiplayerGiftHudTests
{
    private static readonly BitmapFont Font = new BitmapFont(10,
        [new BitmapGlyph('A', 2, 2, 0, 0, 3, [15, 15, 15, 15])]);

    [Theory]
    [InlineData(GameMode.Campaign, false)]
    [InlineData(GameMode.Skirmish, false)]
    [InlineData(GameMode.Multiplayer, true)]
    public void TheNativeAllyOpenerExistsOnlyInModeThree(GameMode mode, bool expected)
    {
        var hud = new MultiplayerGiftHud(_ => Font, _ => "A", _ => "A");
        hud.Capture(mode, new PlayerId(3), new ManaAmount(12345), new GoldAmount(6789), [new PlayerId(3), new PlayerId(4)]);
        var frame = new HudFrame();
        hud.Build(new HudScreen(2560, 1920), new HudVisibility(true, true), false, false, default, frame);
        Assert.Equal(expected, hud.PointerDown(1210, 1470, 0, out _));
        Assert.Equal(expected, hud.Open);
        Assert.Equal(expected, frame.Draws.ToArray().Any(draw => draw.Image.Path == "GUI\\Tabs\\Messages\\mt-ally-00"));
    }

    [Fact]
    public void ARealRowSliderAndGiftPressEmitsTheNativePercentageCommand()
    {
        var hud = new MultiplayerGiftHud(_ => Font, _ => "A", _ => "A");
        hud.Capture(GameMode.Multiplayer, new PlayerId(3), new ManaAmount(12345), new GoldAmount(6789),
            [new PlayerId(1), new PlayerId(2), new PlayerId(3), new PlayerId(4), new PlayerId(5)]);
        var frame = new HudFrame();
        hud.Build(new HudScreen(2560, 1920), new HudVisibility(true, true), false, false, default, frame);
        Assert.True(hud.PointerDown(1210, 1470, 0, out _));
        Assert.True(hud.PointerDown(330, 910, 0, out PlayerCommand? none));
        Assert.Null(none);
        Assert.Equal(1, hud.ManaPercentage);
        Assert.True(hud.PointerDown(330, 370, 0, out _));
        Assert.Equal(new PlayerId(4), hud.SelectedPlayer);
        Assert.True(hud.PointerDown(1500, 950, 0, out _));
        Assert.Equal(2, hud.ManaPercentage);
        Assert.True(hud.PointerDown(330, 910, 0, out PlayerCommand? gift));
        Assert.Equal(new GiveManaCommand(new PlayerId(3), new PlayerId(4), new ManaAmount(246)), gift);
        // The gold row below has its own slider (0x00692918).
        Assert.Equal(1, hud.GoldPercentage);
        Assert.True(hud.PointerDown(1540, 1110, 0, out _));
        Assert.Equal((2, 2), (hud.ManaPercentage, hud.GoldPercentage));
        Assert.True(hud.PointerDown(1540, 1110, 0, out _));
        Assert.True(hud.PointerDown(330, 1070, 0, out PlayerCommand? gold));
        Assert.Equal(new GiveGoldCommand(new PlayerId(3), new PlayerId(4), new GoldAmount(203)), gold);
    }

    [Fact]
    public void TrackStepsOnceWhileTheGrabbedThumbUsesTheNativeTrackFraction()
    {
        var hud = new MultiplayerGiftHud(_ => Font, _ => "A", _ => "A");
        hud.Capture(GameMode.Multiplayer, new PlayerId(3), new ManaAmount(12345), new GoldAmount(6789), [new PlayerId(4)]);
        var frame = new HudFrame();
        var screen = new HudScreen(2560, 1920);
        var visibility = new HudVisibility(true, true);
        hud.Build(screen, visibility, false, false, default, frame);
        hud.PointerDown(1210, 1470, 0, out _);
        hud.PointerDown(1000, 950, 0, out _);
        Assert.Equal(2, hud.ManaPercentage);
        hud.Build(screen, visibility, false, false, (1000, 950, true), frame);
        Assert.Equal(2, hud.ManaPercentage);
        hud.PointerDown(821, 950, 0, out _);
        hud.Build(screen, visibility, false, false, (1150, 950, true), frame);
        Assert.Equal(51, hud.ManaPercentage);
    }

    [Fact]
    public void OptionsAndHiddenHudCannotSendFromThePanel()
    {
        var hud = new MultiplayerGiftHud(_ => Font, _ => "A", _ => "A");
        hud.Capture(GameMode.Multiplayer, new PlayerId(3), new ManaAmount(12345), new GoldAmount(6789), [new PlayerId(4)]);
        var frame = new HudFrame();
        hud.Build(new HudScreen(2560, 1920), new HudVisibility(true, true), false, false, default, frame);
        hud.PointerDown(1210, 1470, 0, out _);
        hud.Build(new HudScreen(2560, 1920), new HudVisibility(true, false), false, true, default, frame);
        Assert.False(hud.Open);
        Assert.False(hud.PointerDown(1210, 1470, 0, out _));
    }
}
