// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Presentation.Tests;

/// <summary>The camera icon under a letterbox (0x00404D2D, 0x0041A190; Q2427).</summary>
public sealed class LetterboxHudTests
{
    [Theory]
    [InlineData(1280, 960, 2432f)]
    [InlineData(1920, 1080, 2432f + 853.3333f)]
    public void TheCameraIconFillsTheTopRightWhileALetterboxIsAskedFor(int width, int height, float x)
    {
        var frame = new HudFrame();
        LetterboxHud.Build(frame, new HudScreen(width, height), requests: 1);

        HudDraw icon = Assert.Single(frame.Draws.ToArray());
        Assert.Equal("GUI\\Icons\\i-camera-no_go", icon.Image.Path);
        Assert.Equal(x, icon.Rect.X, 2);
        Assert.Equal((0f, 128f, 128f), (icon.Rect.Y, icon.Rect.Width, icon.Rect.Height));
    }

    [Fact]
    public void NoLetterboxNoIcon()
    {
        var frame = new HudFrame();
        LetterboxHud.Build(frame, new HudScreen(1280, 960), requests: 0);
        Assert.Equal(0, frame.Count);
    }
}
