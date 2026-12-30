// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using DK2.Data.Model;
using DK2.Data.Settings;

namespace DK2.Presentation.Tests;

/// <summary>The engine-free in-game settings pages (ADR-0805).</summary>
public sealed class GameOptionsHudTests
{
    private static readonly HudScreen FullHd = new HudScreen(1920, 1080);

    /// <summary>One 2x2 glyph 'A' at full coverage, 3 wide with its spacing, in a 10-pixel line.</summary>
    private static readonly BitmapFont Font = new BitmapFont(10, [new BitmapGlyph('A', 2, 2, 0, 0, 3, [15, 15, 15, 15])]);

    private static (GameOptionsHud Hud, OptionsPagesController Settings) Open(BitmapFont? font = null)
    {
        var controls = new ClassicHudControls(); controls.Apply(ClassicHudAction.ToggleOptions);
        var settings = new OptionsPagesController(new GameSettings());
        var hud = new GameOptionsHud(new InGameOptionsController(controls, settings), id => "AA", _ => font ?? Font, scan => "K" + scan.Value);
        hud.Show(true);
        return (hud, settings);
    }

    private static HudDraw[] Build(GameOptionsHud hud, (float, float) pointer = default)
    {
        var frame = new HudFrame();
        hud.Build(FullHd, pointer, frame, 0);
        return frame.Draws.ToArray();
    }

    private static HudRect Virtual(FrontEndRect r)
    {
        return new HudRect(r.X * 2.5f, r.Y * 2.5f, r.Width * 2.5f, r.Height * 2.5f);
    }

    private static InGameOptionsWidget Widget(InGameOptionsPage page, ushort setting)
    {
        return ClassicGameOptionsLayout.ForPage(page).Single(w => w.Setting.Value == setting);
    }

    private static HudDraw[] BuildAt(GameOptionsHud hud, HudScreen screen)
    {
        var frame = new HudFrame();
        hud.Build(screen, default, frame, 0);
        return frame.Draws.ToArray();
    }

    private static HudRect InPixels(HudDraw draw, HudScreen screen)
    {
        return new HudRect(draw.Rect.X * screen.Scale, draw.Rect.Y * screen.Scale,
            draw.Rect.Width * screen.Scale, draw.Rect.Height * screen.Scale);
    }

    /// <summary>A digit sprite from one of the two endpoint families, by its digit suffix.</summary>
    private static bool Digit(HudDraw draw)
    {
        string? path = draw.Image.Path;
        return path is not null && char.IsDigit(path[^1])
            && (path.StartsWith(KeeperResourceHud.LargeDigits) || path.StartsWith(KeeperResourceHud.SmallDigits));
    }

    /// <summary>A widget's physical screen rect from its 1024x768 bounds: left, top and right edges in pixels.</summary>
    private static (float left, float top, float right) AtPixels(FrontEndRect rect, HudScreen screen)
    {
        float scale = 2.5f * screen.Scale;
        return (rect.X * scale, rect.Y * scale, (rect.X + rect.Width) * scale);
    }

    /// <summary>The literal's digit sprites, white, <paramref name="advance"/> physical pixels apart from
    /// <paramref name="x"/> on <paramref name="y"/>, each <paramref name="size"/> square.</summary>
    private static void Digits(HudDraw[] draws, HudScreen screen, string literal, float x, float y, float size, float advance)
    {
        for (int i = 0; i < literal.Length; i++)
        {
            float px = x + i * advance;
            HudDraw draw = Assert.Single(draws, d =>
                Digit(d) && d.Image.Path![^1] == literal[i]
                && Math.Abs(InPixels(d, screen).X - px) < 0.001f && Math.Abs(InPixels(d, screen).Y - y) < 0.001f);
            Assert.Equal(HudColor.White, draw.Tint);
            Assert.Equal(size, InPixels(draw, screen).Width, 3);
            Assert.Equal(size, InPixels(draw, screen).Height, 3);
        }
    }

    [Fact]
    public void TheRootPageTintsItsTitleItsLinksAndTheUnavailableCamerasAndAPressNavigates()
    {
        (GameOptionsHud hud, _) = Open();
        HudDraw[] draws = Build(hud);
        Assert.Equal(7, draws.Length);
        Assert.Equal(HudColor.White, draws[0].Tint);
        Assert.Equal(new HudRect(20, 180, 5 / FullHd.Scale, 10 / FullHd.Scale), draws[0].Rect);
        Assert.Equal(HudColor.Grey(200), draws[1].Tint);   // Graphics
        Assert.Equal(HudColor.Grey(89), draws[4].Tint);    // User cameras: no page yet
        Assert.False(hud.Hits(draws[4].Rect.X + 1, draws[4].Rect.Y + 1));

        Assert.Equal(HudColor.White, Build(hud, (draws[1].Rect.X + 1, draws[1].Rect.Y + 1))[1].Tint);
        Assert.True(hud.PointerDown(draws[1].Rect.X + 1, draws[1].Rect.Y + 1, 0));
        Assert.Equal(InGameOptionsPage.Graphics, hud.Model.Page);
    }

    [Fact]
    public void ASliderStepsAtItsArrowsAndItsBarAndItsThumbFollowsThePointer()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        settings.SetWidget(126, 30);
        Build(hud);
        HudRect box = Virtual(Widget(InGameOptionsPage.Graphics, 126).Bounds);
        float middle = box.Y + 32;
        void Click(float x, int value)
        {
            Assert.True(hud.PointerDown(x, middle, 0));
            hud.PointerUp();
            Assert.Equal(value, settings.Value(126));
            Build(hud);
        }

        Click(box.X + 1, 29);
        Click(box.X + box.Width - 1, 30);
        Click(box.X + 65, 29);
        Click(box.X + box.Width - 65, 30);
        Assert.False(hud.PointerDown(box.X - 2, middle, 0));

        float thumb = box.X + 64 + 15 * (812 - 64) / 45;
        Assert.True(hud.PointerDown(thumb + 32, middle, 0));
        hud.PointerMove(box.X + 875, middle);
        Assert.Equal(60, settings.Value(126));
        hud.PointerMove(box.X + 200, middle + 200);   // off the bar: held, but it does not follow
        Assert.Equal(60, settings.Value(126));
        Assert.True(hud.Hits(0, 0));
        hud.PointerUp();
        Assert.False(hud.Hits(0, 0));
    }

    [Fact]
    public void AHeldSliderArrowRepeatsAsTimePasses()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        settings.SetWidget(126, 30);
        Build(hud);
        HudRect box = hud.SliderRect(126)!.Value;
        Assert.True(hud.PointerDown(box.X + 1, box.Y + 1, 0));
        foreach (double now in new[] { 1, 1.02, 1.06, 1.08, 1.12 })
        {
            hud.Build(FullHd, (0, 0), new HudFrame(), now);
        }

        Assert.Equal(27, settings.Value(126));
        hud.PointerUp();
        hud.Build(FullHd, (0, 0), new HudFrame(), 2);
        Assert.Equal(27, settings.Value(126));
    }

    /// <summary>The window changing size under a held thumb ends the hold with its release sound and stops the test sound.</summary>
    [Fact]
    public void AnotherWindowSizeUnderAHeldThumbLetsItGo()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        hud.Model.Navigate(InGameOptionsPage.Sound);
        settings.SetWidget(144, 0);
        Build(hud);
        HudRect box = hud.SliderRect(144)!.Value;
        Assert.True(hud.PointerDown(box.X + 70, box.Y + 1, 0));
        Assert.DoesNotContain(settings.Sounds.Pending, s => s.Stop);
        BuildAt(hud, new HudScreen(640, 480));
        Assert.False(hud.Holding);
        Assert.Contains(settings.Sounds.Pending, s => s.Stop && s.Voice == OptionsPagesController.SliderVoice);
    }

    /// <summary><c>0x00414850</c>: the squares inside the widget's ends, the track between them and the thumb's picture 4 in and 16 down, 28 high.</summary>
    [Fact]
    public void ASlidersPiecesLieInsideItsWidget()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        settings.SetWidget(126, 60);
        HudRect box = Virtual(Widget(InGameOptionsPage.Graphics, 126).Bounds);
        HudDraw[] draws = Build(hud);
        HudRect At(string art, float y)
        {
            return Assert.Single(draws, d => d.Image.Path == "GUI\\Scroll Bars\\" + art && d.Rect.Y == y).Rect;
        }

        Assert.Equal(new HudRect(box.X, box.Y, 64, 64), At("h-left_arrow", box.Y));
        Assert.Equal(new HudRect(box.X + 64, box.Y, box.Width - 128, 64), At("h-scroll_bar_bg", box.Y));
        Assert.Equal(new HudRect(box.X + box.Width - 64, box.Y, 64, 64), At("h-right_arrow", box.Y));
        Assert.Equal(new HudRect(box.X + box.Width - 124, box.Y + 16, 56, 28), At("h-scroll_bar", box.Y + 16));
    }

    [Fact]
    public void AValueTogglesItsOnOrOffTextAndSoundQualityCyclesThroughThree()
    {
        var controls = new ClassicHudControls(); controls.Apply(ClassicHudAction.ToggleOptions);
        var settings = new OptionsPagesController(new GameSettings());
        // Each text a different length, so the label's text tells which is shown.
        var hud = new GameOptionsHud(new InGameOptionsController(controls, settings), id => new string('A', (int)(id % 7) + 1), _ => Font, _ => "");
        hud.Show(true);
        hud.Model.Navigate(InGameOptionsPage.Sound);
        HudRect toggle = Virtual(Widget(InGameOptionsPage.Sound, 678).Bounds);
        Assert.True(settings.Supports(678));
        HudDraw before = Assert.Single(Build(hud), d => d.Rect.X == toggle.X && d.Rect.Y == toggle.Y);
        Assert.Equal(HudColor.Grey(200), before.Tint);
        int old = settings.Value(678);
        Assert.True(hud.PointerDown(toggle.X + 1, toggle.Y + 1, 0));
        Assert.Equal(old == 0 ? 1 : 0, settings.Value(678));
        HudDraw after = Assert.Single(Build(hud), d => d.Rect.X == toggle.X && d.Rect.Y == toggle.Y);
        Assert.NotEqual(before.Image.Text!.Text, after.Image.Text!.Text);

        HudRect quality = Virtual(Widget(InGameOptionsPage.Sound, 133).Bounds);
        var seen = new List<int>();
        for (int i = 0; i < 3; i++)
        {
            Build(hud);
            int value = settings.Value(133);
            Assert.True(hud.PointerDown(quality.X + 1, quality.Y + 1, 0));
            Assert.Equal(value % 3 + 1, settings.Value(133));
            seen.Add(settings.Value(133));
        }
        Assert.Equal([1, 2, 3], seen.Order());
    }

    [Fact]
    public void OnlyALeftPressHoldsASliderAndWhileHeldNoLabelLights()
    {
        (GameOptionsHud hud, _) = Open();
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        Build(hud);
        HudRect track = hud.SliderRect(126)!.Value;
        Assert.False(hud.PointerDown(track.X + 1, track.Y + 1, 1));
        Assert.False(hud.Holding);
        Assert.True(hud.PointerDown(track.X + track.Width / 2, track.Y + 1, 0));
        Assert.True(hud.Holding);
        HudRect back = hud.WidgetRect(12)!.Value;
        Assert.DoesNotContain(Build(hud, (back.X + 1, back.Y + 1)), d => d.Rect == back && d.Tint == HudColor.White);
        hud.PointerUp();
        Assert.False(hud.Holding);
        Assert.Contains(Build(hud, (back.X + 1, back.Y + 1)), d => d.Rect == back && d.Tint == HudColor.White);
    }

    [Fact]
    public void TheKeyListClipsItsRowsScrollsWhileAnArrowIsHeldAndARowPressCapturesAKey()
    {
        // 60-pixel lines: more keys than the list shows.
        (GameOptionsHud hud, OptionsPagesController settings) = Open(new BitmapFont(60, Font.Glyphs));
        hud.Model.Navigate(InGameOptionsPage.Controls);
        hud.Model.Navigate(InGameOptionsPage.Keyboard);
        FrontEndRect bounds = ClassicGameOptionsLayout.ForPage(InGameOptionsPage.Keyboard).Single(w => w.Kind == InGameOptionsWidgetKind.KeyboardList).Bounds;
        HudRect list = Virtual(bounds);
        HudDraw[] draws = Build(hud);
        Assert.All(draws.Where(d => d.Clip != null), d =>
            Assert.True(d.Clip!.Value.Y >= list.Y && d.Clip.Value.Y + d.Clip.Value.Height <= list.Y + list.Height + .01f));
        float firstRow = draws.First(d => d.Clip != null).Rect.Y;
        Assert.Equal(list.Y, firstRow);

        HudRect down = Virtual(new FrontEndRect(bounds.X + bounds.Width, bounds.Y + bounds.Height - 25.6f, 25.6f, 25.6f));
        Assert.True(hud.PointerDown(down.X + 1, down.Y + 1, 0));
        Build(hud); Build(hud);
        hud.PointerUp();
        Assert.True(draws.First(d => d.Clip != null).Rect.Y > Build(hud).First(d => d.Clip != null).Rect.Y);

        int captured = 0;
        hud.KeyCaptureStarted += () => captured++;
        HudDraw row = Build(hud).First(d => d.Clip != null && d.Rect.Y >= list.Y && d.Tint == HudColor.Grey(200));
        Assert.True(hud.PointerDown(list.X + 1, row.Rect.Y + 1, 0));
        Assert.Equal(1, captured);
        Assert.NotNull(settings.CapturingAction);
    }

    [Fact]
    public void HiddenItDrawsNothingAndTakesNoPress()
    {
        (GameOptionsHud hud, _) = Open();
        HudRect title = Build(hud)[1].Rect;
        hud.Show(false);
        Assert.Empty(Build(hud));
        Assert.False(hud.Hits(title.X + 1, title.Y + 1));
        Assert.False(hud.PointerDown(title.X + 1, title.Y + 1, 0));
    }

    private static GameBindingInput Pressed(KeyModifiers modifiers, params int[] scans)
    {
        return new GameBindingInput(new GameSettings(), modifiers, _ => false, s => scans.Contains(s.Value));
    }

    [Fact]
    public void ACapturingRowTakesThePressedKeyItAcceptsWithTheHeldModifiers()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        Assert.False(hud.CaptureKey(Pressed(KeyModifiers.None, 0x30)));   // nothing is capturing
        hud.Model.Navigate(InGameOptionsPage.Controls);
        hud.Model.Navigate(InGameOptionsPage.Keyboard);
        Assert.True(settings.BeginKeyCapture(GameAction.Heart));
        Assert.False(hud.CaptureKey(Pressed(KeyModifiers.None)));         // no key went down
        Assert.False(hud.CaptureKey(Pressed(KeyModifiers.Shift, 0x2A)));  // a lone modifier waits for its key
        Assert.Equal(GameAction.Heart, settings.CapturingAction);
        Assert.True(hud.CaptureKey(Pressed(KeyModifiers.Shift, 0x2A, 0x30)));
        Assert.Null(settings.CapturingAction);
        Assert.Equal(new GameKeyBinding(GameAction.Heart, 0x30, KeyModifiers.Shift), settings.Pending.Binding(GameAction.Heart));
    }

    /// <summary>Two keys down in one frame: the adapters try them in scan-code order. A (scan 0x1E) comes before Space
    /// (0x39), where Unity's KeyCode order (Space 32, A 97) is the other way round. DK2's own order is not known: its key
    /// capture (0x0042B770) is unread, and plausibly takes the keys in event order.</summary>
    [Fact]
    public void TwoKeysDownInOneFrameAreTriedInScanOrderAsDk2sOrderIsNotKnown()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        hud.Model.Navigate(InGameOptionsPage.Controls);
        hud.Model.Navigate(InGameOptionsPage.Keyboard);
        Assert.True(settings.BeginKeyCapture(GameAction.Heart));
        Assert.True(hud.CaptureKey(Pressed(KeyModifiers.None, 0x39, 0x1E)));
        Assert.Equal(new GameKeyBinding(GameAction.Heart, 0x1E), settings.Pending.Binding(GameAction.Heart));
    }

    [Fact]
    public void PagesNeverShownCaptureNoKey()
    {
        var controls = new ClassicHudControls(); controls.Apply(ClassicHudAction.ToggleOptions);
        var settings = new OptionsPagesController(new GameSettings());
        var model = new InGameOptionsController(controls, settings);
        var hud = new GameOptionsHud(model, id => "AA", _ => Font, scan => "K" + scan.Value);
        model.Open();   // the pages' model, without Show(true)
        Assert.True(model.Navigate(InGameOptionsPage.Controls));
        Assert.True(settings.BeginKeyCapture(GameAction.Heart));
        Assert.False(hud.CaptureKey(Pressed(KeyModifiers.None, 0x30)));
        Assert.Equal(GameAction.Heart, settings.CapturingAction);
    }

    [Fact]
    public void EverySliderShowsItsAuthoredEndpointNumbersInWhiteAt480()
    {
        var screen = new HudScreen(640, 480);
        (GameOptionsHud hud, _) = Open();
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        CheckSlider(hud, screen, InGameOptionsPage.Graphics, 126, "1", "6");
        CheckSlider(hud, screen, InGameOptionsPage.Graphics, 128, "0", "3");

        (hud, _) = Open();
        hud.Model.Navigate(InGameOptionsPage.Sound);
        CheckSlider(hud, screen, InGameOptionsPage.Sound, 141, "0", "100");
        CheckSlider(hud, screen, InGameOptionsPage.Sound, 143, "0", "100");
        CheckSlider(hud, screen, InGameOptionsPage.Sound, 144, "0", "100");
        CheckSlider(hud, screen, InGameOptionsPage.Sound, 139, "0", "100");

        (hud, _) = Open();
        hud.Model.Navigate(InGameOptionsPage.Controls);
        CheckSlider(hud, screen, InGameOptionsPage.Controls, 154, "25", "400");
        CheckSlider(hud, screen, InGameOptionsPage.Controls, 158, "25", "400");
        CheckSlider(hud, screen, InGameOptionsPage.Controls, 156, "50", "200");
    }

    /// <summary>A slider's white endpoint numbers, from the literal pair and the static widget bounds at 480:
    /// the 12-pixel glyph and 10-pixel advance are the 480-tall floors of the 48/40 reference geometry.</summary>
    private static void CheckSlider(GameOptionsHud hud, HudScreen screen, InGameOptionsPage page, ushort setting, string minimum, string maximum)
    {
        (float left, float top, float right) = AtPixels(Widget(page, setting).Bounds, screen);
        HudDraw[] draws = BuildAt(hud, screen);
        Digits(draws, screen, minimum, x: left - 33 + (3 - minimum.Length) * 10, y: top, size: 12, advance: 10);
        Digits(draws, screen, maximum, x: right + 3, y: top, size: 12, advance: 10);
    }

    [Fact]
    public void TheGammaSliderShowsItsEndpointsAtTheAuthoredPhysicalPixelsAt480And1080()
    {
        (GameOptionsHud hud, _) = Open();
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        var at480 = new HudScreen(640, 480);
        Digits(BuildAt(hud, at480), at480, "1", x: 352, y: 105, size: 12, advance: 10);
        Digits(BuildAt(hud, at480), at480, "6", x: 603, y: 105, size: 12, advance: 10);
        var at1080 = new HudScreen(1920, 1080);
        Digits(BuildAt(hud, at1080), at1080, "1", x: 832.25f, y: 236.25f, size: 27, advance: 22);
        Digits(BuildAt(hud, at1080), at1080, "6", x: 1353, y: 236.25f, size: 27, advance: 22);
    }

    [Fact]
    public void TheGameSpeedSliderShowsItsEndpointsAtTheAuthoredPhysicalPixelsAt480And1080()
    {
        (GameOptionsHud hud, _) = Open();
        hud.Model.Navigate(InGameOptionsPage.Controls);
        var at480 = new HudScreen(640, 480);
        Digits(BuildAt(hud, at480), at480, "25", x: 37, y: 105, size: 12, advance: 10);
        Digits(BuildAt(hud, at480), at480, "400", x: 288, y: 105, size: 12, advance: 10);
        var at1080 = new HudScreen(1920, 1080);
        Digits(BuildAt(hud, at1080), at1080, "25", x: 124, y: 236.25f, size: 27, advance: 22);
        Digits(BuildAt(hud, at1080), at1080, "400", x: 644.25f, y: 236.25f, size: 27, advance: 22);
    }

    [Fact]
    public void Below640WideTheEndpointDigitsSwitchToTheSmallFamilyOnTheNextBuild()
    {
        (GameOptionsHud hud, _) = Open();
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        // The same hud at the same 480 height: only the width crosses the family boundary.
        HudDraw[] wide = [.. BuildAt(hud, new HudScreen(640, 480)).Where(Digit)];
        Assert.NotEmpty(wide);
        Assert.All(wide, d => Assert.StartsWith(KeeperResourceHud.LargeDigits, d.Image.Path));
        HudDraw[] narrow = [.. BuildAt(hud, new HudScreen(639, 480)).Where(Digit)];
        Assert.NotEmpty(narrow);
        Assert.All(narrow, d => Assert.StartsWith(KeeperResourceHud.SmallDigits, d.Image.Path));
    }

    [Fact]
    public void ThePreloadCoversBothDigitFamiliesAndEveryBarImage()
    {
        List<string> paths = [.. GameOptionsHud.Images().Select(image => image.Path!)];
        foreach (string family in new[] { KeeperResourceHud.LargeDigits, KeeperResourceHud.SmallDigits })
        {
            for (int digit = 0; digit <= 9; digit++)
            {
                Assert.Contains(family + digit.ToString(CultureInfo.InvariantCulture), paths);
            }
        }

        Assert.Contains("GUI\\Scroll Bars\\h-scroll_bar_bg", paths);
        Assert.Contains("GUI\\Scroll Bars\\h-left_arrow", paths);
        Assert.Contains("GUI\\Scroll Bars\\h-right_arrow", paths);
        Assert.Contains("GUI\\Scroll Bars\\h-scroll_bar", paths);
        Assert.Contains("GUI\\Scroll Bars\\v-up_arrow", paths);
        Assert.Contains("GUI\\Scroll Bars\\v-down_arrow", paths);
        Assert.Contains("GUI\\Scroll Bars\\v-scroll_bar_bg", paths);
        Assert.Contains("GUI\\Scroll Bars\\v-scroll_bar", paths);
    }

    [Fact]
    public void AnUnsupportedSliderShowsWhiteEndpointNumbersBesideItsDimArt()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        Assert.False(settings.Supports(128));
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        var screen = new HudScreen(640, 480);
        (float left, float top, float right) = AtPixels(Widget(InGameOptionsPage.Graphics, 128).Bounds, screen);
        HudDraw[] draws = BuildAt(hud, screen);
        HudDraw[] art = [.. draws.Where(d => d.Image.Path is not null && d.Image.Path!.StartsWith("GUI\\Scroll Bars\\h-")
            && InPixels(d, screen).Y > top - 0.5f && InPixels(d, screen).Y < top + 5)];
        Assert.Equal(4, art.Length);
        Assert.All(art, d => Assert.Equal(new HudColor(255, 255, 255, 89), d.Tint));
        // Only this slider's thumb has a computed length: a quarter of the bar (0x0052A1F0).
        Assert.Equal(195, Assert.Single(art, d => d.Image.Path!.EndsWith("h-scroll_bar")).Rect.Width);
        Digits(draws, screen, "0", x: left - 33 + 2 * 10, y: top, size: 12, advance: 10);
        Digits(draws, screen, "3", x: right + 3, y: top, size: 12, advance: 10);
    }
}
