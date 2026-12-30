// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
namespace DK2.Presentation;

public readonly record struct FullMapPreview(Vector2 Origin, Vector2 Size, ClassicCameraPose Pose);

[Dk2Behavior(Confidence.StronglyInferred, "docs/research/minimap-controls.md")]
public readonly record struct ClassicFullMapLayout(Vector2 Origin, Vector2 Size, int MapWidth, int MapHeight)
{
    /// <summary>The map's window on the screen, 41,33 to 425,417 of 640x480; the map is fitted inside it.</summary>
    public static (int Left, int Top, int Width, int Height) Window(int screenWidth, int screenHeight)
    {
        int left = screenWidth * 41 / 640, top = screenHeight * 33 / 480;
        return (left, top, screenWidth * 425 / 640 - left, screenHeight * 417 / 480 - top);
    }

    public static ClassicFullMapLayout Fit(int screenWidth,int screenHeight,int mapWidth,int mapHeight)
    {
        if (screenWidth <= 0 || screenHeight <= 0 || mapWidth <= 0 || mapHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(screenWidth));
        }

        (int left, int top, int width, int height) = Window(screenWidth, screenHeight);
        int fittedWidth = width, fittedHeight = height;
        if ((float)mapWidth / mapHeight <= (float)width / height)
        {
            fittedWidth = (int)((float)height * mapWidth / mapHeight);
        }
        else
        {
            fittedHeight = (int)((float)width * mapHeight / mapWidth);
        }

        return new ClassicFullMapLayout(new Vector2(left + (width-fittedWidth)/2, top + (height-fittedHeight)/2),new Vector2(fittedWidth,fittedHeight),mapWidth,mapHeight);
    }
    public TilePos ResolveTile(Vector2 screenPoint)
    {
        return new TilePos(
        (int)((screenPoint.X - Origin.X) * MapWidth / Size.X), (int)((screenPoint.Y - Origin.Y) * MapHeight / Size.Y));
    }

    public FullMapPreview Preview(int screenWidth, int screenHeight, Vector2 screenPoint)
    {
        int left = screenWidth * 466 / 640, top = screenHeight * 33 / 480;
        int width = screenWidth * 594 / 640 - left, height = screenHeight * 225 / 480 - top;
        Vector2 point = (screenPoint - Origin) / Size * new Vector2(MapWidth, MapHeight);
        return new FullMapPreview(new Vector2(left, top), new Vector2(width, height), new ClassicCameraPose(
            new Vector3(point.X, 8, -point.Y), -Vector3.UnitY, Vector3.UnitZ,
            2 * (float)Math.Atan(height / 480f) * (180f / (float)Math.PI), 10, 90, 0));
    }
}
