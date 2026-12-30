// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art.Textures;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The loading picture and its bar (<c>0x00511020</c>, <c>0x00510790</c>).</summary>
public sealed class LoadingPictureTests
{
    [Theory]
    [InlineData(640, 480, "640x480")]
    [InlineData(1280, 1024, "1280x1024")]
    [InlineData(1920, 1080, "1600x1200")]
    [InlineData(1280, 720, "1024x768")]
    [InlineData(3840, 2160, "1600x1200")]
    public void EachScreenTakesItsOwnPictureOrTheNearest(int width, int height, string size)
    {
        Assert.Equal("LoadingScreen/LoadingScreen" + size + ".444", LoadingPicture.EntryName(width, height));
    }

    [Fact]
    public void AShippedSizeFillsTheScreenAndAWideOneCentresThePicture()
    {
        Assert.Equal(new HudRect(0, 0, 1280, 1024), LoadingPicture.Place(1280, 1024));
        Assert.Equal(new HudRect(240, 0, 1440, 1080), LoadingPicture.Place(1920, 1080));
    }

    [Fact]
    public void TheBarGrowsWithTheStepToAHundredAndSixtyFivePixels()
    {
        var picture = new HudRect(0, 0, 640, 480);
        Assert.Equal(new HudRect(23, 445, 0, 12), LoadingPicture.Bar(picture, 0));
        Assert.Equal(new HudRect(23, 445, 30, 12), LoadingPicture.Bar(picture, 6));
        Assert.Equal(new HudRect(23, 445, 160, 12), LoadingPicture.Bar(picture, 32));
        Assert.Equal(new HudRect(23, 445, 165, 12), LoadingPicture.Bar(picture, 33));
        // 1024 x 768: 23 * 1024 / 640 = 36 and 188 * 1024 / 640 = 300, 445 * 768 / 480 = 712 and 457 * 768 / 480 = 731.
        Assert.Equal(new HudRect(36, 712, 264, 19), LoadingPicture.Bar(new HudRect(0, 0, 1024, 768), LoadingPicture.Steps));
        Assert.Equal(new HudRect(12, 435, 189, 38), LoadingPicture.BarFrame(picture));
    }

    [Fact]
    public void TheBarIsOrange()
    {
        Assert.Equal((255, 110, 0), (LoadingPicture.BarRed, LoadingPicture.BarGreen, LoadingPicture.BarBlue));
    }

    [InstallFact]
    public void EveryShippedSizeReadsAtItsOwnSize()
    {
        foreach ((int width, int height) in new[] { (400, 300), (512, 384), (640, 480), (800, 600), (1024, 768), (1280, 1024), (1600, 1200) })
        {
            RgbaImage image = LoadingPicture.Read(Dk2InstallGate.Path, width, height);
            Assert.Equal((width, height), (image.Width, image.Height));
        }
    }
}
