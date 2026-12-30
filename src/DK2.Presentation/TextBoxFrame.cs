// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Presentation;

/// <summary>The nine text_box pieces 0x00417EA0 draws behind menu 40, whatever the menu shows: a message or the
/// creature query.</summary>
public static class TextBoxFrame
{
    /// <summary>The pieces in reading order.</summary>
    public static IReadOnlyList<HudImage> Images { get; } =
        [.. new[] { "tl", "t", "tr", "l", "m", "r", "bl", "b", "br" }.Select(p => (HudImage)("GUI\\Windows\\text_box-" + p))];

    /// <summary>0x00411D00 on the menu's rectangle inset by 10: corners 16 square outside the inset, the
    /// edges tiled in 16s and cropped at the far end, the middle tiled in 32s. DK2 draws these in
    /// device pixels; ours scales them by height / 1200, the owner's 1202-line reference.</summary>
    /// <param name="menu">The menu's rectangle in virtual units.</param>
    public static void Build(HudFrame frame, HudRect menu, HudScreen screen)
    {
        ArgumentNullException.ThrowIfNull(frame);
        float pixel = screen.Height / 1200f, border = HudIndicatorLayout.FrameBorder * pixel;
        // In local pixels from the menu's corner, as the frame is pixel art.
        (float ix, float iy, float iw, float ih) = HudIndicatorLayout.FrameInner(0, 0, menu.Width * screen.Height / 1920f,
            menu.Height * screen.Height / 1920f, pixel);
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                float left = column == 0 ? ix - border : column == 1 ? ix : ix + iw;
                float top = row == 0 ? iy - border : row == 1 ? iy : iy + ih;
                float w = column == 1 ? iw : border, h = row == 1 ? ih : border;
                float tile = (row == 1 && column == 1 ? HudIndicatorLayout.FrameMiddleTile : HudIndicatorLayout.FrameBorder) * pixel;
                HudQuads.Tiled(frame, Images[row * 3 + column],
                    new HudRect(menu.X + screen.Virtual(left), menu.Y + screen.Virtual(top), screen.Virtual(w), screen.Virtual(h)),
                    screen.Virtual(tile), HudColor.White);
            }
        }
    }
}
