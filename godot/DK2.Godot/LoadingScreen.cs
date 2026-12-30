// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using System.IO;
using DK2.Art.Textures;
using DK2.Presentation;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>Shows <see cref="LoadingPicture"/> over everything while a scene loads on the main thread: each call draws a
/// frame at once. It belongs to the window, not to a scene, so it stays up from the old scene to the new one's first frame.
/// Without a display, and under Movie Maker, it shows nothing.</summary>
internal static class LoadingScreen
{
    /// <summary>Over the menus and movies, under the failure screen (<see cref="FailureScreen.CanvasLayerIndex"/>).</summary>
    private const int Layer = 123;

    private static ImageTexture? s_texture;
    private static Rid s_canvas, s_item, s_viewport;
    private static HudRect s_picture;
    private static Vector2 s_screen;
    private static bool s_bar;

    public static bool Shown
    {
        get
        {
            return s_canvas.IsValid;
        }
    }

    /// <summary>Shows the picture, with its bar empty for a level or a save (<paramref name="bar"/>), or with the bar's
    /// frame blacked out for the front end.</summary>
    public static void Show(Window window, string install, bool bar)
    {
        if (DisplayServer.GetName() == "headless" || OS.HasFeature("movie"))
        {
            return;
        }

        s_bar = bar;
        if (!Shown)
        {
            Vector2 size = window.GetVisibleRect().Size;
            int width = (int)size.X, height = (int)size.Y;
            try
            {
                RgbaImage pixels = LoadingPicture.Read(install, width, height);
                using var image = Image.CreateFromData(pixels.Width, pixels.Height, false, Image.Format.Rgba8, pixels.Pixels);
                s_texture = ImageTexture.CreateFromImage(image);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException)
            {
                GD.PushWarning("DK2.Godot: no loading picture (", ex.Message, ").");
                return;
            }

            s_screen = size;
            s_picture = LoadingPicture.Place(width, height);
            s_viewport = window.GetViewportRid();
            s_canvas = RenderingServer.CanvasCreate();
            s_item = RenderingServer.CanvasItemCreate();
            RenderingServer.CanvasItemSetParent(s_item, s_canvas);
            RenderingServer.ViewportAttachCanvas(s_viewport, s_canvas);
            RenderingServer.ViewportSetCanvasStacking(s_viewport, s_canvas, Layer, 0);
        }

        Step(0);
    }

    /// <summary>Moves the bar to <paramref name="step"/> of <see cref="LoadingPicture.Steps"/> and draws a frame.</summary>
    public static void Step(int step)
    {
        if (!Shown)
        {
            return;
        }

        RenderingServer.CanvasItemClear(s_item);
        RenderingServer.CanvasItemAddRect(s_item, new Rect2(Vector2.Zero, s_screen), Colors.Black);
        RenderingServer.CanvasItemAddTextureRect(s_item, ToRect(s_picture), s_texture!.GetRid());
        if (s_bar)
        {
            RenderingServer.CanvasItemAddRect(s_item, ToRect(LoadingPicture.Bar(s_picture, step)),
                Color.Color8(LoadingPicture.BarRed, LoadingPicture.BarGreen, LoadingPicture.BarBlue));
        }
        else
        {
            RenderingServer.CanvasItemAddRect(s_item, ToRect(LoadingPicture.BarFrame(s_picture)), Colors.Black);
        }

        // Nothing under the picture is worth drawing, and a half-built level must not be.
        RenderingServer.ViewportSetDisable3D(s_viewport, true);
        RenderingServer.ForceDraw();
        RenderingServer.ViewportSetDisable3D(s_viewport, false);
    }

    /// <summary>Takes the picture away; the next frame shows the scene.</summary>
    public static void Close()
    {
        if (!Shown)
        {
            return;
        }

        RenderingServer.FreeRid(s_item);
        RenderingServer.FreeRid(s_canvas);
        s_item = s_canvas = default;
        s_texture?.Dispose();
        s_texture = null;
    }

    private static Rect2 ToRect(in HudRect rect)
    {
        return new Rect2(rect.X, rect.Y, rect.Width, rect.Height);
    }
}
