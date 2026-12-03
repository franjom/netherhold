// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Data.Settings;

namespace DK2.Presentation;

/// <summary>The frame's pointer as the ordinary camera reads it.</summary>
/// <param name="Position">Host pixels from the window's bottom-left corner, y up: a top-left host passes
/// <c>y = ScreenHeight - yTop</c>. It may lie outside the window.</param>
/// <param name="Focused">Whether the game window has the focus; edge scrolling needs it.</param>
/// <param name="OverHud">Whether the pointer is over a HUD panel (<see cref="HudPointerMap.Over{TPanels}"/>); the wheel
/// zooms only over the world.</param>
/// <param name="Wheel">The wheel's vertical step this frame, positive away from the user.</param>
public readonly record struct CameraPointerSample(Vector2 Position, int ScreenWidth, int ScreenHeight, bool Focused,
    bool OverHud, float Wheel);

/// <summary>The ordinary camera's input mapping: edge scroll,
/// bound keys, the wheel and key zoom and the held-button mouse rotate and zoom, over <see cref="ClassicCameraControls"/>.</summary>
public static class ClassicCameraInput
{
    /// <summary>The edge-scroll band, pixels: 0x00406DF0's strict test (x &lt; 5, x &gt; width - 5, likewise y).</summary>
    public const int EdgeScrollMargin = 5;

    /// <summary>The edges the pointer is within <see cref="EdgeScrollMargin"/> of or beyond, only while the window has
    /// the focus. 0x00406DF0 compares the pointer with the margins alone (signed, no on-screen test), so a pointer that
    /// has left a window still scrolls toward the side it left by.</summary>
    public static ClassicCameraKeys EdgeScroll(in CameraPointerSample pointer)
    {
        ClassicCameraKeys edges = ClassicCameraKeys.None;
        if (!pointer.Focused)
        {
            return edges;
        }

        float fromLeft = pointer.Position.X, fromTop = pointer.ScreenHeight - pointer.Position.Y;
        if (fromLeft < EdgeScrollMargin)
        {
            edges |= ClassicCameraKeys.Left;
        }

        if (fromLeft > pointer.ScreenWidth - EdgeScrollMargin)
        {
            edges |= ClassicCameraKeys.Right;
        }

        if (fromTop < EdgeScrollMargin)
        {
            edges |= ClassicCameraKeys.Up;
        }

        if (fromTop > pointer.ScreenHeight - EdgeScrollMargin)
        {
            edges |= ClassicCameraKeys.Down;
        }

        return edges;
    }

    /// <summary>A frame's length in seconds as the <see cref="TimeSpan"/> <see cref="ClassicCameraControls.Advance"/>
    /// and <see cref="ClassicCameraControls.AdvanceHostFrame"/> take, rounded to the nearest 100 ns tick.</summary>
    public static TimeSpan FrameTime(double seconds)
    {
        return TimeSpan.FromTicks((long)Math.Round(seconds * TimeSpan.TicksPerSecond));
    }

    /// <summary>The native pointer delta (right and down) between two y-up host positions, scaled by the mouse sensitivity
    /// (<see cref="GameBindingInput.HostPointerDelta"/>).</summary>
    public static Vector2 PointerDelta(Vector2 previous, Vector2 current, int mouseSensitivity)
    {
        return GameBindingInput.HostPointerDelta(new Vector2(current.X - previous.X, previous.Y - current.Y), mouseSensitivity);
    }

    /// <summary>One frame of the ordinary camera: the pan by the bound keys and the edges, then one zoom step (the wheel
    /// away from the HUD, or the zoom keys), then the held-button rotate or zoom by the pointer's move since
    /// <paramref name="previousPointer"/>. Returns the new focus.</summary>
    public static Vector3 Apply(ClassicCameraControls controls, Vector3 focus, in GameBindingInput input,
        in CameraPointerSample pointer, Vector2 previousPointer, int mouseSensitivity, double frameSeconds)
    {
        if (controls is null)
        {
            throw new ArgumentNullException(nameof(controls));
        }

        ClassicCameraKeys keys = input.CameraKeys;
        ClassicCameraKeys edges = EdgeScroll(pointer);
        Vector3 next = controls.AdvanceHostFrame(focus, keys, FrameTime(frameSeconds), edges);
        ClassicCamera camera = controls.Camera;
        float wheel = pointer.OverHud ? 0 : pointer.Wheel;
        if (wheel > 0 || input.ZoomIn)
        {
            camera.ZoomIn();
        }
        else if (wheel < 0 || input.ZoomOut)
        {
            camera.ZoomOut();
        }

        controls.AdvancePointer(PointerDelta(previousPointer, pointer.Position, mouseSensitivity),
            input.Held(GameAction.MouseRotate, exactModifiers: true), input.Held(GameAction.MouseZoom, exactModifiers: true));
        return next;
    }
}
