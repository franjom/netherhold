// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Presentation.Tests;

/// <summary>The engine-free creature query details (ADR-0805): menu 40's text widget and its scroll bar.</summary>
public sealed class CreatureQueryHudTests
{
    private static readonly HudScreen FullHd = new HudScreen(1920, 1080);
    private static readonly HudVisibility Shown = new HudVisibility(ShowNormalHud: true, AllowOrdinaryInput: true);
    private static readonly HudRect Widget = new HudRect(1040, 1000, 1096, 288);

    /// <summary>One 2x2 glyph 'A' at full coverage, 3 wide with its spacing, in a 10-pixel line.</summary>
    private static readonly BitmapFont Font = new BitmapFont(10, [new BitmapGlyph('A', 2, 2, 0, 0, 3, [15, 15, 15, 15])]);

    /// <summary>What is drawn over the frame, but the tick.</summary>
    private static HudDraw[] Build(CreatureQueryHud hud, string text, bool otherPanelOpen = false)
    {
        return [.. BuildAll(hud, text, otherPanelOpen).Where(d => !IsFrame(d) && !IsTick(d))];
    }

    private static bool IsTick(HudDraw draw)
    {
        return draw.Image.Path?.StartsWith("GUI\\Tabs\\Messages\\mt-tick", StringComparison.Ordinal) == true;
    }

    private static bool IsFrame(HudDraw draw)
    {
        return draw.Image.Path?.StartsWith("GUI\\Windows\\text_box-", StringComparison.Ordinal) == true;
    }

    private static HudDraw[] BuildAll(CreatureQueryHud hud, string text, bool otherPanelOpen = false)
    {
        var frame = new HudFrame();
        hud.Build(FullHd, new CreatureQuerySnapshot(default, text, default), Shown, otherPanelOpen, frame);
        return frame.Draws.ToArray();
    }

    [Fact]
    public void TextThatFitsTakesTheWholeWidgetWithoutABar()
    {
        HudDraw text = Assert.Single(Build(new CreatureQueryHud(_ => Font), "AA"));
        Assert.Equal(Widget, text.Clip);
        Assert.Equal(new HudRect(1040, 1000, 5 / FullHd.Scale, 10 / FullHd.Scale), text.Rect);
        // 1096 units at 1080 is 616 pixels.
        Assert.Equal(616, text.Image.Text!.WrapWidth);
    }

    [Fact]
    public void TallerTextIsWrapped64NarrowerAndShowsTheBarWithItsThumbAtTheTop()
    {
        string tall = string.Join("\n", Enumerable.Repeat("A", 20));   // 200 px against the widget's 162
        HudDraw[] draws = Build(new CreatureQueryHud(_ => Font), tall);
        Assert.Equal(5, draws.Length);
        Assert.Equal(580, draws[0].Image.Text!.WrapWidth);
        Assert.Equal(Widget, draws[0].Clip);
        Assert.Equal(new HudRect(2136, 1000, 64, 64), draws[1].Rect);
        Assert.Equal(new HudRect(2136, 1064, 64, 160), draws[2].Rect);
        Assert.Equal(new HudRect(2156, 1068, 28, 8), draws[3].Rect);
        Assert.Equal(new HudRect(2136, 1224, 64, 64), draws[4].Rect);
        Assert.Equal("GUI\\Scroll Bars\\v-down_arrow", draws[4].Image.Path);
    }

    /// <summary>Q2224: 0x00417EA0 frames menu 40, 1020,980 and 1200 x 440, whatever it shows, before its widgets.</summary>
    [Fact]
    public void TheDetailsStandInTheTextBoxFrame()
    {
        HudDraw[] draws = BuildAll(new CreatureQueryHud(_ => Font), "AA");
        int frames = draws.TakeWhile(IsFrame).Count();
        Assert.Equal(draws.Length - 2, frames);   // the text and the tick over it
        Assert.Equal(9, draws.Take(frames).Select(d => d.Image.Path).Distinct().Count());
        // The pieces stand 16 device pixels outside the rectangle inset by 10: 6 pixels out, 1.6 units each.
        Assert.Equal(1020 - 6 * 1.6f, draws[0].Rect.X, 2);
        Assert.Equal(980 - 6 * 1.6f, draws[0].Rect.Y, 2);
        Assert.Equal(1020 + 1200 + 6 * 1.6f, draws.Take(frames).Max(d => d.Rect.X + d.Rect.Width), 2);
        Assert.Equal(980 + 440 + 6 * 1.6f, draws.Take(frames).Max(d => d.Rect.Y + d.Rect.Height), 2);
        Assert.Empty(BuildAll(new CreatureQueryHud(_ => Font), ""));
    }

    /// <summary>Q2352: widget 0x00691F68, 88 square at 88 from the menu's left and 20 above its bottom, lit under the pointer.</summary>
    [Fact]
    public void TheTickStandsInTheBoxAndLightsUnderThePointer()
    {
        var hud = new CreatureQueryHud(_ => Font);
        HudDraw tick = Assert.Single(BuildAll(hud, "AA"), IsTick);
        Assert.Equal("GUI\\Tabs\\Messages\\mt-tick-00", tick.Image.Path);
        Assert.Equal(new HudRect(1020 + 88, 980 + 440 - 20 - 88, 88, 88), tick.Rect);
        Assert.Contains(CreatureQueryHud.Images(), i => i.Path == "GUI\\Tabs\\Messages\\mt-tick-01");

        Assert.True(hud.OverTick(1110, 1314, Shown));
        Assert.False(hud.OverTick(1100, 1314, Shown));
        Assert.False(hud.OverTick(1110, 1314, new HudVisibility(true, false)));
        Assert.Equal("GUI\\Tabs\\Messages\\mt-tick-01", Pointed(hud, 1110, 1314).Image.Path);
        Assert.Equal("GUI\\Tabs\\Messages\\mt-tick-00", Pointed(hud, 1100, 1314).Image.Path);

        BuildAll(hud, "AA", otherPanelOpen: true);
        Assert.False(hud.OverTick(1110, 1314, Shown));
    }

    private static HudDraw Pointed(CreatureQueryHud hud, float x, float y)
    {
        var frame = new HudFrame();
        hud.Build(FullHd, new CreatureQuerySnapshot(default, "AA", default), Shown, false, frame, (x, y));
        return Assert.Single(frame.Draws.ToArray(), IsTick);
    }

    [Fact]
    public void NewTextIsSetAgainAndCanBringTheBar()
    {
        var hud = new CreatureQueryHud(_ => Font);
        Assert.Single(Build(hud, "AA"));
        Assert.Equal(5, Build(hud, string.Join("\n", Enumerable.Repeat("A", 20))).Length);
        Assert.Equal(616, Assert.Single(Build(hud, "A")).Image.Text!.WrapWidth);
    }

    [Fact]
    public void NoTextOrAnOpenPanelHidesItAndLetsThePointerThrough()
    {
        var hud = new CreatureQueryHud(_ => Font);
        Build(hud, "AA");
        Assert.True(hud.ContainsPointer(1100, 1100, Shown));
        Assert.False(hud.ContainsPointer(1100, 1100, new HudVisibility(true, false)));
        Assert.Empty(Build(hud, "AA", otherPanelOpen: true));
        Assert.False(hud.ContainsPointer(1100, 1100, Shown));
        Assert.Empty(Build(hud, ""));
    }
}
