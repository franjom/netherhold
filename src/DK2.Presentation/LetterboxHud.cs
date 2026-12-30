// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Presentation;

/// <summary>The camera icon DK2 draws over the letterbox whenever one is asked for (<c>0x00404D2D</c>, <c>0x0041A190</c>:
/// catalogue 236, reference (2432, 0) to (2560, 128)), so on every camera path.</summary>
public static class LetterboxHud
{
    private const float Size = 128;

    public static HudImage Icon { get; } = new HudImage("GUI\\Icons\\i-camera-no_go");

    /// <param name="requests">The letterbox count (camera <c>+0xE48</c>).</param>
    public static void Build(HudFrame frame, HudScreen screen, int requests)
    {
        if (frame is null)
        {
            throw new ArgumentNullException(nameof(frame));
        }

        if (requests != 0)
        {
            frame.Add(new HudDraw(HudDrawKind.Quad, Icon, new HudRect(screen.FromRight(HudScreen.ReferenceWidth - Size), 0, Size, Size),
                HudColor.White));
        }
    }
}
