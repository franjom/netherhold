// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation.Tests;

public sealed class MultiplayerManaGiftHudTests
{
    private static readonly BitmapFont Font = new BitmapFont(10,
        [new BitmapGlyph('A', 2, 2, 0, 0, 3, [15, 15, 15, 15])]);

    [Theory]
    [InlineData(GameMode.Campaign, false)]
    [InlineData(GameMode.Skirmish, false)]
    [InlineData(GameMode.Multiplayer, true)]
    public void TheNativeAllyOpenerExistsOnlyInModeThree(GameMode mode, bool expected)
    {
        var hud = new MultiplayerManaGiftHud(_ => Font, _ => "A", _ => "A");
        hud.Capture(mode, new PlayerId(3), new ManaAmount(12345), [new PlayerId(3), new PlayerId(4)]);
        var frame = new HudFrame();
        hud.Build(new HudScreen(2560, 1920), new HudVisibility(true, true), false, false, default, frame);
        Assert.Equal(expected, hud.PointerDown(1210, 1470, 0, out _));
        Assert.Equal(expected, hud.Open);
        Assert.Equal(expected, frame.Draws.ToArray().Any(draw => draw.Image.Path == "GUI\\Tabs\\Messages\\mt-ally-00"));
    }

    [Fact]
    public void ARealRowSliderAndGiftPressEmitsTheNativePercentageCommand()
    {
        var hud = new MultiplayerManaGiftHud(_ => Font, _ => "A", _ => "A");
        hud.Capture(GameMode.Multiplayer, new PlayerId(3), new ManaAmount(12345),
            [new PlayerId(1), new PlayerId(2), new PlayerId(3), new PlayerId(4), new PlayerId(5)]);
        var frame = new HudFrame();
        hud.Build(new HudScreen(2560, 1920), new HudVisibility(true, true), false, false, default, frame);
        Assert.True(hud.PointerDown(1210, 1470, 0, out _));
        Assert.True(hud.PointerDown(330, 910, 0, out GiveManaCommand? none));
        Assert.Null(none);
        Assert.Equal(1, hud.Percentage);
        Assert.True(hud.PointerDown(330, 370, 0, out _));
        Assert.Equal(new PlayerId(4), hud.SelectedPlayer);
        Assert.True(hud.PointerDown(1500, 950, 0, out _));
        Assert.Equal(2, hud.Percentage);
        Assert.True(hud.PointerDown(330, 910, 0, out GiveManaCommand? gift));
        Assert.Equal(new GiveManaCommand(new PlayerId(3), new PlayerId(4), new ManaAmount(246)), gift);
    }

    [Fact]
    public void TrackStepsOnceWhileTheGrabbedThumbUsesTheNativeTrackFraction()
    {
        var hud = new MultiplayerManaGiftHud(_ => Font, _ => "A", _ => "A");
        hud.Capture(GameMode.Multiplayer, new PlayerId(3), new ManaAmount(12345), [new PlayerId(4)]);
        var frame = new HudFrame();
        var screen = new HudScreen(2560, 1920);
        var visibility = new HudVisibility(true, true);
        hud.Build(screen, visibility, false, false, default, frame);
        hud.PointerDown(1210, 1470, 0, out _);
        hud.PointerDown(1000, 950, 0, out _);
        Assert.Equal(2, hud.Percentage);
        hud.Build(screen, visibility, false, false, (1000, 950, true), frame);
        Assert.Equal(2, hud.Percentage);
        hud.PointerDown(821, 950, 0, out _);
        hud.Build(screen, visibility, false, false, (1150, 950, true), frame);
        Assert.Equal(51, hud.Percentage);
    }

    [Fact]
    public void OptionsAndHiddenHudCannotSendFromThePanel()
    {
        var hud = new MultiplayerManaGiftHud(_ => Font, _ => "A", _ => "A");
        hud.Capture(GameMode.Multiplayer, new PlayerId(3), new ManaAmount(12345), [new PlayerId(4)]);
        var frame = new HudFrame();
        hud.Build(new HudScreen(2560, 1920), new HudVisibility(true, true), false, false, default, frame);
        hud.PointerDown(1210, 1470, 0, out _);
        hud.Build(new HudScreen(2560, 1920), new HudVisibility(true, false), false, true, default, frame);
        Assert.False(hud.Open);
        Assert.False(hud.PointerDown(1210, 1470, 0, out _));
    }
}
