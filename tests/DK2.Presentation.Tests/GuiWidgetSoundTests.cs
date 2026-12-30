// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Data.Settings;

namespace DK2.Presentation.Tests;

/// <summary>The GUI sound table's slot-plus-part entries and the in-game Options presses that ask them
/// (docs/research/sound-effects-interface.md section 1).</summary>
public sealed class GuiWidgetSoundTests
{
    private static (string Category, uint Id)? Of(SoundRequest? request)
    {
        return request is SoundRequest r ? (r.Category.Name, r.Id.Value) : null;
    }

    private static (string, uint)[] Pending(SoundRequests requests)
    {
        return [.. requests.Pending.Select(r => (r.Category.Name, r.Id.Value))];
    }

    // Gui_PlayWidgetSound (0x0052CAD0) asks entry slot + part: a slot-16 slider's arrows are entries 17 and 18, a slot-22
    // list's scroll bar arrows 25 and 26, a slot-27 front-end slider's and scroll bar's 28 to 31.
    [Theory]
    [InlineData(GuiSoundSlot.OptionsSlider, GuiSoundPart.Thumb, "options", 0x304u)]
    [InlineData(GuiSoundSlot.OptionsSlider, GuiSoundPart.Left, "options", 0x306u)]
    [InlineData(GuiSoundSlot.OptionsSlider, GuiSoundPart.Right, "options", 0x307u)]
    [InlineData(GuiSoundSlot.OptionsRow, GuiSoundPart.Thumb, "options", 0x30Au)]
    [InlineData(GuiSoundSlot.OptionsRow, GuiSoundPart.Left, "options", 0x30Bu)]
    [InlineData(GuiSoundSlot.OptionsRow, GuiSoundPart.Right, "options", 0x30Du)]
    [InlineData(GuiSoundSlot.OptionsList, GuiSoundPart.Thumb, "options", 0x30Bu)]
    [InlineData(GuiSoundSlot.OptionsList, GuiSoundPart.Up, "options", 0x341u)]
    [InlineData(GuiSoundSlot.OptionsList, GuiSoundPart.Down, "options", 0x33Cu)]
    [InlineData(GuiSoundSlot.OptionsExit, GuiSoundPart.Thumb, "options", 0x30Du)]
    [InlineData(GuiSoundSlot.Parchment, GuiSoundPart.Left, "object_fe_parchment", 0x306u)]
    [InlineData(GuiSoundSlot.Parchment, GuiSoundPart.Right, "object_fe_parchment", 0x307u)]
    [InlineData(GuiSoundSlot.Parchment, GuiSoundPart.Up, "object_fe_parchment", 0x308u)]
    [InlineData(GuiSoundSlot.Parchment, GuiSoundPart.Down, "object_fe_parchment", 0x309u)]
    [InlineData(GuiSoundSlot.Default, GuiSoundPart.Thumb, "gui_button_default", 0x104u)]
    [InlineData(GuiSoundSlot.Size, GuiSoundPart.Thumb, "gui_button_size", 0x104u)]
    public void APressAsksTheEntryAtSlotPlusPart(GuiSoundSlot slot, GuiSoundPart part, string category, uint id)
    {
        Assert.Equal((category, id), Of(GuiSoundSlots.Press(slot, part)));
    }

    [Fact]
    public void OnlyTheSliderThumbsAndTheGuiButtonsHaveAReleaseAndSlotZeroAsksNothing()
    {
        Assert.Equal(("options", 0x305u), Of(GuiSoundSlots.Release(GuiSoundSlot.OptionsSlider)));
        Assert.Equal(("gui_button_default", GuiSoundSlots.ReleaseSound), Of(GuiSoundSlots.Release(GuiSoundSlot.Default)));
        Assert.Null(GuiSoundSlots.Release(GuiSoundSlot.Size));
        Assert.Null(GuiSoundSlots.Release(GuiSoundSlot.OptionsRow));
        Assert.Null(GuiSoundSlots.Release(GuiSoundSlot.OptionsSlider, GuiSoundPart.Left));
        Assert.Null(GuiSoundSlots.Press(GuiSoundSlot.None));
        Assert.Null(GuiSoundSlots.Press((GuiSoundSlot)13));
    }

    // The records' slots by kind, and their three exceptions (menu 25 index 3, menu 28 index 1, menu 26 index 8).
    [Theory]
    [InlineData(InGameOptionsPage.Root, 1, GuiSoundSlot.OptionsRow)]
    [InlineData(InGameOptionsPage.Root, 3, GuiSoundSlot.None)]
    [InlineData(InGameOptionsPage.Root, 5, GuiSoundSlot.OptionsExit)]
    [InlineData(InGameOptionsPage.Root, 0, GuiSoundSlot.None)]
    [InlineData(InGameOptionsPage.Graphics, 2, GuiSoundSlot.OptionsSlider)]
    [InlineData(InGameOptionsPage.Graphics, 8, GuiSoundSlot.OptionsRow)]
    [InlineData(InGameOptionsPage.Graphics, 4, GuiSoundSlot.OptionsRow)]
    [InlineData(InGameOptionsPage.AdvancedSound, 1, GuiSoundSlot.None)]
    [InlineData(InGameOptionsPage.Keyboard, 1, GuiSoundSlot.OptionsList)]
    [InlineData(InGameOptionsPage.Keyboard, 3, GuiSoundSlot.OptionsExit)]
    public void EachOptionsWidgetCarriesItsRecordsSlot(InGameOptionsPage page, int index, GuiSoundSlot slot)
    {
        InGameOptionsWidget widget = ClassicGameOptionsLayout.ForPage(page).Single(w => w.NativeIndex == index);
        Assert.Equal(slot, GuiSoundSlots.OfOptionsWidget(page, widget));
    }

    private static (GameOptionsHud Hud, OptionsPagesController Settings) Open(bool shadows = false)
    {
        var controls = new ClassicHudControls(); controls.Apply(ClassicHudAction.ToggleOptions);
        var settings = new OptionsPagesController(new GameSettings()) { CreatureShadowsSupported = shadows };
        var hud = new GameOptionsHud(new InGameOptionsController(controls, settings), id => "AA",
            _ => new BitmapFont(10, [new BitmapGlyph('A', 2, 2, 0, 0, 3, [15, 15, 15, 15])]), scan => "K");
        hud.Show(true);
        return (hud, settings);
    }

    private static void Build(GameOptionsHud hud)
    {
        hud.Build(new HudScreen(1920, 1080), default, new HudFrame(), 0);
    }

    [Fact]
    public void ARowPressAsks30AAndTheSilentControlsRowAsksNothing()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        Build(hud);
        HudRect controls = hud.WidgetRect(3)!.Value;
        Assert.True(hud.PointerDown(controls.X + 1, controls.Y + 1, 0));
        Assert.Empty(settings.Sounds.Pending);
        Assert.Equal(InGameOptionsPage.Controls, hud.Model.Page);

        Build(hud);
        HudRect back = hud.WidgetRect(17)!.Value;
        Assert.True(hud.PointerDown(back.X + 1, back.Y + 1, 0));
        Assert.Equal([("options", 0x30Du)], Pending(settings.Sounds));
        settings.Sounds.Clear();

        Build(hud);
        HudRect graphics = hud.WidgetRect(1)!.Value;
        Assert.True(hud.PointerDown(graphics.X + 1, graphics.Y + 1, 0));
        Assert.Equal([("options", 0x30Au)], Pending(settings.Sounds));
    }

    // A slot-16 slider: its thumb 0x304 at the grab and 0x305 at the release, a track press beside the thumb 0x306 or 0x307,
    // the arrows likewise. The gamma slider (126) has no test sound of its own in game.
    [Fact]
    public void ASlidersThumbTrackAndArrowsAskTheirParts()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        Build(hud);
        HudRect track = hud.SliderRect(126)!.Value;
        settings.SetWidget(126, settings.Range(126).Minimum);
        Build(hud);
        float bar = track.X + track.Height;
        Assert.True(hud.PointerDown(track.X + track.Width - track.Height - 2, track.Y + 1, 0));   // the bar right of the thumb
        hud.PointerUp();
        Assert.Equal([("options", 0x307u)], Pending(settings.Sounds));
        settings.Sounds.Clear();

        Build(hud);   // the thumb is still near the left end
        Assert.True(hud.PointerDown(bar + track.Height / 2, track.Y + 1, 0));
        hud.PointerUp();
        Assert.Equal([("options", 0x304u), ("options", 0x305u)], Pending(settings.Sounds));
        settings.Sounds.Clear();

        Build(hud);
        Assert.True(hud.PointerDown(track.X + track.Height / 2, track.Y + 1, 0));   // the left arrow
        hud.PointerUp();
        Assert.Equal([("options", 0x306u)], Pending(settings.Sounds));
        settings.Sounds.Clear();

        Build(hud);
        Assert.True(hud.PointerDown(track.X + track.Width - track.Height / 2, track.Y + 1, 0));   // the right arrow
        hud.PointerUp();
        Assert.Equal([("options", 0x307u)], Pending(settings.Sounds));
        settings.Sounds.Clear();

        // The bar left of the thumb's left edge is part 1 (0x00529510 compares with +0x90), wherever the thumb sits.
        settings.SetWidget(126, settings.Range(126).Maximum);
        Build(hud);
        Assert.True(hud.PointerDown(track.X + track.Width - 2 * track.Height - 1, track.Y + 1, 0));
        hud.PointerUp();
        Assert.Equal([("options", 0x306u)], Pending(settings.Sounds));
    }

    // The second graphics slider (128) is slot 21: its thumb asks 0x30A and nothing at the release.
    [Fact]
    public void TheShadowSliderUsesTheRowSlotWithNoThumbRelease()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open(shadows: true);
        hud.Model.Navigate(InGameOptionsPage.Graphics);
        settings.SetWidget(128, 0);
        Build(hud);
        HudRect track = hud.SliderRect(128)!.Value;
        Assert.True(hud.PointerDown(track.X + track.Height * 1.5f, track.Y + 1, 0));   // the thumb at the bar's left end
        hud.PointerUp();
        Assert.Equal([("options", 0x30Au)], Pending(settings.Sounds));
    }

    // The key list (slot 22): its arrows ask 0x341 (up) and 0x33C (down), once per press however long it is held.
    [Fact]
    public void TheKeyListsArrowsAsk341And33COncePerPress()
    {
        (GameOptionsHud hud, OptionsPagesController settings) = Open();
        hud.Model.Navigate(InGameOptionsPage.Controls);
        hud.Model.Navigate(InGameOptionsPage.Keyboard);
        FrontEndRect bounds = ClassicGameOptionsLayout.ForPage(InGameOptionsPage.Keyboard).Single(w => w.Kind == InGameOptionsWidgetKind.KeyboardList).Bounds;
        Build(hud);
        var down = new HudRect((bounds.X + bounds.Width) * 2.5f, (bounds.Y + bounds.Height - 25.6f) * 2.5f, 64, 64);
        Assert.True(hud.PointerDown(down.X + 1, down.Y + 1, 0));
        Build(hud); Build(hud);
        hud.PointerUp();
        Assert.Equal([("options", 0x33Cu)], Pending(settings.Sounds));
        settings.Sounds.Clear();

        Build(hud);
        var up = new HudRect((bounds.X + bounds.Width) * 2.5f, bounds.Y * 2.5f, 64, 64);
        Assert.True(hud.PointerDown(up.X + 1, up.Y + 1, 0));
        hud.PointerUp();
        Assert.Equal([("options", 0x341u)], Pending(settings.Sounds));
        settings.Sounds.Clear();

        // A press on the list itself is the list widget's generic press: 0x30B.
        Build(hud);
        Assert.True(hud.PointerDown(bounds.X * 2.5f + 4, bounds.Y * 2.5f + 4, 0));
        Assert.Equal([("options", 0x30Bu)], Pending(settings.Sounds));
    }
}
