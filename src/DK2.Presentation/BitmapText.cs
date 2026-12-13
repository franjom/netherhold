// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Presentation;

/// <summary>Which in-game <c>.bf4</c> font DK2 loads for a text style at a screen width.</summary>
public static class InterfaceFonts
{
    /// <summary>
    /// The base size of the style the path subtitle uses. <c>0x005534D0</c> loads base 10
    /// into style <c>0x00741320</c> (which <c>0x0040A3E0</c> copies), 14 into <c>0x00741370</c>,
    /// and 18 into the third.
    /// </summary>
    public const int SubtitleBaseSize = 10;

    /// <summary>
    /// <c>0x00553690</c>: adjusts the base size for the screen width. It subtracts 2 at 512,
    /// and 2 (below 11) or 4 at 400. It adds 2 at 800 and 4 at 1024. Any other width, 640
    /// included, keeps the base size: a DK2 capture at 1600 x 1200 draws Level 1's subtitle
    /// in <c>FONT_INGAME10</c>, unscaled (owner, 2026-10-17). The size then picks
    /// <c>FONT_INGAME&lt;n&gt;</c>: 6 picks 7, and any size without its own case picks 12.
    /// For captions at high resolutions, the presentation uses <see cref="LegibleFileName"/>.
    /// </summary>
    public static int IngamePointSize(int baseSize, int screenWidth)
    {
        int size = screenWidth switch
        {
            512 => baseSize - 2,
            400 => baseSize < 11 ? baseSize - 2 : baseSize - 4,
            800 => baseSize + 2,
            1024 => baseSize + 4,
            _ => baseSize,
        };
        return size switch
        {
            6 => 7,
            8 or 10 or 14 or 16 or 18 or 20 or 22 or 24 => size,
            _ => 12,
        };
    }

    public static string IngameFileName(int baseSize, int screenWidth)
    {
        return $"FONT_INGAME{IngamePointSize(baseSize, screenWidth)}.bf4";
    }

    /// <summary>The shipped in-game sizes, smallest first.</summary>
    public static readonly int[] IngameSizes = [7, 8, 9, 10, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    /// <summary>
    /// Our choice, not DK2's: the largest shipped in-game size no bigger than a fortieth of
    /// the screen height, drawn unscaled so it stays crisp. That is 10 at 400 high, 26 at
    /// 1080 and 36 at 1440. DK2 itself keeps size 10 at most widths (<see cref="IngamePointSize"/>),
    /// which the owner found unreadable at high resolutions (2026-10-17).
    /// </summary>
    public static string LegibleFileName(int screenHeight)
    {
        return LargestWithin(screenHeight, 40);
    }

    /// <summary>
    /// Our choice, not DK2's: the top status strip and the world hover popup use the largest
    /// shipped in-game size no bigger than a sixtieth of the screen height: 12 at 768, 18 at
    /// 1080 and 24 at 1440. The owner found the subtitle size too large for them (2026-10-19).
    /// </summary>
    public static string HudTextFileName(int screenHeight)
    {
        return LargestWithin(screenHeight, 60);
    }

    /// <summary>
    /// Our choice, not DK2's: hover tooltips use the largest shipped size within 1.3 × a 120th of
    /// the screen height, unscaled so the bitmap stays sharp. Half the status strip at the owner's
    /// request (2026-10-19), then about 30% larger (2026-10-20; "doesn't need to be exactly 30%").
    /// </summary>
    public static string HudTooltipFileName(int screenHeight)
    {
        return $"FONT_INGAME{HudTooltipFontSize(screenHeight)}.bf4";
    }

    /// <summary>Every font the in-game HUD draws with at this screen height: the status strip and
    /// hover popup, the tooltip, the legible panel text, and the message tabs' smaller legible
    /// size (85% of the height).</summary>
    public static string[] HudFileNames(int screenHeight)
    {
        return [
        HudTextFileName(screenHeight), HudTooltipFileName(screenHeight),
        LegibleFileName(screenHeight), LegibleFileName(screenHeight * 85 / 100),
    ];
    }

    /// <summary>The tooltip's target pixel height: 1.3 × height / 120.</summary>
    public static float HudTooltipPixels(int screenHeight)
    {
        return screenHeight * 1.3f / 120f;
    }

    /// <summary>The largest shipped size within <see cref="HudTooltipPixels"/>, or the smallest.</summary>
    public static int HudTooltipFontSize(int screenHeight)
    {
        int chosen = IngameSizes[0];
        foreach (int size in IngameSizes)
        {
            if (size <= HudTooltipPixels(screenHeight))
            {
                chosen = size;
            }
        }

        return chosen;
    }

    private static string LargestWithin(int screenHeight, int divisor)
    {
        int chosen = IngameSizes[0];
        foreach (int size in IngameSizes)
        {
            if (size * divisor <= screenHeight)
            {
                chosen = size;
            }
        }

        return $"FONT_INGAME{chosen}.bf4";
    }

}

/// <summary>One laid-out line: its text and its width in font pixels.</summary>
public readonly record struct BitmapTextLine(string Text, int Width);

/// <summary>
/// Lays text out in a <see cref="BitmapFont"/>. A glyph's width on the line is its advance.
/// The missing-character and Unicode lookup rules remain INFERRED. The selected native
/// plain-popup traversal through <c>0x0062CAE0</c> is now read; its scope and remaining
/// general-layout boundary are in <c>docs/research/world-hover-text.md</c>, Q608/Q935.
/// </summary>
public static class BitmapTextLayout
{
    public static int Measure(BitmapFont font, string text)
    {
        int width = 0;
        foreach (char c in text)
        {
            width += font.Find(c)?.Advance ?? 0;
        }

        return width;
    }

    /// <summary>
    /// Word-wraps <paramref name="text"/> to <paramref name="maxWidth"/>, breaking at
    /// spaces and inside a word only when the word alone is too wide. Spaces inside a line
    /// are kept, as DK2 keeps the double space after a full stop (the 1600 x 1200 capture).
    /// This general wrapping policy remains INFERRED; the selected plain-popup read through
    /// <c>0x0062CAE0</c> does not close Q608's oversized-line and general-layout boundary.
    /// </summary>
    public static IReadOnlyList<BitmapTextLine> Wrap(BitmapFont font, string text, int maxWidth)
    {
        var lines = new List<BitmapTextLine>();
        foreach (string paragraph in text.Replace("\r", "").Split('\n'))
        {
            string line = "";
            bool started = false;
            int first = lines.Count;
            foreach (string word in paragraph.Split(' '))
            {
                if (!started && word.Length == 0)
                {
                    continue;
                }

                string candidate = started ? line + " " + word : word;
                if (Measure(font, candidate) <= maxWidth)
                {
                    line = candidate;
                    started = true;
                    continue;
                }
                if (started)
                {
                    string done = line.TrimEnd(' ');
                    lines.Add(new BitmapTextLine(done, Measure(font, done)));
                }
                started = word.Length > 0;
                line = word;
                while (line.Length > 1 && Measure(font, line) > maxWidth)
                {
                    int fit = 1;
                    while (fit < line.Length && Measure(font, line[..(fit + 1)]) <= maxWidth)
                    {
                        fit++;
                    }

                    lines.Add(new BitmapTextLine(line[..fit], Measure(font, line[..fit])));
                    line = line[fit..];
                }
            }
            // A paragraph that ended in an overflowing space has nothing left; an empty
            // paragraph still makes its blank line.
            if (!started && lines.Count > first)
            {
                continue;
            }

            line = line.TrimEnd(' ');
            lines.Add(new BitmapTextLine(line, Measure(font, line)));
        }
        return lines;
    }
}

/// <summary>One glyph placed on screen: the font's glyph, whose pixels are the source, and its rectangle in the box's
/// pixels. A renderer finds the glyph's cell in its own atlas by <see cref="BitmapGlyph.Character"/> and blits it,
/// unfiltered, into <see cref="Rect"/>.</summary>
public readonly record struct PlacedBitmapGlyph(BitmapGlyph Glyph, HudRect Rect);

/// <summary>
/// Places laid-out lines in a box: the block centred vertically and, when centred, each line centred horizontally;
/// the subtitle's flags 0x44 (horizontal and vertical mode 2 of 0x0062CA70/0x0062CA00; that 2 is centre is INFERRED).
/// A glyph sits at the pen plus its offset, scaled, its corner rounded to a whole pixel, and the pen then moves on by
/// its advance. A character the font lacks is skipped and takes no space; a glyph with no width takes its advance but
/// is not placed. <paramref name="scale"/> magnifies the font's pixels.
/// </summary>
public static class BitmapTextPlacement
{
    /// <summary>The wrap width, in font pixels, for a box drawn at a scale.</summary>
    public static int WrapWidth(float boxWidth, float scale)
    {
        return (int)MathF.Floor(boxWidth / scale);
    }

    /// <summary>The placed glyphs, enumerated without allocating.</summary>
    public static PlacedBitmapGlyphs Place(BitmapFont font, HudRect box, IReadOnlyList<BitmapTextLine> lines, float scale,
        bool centred = true)
    {
        return new PlacedBitmapGlyphs(font, box, lines, scale, centred);
    }
}

/// <summary>The glyphs <see cref="BitmapTextPlacement.Place"/> places, as a struct enumerable.</summary>
public readonly struct PlacedBitmapGlyphs
{
    private readonly BitmapFont _font;
    private readonly HudRect _box;
    private readonly IReadOnlyList<BitmapTextLine> _lines;
    private readonly float _scale;
    private readonly bool _centred;

    public PlacedBitmapGlyphs(BitmapFont font, HudRect box, IReadOnlyList<BitmapTextLine> lines, float scale,
        bool centred)
    {
        _font = font;
        _box = box;
        _lines = lines;
        _scale = scale;
        _centred = centred;
    }

    public Enumerator GetEnumerator()
    {
        return new Enumerator(_font, _box, _lines, _scale, _centred);
    }

    public struct Enumerator
    {
        private readonly BitmapFont _font;
        private readonly HudRect _box;
        private readonly IReadOnlyList<BitmapTextLine> _lines;
        private readonly float _scale, _lineHeight, _top;
        private readonly bool _centred;
        private int _line, _char;
        private string _text;
        private float _pen, _y;

        internal Enumerator(BitmapFont font, HudRect box, IReadOnlyList<BitmapTextLine> lines, float scale, bool centred)
        {
            _font = font;
            _box = box;
            _lines = lines;
            _scale = scale;
            _centred = centred;
            _lineHeight = font.LineHeight * scale;
            _top = box.Y + (box.Height - lines.Count * _lineHeight) / 2f;
            _line = -1;
            _char = 0;
            _text = "";
            _pen = _y = 0;
            Current = default;
        }

        public PlacedBitmapGlyph Current { get; private set; }

        public bool MoveNext()
        {
            while (true)
            {
                if (_char >= _text.Length)
                {
                    if (++_line >= _lines.Count)
                    {
                        return false;
                    }

                    BitmapTextLine line = _lines[_line];
                    _text = line.Text;
                    _char = 0;
                    _pen = _centred ? _box.X + (_box.Width - line.Width * _scale) / 2f : _box.X;
                    _y = _top + _line * _lineHeight;
                    continue;
                }
                BitmapGlyph? glyph = _font.Find(_text[_char++]);
                if (glyph == null)
                {
                    continue;
                }

                float pen = _pen;
                _pen += glyph.Advance * _scale;
                if (glyph.Width <= 0)
                {
                    continue;
                }

                Current = new PlacedBitmapGlyph(glyph, new HudRect(
                    MathF.Round(pen + glyph.OffsetX * _scale), MathF.Round(_y + glyph.OffsetY * _scale),
                    glyph.Width * _scale, glyph.Height * _scale));
                return true;
            }
        }
    }
}

/// <summary>A wrapped and centred text kept between frames. The
/// text is wrapped again only when the font, the text or the wrap width changes, so a subtitle that stays allocates
/// nothing. <see cref="Update"/> says when the glyphs may have changed, for an adapter that keeps its draw until then.</summary>
public sealed class BitmapTextBlock
{
    private IReadOnlyList<BitmapTextLine> _lines = [];
    private int _wrapWidth = -1;

    /// <summary>The font of the text shown, or null when nothing is shown.</summary>
    public BitmapFont? Font { get; private set; }

    public string? Text { get; private set; }
    public HudRect Box { get; private set; }
    public float Scale { get; private set; }

    /// <summary>The lines shown, wrapped to the box at the scale (<see cref="BitmapTextPlacement.WrapWidth"/>).</summary>
    public IReadOnlyList<BitmapTextLine> Lines
    {
        get
        {
            return _lines;
        }
    }

    /// <summary>Shows <paramref name="text"/> in <paramref name="font"/>, centred in <paramref name="box"/> at
    /// <paramref name="scale"/>; a null font or text shows nothing.</summary>
    /// <returns>Whether the glyphs may differ from the last call's.</returns>
    public bool Update(BitmapFont? font, string? text, HudRect box, float scale)
    {
        if (font == null || text == null)
        {
            if (Font == null)
            {
                return false;
            }

            Font = null;
            Text = null;
            _lines = [];
            _wrapWidth = -1;
            return true;
        }
        int wrapWidth = BitmapTextPlacement.WrapWidth(box.Width, scale);
        bool rewrap = !ReferenceEquals(font, Font) || wrapWidth != _wrapWidth || !string.Equals(text, Text, StringComparison.Ordinal);
        if (!rewrap && box == Box && scale == Scale)
        {
            return false;
        }

        if (rewrap)
        {
            _lines = BitmapTextLayout.Wrap(font, text, wrapWidth);
        }

        Font = font;
        Text = text;
        Box = box;
        Scale = scale;
        _wrapWidth = wrapWidth;
        return true;
    }

    /// <summary>The glyphs <see cref="BitmapTextPlacement.Place"/> places for the text shown, while <see cref="Font"/> is set.</summary>
    public PlacedBitmapGlyphs Glyphs
    {
        get
        {
            return BitmapTextPlacement.Place(
        Font ?? throw new InvalidOperationException("No text is shown."), Box, _lines, Scale);
        }
    }
}

/// <summary>
/// Where the remake shows speech subtitles, the win screen's text, the level end's prompt and the cutscene title card, in
/// screen pixels.
/// Our layout, not DK2's: that DK2 shows no win-screen text is carried over uncited from the runner, and its title
/// card's size is unread. The bitmap face is
/// <see cref="InterfaceFonts.LegibleFileName"/> at the screen height; the TrueType face (the owner's first choice,
/// 2026-10-17) is drawn in <see cref="TrueTypeLabel"/> at <see cref="TrueTypePixelSize"/>.
/// </summary>
public static class SubtitleLayout
{
    /// <summary>The title card's text over the subtitle size.</summary>
    public const float TitleScale = 2f;

    /// <summary>The speech subtitle: the bottom eighth of the screen.</summary>
    public static HudRect SpeechBox(int screenWidth, int screenHeight)
    {
        float height = screenHeight / 8f;
        return new HudRect(0f, screenHeight - height, screenWidth, height);
    }

    /// <summary>The win screen's text with speech off: an eighth of the screen high, from 70% down.</summary>
    public static HudRect WinScreenBox(int screenWidth, int screenHeight)
    {
        return new HudRect(0f, screenHeight * 0.70f, screenWidth, screenHeight / 8f);
    }

    /// <summary>The level end's prompt (<see cref="CampaignResultFlow.Prompt"/>): a 60-pixel band, its top 90 pixels above
    /// the screen's bottom, across its whole width, drawn at <see cref="ResultPromptScale"/>.</summary>
    public static HudRect ResultPromptBox(int screenWidth, int screenHeight)
    {
        return new HudRect(0f, screenHeight - 90f, screenWidth, 60f);
    }

    /// <summary>The prompt's text scale: the subtitle's, as DK2 draws its result line in the subtitle font. Twice that was too
    /// big for the owner once the line carried DK2's longer Text.str 2901 (Q907).</summary>
    public const float ResultPromptScale = 1f;

    /// <summary>The cutscene title card: the whole screen, at <see cref="TitleScale"/>.</summary>
    public static HudRect TitleBox(int screenWidth, int screenHeight)
    {
        return new HudRect(0, 0, screenWidth, screenHeight);
    }

    /// <summary>The TrueType label: the box's band, inset by 5% of the screen width each side, wrapped and centred.</summary>
    public static HudRect TrueTypeLabel(HudRect box, int screenWidth)
    {
        return new HudRect(screenWidth * 0.05f, box.Y, screenWidth * 0.9f, box.Height);
    }

    /// <summary>The TrueType size in pixels: a thirtieth of the screen height times the scale (halves to even), at
    /// least 12.</summary>
    public static int TrueTypePixelSize(int screenHeight, float scale)
    {
        return Math.Max(12, (int)MathF.Round(screenHeight / 30f * scale));
    }
}
