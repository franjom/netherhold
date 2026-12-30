// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art.Textures;

namespace DK2.Convert.Tests;

public class FrontEndGlowTests
{
    [Fact]
    public void NativeExclusiveBlurBoundsDoNotNormalizeTheUnusedKernelTail()
    {
        byte[] pixels = new byte[20 * 20 * 4];
        for (int i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
        }

        RgbaImage glow = FrontEndLabelGlow.Create(new RgbaImage(20, 20, pixels));
        int centre = (10 * 20 + 10) * 4;
        Assert.Equal(189, glow.Pixels[centre + 3]);
        Assert.Equal(new byte[] { 255, 168, 0 }, glow.Pixels.Skip(centre).Take(3));
    }

    /// <summary>Radius 2 dilates two pixels and blurs with the first 36 weights of the table at 0x006BB570.</summary>
    [Fact]
    public void RadiusTwoTakesTheEightWideTableAndTheCallersColour()
    {
        byte[] pixels = new byte[20 * 20 * 4];
        for (int i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
        }

        RgbaImage full = FrontEndLabelGlow.Create(new RgbaImage(20, 20, pixels), 2, 255, 84, 0);
        int centre = (10 * 20 + 10) * 4;
        Assert.Equal(178, full.Pixels[centre + 3]);
        Assert.Equal((255, 84, 0), (full.Pixels[centre], full.Pixels[centre + 1], full.Pixels[centre + 2]));

        byte[] dot = new byte[20 * 20 * 4];
        dot[centre + 3] = 255;
        RgbaImage two = FrontEndLabelGlow.Create(new RgbaImage(20, 20, dot), 2, 255, 84, 0);
        RgbaImage three = FrontEndLabelGlow.Create(new RgbaImage(20, 20, dot), 3, 255, 84, 0);
        Assert.Equal((10, 14), (Reach(two), Reach(three)));

        static int Reach(RgbaImage glow)
        {
            return Enumerable.Range(0, 20).Count(x => glow.Pixels[(10 * 20 + x) * 4 + 3] != 0);
        }
    }

    [Fact]
    public void AnEmptyLabelHasNoGlow()
    {
        RgbaImage glow = FrontEndLabelGlow.Create(new RgbaImage(20, 20, new byte[20 * 20 * 4]));
        Assert.All(Enumerable.Range(0, 400), i => Assert.Equal(0, glow.Pixels[i * 4 + 3]));
    }
}
