// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Presentation;

/// <summary>The engine-free creature query details (ADR-0805): menu 40's frame and text widget over the bottom panel,
/// showing the queried creature's text, with its scroll bar when the text is taller than the widget, and the tick that ends the
/// query.</summary>
public sealed class CreatureQueryHud
{
    /// <summary>The text widget: 1040,1000, 1096 x 288 virtual.</summary>
    private static readonly HudRect Text = new HudRect(1040, 1000, 1096, 288);
    /// <summary>Menu 40: what 0x00417EA0 frames, and the area that keeps the pointer from the world while the details show.</summary>
    private static readonly HudRect Menu = new HudRect(1020, 980, 1200, 440);

    /// <summary>The tick, widget <c>0x00691F68</c>: 88 square, 88 in from the menu's left and 20 up from its bottom, as a
    /// message's buttons stand; shown in Query mode only (<c>0x004246E0</c>).</summary>
    private static readonly HudRect Tick = new HudRect(1108, 1312, 88, 88);

    private static readonly HudImage TickArt = "GUI\\Tabs\\Messages\\mt-tick-00", TickHovered = "GUI\\Tabs\\Messages\\mt-tick-01";

    // Menu40's text widget owns a bar (0x0052A0D0) at menu-local (1116,20) 64x288: up arrow, track, thumb,
    // down arrow (0x00414400).
    private static readonly HudImage Up = "GUI\\Scroll Bars\\v-up_arrow", Track = "GUI\\Scroll Bars\\v-scroll_bar_bg",
        Thumb = "GUI\\Scroll Bars\\v-scroll_bar", Down = "GUI\\Scroll Bars\\v-down_arrow";

    private readonly Func<int, BitmapFont> _font;
    private string? _source;
    private int _height;
    private HudText? _text;
    private (int Width, int Height) _size;
    private bool _overflow, _visible;

    /// <param name="font">The legible font for a screen height.</param>
    public CreatureQueryHud(Func<int, BitmapFont> font)
    {
        _font = font ?? throw new ArgumentNullException(nameof(font));
    }

    public static IEnumerable<HudImage> Images()
    {
        return [.. TextBoxFrame.Images, Up, Track, Thumb, Down, TickArt, TickHovered];
    }

    /// <param name="otherPanelOpen">A modal panel is open: the details hide.</param>
    /// <param name="pointer">The pointer in virtual units, which lights the tick; null when it is elsewhere.</param>
    public void Build(HudScreen screen, CreatureQuerySnapshot snapshot, HudVisibility visibility, bool otherPanelOpen, HudFrame frame,
        (float X, float Y)? pointer = null)
    {
        _visible = visibility.ShowNormalHud && !otherPanelOpen && !string.IsNullOrEmpty(snapshot.Text);
        if (!_visible)
        {
            return;
        }

        if (_source != snapshot.Text || _height != screen.Height)
        {
            Set(screen, snapshot.Text);
        }

        TextBoxFrame.Build(frame, Menu, screen);
        var text = new HudRect(Text.X, Text.Y, screen.Virtual(_size.Width), screen.Virtual(_size.Height));
        HudQuads.Clipped(frame, HudImage.Of(_text!), text, Text, HudColor.White);
        Quad(frame, pointer is (float px, float py) && OverTick(px, py, visibility) ? TickHovered : TickArt, Tick);
        if (!_overflow)
        {
            return;
        }

        const float x = 2136, y = 1000, w = TextScrollBar.Width, h = 288, arrow = TextScrollBar.Arrow;
        Quad(frame, Up, new HudRect(x, y, w, arrow));
        Quad(frame, Track, new HudRect(x, y + arrow, w, h - 2 * arrow));
        // Query mode resets the position to the top every draw (0x004242F0), so the thumb stays there.
        Quad(frame, Thumb, new HudRect(x + 20, y + arrow + 4, 28, TextScrollBar.MinimumThumb - 8));
        Quad(frame, Down, new HudRect(x, y + h - arrow, w, arrow));
    }

    /// <summary>0x0052A330 measures 64 narrower than the widget: text taller than it shows the bar, which in
    /// Query mode never scrolls (0x004242F0 draws the text at offset 0). Shorter text takes the full width.</summary>
    private void Set(HudScreen screen, string source)
    {
        _source = source; _height = screen.Height;
        _text = Wrap(_font(screen.Height), source, screen, out _size, out _overflow);
    }

    /// <summary><paramref name="source"/> wrapped as the text widget wraps it, its size in pixels, and whether it is too tall.</summary>
    internal static HudText Wrap(BitmapFont font, string source, HudScreen screen, out (int Width, int Height) size, out bool overflow)
    {
        float pixels = screen.Scale;
        var text = new HudText(font, source, Math.Max(1, (int)((Text.Width - TextScrollBar.Width) * pixels)));
        size = HudTextPixels.Measure(text);
        overflow = size.Height > Text.Height * pixels;
        if (!overflow)
        {
            text = new HudText(font, source, Math.Max(1, (int)(Text.Width * pixels)));
            size = HudTextPixels.Measure(text);
        }

        return text;
    }

    private static void Quad(HudFrame frame, HudImage image, HudRect rect)
    {
        frame.Add(new HudDraw(HudDrawKind.Quad, image, rect, HudColor.White));
    }

    /// <summary>Whether the last built frame showed the details and the pointer is over their tick, whose press cancels the query
    /// (<c>0x00424710</c>).</summary>
    public bool OverTick(float x, float y, HudVisibility visibility)
    {
        return ContainsPointer(x, y, visibility) && Tick.Contains(x, y);
    }

    /// <summary>Whether the last built frame showed the details and the pointer is over them.</summary>
    public bool ContainsPointer(float x, float y, HudVisibility visibility)
    {
        return _visible && visibility.ShowNormalHud && visibility.AllowOrdinaryInput && Menu.Contains(x, y);
    }
}
