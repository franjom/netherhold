// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art.Textures;
using DK2.Core;
using DK2.Data.Model;
using DK2.Data.Settings;
using DK2.Data.Text;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The engine-free front-end menu (ADR-0805): labels as BF4 glyph boxes, hover and press, the label raster and
/// glow, the lists' scroll bars and the frame-delayed content.</summary>
public sealed class FrontEndMenuHudTests
{
    [Fact]
    public void MpdSelectionShowsTheShippedTitlesIncludingItsLockedChoices()
    {
        Assert.Equal(new FrontEndFont(FrontEndFontFamily.InGame, 18), FrontEndLabelStyles.FontFor(FrontEndDrawKind.PetDungeonLevel));
        FrontEndSession session = Session();
        var profiles = new CampaignProfileStore(null, () => new DateTime(2026, 11, 30));
        profiles.Adopt(new CampaignProfile());
        using FrontEndMenuHud hud = Menu(session);
        hud.Model.SetPetDungeon(new FrontEndPetDungeonController(session, profiles,
            id => new CampaignBriefing(CampaignSlot.None, "Dungeon " + id.Value, "", "", [])));
        Assert.True(session.TryShowPage(FrontEndPage.PetDungeon));
        hud.Sync();
        for (ushort id = 539; id <= 544; id++)
        {
            HudLabel label = Assert.IsType<HudLabel>(hud.LabelOf(new FrontEndWidgetId(id)));
            Assert.Equal(FrontEndLabelGeometry.Measure(Font, "Dungeon " + (id - 538)).Glyphs.Count, label.Geometry.Glyphs.Count);
        }
        Assert.NotNull(hud.LabelOf(new FrontEndWidgetId(561)));
        Assert.True(hud.Model.IsEnabled(hud.Model.Widgets.Single(w => w.Id.Value == 539)));
        Assert.False(hud.Model.IsEnabled(hud.Model.Widgets.Single(w => w.Id.Value == 540)));
        Assert.False(hud.Model.IsEnabled(hud.Model.Widgets.Single(w => w.Id.Value == 561)));
        HudDraw[] draws = Draws(hud);
        Assert.Equal(new HudColor(191, 191, 191, 255), LabelDraw(draws, hud, 539).Tint);
        Assert.Equal(new HudColor(191, 191, 191, 255), LabelDraw(draws, hud, 540).Tint);
        Assert.Equal(new HudColor(191, 191, 191, 90), LabelDraw(draws, hud, 561).Tint);
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(539))), 0, 0);
        Assert.Equal(new HudColor(255, 255, 255, 255), LabelDraw(Draws(hud), hud, 539).Tint);
    }

    /// <summary>The main menu's My Pet Dungeon is station command 11 (<c>0x00538376</c>), and its page's back icon is command
    /// 0x5D, which flies path 263 to the main menu (<c>0x00531B9F</c>, <c>0x005387D1</c>).</summary>
    [Fact]
    public void PressingTheMainMenusMyPetDungeonOpensItsPageAndItsBackReturnsToTheMainMenu()
    {
        FrontEndSession session = Session();
        using FrontEndMenuHud hud = PetDungeonMenu(session);
        hud.Sync();

        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(10)), true), 0, 0);
        Assert.Equal(FrontEndPath.EntryToPetDungeon, session.Path);
        session.Update(TimeSpan.FromSeconds(3));
        Assert.Equal(FrontEndPage.PetDungeon, hud.Model.Page);

        hud.Sync();
        hud.Advance(new FrontEndPointer(-1, -1, false), 0, 0);
        hud.Advance(Centre(hud.HitBounds(hud.Model.Widgets.Single(w => w.Id.Value == PetDungeonWidgets.Back)), true), 0, 0);
        Assert.Equal(FrontEndPath.PetDungeonToEntry, session.Path);
        // Session time is absolute: path 263, then the static path 274, then page 1.
        for (int second = 6; second <= 15; second += 3) { session.Update(TimeSpan.FromSeconds(second)); }
        Assert.Equal(FrontEndPage.Main, hud.Model.Page);
    }

    /// <summary>Single Player's Skirmish is station command 10 (<c>0x0053827F</c>), the lobby, which is not built (Q2176): the
    /// label is dim, takes no press and does not light or sound.</summary>
    [Fact]
    public void PressingSkirmishDoesNothingWhileItsLobbyIsNotBuilt()
    {
        FrontEndSession session = Session();
        using FrontEndMenuHud hud = PetDungeonMenu(session);
        hud.Sync();
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(1)), true), 0, 0);
        hud.Sync();
        hud.Advance(new FrontEndPointer(-1, -1, false), 0, 0);
        FrontEndPath? path = session.Path;
        var sounds = new List<int>();
        hud.Model.SoundRequested += sound => sounds.Add(sound.Id);

        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(8)), true), 0, 0);

        Assert.Equal(FrontEndPage.SinglePlayer, hud.Model.Page);
        Assert.False(session.PathPlaying);
        Assert.Equal(path, session.Path);
        Assert.Empty(sounds);
        Assert.Equal(new HudColor(191, 191, 191, 90), LabelDraw(Draws(hud), hud, 8).Tint);
    }

    private static FrontEndMenuHud PetDungeonMenu(FrontEndSession session)
    {
        var profiles = new CampaignProfileStore(null, () => new DateTime(2026, 11, 30));
        profiles.Adopt(new CampaignProfile());
        FrontEndMenuHud hud = Menu(session);
        hud.Model.SetPetDungeon(new FrontEndPetDungeonController(session, profiles,
            id => new CampaignBriefing(CampaignSlot.None, "Dungeon " + id.Value, "", "", [])));
        return hud;
    }

    /// <summary>Every printable ASCII glyph as a 2x2 block of full coverage, 3 wide with its spacing, in a 10-pixel line.</summary>
    private static readonly BitmapFont Font = new BitmapFont(10, Enumerable.Range(33, 94)
        .Select(c => new BitmapGlyph((char)c, 2, 2, 0, 0, 3, [15, 15, 15, 15]))
        .Append(new BitmapGlyph(' ', 1, 1, 0, 0, 3, [0])).ToArray());

    private sealed class Sources : IFrontEndMenuSources
    {
        public readonly HashSet<string> Missing = new HashSet<string>();
        public readonly Dictionary<FrontEndFont, BitmapFont> FontOverrides = new Dictionary<FrontEndFont, BitmapFont>();
        public int ThumbArtHeight = 20;
        public string Text(uint id)
        {
            return "T" + id;
        }

        public BitmapFont Font(FrontEndFont font)
        {
            if (FontOverrides.TryGetValue(font, out BitmapFont? selected))
            {
                return selected;
            }

            return FrontEndMenuHudTests.Font;
        }

        public (int Width, int Height)? ImageSize(string name)
        {
            return Missing.Contains(name) ? null
                    : name switch { "Logo" => (96, 64), "0-V-Scroll_Bar" => (12, ThumbArtHeight), "0-H-Scroll_Bar" => (32, 14), "2-H-Scroll_Bar_BG" => (150, 16), "Tick_Toggle-0" or "Tick_Toggle-1" => (32, 32), _ => (14, 14) };
        }
    }

    /// <summary>On the Main page: the intro path is one frame, so it has already finished.</summary>
    private static FrontEndSession Session()
    {
        var session = new FrontEndSession(path => Enumerable.Range(0, path == FrontEndPath.Intro ? 1 : 30)
            .Select(i => new KcsFrame(i, 0, -3, new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000)).ToArray());
        session.Update(TimeSpan.Zero); session.Update(TimeSpan.Zero);
        return session;
    }

    private static FrontEndMenuHud Menu(FrontEndSession? session = null, Sources? sources = null,
        CampaignMapController? campaign = null, OptionsPagesController? options = null)
    {
        return new FrontEndMenuHud(session ?? Session(), sources ?? new Sources(), percent => percent, scan => "K" + scan.Value, campaign, options);
    }

    private static HudDraw[] Draws(FrontEndMenuHud hud)
    {
        var frame = new HudFrame();
        hud.Build(frame);
        return frame.Draws.ToArray();
    }

    private static HudRect Virtual(FrontEndRect r)
    {
        return new HudRect(r.X * 4, r.Y * 4, r.Width * 4, r.Height * 4);
    }

    private static FrontEndPointer Centre(FrontEndRect r, bool held = false)
    {
        return new FrontEndPointer(r.X + r.Width / 2, r.Y + r.Height / 2, held);
    }

    private static HudDraw LabelDraw(HudDraw[] draws, FrontEndMenuHud hud, ushort widget)
    {
        return draws.Single(d => d.Image.Label is not null && d.Image.Variant == HudImageVariant.None && ReferenceEquals(d.Image.Label, hud.LabelOf(new FrontEndWidgetId(widget))));
    }

    [Fact]
    public void AMainPageLaysItsLabelsOutAsBf4BoxesInDk2sColoursAndDimsTheOnesItCannotTake()
    {
        using FrontEndMenuHud hud = Menu();
        hud.Sync();
        Assert.Equal(FrontEndPage.Main, hud.ShownPage);
        HudDraw[] draws = Draws(hud);

        HudLabel single = hud.LabelOf(new FrontEndWidgetId(1))!;
        Assert.Same(Font, single.Font);
        Assert.Equal(FrontEndLabelGeometry.Measure(Font, "T71").Glyphs.Count, single.Geometry.Glyphs.Count);
        HudDraw label = LabelDraw(draws, hud, 1);
        Assert.Equal(Virtual(hud.LabelInkBounds(new FrontEndWidgetId(1))), label.Rect);   // the ink box, 4 virtual units per 640 x 480 unit
        Assert.Equal(new HudColor(191, 191, 191, 255), label.Tint);       // a label not under the pointer
        Assert.Null(label.Clip);

        FrontEndWidget disabled = hud.Model.Widgets.First(w => w.Draw == FrontEndDrawKind.Label && !hud.Model.IsEnabled(w) && hud.LabelOf(w.Id) is not null);
        Assert.Equal(new HudColor(191, 191, 191, 90), LabelDraw(draws, hud, disabled.Id.Value).Tint);
        Assert.DoesNotContain(draws, d => d.Image.Variant == HudImageVariant.Glow);
    }

    [Fact]
    public void AHoverLightsTheLabelAndStartsItsGlowWhichFadesInQuartersAfterThePointerLeaves()
    {
        using FrontEndMenuHud hud = Menu();
        hud.Sync();
        FrontEndRect ink = hud.LabelInkBounds(new FrontEndWidgetId(1));
        hud.Advance(Centre(ink), 0, 0);
        HudDraw[] draws = Draws(hud);
        Assert.Equal(new HudColor(255, 255, 255, 255), LabelDraw(draws, hud, 1).Tint);
        HudDraw glow = Assert.Single(draws, d => d.Image.Variant == HudImageVariant.Glow);
        Assert.Same(hud.LabelOf(new FrontEndWidgetId(1)), glow.Image.Label);
        Assert.Equal(4, glow.Image.Pieces);
        Assert.Equal(Virtual(ink.Inflate(HudLabel.GlowPadding)), glow.Rect);   // under the label, grown by the glow's padding
        Assert.True(Array.IndexOf(draws, glow) < Array.IndexOf(draws, LabelDraw(draws, hud, 1)));

        var away = new FrontEndPointer(-100, -100, false);
        hud.Advance(away, 0, 0);
        Assert.Equal(4, Assert.Single(Draws(hud), d => d.Image.Variant == HudImageVariant.Glow).Image.Pieces);
        for (int i = 0; i < 3; i++)
        {
            hud.Advance(away, 0, 0);
        }

        Assert.Equal(3, Assert.Single(Draws(hud), d => d.Image.Variant == HudImageVariant.Glow).Image.Pieces);
        for (int i = 0; i < 2; i++)
        {
            hud.Advance(away, 0, 0);
        }

        Assert.Equal(1, Assert.Single(Draws(hud), d => d.Image.Variant == HudImageVariant.Glow).Image.Pieces);
        hud.Advance(away, 0, 0);
        Assert.DoesNotContain(Draws(hud), d => d.Image.Variant == HudImageVariant.Glow);
        Assert.Equal(new HudColor(191, 191, 191, 255), LabelDraw(Draws(hud), hud, 1).Tint);
    }

    [Fact]
    public void APressNavigatesAndTheNewPagesLabelsAreLaidOutBeforeTheNextFrame()
    {
        using FrontEndMenuHud hud = Menu();
        hud.Sync();
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(1)), true), 0, 0);
        Assert.Equal(FrontEndPage.SinglePlayer, hud.Model.Page);
        Assert.Equal(FrontEndPage.Main, hud.ShownPage);   // not yet: the page's labels are laid out by the next Sync
        HudDraw[] draws = Draws(hud);                    // Build syncs
        Assert.Equal(FrontEndPage.SinglePlayer, hud.ShownPage);
        Assert.Contains(draws, d => d.Image.Label is not null);
        Assert.Null(hud.LabelOf(new FrontEndWidgetId(1)));                // Main's widget 1 is gone
    }

    [Fact]
    public void ADialogShowsOnlyItsTitleBodyAndButtonsAndTheButtonArtFollowsHoverAndPress()
    {
        using FrontEndMenuHud hud = Menu();
        hud.Sync();
        hud.Model.Activate(new FrontEndWidgetId(5));   // Quit
        HudDraw[] draws = Draws(hud);
        Assert.Equal(FrontEndPage.Dialog, hud.ShownPage);
        Assert.NotNull(hud.LabelOf(new FrontEndWidgetId(684))); Assert.NotNull(hud.LabelOf(new FrontEndWidgetId(686)));
        Assert.Equal(2, draws.Count(d => d.Image.Label is not null));
        FrontEndWidget accept = hud.Model.Widgets.Single(w => w.Id.Value == 667);
        FrontEndRect box = accept.ReferenceRect(FrontEndPages.Get(FrontEndPage.Dialog).DrawRect);
        Assert.Equal(new HudDraw(HudDrawKind.Quad, "Confirm", Virtual(box), HudColor.White), draws.Single(d => d.Image.Path == "Confirm"));

        hud.Advance(Centre(box), 0, 0);
        Assert.Contains(Draws(hud), d => d.Image.Path == "Confirm-Over");
        hud.Advance(Centre(box, true), 0, 0);
        Assert.Contains(Draws(hud), d => d.Image.Path == "Confirm-Click");
        Assert.DoesNotContain(Draws(hud), d => d.Image.Path == "Confirm");
    }

    [Fact]
    public void ALabelIsRasterizedFromItsGlyphBoxesKeepingTheStrongerInkWhereBoxesOverlap()
    {
        // 'A' is [3, 15] wide 2 at pen 0; 'B' is [5, 15] reaching back 2 from pen 3, so it starts under A's last pixel.
        var font = new BitmapFont(4, [new BitmapGlyph('A', 2, 1, 0, 0, 3, [15, 3]), new BitmapGlyph('B', 2, 1, -2, 0, 3, [5, 15])]);
        var geometry = FrontEndLabelGeometry.Measure(font, "AB");
        var label = new HudLabel(font, geometry);
        RgbaImage plain = HudLabelPixels.Render(label);
        Assert.Equal((3, 1), (plain.Width, plain.Height));
        Assert.Equal(new byte[] { 255, 85, 255 }, new[] { plain.Pixels[3], plain.Pixels[7], plain.Pixels[11] });
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(new byte[] { 255, 255, 255 }, plain.Pixels.Skip(i * 4).Take(3)));

        RgbaImage padded = HudLabelPixels.Render(label, HudLabel.GlowPadding);
        Assert.Equal((3 + 32, 1 + 32), (padded.Width, padded.Height));
        Assert.Equal(255, padded.Pixels[((16 * padded.Width) + 16) * 4 + 3]);
        Assert.Equal(0, padded.Pixels[3]);
    }

    [Fact]
    public void AGlowFrameIsTheNativeGlowAtItsShareOfFullStrength()
    {
        var geometry = FrontEndLabelGeometry.Measure(Font, "TEST");
        RgbaImage padded = HudLabelPixels.Render(new HudLabel(Font, geometry), HudLabel.GlowPadding);
        RgbaImage full = FrontEndLabelGlow.Create(padded);
        Assert.Equal(full.Pixels, HudLabelPixels.GlowFrame(padded, 4).Pixels);
        RgbaImage half = HudLabelPixels.GlowFrame(padded, 2);
        Assert.Equal((padded.Width, padded.Height), (half.Width, half.Height));
        for (int i = 0; i < full.Pixels.Length; i += 4)
        {
            Assert.Equal((byte)(full.Pixels[i + 3] * 2 / 4), half.Pixels[i + 3]);
            Assert.Equal(new byte[] { 255, 168, 0 }, half.Pixels.Skip(i).Take(3));
        }
        Assert.Contains(full.Pixels.Where((_, i) => i % 4 == 3), a => a > 0);

        var art = new RgbaImage(2, 3, new byte[2 * 3 * 4]);
        RgbaImage artPadded = HudLabelPixels.Pad(art, 6);
        Assert.Equal((14, 15), (artPadded.Width, artPadded.Height));
    }

    [Fact]
    public void ALabelImageComparesByItsFontAndGeometryReferenceSoAFrameStaysCheapToCompare()
    {
        var geometry = FrontEndLabelGeometry.Measure(Font, "AB");
        var label = new HudLabel(Font, geometry);
        Assert.Equal(HudImage.Of(label), HudImage.Of(new HudLabel(Font, geometry)));
        Assert.NotEqual(HudImage.Of(label), HudImage.Of(new HudLabel(Font, FrontEndLabelGeometry.Measure(Font, "AB"))));
        Assert.NotEqual(HudImage.Of(label), HudImage.Of(label, 2));
        Assert.NotEqual(HudImage.Of(label, 2), HudImage.Of(label, 3));
        Assert.True(HudImage.Of(label).IsGenerated);
        Assert.False(HudImage.Of(label).IsNone);
        Assert.Equal(HudImageVariant.Glow, HudImage.Glowing("art", 2).Variant);

        using FrontEndMenuHud hud = Menu();
        var first = new HudFrame(); var second = new HudFrame();
        hud.Build(first); hud.Build(second);
        Assert.True(first.SameAs(second));
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(1))), 0, 0);
        hud.Build(second);
        Assert.False(first.SameAs(second));
    }

    [Fact]
    public void BuildingAnUnchangedPageAllocatesNothing()
    {
        using FrontEndMenuHud hud = Menu();
        var frame = new HudFrame();
        hud.Sync();
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(1))), 0, 0);
        for (int i = 0; i < 4; i++) { frame.Clear(); hud.Build(frame); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++) { frame.Clear(); hud.Build(frame); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void TheMovieListsBarDrawsItsArtAndThumbHighlightsUnderThePointerAndAPressScrollsTheRows()
    {
        FrontEndSession session = Session();
        using FrontEndMenuHud hud = Menu(session);
        hud.Model.SetMovieGallery(new FrontEndMovieGallery(new CampaignProfile(), _ => true, id => "S" + id, id => "X" + id));
        Assert.True(session.TryShowPage(FrontEndPage.Movies));
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);   // the bar is armed by the page's first update
        HudDraw[] draws = Draws(hud);
        var bar = new FrontEndScrollBar(FrontEndPages.Get(FrontEndPage.Movies).Widgets.First(w => w.Id.Value == 52).DrawRect);
        bar.Bar.Arm(16);
        // Up arrow, track and down arrow at the bar's origin plus the glow padding, the thumb cut from art row 8.
        const int pad = FrontEndScrollBar.GlowPadding;
        FrontEndPoint origin = bar.ArtOrigin(0);
        Assert.Contains(draws, d => d.Image.Path == FrontEndScrollBar.UpArrowArt && d.Rect == Virtual(new FrontEndRect(origin.X + pad, origin.Y + pad, 14, 14)));
        HudDraw thumb = Assert.Single(draws, d => d.Image.Path == FrontEndScrollBar.ThumbArt);
        FrontEndRect box = bar.ThumbRect();
        Assert.Equal(Virtual(new FrontEndRect(box.X, box.Y, Math.Min(box.Width, 12), Math.Min(box.Height, 20 - FrontEndScrollBar.ThumbArtTop))), thumb.Rect);
        Assert.Equal(new HudRect(0, 8 / 20f, Math.Min(box.Width, 12) / 12f, Math.Min(box.Height, 12f) / 20f), thumb.Uv);
        Assert.DoesNotContain(draws, d => d.Image.Variant == HudImageVariant.Glow && d.Image.Label?.Glow != HudLabelGlow.Title);
        Assert.Equal("X77", Text(hud, 59));   // the first row's title

        // Hovering the down arrow lights its glow; pressing it scrolls one row, and the titles follow one frame later.
        FrontEndRect screen = bar.Screen;
        var arrow = new FrontEndPointer(screen.X + screen.Width / 2, screen.Y + screen.Height - 2, false);
        hud.Advance(arrow, 0, 0);
        Assert.Contains(Draws(hud), d => d.Image.Variant == HudImageVariant.Glow && d.Image.Path == FrontEndScrollBar.DownArrowArt && d.Image.Pieces == 4);
        hud.Advance(arrow with { PrimaryHeld = true }, 0, 1);
        Assert.Equal(1, hud.Model.Movies!.FirstRow);
        Assert.Equal("X77", Text(hud, 59, sync: false));
        Assert.Equal(hud.Model.Movies!.Entries[1].Title, Text(hud, 59));
    }

    /// <summary>Widget52 uses a fixed 64-unit thumb (0x00528EF0); taller fake art exposes its full height.</summary>
    [Fact]
    public void TheMovieListsBarDrawsItsFixedThumbLength()
    {
        FrontEndSession session = Session();
        var sources = new Sources();
        sources.ThumbArtHeight = 32;
        using FrontEndMenuHud hud = Menu(session, sources);
        hud.Model.SetMovieGallery(new FrontEndMovieGallery(new CampaignProfile(), _ => true, id => "S" + id, id => "X" + id));
        Assert.True(session.TryShowPage(FrontEndPage.Movies));
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);   // the bar is armed by the page's first update
        HudDraw[] draws = Draws(hud);
        HudDraw thumb = Assert.Single(draws, d => d.Image.Path == FrontEndScrollBar.ThumbArt);
        Assert.Equal(64f, thumb.Rect.Height);
        Assert.Equal(new HudRect(0, 8 / 32f, 1, 16 / 32f), thumb.Uv);
    }

    [Fact]
    public void HoldingTheMovieDownArrowStopsAtTheOutroPage()
    {
        CampaignLevelStatus[] won = [.. Enumerable.Repeat(CampaignLevelStatus.Won, 40)];
        var profile = new CampaignProfile { PlayerLevelStatus = won };
        var gallery = new FrontEndMovieGallery(profile, _ => true, speech: id => "S" + id, text: id => "X" + id);
        FrontEndSession session = Session();
        using FrontEndMenuHud hud = Menu(session);
        hud.Model.SetMovieGallery(gallery);
        Assert.True(session.TryShowPage(FrontEndPage.Movies));
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        Assert.Equal(0, gallery.FirstRow);
        FrontEndWidget scrollbar = FrontEndPages.Get(FrontEndPage.Movies).Widgets.First(w => w.Id.Value == 52);
        var probe = new FrontEndScrollBar(scrollbar.DrawRect);
        FrontEndRect screen = probe.Screen;
        var down = new FrontEndPointer(screen.X + screen.Width / 2, screen.Y + screen.Height - 2, true);
        for (int step = 1; step <= 16; step++)
        {
            hud.Advance(down, 0, step);
        }
        HudRect thumbAtSixteen = Assert.Single(Draws(hud), draw => draw.Image.Path == FrontEndScrollBar.ThumbArt).Rect;
        for (int step = 17; step <= 20; step++)
        {
            hud.Advance(down, 0, step);
        }
        HudRect thumbAtTwenty = Assert.Single(Draws(hud), draw => draw.Image.Path == FrontEndScrollBar.ThumbArt).Rect;
        Assert.Equal(thumbAtSixteen, thumbAtTwenty);
        hud.Sync();
        Assert.Equal(16, gallery.FirstRow);
        HudDraw[] draws = Draws(hud);
        HudLabel first = Assert.IsType<HudLabel>(LabelDraw(draws, hud, 59).Image.Label);
        HudLabel last = Assert.IsType<HudLabel>(LabelDraw(draws, hud, 63).Image.Label);
        Assert.Equal("S1420", string.Concat(first.Geometry.Glyphs.Select(g => g.Character)));
        Assert.Equal("X2843", string.Concat(last.Geometry.Glyphs.Select(g => g.Character)));
    }

    [Fact]
    public void ReenteringTheMoviesPageReturnsItsRowsAndThumbToTheTop()
    {
        CampaignLevelStatus[] won = [.. Enumerable.Repeat(CampaignLevelStatus.Won, 40)];
        var profile = new CampaignProfile { PlayerLevelStatus = won };
        var gallery = new FrontEndMovieGallery(profile, _ => true, speech: id => "S" + id, text: id => "X" + id);
        FrontEndSession session = Session();
        using FrontEndMenuHud hud = Menu(session);
        hud.Model.SetMovieGallery(gallery);
        Assert.True(session.TryShowPage(FrontEndPage.Movies));
        var away = new FrontEndPointer(-100, -100, false);
        hud.Advance(away, 0, 0);
        Assert.Equal(0, gallery.FirstRow);
        HudRect initialThumb = Assert.Single(Draws(hud), draw => draw.Image.Path == FrontEndScrollBar.ThumbArt).Rect;

        FrontEndWidget widget = FrontEndPages.Get(FrontEndPage.Movies).Widgets.First(w => w.Id.Value == 52);
        var probe = new FrontEndScrollBar(widget.DrawRect);
        FrontEndRect screen = probe.Screen;
        var down = new FrontEndPointer(screen.X + screen.Width / 2, screen.Y + screen.Height - 2, true);
        for (int step = 1; step <= 6; step++)
        {
            hud.Advance(down, 0, step);
        }
        Assert.Equal(6, gallery.FirstRow);
        hud.Sync();
        Assert.Equal(6, gallery.FirstRow);
        HudRect scrolledThumb = Assert.Single(Draws(hud), draw => draw.Image.Path == FrontEndScrollBar.ThumbArt).Rect;
        Assert.NotEqual(initialThumb, scrolledThumb);

        Assert.True(session.TryShowPage(FrontEndPage.Main));
        hud.Sync();
        Assert.True(session.TryShowPage(FrontEndPage.Movies));
        hud.Sync();
        Assert.Equal(0, gallery.FirstRow);
        HudDraw[] draws = Draws(hud);
        HudLabel first = Assert.IsType<HudLabel>(LabelDraw(draws, hud, 59).Image.Label);
        Assert.Equal("X77", string.Concat(first.Geometry.Glyphs.Select(g => g.Character)));
        Assert.Equal(initialThumb, Assert.Single(draws, draw => draw.Image.Path == FrontEndScrollBar.ThumbArt).Rect);
        hud.Advance(away, 0, 7);
        Assert.Equal(0, gallery.FirstRow);
    }

    [Fact]
    public void TheMoviesPageLastRowShowsTheOutroCaptionFromTheGeneralTextTable()
    {
        CampaignLevelStatus[] won = [.. Enumerable.Repeat(CampaignLevelStatus.Won, 40)];
        var profile = new CampaignProfile { PlayerLevelStatus = won };
        var gallery = new FrontEndMovieGallery(profile, _ => true, speech: id => "S" + id, text: id => "X" + id);
        FrontEndSession session = Session();
        using FrontEndMenuHud hud = Menu(session);
        hud.Model.SetMovieGallery(gallery);
        Assert.True(session.TryShowPage(FrontEndPage.Movies));
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        gallery.ScrollTo(16);
        hud.Sync();
        Assert.Equal(16, gallery.FirstRow);
        HudDraw draw = LabelDraw(Draws(hud), hud, 63);
        HudLabel label = Assert.IsType<HudLabel>(draw.Image.Label);
        Assert.Equal("X2843", string.Concat(label.Geometry.Glyphs.Select(g => g.Character)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public void MovieCaptionsUseTheTwentyPointFrontEndFont(int firstRow)
    {
        var movieFont = new BitmapFont(20, Font.Glyphs);
        var sources = new Sources();
        sources.FontOverrides.Add(new FrontEndFont(FrontEndFontFamily.FrontEnd, 20), movieFont);
        CampaignLevelStatus[] won = [.. Enumerable.Repeat(CampaignLevelStatus.Won, 40)];
        var profile = new CampaignProfile { PlayerLevelStatus = won };
        var gallery = new FrontEndMovieGallery(profile, _ => true, speech: _ => "X", text: _ => "X");
        FrontEndSession session = Session();
        using FrontEndMenuHud hud = Menu(session, sources);
        hud.Model.SetMovieGallery(gallery);
        Assert.True(session.TryShowPage(FrontEndPage.Movies));
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        gallery.ScrollTo(firstRow);
        hud.Sync();
        Assert.Equal(firstRow, gallery.FirstRow);
        HudDraw[] draws = Draws(hud);
        for (ushort id = 59; id <= 63; id++)
        {
            HudDraw draw = LabelDraw(draws, hud, id);
            HudLabel label = Assert.IsType<HudLabel>(draw.Image.Label);
            Assert.Same(movieFont, label.Font);
            Assert.Equal("X", string.Concat(label.Geometry.Glyphs.Select(g => g.Character)));
        }
    }

    /// <summary>The text a label shows: its glyph characters in order.</summary>
    private static string Text(FrontEndMenuHud hud, ushort widget, bool sync = true)
    {
        if (sync)
        {
            hud.Sync();
        }

        HudLabel? label = hud.LabelOf(new FrontEndWidgetId(widget));
        return label is null ? "" : string.Concat(label.Geometry.Glyphs.Select(g => g.Character));
    }

    [Fact]
    public void ContentThatArrivesAfterItsPageIsLaidOutOnTheNextSync()
    {
        FrontEndSession session = Session();
        using FrontEndMenuHud hud = Menu(session);
        Assert.True(session.TryShowPage(FrontEndPage.Movies));
        hud.Sync();
        Assert.Null(hud.LabelOf(new FrontEndWidgetId(59)));   // no gallery yet
        hud.Model.SetMovieGallery(new FrontEndMovieGallery(new CampaignProfile(), _ => true, id => "S" + id, id => "X" + id));
        Assert.Null(hud.LabelOf(new FrontEndWidgetId(59)));   // not until the next update
        hud.Sync();
        Assert.Equal("X77", Text(hud, 59));
        hud.Model.Movies!.ScrollTo(3);
        Assert.Equal("X77", Text(hud, 59, sync: false));
        Assert.Equal(hud.Model.Movies!.Entries[3].Title, Text(hud, 59));
    }

    private static (FrontEndMenuHud Hud, CampaignMapController Map) BriefingPage(params string[] subObjectives)
    {
        FrontEndSession session = Session();
        var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "A realm", "A description", "Keep the Heart alive.", subObjectives));
        FrontEndMenuHud hud = Menu(session, campaign: map);
        map.Continue(); session.Update(TimeSpan.FromSeconds(2));
        map.Select(new CampaignSlot(1)); session.Update(TimeSpan.FromSeconds(3));
        Assert.Equal(FrontEndPage.Briefing, session.Page);
        return (hud, map);
    }

    /// <summary>0x00536370 bakes a glow under a title and under the briefing's heading: it is always there, at full strength.</summary>
    [Fact]
    public void ATitleAndTheBriefingsHeadingAlwaysCarryTheirOwnGlowUnderTheText()
    {
        FrontEndSession session = Session();
        using FrontEndMenuHud single = Menu(session);
        Assert.True(session.TryShowPage(FrontEndPage.SinglePlayer));
        AssertGlow(single, FrontEndPage.SinglePlayer, w => w.Draw == FrontEndDrawKind.Title, new HudLabelGlow(3, 255, 84, 0));
        (FrontEndMenuHud hud, CampaignMapController map) = BriefingPage();
        using (map)
        using (hud)
        {
            AssertGlow(hud, FrontEndPage.Briefing, w => w.Draw == FrontEndDrawKind.BriefingSection && w.DrawArgument2 == 1, new HudLabelGlow(2, 255, 168, 0));
        }

        static void AssertGlow(FrontEndMenuHud hud, FrontEndPage page, Func<FrontEndWidget, bool> which, HudLabelGlow style)
        {
            HudDraw[] draws = Draws(hud);
            Assert.Equal(page, hud.ShownPage);
            FrontEndWidget widget = hud.Model.Widgets.Single(which);
            HudLabel label = hud.LabelOf(widget.Id)!;
            Assert.Equal(style, label.Glow);
            int glow = Array.FindIndex(draws, d => d.Image == HudImage.Of(label, 4));
            int text = Array.FindIndex(draws, d => d.Image == HudImage.Of(label));
            Assert.Equal(glow + 1, text);
            Assert.True(glow >= 0);
            Assert.Equal(Virtual(hud.LabelInkBounds(widget.Id).Inflate(HudLabel.GlowPadding)), draws[glow].Rect);
            Assert.Equal(HudColor.White, draws[glow].Tint);
        }
    }

    /// <summary>0x0053A8DB-0x0053AC2C: grey, the text 15 right of its dash, one line a sub-objective, a second for a wrapped
    /// one, and an empty one still takes its line.</summary>
    [Fact]
    public void SubObjectivesAreGreyIndentedFifteenAndOneLineApartOrTwoAfterAWrappedOne()
    {
        string wrapped = string.Join(" ", Enumerable.Repeat("dig", 40));
        (FrontEndMenuHud hud, CampaignMapController map) = BriefingPage("dig", "", wrapped, "dig");
        using (map)
        using (hud)
        {
            HudDraw[] grey = [.. Draws(hud).Where(d => d.Image.Label is not null && d.Tint == new HudColor(191, 191, 191, 255)
                && d.Image.Label!.Geometry.Glyphs[0].Character is '-' or 'd')];
            Assert.Equal(new[] { "-", "dig", "-", wrapped.Replace(" ", ""), "-", "dig" },
                grey.Select(d => string.Concat(d.Image.Label!.Geometry.Glyphs.Select(g => g.Character))));
            Assert.True(grey[3].Image.Label!.Geometry.CanvasHeight > 10);
            float unit = Virtual(new FrontEndRect(0, 0, 1, 1)).Width;
            Assert.Equal(new[] { 0f, 2f, 4f }, new[] { grey[0], grey[2], grey[4] }.Select(d => (d.Rect.Y - grey[0].Rect.Y) / (10 * unit)));
            Assert.Equal(new[] { 0f, 2f, 4f }, new[] { grey[1], grey[3], grey[5] }.Select(d => (d.Rect.Y - grey[1].Rect.Y) / (10 * unit)));
            Assert.All(new[] { 0, 2, 4 }, i => Assert.Equal(15 * unit, grey[i + 1].Rect.X - grey[i].Rect.X));
        }
    }

    /// <summary>An open edit drops the accept's click (0x0052C17F); the name field's press opens it again (0x0052A918).</summary>
    [Fact]
    public void APressOnTheAcceptWaitsForEnterAndAPressOnTheNameOpensItAgain()
    {
        var frame = new KcsFrame(0, 0, -3, new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000);
        var session = new FrontEndSession(_ => new[] { frame, frame, frame }, FrontEndPage.CampaignResults);
        CampaignProfile profile = CampaignProgression.RecordResult(new CampaignProfile { LevelNumber = 2 }, new CampaignSlot(2), won: true);
        profile = CampaignProgression.RecordStatistics(profile, PlayerIds.FirstKeeper,
            new LevelStatisticsBlock { LevelWon = true, GoldMined = 700 }, new CampaignSlot(2), keeperRank: 10);
        HiScoreEntry[] scores = [.. Enumerable.Range(0, 10).Select(i => new HiScoreEntry((uint)(1000 - i * 100), "K", "1"))];
        using var map = new CampaignMapController(session, profile, false, slot => new CampaignBriefing(slot, "", "", "", []), scores);
        using FrontEndMenuHud hud = Menu(session, campaign: map);
        session.Update(TimeSpan.Zero); session.Update(TimeSpan.FromMilliseconds(10)); session.Update(TimeSpan.FromSeconds(2));
        Assert.True(map.AcceptResults());
        Assert.Equal(3, map.EntryRow);
        FrontEndHost.TypeName(map, "Ab");
        Assert.Contains("Ab_", RedTexts());
        var sounds = new List<int>();
        hud.Model.SoundRequested += s => sounds.Add(s.Id);
        Press(47);
        Assert.Equal(3, map.EntryRow);
        Assert.True(map.EntryEditing);
        Assert.DoesNotContain(sounds, id => id is >= 0x30a and <= 0x30e);   // the dropped click is silent

        Press(41);                           // another row's hidden field: from there on it is the pressed one
        Assert.Contains("Ab_", RedTexts());
        Press(40);                           // so it takes the text, and the entry's field opens on its own old one
        Assert.True(map.EntryEditing);
        Assert.Contains("_", RedTexts());
        FrontEndHost.TypeName(map, "Ab");

        FrontEndHost.TypeName(map, "\r");
        Assert.Contains("Ab", RedTexts());   // the caret goes, the red stays
        Press(41);                           // another row's hidden field
        Assert.False(map.EntryEditing);
        HudLabel title = Title();
        Press(40);
        Assert.True(map.EntryEditing);
        FrontEndHost.TypeName(map, "c");
        Assert.Same(title, Title());         // typing keeps the title's label, and with it its baked glow
        PressOther(47);                      // any button outside the pressed field closes the edit (0x0052FC18)
        Assert.False(map.EntryEditing);
        Assert.Equal(3, map.EntryRow);       // but only the left one uses the accept
        Press(40);
        FrontEndHost.TypeName(map, "d");
        Press(47);                           // the left press closes the edit and still lands (0x0052FC9A)
        Assert.Contains(sounds, id => id is >= 0x30a and <= 0x30e);
        Assert.Equal(-1, map.EntryRow);
        Assert.Equal("Abcd", map.HiScores[3].Name);
        Assert.Equal(FrontEndPath.BriefingToTable, session.Path);

        HudLabel Title()
        {
            hud.Sync();
            return hud.LabelOf(hud.Model.Widgets.Single(w => w.Draw == FrontEndDrawKind.Title).Id)!;
        }

        void Press(ushort id)
        {
            hud.Advance(new FrontEndPointer(-1, -1, false), 0, 0);
            hud.Advance(Centre(hud.HitBounds(hud.Model.Widgets.Single(w => w.Id.Value == id)), true), 0, 0);
        }

        void PressOther(ushort id)
        {
            hud.Advance(new FrontEndPointer(-1, -1, false), 0, 0);
            hud.Advance(Centre(hud.HitBounds(hud.Model.Widgets.Single(w => w.Id.Value == id)), false) with { OtherHeld = true }, 0, 0);
        }

        string[] RedTexts()
        {
            return [.. Draws(hud).Where(d => d.Image.Label is not null && d.Tint == new HudColor(255, 0, 0, 255))
                .Select(d => string.Concat(d.Image.Label!.Geometry.Glyphs.Select(g => g.Character)))];
        }
    }

    [Fact]
    public void ABriefingsPicturesSitUnderItsTextAndAMissingOneIsSkipped()
    {
        var session = new FrontEndSession(_ => new[] { new KcsFrame(0, 0, -3, new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000) });
        session.Update(TimeSpan.Zero); session.Update(TimeSpan.FromSeconds(1));
        var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "A realm", "A description", "Keep the Heart alive.", ["Dig"]));
        var sources = new Sources();
        sources.Missing.Add(FrontEndBriefingImages.ShotArtName(new CampaignSlot(1), CampaignObjectiveShot.Second));
        using FrontEndMenuHud hud = Menu(session, sources, map);
        map.Continue(); session.Update(TimeSpan.FromSeconds(2));
        map.Select(new CampaignSlot(1)); session.Update(TimeSpan.FromSeconds(3));
        Assert.Equal(FrontEndPage.Briefing, session.Page);
        Assert.NotNull(map.Briefing);

        HudDraw[] draws = Draws(hud);
        string first = FrontEndBriefingImages.ShotArtName(new CampaignSlot(1), CampaignObjectiveShot.First);
        string second = FrontEndBriefingImages.ShotArtName(new CampaignSlot(1), CampaignObjectiveShot.Second);
        Assert.Equal(new HudDraw(HudDrawKind.Quad, first, Virtual(new FrontEndRect(20, 110, 14, 14)), HudColor.White), draws.First());   // pictures first
        Assert.DoesNotContain(draws, d => d.Image.Path == second);
        Assert.Contains(draws, d => d.Image.Path == "BG_Tiles/BG-Objective-00");
        Assert.True(Array.FindIndex(draws, d => d.Image.Label is not null) > Array.FindIndex(draws, d => d.Image.Path == first));
        // The heading is a clipped white label (+0x3031E, 0x0053AF23).
        HudLabel heading = hud.LabelOf(new FrontEndWidgetId(162))!;
        HudDraw drawn = draws.Single(d => d.Image == HudImage.Of(heading));
        Assert.Equal(HudColor.White, drawn.Tint);
        Assert.NotNull(drawn.Clip);
    }

    [Fact]
    public void TheControlsPageShowsFiveKeyRowsAWheelScrollsThemAndAPressedRowWaitsForAKey()
    {
        FrontEndSession session = Session();
        var options = new OptionsPagesController(new GameSettings());
        using FrontEndMenuHud hud = Menu(session, options: options);
        Assert.True(session.TryShowPage(FrontEndPage.Controls));
        hud.Sync();
        FrontEndWidget list = hud.Model.Widgets.Single(w => w.Id.Value == 150);
        FrontEndRect box = list.ReferenceRect(FrontEndPages.Get(FrontEndPage.Controls).DrawRect);
        Assert.Equal("T" + KeyboardSetup.Actions[0].TextId, Text(hud, 800));
        Assert.Equal("T" + KeyboardSetup.Actions[4].TextId, Text(hud, 804));

        // Scroll to the first row whose action a key reaches: the others cannot be bound.
        int built = Enumerable.Range(1, KeyboardSetup.Actions.Count - 1).First(i => KeyboardSetup.IsBuilt(KeyboardSetup.Actions[i].Action));
        var inside = new FrontEndPointer(box.X + 4, box.Y + 4, false);
        hud.Advance(inside, -built, 0);   // one notch down per row
        Assert.Equal("T" + KeyboardSetup.Actions[0].TextId, Text(hud, 800, sync: false));
        Assert.Equal("T" + KeyboardSetup.Actions[built].TextId, Text(hud, 800));

        hud.Advance(inside with { PrimaryHeld = true }, 0, 1);
        Assert.Equal(KeyboardSetup.Actions[built].Action, options.CapturingAction);
        Assert.Equal("T1475", Text(hud, 810));   // the key column asks for a key
        options.CancelKeyCapture();
        Assert.NotEqual("T1475", Text(hud, 810));
    }

    private static (FrontEndMenuHud Hud, OptionsPagesController Options) OptionsPage(FrontEndPage page, GameSettings? settings = null, bool shadows = true)
    {
        FrontEndSession session = Session();
        var options = new OptionsPagesController(settings ?? new GameSettings()) { CreatureShadowsSupported = shadows };
        FrontEndMenuHud hud = Menu(session, options: options);
        Assert.True(session.TryShowPage(page));
        hud.Advance(new FrontEndPointer(-1, -1, false), 0, 0);
        return (hud, options);
    }

    private static FrontEndRect BoxOf(FrontEndMenuHud hud, ushort id)
    {
        return hud.Model.Widgets.Single(w => w.Id.Value == id).ReferenceRect(FrontEndPages.Get(hud.Model.Page).DrawRect);
    }

    /// <summary>A press on Master Volume's left arrow is one step down, not a jump to the least value.</summary>
    [Fact]
    public void AFrontEndSliderStepsAtItsArrowsAndBarAndItsThumbFollows()
    {
        (FrontEndMenuHud hud, OptionsPagesController options) = OptionsPage(FrontEndPage.Sound, new GameSettings { MasterVolume = 50 });
        using FrontEndMenuHud owned = hud;
        FrontEndRect box = BoxOf(hud, 139);
        double now = 1;
        void Click(float x, int value)
        {
            hud.Advance(new FrontEndPointer(box.X + x, box.Y + 6, true), 0, now++);
            hud.Advance(new FrontEndPointer(box.X + x, box.Y + 6, false), 0, now++);
            Assert.Equal(value, options.Value(139));
        }

        Click(1, 49);
        Click(169, 50);
        Click(13, 49);
        Click(157, 50);

        // Held on the arrow, off it: it steps on every 0.05 s.
        hud.Advance(new FrontEndPointer(box.X + 1, box.Y + 6, true), 0, 20);
        hud.Advance(new FrontEndPointer(0, 0, true), 0, 20.01);
        hud.Advance(new FrontEndPointer(0, 0, true), 0, 20.07);
        hud.Advance(new FrontEndPointer(0, 0, true), 0, 20.13);
        Assert.Equal(47, options.Value(139));
        hud.Advance(new FrontEndPointer(0, 0, false), 0, 20.2);

        // The thumb: 584 wide bar from 48, 64 wide thumb.
        float thumb = (48 + 47 * 520 / 100 + 32) / 4f;
        hud.Advance(new FrontEndPointer(box.X + thumb, box.Y + 6, true), 0, 21);
        hud.Advance(new FrontEndPointer(box.X + 157.75f, box.Y + 6, true), 0, 22);
        Assert.Equal(100, options.Value(139));
        hud.Advance(new FrontEndPointer(box.X + 30, box.Y + 40, true), 0, 23);
        Assert.Equal(100, options.Value(139));
    }

    /// <summary><c>0x00550D90</c>: left arrow, right arrow and bar over their fading light, and the thumb cut to 16 x 12.</summary>
    [Fact]
    public void AFrontEndSliderDrawsItsPiecesItsThumbAndTheLightUnderThePointer()
    {
        (FrontEndMenuHud hud, _) = OptionsPage(FrontEndPage.Sound, new GameSettings { MasterVolume = 0 });
        using FrontEndMenuHud owned = hud;
        FrontEndRect box = BoxOf(hud, 139);
        HudDraw Piece(string art)
        {
            return Assert.Single(Draws(hud), d => d.Image.Path == art && d.Image.Variant == HudImageVariant.None && d.Rect.Y >= box.Y * 4 - 8 && d.Rect.Y <= box.Y * 4);
        }

        Assert.Equal(Virtual(new FrontEndRect(box.X, box.Y - 2, 14, 14)), Piece("1-H-Down_Arrow").Rect);
        Assert.Equal(Virtual(new FrontEndRect(box.X + 162, box.Y - 2, 14, 14)), Piece("1-H-Up_Arrow").Rect);
        Assert.Equal(Virtual(new FrontEndRect(box.X + 10, box.Y - 2, 150, 16)), Piece("2-H-Scroll_Bar_BG").Rect);
        HudDraw thumb = Piece("0-H-Scroll_Bar");
        Assert.Equal(Virtual(new FrontEndRect(box.X + 12, box.Y, 16, 12)), thumb.Rect);
        Assert.Equal(new HudRect(0, 0, 0.5f, 12f / 14), thumb.Uv);

        string[] Lit()
        {
            return [.. Draws(hud).Where(d => d.Image.Path != null && d.Image.Path.Contains("-H-") && d.Image.Variant != HudImageVariant.None).Select(d => d.Image.Path!)];
        }

        Assert.Empty(Lit());
        foreach ((float x, string art) in new[] { (1f, "1-H-Down_Arrow"), (169f, "1-H-Up_Arrow"), (20f, "2-H-Scroll_Bar_BG"), (100f, "2-H-Scroll_Bar_BG") })
        {
            hud.Advance(new FrontEndPointer(box.X + x, box.Y + 6, false), 0, 1);
            Assert.Equal([art], Lit());
            for (int i = 0; i < 8; i++)
            {
                hud.Advance(new FrontEndPointer(-1, -1, false), 0, 1);
            }

            Assert.Empty(Lit());
        }
    }

    [Theory]
    [InlineData(FrontEndPage.Graphics, 126, "1", "6", "3")]
    [InlineData(FrontEndPage.Graphics, 128, "0", "3", "2")]
    [InlineData(FrontEndPage.Graphics, 900, "50", "200", "100%")]
    [InlineData(FrontEndPage.Sound, 139, "0", "100", "35")]
    [InlineData(FrontEndPage.Controls, 154, "25", "400", "100%")]
    [InlineData(FrontEndPage.Controls, 156, "50", "200", "70%")]
    [InlineData(FrontEndPage.Controls, 158, "25", "400", "200%")]
    public void AFrontEndSliderShowsItsLeastGreatestAndCurrentValue(FrontEndPage page, ushort id, string least, string greatest, string current)
    {
        (FrontEndMenuHud hud, _) = OptionsPage(page, new GameSettings
        { Gamma = 35, ShadowLevel = 2, MasterVolume = 35, GameSpeed = 4, MouseSensitivity = 7, ScrollSpeed = 12, UiScale = 100 });
        using FrontEndMenuHud owned = hud;
        int text = 0xE000 + id * 4;
        Assert.Equal(least, Text(hud, (ushort)text));
        Assert.Equal(greatest, Text(hud, (ushort)(text + 1)));
        Assert.Equal(current, Text(hud, (ushort)(text + 2)));
        HudDraw draw = LabelDraw(Draws(hud), hud, (ushort)text);
        Assert.Equal(new HudColor(191, 191, 191, 255), draw.Tint);
        if (id != 900)
        {
            FrontEndRect box = BoxOf(hud, id);
            Assert.True(draw.Rect.X + draw.Rect.Width <= box.X * 4 - 4);
            Assert.True(LabelDraw(Draws(hud), hud, (ushort)(text + 1)).Rect.X >= (box.X + box.Width) * 4 + 8);
            Assert.True(LabelDraw(Draws(hud), hud, (ushort)(text + 2)).Rect.Y < box.Y * 4 - 8);
        }
    }

    /// <summary><c>0x00536190</c>: Invert Mouse is the one front-end tick box this program can change.</summary>
    [Fact]
    public void InvertMouseShowsItsSixFormsAndConfirmWritesIt()
    {
        (FrontEndMenuHud hud, OptionsPagesController options) = OptionsPage(FrontEndPage.Controls);
        using FrontEndMenuHud owned = hud;
        FrontEndRect box = BoxOf(hud, 152);
        void Shows(string form)
        {
            HudDraw draw = Assert.Single(Draws(hud), d => d.Image.Path?.StartsWith("Tick_Toggle") == true);
            Assert.Equal(form, draw.Image.Path);
            Assert.Equal((box.X * 4, box.Y * 4), (draw.Rect.X, draw.Rect.Y));
            Assert.Equal(HudColor.White, draw.Tint);
        }

        Shows("Tick_Toggle-0");
        hud.Advance(Centre(box), 0, 1);
        Shows("Tick_Toggle-0-Over");
        hud.Advance(Centre(box, true), 0, 2);
        Shows("Tick_Toggle-0-Click");
        hud.Advance(new FrontEndPointer(-1, -1, true), 0, 2.1);     // dragged off: still held, and let go there it does not turn
        Shows("Tick_Toggle-0-Click");
        hud.Advance(new FrontEndPointer(-1, -1, false), 0, 2.2);
        Shows("Tick_Toggle-0");
        hud.Advance(new FrontEndPointer(-1, -1, true), 0, 2.3);     // pressed elsewhere and dragged on: not its press
        hud.Advance(Centre(box, true), 0, 2.4);
        Shows("Tick_Toggle-0-Over");
        hud.Advance(Centre(box), 0, 2.5);
        Shows("Tick_Toggle-0-Over");
        hud.Advance(Centre(box, true), 0, 2.6);
        hud.Advance(Centre(box), 0, 3);
        Shows("Tick_Toggle-1-Over");
        hud.Advance(new FrontEndPointer(-1, -1, false), 0, 4);
        Shows("Tick_Toggle-1");
        Assert.False(options.Current.InvertMouse);
        hud.Advance(Centre(BoxOf(hud, 159), true), 0, 5);
        Assert.True(options.Current.InvertMouse);
    }

    [Fact]
    public void TickBoxesThisProgramCannotChangeAreFadedAndEnvironmentalEffectsIsHidden()
    {
        (FrontEndMenuHud graphics, _) = OptionsPage(FrontEndPage.Graphics, new GameSettings { WaterTranslucency = false, EnvironmentMapping = true }, shadows: false);
        using FrontEndMenuHud first = graphics;
        graphics.Advance(Centre(BoxOf(graphics, 118)), 0, 1);
        HudDraw[] boxes = [.. Draws(graphics).Where(d => d.Image.Path?.StartsWith("Tick_Toggle") == true)];
        Assert.Equal(["Tick_Toggle-0", "Tick_Toggle-1", "Tick_Toggle-1"], boxes.Select(d => d.Image.Path));
        // Translucent Water (the first box) can be changed; the other two cannot.
        Assert.All(boxes.Skip(1), d => Assert.Equal(new HudColor(255, 255, 255, 89), d.Tint));
        Assert.NotEqual(89, boxes[0].Tint.A);
        Assert.NotEqual(90, LabelDraw(Draws(graphics), graphics, 115).Tint.A);
        foreach (ushort label in new ushort[] { 117, 119, 127, 0xE000 + 128 * 4 })
        {
            Assert.Equal(90, LabelDraw(Draws(graphics), graphics, label).Tint.A);
        }

        (FrontEndMenuHud sound, _) = OptionsPage(FrontEndPage.Sound);
        using FrontEndMenuHud second = sound;
        Assert.Equal(BoxOf(sound, 137).Y * 4, Assert.Single(Draws(sound), d => d.Image.Path?.StartsWith("Tick_Toggle") == true).Rect.Y);
        Assert.NotNull(sound.LabelOf(new FrontEndWidgetId(136)));
        Assert.Null(sound.LabelOf(new FrontEndWidgetId(675)));
    }

    [Fact]
    public void AFrontEndSlidersThumbAloneStartsTheTestSoundAndSpeechsPartsAreSilent()
    {
        (FrontEndMenuHud hud, OptionsPagesController options) = OptionsPage(FrontEndPage.Sound, new GameSettings { SpeechVolume = 0, MusicVolume = 0, MasterVolume = 0 });
        using FrontEndMenuHud owned = hud;
        uint[] Press(ushort id, float x)
        {
            FrontEndRect box = BoxOf(hud, id);
            options.Sounds.Clear();
            hud.Advance(new FrontEndPointer(box.X + x, box.Y + 6, true), 0, 1);
            hud.Advance(new FrontEndPointer(box.X + x, box.Y + 6, false), 0, 1);
            return [.. options.Sounds.Pending.Where(s => !s.Stop).Select(s => s.Id.Value)];
        }

        Assert.Equal([0x307u], Press(139, 100));
        Assert.Equal([0x306u], Press(139, 1));
        Assert.Equal([0x304u, 0x31Du, 0x305u], Press(139, 14));
        Assert.Empty(Press(141, 100));
        Assert.Equal([0x345u], Press(141, 14));
        Assert.Equal([0x304u, 0x346u, 0x305u], Press(143, 14));
    }

    [Fact]
    public void AnUnsupportedSliderTakesNoPressAndAPageLeftWhileHeldLetsItsSliderGo()
    {
        (FrontEndMenuHud graphics, OptionsPagesController fixedOptions) = OptionsPage(FrontEndPage.Graphics, new GameSettings { ShadowLevel = 0 }, shadows: false);
        using FrontEndMenuHud first = graphics;
        FrontEndRect shadow = BoxOf(graphics, 128);
        graphics.Advance(new FrontEndPointer(shadow.X + 169, shadow.Y + 6, true), 0, 1);
        Assert.Equal(0, fixedOptions.Value(128));
        Assert.Empty(fixedOptions.Sounds.Pending);

        FrontEndSession session = Session();
        var options = new OptionsPagesController(new GameSettings { MasterVolume = 50 });
        using FrontEndMenuHud hud = Menu(session, options: options);
        Assert.True(session.TryShowPage(FrontEndPage.Sound));
        hud.Advance(new FrontEndPointer(-1, -1, false), 0, 1);
        FrontEndRect box = BoxOf(hud, 139);
        var arrow = new FrontEndPointer(box.X + 1, box.Y + 6, true);
        hud.Advance(arrow, 0, 2);
        Assert.Equal(49, options.Value(139));
        options.Accept();
        Assert.True(session.TryShowPage(FrontEndPage.Main));
        hud.Advance(arrow, 0, 3);
        Assert.True(session.TryShowPage(FrontEndPage.Sound));
        for (int i = 0; i < 5; i++)
        {
            hud.Advance(arrow, 0, 4 + i);       // still down since the page before: no press here
        }

        Assert.Equal(49, options.Value(139));

        // The same with a press that began on the page before.
        hud.Advance(arrow with { PrimaryHeld = false }, 0, 10);
        Assert.True(session.TryShowPage(FrontEndPage.Main));
        hud.Advance(arrow, 0, 11);
        Assert.True(session.TryShowPage(FrontEndPage.Sound));
        hud.Advance(arrow, 0, 12);
        Assert.Equal(49, options.Value(139));
    }

    [Fact]
    public void TheGraphicsCaptionNamesTheFittingScale()
    {
        (FrontEndMenuHud hud, _) = OptionsPage(FrontEndPage.Graphics);
        using FrontEndMenuHud owned = hud;
        Assert.Equal("HUDscale100%(fits100%)", Text(hud, 901).Replace(" ", ""));
    }

    private sealed class InstallSources : IFrontEndMenuSources
    {
        private readonly string _text = Path.Combine(Dk2InstallGate.Path, "Data", "Text", "Default");
        private readonly Dk2StringTable _strings;
        private readonly Dictionary<string, BitmapFont> _fonts = new Dictionary<string, BitmapFont>();
        public InstallSources()
        {
            _strings = Dk2StringTable.Open(Path.Combine(_text, "Text.str"));
        }

        public string Text(uint id)
        {
            return _strings.TryResolve(id, out string? text) ? text : "";
        }

        public BitmapFont Font(FrontEndFont font)
        {
            return _fonts.TryGetValue(font.FileName, out BitmapFont? known) ? known : _fonts[font.FileName] = Bf4FontReader.Open(Path.Combine(_text, font.FileName));
        }

        public (int Width, int Height)? ImageSize(string name)
        {
            return (14, 14);
        }
    }

    /// <summary>The install's own BF4 fonts and strings through the label primitive: every label's raster covers its ink
    /// box with the font's coverage, and a glow frame reaches past it.</summary>
    [InstallFact]
    public void EveryLabelOfTheInstallsMainPageRastersToItsInkBoxAndGlowsBeyondIt()
    {
        using var real = new FrontEndMenuHud(Session(), new InstallSources(), percent => percent, scan => "K" + scan.Value);
        real.Sync();
        HudDraw[] draws = Draws(real);
        HudDraw[] labels = [.. draws.Where(d => d.Image.Label is not null && d.Image.Variant == HudImageVariant.None)];
        Assert.NotEmpty(labels);
        foreach (HudDraw draw in labels)
        {
            HudLabel label = draw.Image.Label!;
            RgbaImage raster = HudLabelPixels.Render(label);
            Assert.Equal(Math.Max(1, (int)label.Geometry.InkBounds.Width), raster.Width);
            Assert.Equal(Math.Max(1, (int)label.Geometry.InkBounds.Height), raster.Height);
            Assert.Contains(raster.Pixels.Where((_, i) => i % 4 == 3), a => a == 255);
            Assert.Equal(label.Geometry.InkBounds.Width * 4, draw.Rect.Width);
            RgbaImage glow = HudLabelPixels.GlowFrame(HudLabelPixels.Render(label, HudLabel.GlowPadding), 4);
            Assert.Equal((raster.Width + 32, raster.Height + 32), (glow.Width, glow.Height));
            Assert.Equal(0, glow.Pixels[3]);   // the far corner stays clear of the halo
        }
    }

    [Theory]
    [InlineData(1024, 768, 1.6f, 0f, 0f)]
    [InlineData(1600, 900, 1.875f, 200f, 0f)]
    [InlineData(800, 800, 1.25f, 0f, 100f)]
    public void TheBoxIsCentredAtTheLargestScaleThatFits(int width, int height, float scale, float left, float top)
    {
        Assert.Equal(scale, FrontEndBox.Scale(width, height));
        FrontEndPoint corner = FrontEndBox.ToUnits(left, top, width, height);
        Assert.Equal((0f, 0f), (corner.X, corner.Y));
        FrontEndPoint far = FrontEndBox.ToUnits(left + 640 * scale, top + 480 * scale, width, height);
        Assert.Equal(640f, far.X, 2); Assert.Equal(480f, far.Y, 2);
    }

    [Fact]
    public void TheTopKeepersHeaderUsesTheTwentyPointFontAndItsRowsTheFourteenPoint()
    {
        var headerFont = new BitmapFont(20, Font.Glyphs);
        var bodyFont = new BitmapFont(14, Font.Glyphs);
        var sources = new Sources();
        sources.FontOverrides.Add(new FrontEndFont(FrontEndFontFamily.FrontEnd, 20), headerFont);
        sources.FontOverrides.Add(new FrontEndFont(FrontEndFontFamily.FrontEnd, 14), bodyFont);
        FrontEndSession session = Session();
        var map = new CampaignMapController(session, new CampaignProfile(), false,
            _ => throw new InvalidOperationException(), [new HiScoreEntry(123456, "ROW_NAME", "ROW_LEVEL")]);
        using FrontEndMenuHud hud = Menu(session, sources, map);
        hud.Sync();
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(4)), true), 0, 0);   // Main to Extras
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        session.Update(TimeSpan.FromSeconds(3));   // the station's path plays out
        hud.Sync();
        Assert.Equal(FrontEndPage.Extras, hud.Model.Page);
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(19)), true), 0, 0);   // Extras to HighScores
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        HudDraw[] draws = Draws(hud);
        Assert.Equal(FrontEndPage.HighScores, hud.ShownPage);

        string TextOf(HudDraw draw)
        {
            return string.Concat(draw.Image.Label!.Geometry.Glyphs.Select(g => g.Character));
        }

        IEnumerable<HudDraw> labels = draws.Where(d => d.Image.Label is not null && d.Image.Variant == HudImageVariant.None);
        string[] headers = ["T80", "T82", "T2042", "T83"];
        foreach (string header in headers)
        {
            HudDraw draw = Assert.Single(labels, d => TextOf(d) == header);
            Assert.Same(headerFont, draw.Image.Label!.Font);
        }

        string[] bodies = ["1", "123456", "ROW_LEVEL", "ROW_NAME"];
        foreach (string body in bodies)
        {
            HudDraw draw = Assert.Single(labels, d => TextOf(d) == body);
            Assert.Same(bodyFont, draw.Image.Label!.Font);
        }
    }

    [Theory]
    [InlineData("T80", 400f)]
    [InlineData("T82", 1044f)]
    [InlineData("T2042", 1328f)]
    [InlineData("T83", 1640f)]
    [InlineData("1", 460f)]
    [InlineData("123456", 1008f)]
    [InlineData("ROW_LEVEL", 1304f)]
    [InlineData("ROW_NAME", 1640f)]
    public void TopKeepersColumnsUseTheNativeCoordinatesAndAlignment(string text, float expectedLeft)
    {
        var headerFont = new BitmapFont(20, Font.Glyphs);
        var bodyFont = new BitmapFont(14, Font.Glyphs);
        var sources = new Sources();
        sources.FontOverrides.Add(new FrontEndFont(FrontEndFontFamily.FrontEnd, 20), headerFont);
        sources.FontOverrides.Add(new FrontEndFont(FrontEndFontFamily.FrontEnd, 14), bodyFont);
        FrontEndSession session = Session();
        var map = new CampaignMapController(session, new CampaignProfile(), false,
            _ => throw new InvalidOperationException(), [new HiScoreEntry(123456, "ROW_NAME", "ROW_LEVEL")]);
        using FrontEndMenuHud hud = Menu(session, sources, map);
        hud.Sync();
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(4)), true), 0, 0);
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        session.Update(TimeSpan.FromSeconds(3));
        hud.Sync();
        Assert.Equal(FrontEndPage.Extras, hud.Model.Page);
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(19)), true), 0, 0);
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        Assert.Equal(FrontEndPage.HighScores, hud.ShownPage);
        HudDraw[] draws = Draws(hud);

        string TextOf(HudDraw draw)
        {
            return string.Concat(draw.Image.Label!.Geometry.Glyphs.Select(g => g.Character));
        }

        HudDraw selected = Assert.Single(draws, draw => draw.Image.Label is not null
            && draw.Image.Variant == HudImageVariant.None && TextOf(draw) == text);
        // Native 640-unit columns, with the fixture's 3-unit advance and four virtual units per unit.
        Assert.Equal(expectedLeft, selected.Rect.X);
    }

    [Theory]
    [InlineData(7u, "7", 15, 12f, false)]
    [InlineData(12345u, "12345", 15, 0f, false)]
    [InlineData(123456u, "123456", 18, 0f, false)]
    [InlineData(123456u, "123456", 18, 0f, true)]
    public void TopKeepersNumbersUseSpacePaddedMinimumWidths(
        uint score, string visibleDigits, int expectedScoreAdvance, float expectedScoreInkOffset, bool fullTable)
    {
        int rowCount = fullTable ? 10 : 1;
        HiScoreEntry[] entries = [.. Enumerable.Range(0, rowCount)
            .Select(i => new HiScoreEntry(score + (uint)i, "ROW_NAME_" + i, "ROW_LEVEL_" + i))];
        FrontEndSession session = Session();
        var map = new CampaignMapController(session, new CampaignProfile(), false,
            _ => throw new InvalidOperationException(), entries);
        using FrontEndMenuHud hud = Menu(session, campaign: map);
        hud.Sync();
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(4)), true), 0, 0);
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        session.Update(TimeSpan.FromSeconds(3));
        hud.Sync();
        Assert.Equal(FrontEndPage.Extras, hud.Model.Page);
        hud.Advance(Centre(hud.LabelInkBounds(new FrontEndWidgetId(19)), true), 0, 0);
        hud.Advance(new FrontEndPointer(-100, -100, false), 0, 0);
        Assert.Equal(FrontEndPage.HighScores, hud.ShownPage);
        HudDraw[] draws = Draws(hud);

        string TextOf(HudDraw draw)
        {
            return string.Concat(draw.Image.Label!.Geometry.Glyphs.Select(g => g.Character));
        }

        HudLabel NumericLabel(string digits)
        {
            return Assert.Single(draws, draw => draw.Image.Label is not null
                && draw.Image.Variant == HudImageVariant.None && TextOf(draw) == digits).Image.Label!;
        }

        HudLabel rating = NumericLabel(visibleDigits);
        Assert.Equal(expectedScoreAdvance, rating.Geometry.Advance);
        Assert.Equal(expectedScoreInkOffset, rating.Geometry.InkBounds.X);

        if (fullTable)
        {
            HudLabel tenthRank = NumericLabel("10");
            Assert.Equal(6, tenthRank.Geometry.Advance);
            Assert.Equal(0f, tenthRank.Geometry.InkBounds.X);
        }

        HudLabel firstRank = NumericLabel("1");
        Assert.Equal(6, firstRank.Geometry.Advance);
        Assert.Equal(3f, firstRank.Geometry.InkBounds.X);
    }
}
