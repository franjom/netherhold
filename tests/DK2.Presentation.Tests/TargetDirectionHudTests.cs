// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;

namespace DK2.Presentation.Tests;

/// <summary>The icons pointing to marked targets (Q2395; 0x0041F600, 0x0041FB40, 0x0041FCF0): a camera ten tiles over the
/// map, looking down and north, on a 640 x 480 screen.</summary>
public sealed class TargetDirectionHudTests
{
    private const float Half = 0xA8 / 2f, Tilt = .7f;
    private static readonly HudVisibility Shown = new HudVisibility(true, true);
    private static readonly HudScaleLayout FourThree = new HudScaleLayout(640, 480, 100);
    private static readonly FpPosition3 Focus = At(40, 40);

    private static FpPosition3 At(int x, int y)
    {
        return new FpPosition3(new Fp32(x << 12), new Fp32(y << 12), new Fp32(0));
    }

    /// <summary>Looks at the focus along <paramref name="heading"/> (0 north, 0x200 east).</summary>
    private static MinimapCameraView View(int heading = 0, float aspect = 4f / 3)
    {
        (float sin, float cos) = MathF.SinCos(heading * MathF.PI / 1024);
        var ahead = new Vector3(sin, 0, cos);
        var forward = Vector3.Normalize(ahead * Tilt - Vector3.UnitY);
        return new MinimapCameraView(new Vector3(40, 0, -40) - forward * 10, forward, Vector3.Normalize(ahead + Vector3.UnitY * Tilt), 60, aspect, 0);
    }

    private static TargetDirectionHud Build(FpPosition3 target, out HudFrame frame, int heading = 0, bool collapsed = false,
        HudVisibility? visibility = null, HudScaleLayout? layout = null)
    {
        HudScaleLayout screen = layout ?? FourThree;
        var hud = new TargetDirectionHud();
        frame = new HudFrame();
        hud.Build(screen, visibility ?? Shown, collapsed, [target], Focus, View(heading, screen.Width / (float)screen.Height), frame);
        return hud;
    }

    private static Vector2 Centre(TargetDirectionHud hud)
    {
        HudRect rect = Assert.Single(hud.Shown).Rect;
        return new Vector2(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
    }

    [Fact]
    public void ATargetOnTheScreenHasNoIcon()
    {
        TargetDirectionHud hud = Build(At(41, 41), out HudFrame frame);
        Assert.Empty(hud.Shown);
        Assert.Equal(0, frame.Count);
    }

    /// <summary>The border 0x0041F480 writes at 640 x 480: (16,36), (624,36), (624, panel - 16). A target right behind the
    /// camera is off the bottom, not the top.</summary>
    [Fact]
    public void AnIconSitsWhereTheLineToItsTargetLeavesTheBorder()
    {
        Assert.Equal(0xE0, Centre(Build(At(40, 0), out _)).Y, 2);
        Assert.Equal(1280, Centre(Build(At(40, 0), out _)).X, 2);
        Assert.Equal(0x9C0, Centre(Build(At(80, 40), out _)).X, 2);
        Assert.Equal(0x40, Centre(Build(At(0, 40), out _)).X, 2);
        Assert.Equal(1460 - 0x40, Centre(Build(At(40, 80), out _)).Y, 2);
        Assert.Equal(1280, Centre(Build(At(40, 80), out _)).X, 2);
        Assert.Equal(1772 - 0x40, Centre(Build(At(40, 80), out _, collapsed: true)).Y, 2);
        // Lower left: the border steps up over the minimap, from (0x220, 0x578) to (0x40, 0x550).
        Vector2 corner = Centre(Build(At(28, 46), out _));
        Assert.InRange(corner.Y, 0x550, 0x578);
        Assert.InRange(corner.X, 0x40, 0x220);
    }

    /// <summary>The arrow turns clockwise from up by the target's bearing less the camera's heading.</summary>
    [Theory]
    [InlineData(40, 0, 0, 0)]
    [InlineData(80, 40, 0, 0x200)]
    [InlineData(40, 80, 0, 0x400)]
    [InlineData(0, 40, 0, 0x600)]
    [InlineData(80, 40, 0x200, 0)]
    [InlineData(40, 0, 0x200, 0x600)]
    public void TheArrowPointsAtTheTarget(int x, int y, int heading, int turn)
    {
        TargetDirectionHud hud = Build(At(x, y), out HudFrame frame, heading);
        TargetDirection shown = Assert.Single(hud.Shown);
        Assert.Equal(turn, shown.Turn.Value);

        Assert.Equal(2, frame.Count);
        HudDraw arrow = frame.Draws[0];
        Assert.Equal(HudDrawKind.Triangles, arrow.Kind);
        // The art points up: its top edge's middle leads.
        ReadOnlySpan<HudVertex> corners = frame.Vertices(arrow);
        Vector2 centre = Centre(hud), tip = new Vector2(corners[0].X + corners[1].X, corners[0].Y + corners[1].Y) / 2 - centre;
        (float sin, float cos) = MathF.SinCos(turn * MathF.PI / 1024);
        Assert.Equal(sin * Half, tip.X, 2);
        Assert.Equal(-cos * Half, tip.Y, 2);
        Assert.Equal(new HudDraw(HudDrawKind.Quad, "GUI\\Nav\\Objective", shown.Rect, HudColor.White), frame.Draws[1]);
    }

    /// <summary>The box is 0x20 to 0x80 of the 0xA8 icon; any press on it is the HUD's and the right one glides.</summary>
    [Fact]
    public void ARightPressOnAnIconGlidesToItsTarget()
    {
        TargetDirectionHud hud = Build(At(80, 40), out _);
        var glides = new List<TilePos>();
        hud.Glide += glides.Add;
        HudRect rect = Assert.Single(hud.Shown).Rect;
        Assert.False(hud.PointerDown(rect.X + 0x1F, rect.Y + 0x40, 1));
        Assert.False(hud.PointerDown(rect.X + 0x81, rect.Y + 0x40, 1));
        Assert.True(hud.ContainsPointer(rect.X + 0x21, rect.Y + 0x21));
        Assert.True(hud.PointerDown(rect.X + 0x40, rect.Y + 0x40, 0));
        Assert.Empty(glides);
        Assert.True(hud.PointerDown(rect.X + 0x7F, rect.Y + 0x7F, 1));
        Assert.Equal([new TilePos(80, 40)], glides);
    }

    [Fact]
    public void AHiddenHudShowsNoneAndOneWithoutInputTakesNoPress()
    {
        Assert.Empty(Build(At(80, 40), out _, visibility: new HudVisibility(false, true)).Shown);
        TargetDirectionHud hud = Build(At(80, 40), out _, visibility: new HudVisibility(true, false));
        HudRect rect = Assert.Single(hud.Shown).Rect;
        Assert.False(hud.PointerDown(rect.X + 0x40, rect.Y + 0x40, 1));
    }

    /// <summary>On a wide screen, and with a smaller HUD docked to its bottom, the border still follows the window's edges.</summary>
    [Fact]
    public void TheBorderFollowsAWideWindowAndASmallHud()
    {
        var wide = new HudScaleLayout(1920, 1080, 100);
        Assert.Equal(wide.Screen.VirtualWidth - 0x40, Centre(Build(At(120, 40), out _, layout: wide)).X, 1);

        var small = new HudScaleLayout(1920, 1080, 50);
        Assert.Equal(1920 - 1920 / small.Factor + 0xE0, Centre(Build(At(40, 0), out _, layout: small)).Y, 1);
    }

    /// <summary>A HUD at 200% on a double-wide window reaches over the screen's middle: the line starts inside the border
    /// all the same, so a target there has no icon and one past the edge has one.</summary>
    [Fact]
    public void AnEnlargedHudOverTheMiddleKeepsTheLineInsideTheBorder()
    {
        var large = new HudScaleLayout(3840, 1080, 200);
        Assert.Equal(2, large.Factor);
        Assert.Empty(Build(At(40, 38), out _, layout: large).Shown);
        Assert.Equal(large.Screen.VirtualWidth - 0x40, Centre(Build(At(120, 40), out _, layout: large)).X, 1);
    }

    /// <summary>The classic camera's view axis meets the screen above its middle; the line ends where the camera draws the target.</summary>
    [Fact]
    public void TheLineEndsWhereAShiftedCameraDrawsTheTarget()
    {
        MinimapCameraView view = View() with { ProjectionCentreShift = .4f };
        FpPosition3 target = At(54, 36);
        Assert.True(view.TryViewportPoint(new Vector3(54, 1, -36), out float x, out float y));
        var hud = new TargetDirectionHud();
        hud.Build(FourThree, Shown, false, [target], Focus, view, new HudFrame());
        Vector2 icon = Centre(hud), end = new Vector2(x * 2560, (1 - y) * 1920);
        Assert.Equal(0x9C0, icon.X, 2);
        Assert.Equal(960 + (end.Y - 960) * (0x9C0 - 1280) / (end.X - 1280), icon.Y, 1);
    }
}
