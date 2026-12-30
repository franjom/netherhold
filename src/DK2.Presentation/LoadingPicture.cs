// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Art.Textures;
using DK2.Core;
using DK2.Data.Wad;

namespace DK2.Presentation;

/// <summary>The picture DK2 shows while a level, a save or the front end loads (<c>0x00511020</c>), its progress bar for a
/// level or a save (<c>0x00510790</c>) and the front end's black strip over the bar's frame (<c>0x0052F362</c>). FrontEnd.WAD
/// holds one picture for each screen size DK2 offers; another size here takes the nearest and is drawn in the front end's
/// centred box (<see cref="FrontEndBox"/>). The multiplayer (<c>M-</c>) and Japanese pictures are not used.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00511020.md")]
public static class LoadingPicture
{
    /// <summary>The step of a finished load (<c>0x0050E8EE</c>).</summary>
    public const int Steps = 33;
    /// <summary>The bar's colour, bytes 00 6E FF FF of a little-endian ARGB word.</summary>
    public const byte BarRed = 255, BarGreen = 110, BarBlue = 0;

    private static readonly (int Width, int Height)[] Sizes =
        [(400, 300), (512, 384), (640, 480), (800, 600), (1024, 768), (1280, 1024), (1600, 1200)];

    /// <summary>The shipped size for a screen: its own, else the first 4:3 one that covers the front end's box, else the largest.</summary>
    public static (int Width, int Height) SizeFor(int screenWidth, int screenHeight)
    {
        if (Array.IndexOf(Sizes, (screenWidth, screenHeight)) >= 0)
        {
            return (screenWidth, screenHeight);
        }

        float scale = FrontEndBox.Scale(screenWidth, screenHeight);
        foreach ((int Width, int Height) size in Sizes)
        {
            if (size.Width * 3 == size.Height * 4 && size.Height >= FrontEndBox.Height * scale)
            {
                return size;
            }
        }

        return Sizes[^1];
    }

    /// <summary>The picture's name in FrontEnd.WAD (<c>0x006A5418</c>).</summary>
    public static string EntryName(int screenWidth, int screenHeight)
    {
        (int width, int height) = SizeFor(screenWidth, screenHeight);
        return $"LoadingScreen/LoadingScreen{width}x{height}.444";
    }

    /// <summary>Where the picture goes, in screen pixels: the whole screen at a shipped size, else the front end's box.</summary>
    public static HudRect Place(int screenWidth, int screenHeight)
    {
        if (SizeFor(screenWidth, screenHeight) == (screenWidth, screenHeight))
        {
            return new HudRect(0, 0, screenWidth, screenHeight);
        }

        float scale = FrontEndBox.Scale(screenWidth, screenHeight);
        (float left, float top) = FrontEndBox.Origin(screenWidth, screenHeight);
        return new HudRect(left, top, FrontEndBox.Width * scale, FrontEndBox.Height * scale);
    }

    /// <summary>The bar at <paramref name="step"/> of <see cref="Steps"/>, in screen pixels: x 23 to 188 of 640 and y 445 to
    /// 457 of 480, in whole pixels of <paramref name="picture"/>.</summary>
    public static HudRect Bar(in HudRect picture, int step)
    {
        int width = (int)picture.Width, height = (int)picture.Height;
        int left = 23 * width / 640, right = 188 * width / 640, top = 445 * height / 480, bottom = 457 * height / 480;
        return new HudRect(picture.X + left, picture.Y + top, (right - left) * Math.Clamp(step, 0, Steps) / Steps, bottom - top);
    }

    /// <summary>The strip the front end's own load blacks out, (12, 435) to (201, 473) in pixels whatever the screen
    /// (<c>0x0052F36A</c>-<c>0x0052F38C</c>); the bar's frame at 640 × 480, and scaled with it here.</summary>
    public static HudRect BarFrame(in HudRect picture)
    {
        float x = picture.Width / FrontEndBox.Width, y = picture.Height / FrontEndBox.Height;
        return new HudRect(picture.X + 12 * x, picture.Y + 435 * y, 189 * x, 38 * y);
    }

    /// <summary>Reads the picture for a screen from an install.</summary>
    public static RgbaImage Read(string install, int screenWidth, int screenHeight)
    {
        using var images = new WadImageSource(WadArchive.Open(Path.Combine(install, "Data", "FrontEnd.WAD")),
            _ => throw new NotSupportedException("The loading pictures are not PNGs."));
        return images.Read(new WadDirectoryIndex(images.Entries).Find(EntryName(screenWidth, screenHeight)));
    }
}
