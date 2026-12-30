// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using Xunit;

namespace DK2.Presentation.Tests;

/// <summary>The horizontal slider's rule (<c>0x00529510</c>, <c>0x005298E0</c>, <c>0x00529970</c>, <c>0x005299E0</c>, <c>0x0052A1F0</c>).</summary>
public class HorizontalSliderTests
{
    // Squares 1000-1064 and 1876-1940, the bar 812 long between them, the thumb 64: 748 to travel.
    private static HorizontalSlider Volume(int value)
    {
        var slider = new HorizontalSlider(new FrontEndRect(1000, 500, 940, 64), 0, 100, fixedThumb: true);
        slider.Show(value);
        return slider;
    }

    [Theory]
    [InlineData(0, 1064)]
    [InlineData(50, 1438)]
    [InlineData(99, 1804)]
    [InlineData(100, 1812)]
    public void TheThumbStandsAtTheValuesWholeShareOfTheBarLessItsLength(int value, int left)
    {
        Assert.Equal(new FrontEndRect(left, 500, 64, 64), Volume(value).Thumb);
    }

    [Theory]
    [InlineData(940, 64, 0, 3, false, 203)]     // the shadow slider
    [InlineData(940, 64, 0, 100, false, 16)]    // 8, less than the least
    [InlineData(680, 48, 0, 3, true, 64)]
    public void TheThumbsLengthIsFixedOrTheBarsShareForOneValueButAtLeastSixteen(int width, int height, int lo, int hi, bool fixedThumb, int length)
    {
        Assert.Equal(length, new HorizontalSlider(new FrontEndRect(0, 0, width, height), lo, hi, fixedThumb).Thumb.Width);
    }

    [Theory]
    [InlineData(1000, SliderPart.Left)]
    [InlineData(1063, SliderPart.Left)]
    [InlineData(1064, SliderPart.Bar)]
    [InlineData(1437, SliderPart.Bar)]
    [InlineData(1438, SliderPart.Thumb)]
    [InlineData(1501, SliderPart.Thumb)]
    [InlineData(1502, SliderPart.Bar)]
    [InlineData(1875, SliderPart.Bar)]
    [InlineData(1876, SliderPart.Right)]
    [InlineData(1939, SliderPart.Right)]
    [InlineData(1940, SliderPart.None)]
    [InlineData(999, SliderPart.None)]
    public void TheArrowsAreSquaresInsideBothEnds(int x, SliderPart part)
    {
        Assert.Equal(part, Volume(50).HitTest(x, 500));
        Assert.Equal(SliderPart.None, Volume(50).HitTest(x, 499));
        Assert.Equal(SliderPart.None, Volume(50).HitTest(x, 564));
    }

    [Theory]
    [InlineData(1010, 49, GuiSoundPart.Left)]
    [InlineData(1930, 51, GuiSoundPart.Right)]
    [InlineData(1070, 49, GuiSoundPart.Left)]
    [InlineData(1870, 51, GuiSoundPart.Right)]
    public void APressOnAnArrowOrTheBarStepsByOneTowardsIt(int x, int value, GuiSoundPart sound)
    {
        HorizontalSlider slider = Volume(50);
        Assert.Equal(sound, slider.Press(x, 510));
        Assert.Equal(value, slider.Value);
        Assert.False(slider.Release());
        Assert.Equal(value, slider.Value);
    }

    [Fact]
    public void AHeldArrowGoesOnSteppingToTheEndWhereverThePointerGoes()
    {
        HorizontalSlider slider = Volume(3);
        slider.Press(1010, 510);
        Assert.Equal(2, slider.Value);
        Assert.False(slider.Repeat(10));
        Assert.False(slider.Repeat(10.04));
        slider.Drag(1700, 510);
        Assert.Equal(2, slider.Value);
        Assert.True(slider.Repeat(10.051));
        Assert.Equal(1, slider.Value);
        for (int i = 1; i < 9; i++)
        {
            slider.Repeat(10.051 + i * 0.06);
        }

        Assert.Equal(0, slider.Value);
        slider.Release();
        slider.Show(50);
        Assert.False(slider.Repeat(20));
        Assert.Equal(50, slider.Value);
    }

    [Fact]
    public void AHeldBarAwayFromTheThumbStepsOnlyOnce()
    {
        HorizontalSlider slider = Volume(50);
        slider.Press(1870, 510);
        slider.Drag(1300, 510);
        Assert.False(slider.Repeat(1));
        Assert.False(slider.Repeat(2));
        Assert.Equal(51, slider.Value);
    }

    /// <summary>The front end's game speed: 584 wide bar from 48, 16 values, so a step is about 35 and the press's point can come under the thumb.</summary>
    [Fact]
    public void ABarPressWhoseStepBringsTheThumbUnderItFollowsThePointerWhileTheThumbCoversThePressPoint()
    {
        var slider = new HorizontalSlider(new FrontEndRect(0, 0, 680, 48), 1, 16, fixedThumb: true);
        slider.Show(4);
        Assert.Equal(152, slider.Thumb.X);
        Assert.Equal(GuiSoundPart.Right, slider.Press(238, 10));
        Assert.Equal((5, 186f), (slider.Value, slider.Thumb.X));
        slider.Drag(238, 10);           // no grab yet: the thumb's left edge goes to the pointer
        Assert.Equal((6, 238f), (slider.Value, slider.Thumb.X));
        slider.Drag(230, 10);
        Assert.Equal(230, slider.Thumb.X);
        slider.Drag(300, 10);           // the thumb leaves the press's point, and that ends it
        Assert.Equal((7, 300f), (slider.Value, slider.Thumb.X));
        slider.Drag(400, 10);
        Assert.Equal(7, slider.Value);
        Assert.False(slider.Release());
        Assert.Equal(48 + 6 * 520 / 15, slider.Thumb.X);
    }

    [Fact]
    public void AGrabbedThumbTakesThePointersValueWhileThePointerIsOnTheBarOnly()
    {
        HorizontalSlider slider = Volume(50);
        Assert.Equal(GuiSoundPart.Thumb, slider.Press(1448, 510));   // 10 into the thumb
        Assert.Equal((1448 - 1064) * 101 / 812, slider.Value);
        Assert.Equal(1438, slider.Thumb.X);
        slider.Drag(1264, 510);
        Assert.Equal(200 * 101 / 812, slider.Value);
        Assert.Equal(1254, slider.Thumb.X);
        slider.Drag(1700, 499);     // above the bar
        slider.Drag(1700, 564);     // below it
        slider.Drag(1063, 510);     // on the left arrow
        slider.Drag(1876, 510);     // on the right arrow
        Assert.Equal(24, slider.Value);
        slider.Drag(1875, 510);
        Assert.Equal(100, slider.Value);
        Assert.Equal(1812, slider.Thumb.X);
        slider.Show(7);             // a held slider keeps its own
        Assert.Equal(100, slider.Value);
        slider.Drag(1264, 510);
        Assert.True(slider.Release());
        Assert.Equal(1064 + 24 * 748 / 100, slider.Thumb.X);
    }

    [Fact]
    public void AnEmptyRangeKeepsTheThumbAtTheBarsLeftEnd()
    {
        Assert.Equal(1064, new HorizontalSlider(new FrontEndRect(1000, 500, 940, 64), 5, 5, true).Thumb.X);
    }
}
