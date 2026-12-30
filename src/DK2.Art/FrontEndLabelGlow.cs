// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Art.Textures;

/// <summary>Front-end label alpha dilation and native weighted blur (0x00552770/0x00552990).</summary>
public static class FrontEndLabelGlow
{
    // The radius picks the table (0x006BBFD0): 3 the ten-wide one at 0x006BB770, 2 the eight-wide one at 0x006BB570.
    // Exclusive sample bounds consume at most 64 and 36 coefficients, one after the other.
    private static readonly double[] KernelOfThree =
    [
        0.003679, 0.005428, 0.007165, 0.008465, 0.008949, 0.008465, 0.007165, 0.005428,
        0.003679, 0.002231, 0.005428, 0.008008, 0.010571, 0.012489, 0.013202, 0.012489,
        0.010571, 0.008008, 0.005428, 0.003292, 0.007165, 0.010571, 0.013956, 0.016488,
        0.017429, 0.016488, 0.013956, 0.010571, 0.007165, 0.004346, 0.008465, 0.012489,
        0.016488, 0.019478, 0.020590, 0.019478, 0.016488, 0.012489, 0.008465, 0.005134,
        0.008949, 0.013202, 0.017429, 0.020590, 0.021767, 0.020590, 0.017429, 0.013202,
        0.008949, 0.005428, 0.008465, 0.012489, 0.016488, 0.019478, 0.020590, 0.019478,
        0.016488, 0.012489, 0.008465, 0.005134, 0.007165, 0.010571, 0.013956, 0.016488,
    ];

    private static readonly double[] KernelOfTwo =
    [
        0.004647, 0.008681, 0.012631, 0.014312, 0.012631, 0.008681, 0.004647, 0.001937,
        0.008681, 0.016218, 0.023597, 0.026739, 0.023597, 0.016218, 0.008681, 0.003619,
        0.012631, 0.023597, 0.034334, 0.038905, 0.034334, 0.023597, 0.012631, 0.005265,
        0.014312, 0.026739, 0.038905, 0.044085, 0.038905, 0.026739, 0.014312, 0.005966,
        0.012631, 0.023597, 0.034334, 0.038905,
    ];

    /// <summary>The menu labels' glow: radius 3, (255, 168, 0).</summary>
    public static RgbaImage Create(RgbaImage source)
    {
        return Create(source, 3, 255, 168, 0);
    }

    /// <summary>The glow of <paramref name="source"/>'s alpha in one colour.</summary>
    /// <param name="radius">2 or 3, the two that DK2's callers give.</param>
    public static RgbaImage Create(RgbaImage source, int radius, byte red, byte green, byte blue)
    {
        if (radius is not 2 and not 3)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), "DK2 glows with radius 2 or 3.");
        }

        double[] kernel = radius == 3 ? KernelOfThree : KernelOfTwo;
        int half = radius + 1;
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        int width = source.Width, height = source.Height;
        if (width <= 0 || height <= 0 || source.Pixels.Length != checked(width * height * 4))
        {
            throw new ArgumentException("A label needs a complete RGBA surface.", nameof(source));
        }

        byte[] dilated = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte maximum = 0;
                for (int sy = Math.Max(0, y - radius); sy <= Math.Min(height - 1, y + radius); sy++)
                {
                    for (int sx = Math.Max(0, x - radius); sx <= Math.Min(width - 1, x + radius); sx++)
                    {
                        maximum = Math.Max(maximum, source.Pixels[(sy * width + sx) * 4 + 3]);
                    }
                }

                dilated[y * width + x] = maximum;
            }
        }

        byte[] result = new byte[source.Pixels.Length];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double alpha = 0;
                int coefficient = 0;
                for (int sy = Math.Max(0, y - half); sy < Math.Min(height - 1, y + half); sy++)
                {
                    for (int sx = Math.Max(0, x - half); sx < Math.Min(width - 1, x + half); sx++)
                    {
                        alpha += dilated[sy * width + sx] * kernel[coefficient++];
                    }
                }

                int at = (y * width + x) * 4;
                result[at] = red; result[at + 1] = green; result[at + 2] = blue;
                result[at + 3] = (byte)Math.Min(255, (int)alpha);
            }
        }

        return new RgbaImage(width, height, result);
    }
}
