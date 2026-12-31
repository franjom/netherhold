// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Media;

namespace DK2.Presentation;

/// <summary>A widget's sound slot: the record number of the GUI sound table <c>0x006AC8C4</c>
/// (docs/research/sound-effects-interface.md section 1), copied from the widget record's <c>+0x4C</c>. Zero is the
/// table's silent record.</summary>
public enum GuiSoundSlot : byte
{
    None = 0, TabRooms = 1, TabSpells = 2, TabWorkshop = 3, TabCreature = 4, Icon = 5, IconLarge = 6, Size = 7,
    /// <summary>The minimap's corners and its map: Query, Sell, Options, the magnifier (widgets <c>0x00690E88</c> to <c>0x00690FC8</c>).</summary>
    Query = 8, Sell = 9, Options = 10, Zoom = 11, Minimap = 12,
    /// <summary><c>gui_button_default</c>: the page arrows of the Rooms, Spells and Workshop panels and the creature strip.</summary>
    Default = 14,
    /// <summary><c>options</c>: an in-game slider (thumb 16, left part 17, right part 18).</summary>
    OptionsSlider = 16,
    /// <summary><c>options</c>: an in-game text row (navigation, value), and the second graphics slider's thumb.</summary>
    OptionsRow = 21,
    /// <summary><c>options</c>: an in-game list and its child scroll bar (thumb 22, up part 25, down part 26).</summary>
    OptionsList = 22,
    /// <summary><c>options</c>: an in-game page's Continue and Back, and the tick of the query details.</summary>
    OptionsExit = 23,
    /// <summary><c>object_fe_parchment</c>: every front-end slider but Speech, and the Movies and results scroll bars.</summary>
    Parchment = 27,
}

/// <summary>Which part of a slider or scroll bar a press takes: the table entry asked is the widget's slot plus the
/// part (<c>Gui_PlayWidgetSound</c> <c>0x0052CAD0</c>; slider <c>0x00529510</c> uses 0 to 2, scroll bar <c>0x00528B20</c>
/// 0, 3 and 4). A plain button is part 0.</summary>
public enum GuiSoundPart : byte { Thumb = 0, Left = 1, Right = 2, Up = 3, Down = 4 }

public static class GuiSoundSlots
{
    /// <summary>The release sound most records carry; it has no samples in any shipped GUI category, so every release is
    /// silent in practice. Asked anyway, as DK2 asks it.</summary>
    public const uint ReleaseSound = 0x136;

    /// <summary>The category the table names for record <paramref name="record"/>; record 0 has none, so a request in it plays nothing.</summary>
    public static SoundCategory CategoryOf(GuiSoundSlot record)
    {
        return (byte)record switch
        {
            1 => new SoundCategory("gui_button_tab_rooms"),
            2 => new SoundCategory("gui_button_tab_spells"),
            3 => new SoundCategory("gui_button_tab_workshop"),
            4 => new SoundCategory("gui_button_tab_creature"),
            5 => new SoundCategory("gui_button_icon"),
            6 => new SoundCategory("gui_button_icon_large"),
            7 => new SoundCategory("gui_button_size"),
            8 => new SoundCategory("gui_button_info"),
            9 => new SoundCategory("gui_sell"),
            10 => new SoundCategory("gui_button_options"),
            11 => new SoundCategory("gui_button_zoom"),
            12 => new SoundCategory("gui_minimap"),
            13 => new SoundCategory("gui_message_bar"),
            14 => new SoundCategory("gui_button_default"),
            15 => new SoundCategory("gui_button_tab_new_combat"),
            >= 16 and <= 26 => new SoundCategory("options"),
            32 => SoundCategory.FrontEnd,
            >= 27 and <= 36 => SoundCategory.FrontEndClick,
            _ => SoundCategory.None,
        };
    }

    /// <summary>Record <paramref name="record"/>'s press sound (<c>+0x28</c>), 0 for none.</summary>
    public static uint PressOf(int record)
    {
        return record switch
        {
            >= 1 and <= 12 or 14 => 0x104,
            16 or 27 => 0x304,
            >= 17 and <= 20 => 0x306u + (uint)(record - 17),
            21 => 0x30A,
            22 => 0x30B,
            23 => 0x30D,
            24 => 0x30E,
            25 => 0x341,
            26 => 0x33C,
            >= 28 and <= 31 => 0x306u + (uint)(record - 28),
            32 => 0x30A,
            >= 33 and <= 36 => 0x30Bu + (uint)(record - 33),
            _ => 0,
        };
    }

    /// <summary>Record <paramref name="record"/>'s release sound (<c>+0x2C</c>), 0 for none: <see cref="ReleaseSound"/> on
    /// the GUI buttons but slot 7, <c>0x305</c> on the two slider thumbs, nothing elsewhere.</summary>
    public static uint ReleaseOf(int record)
    {
        return record switch
        {
            >= 1 and <= 6 or >= 8 and <= 12 or 14 => ReleaseSound,
            16 or 27 => 0x305,
            _ => 0,
        };
    }

    /// <summary>The press a widget with <paramref name="slot"/> asks for <paramref name="part"/>: entry slot plus part, handle
    /// 0, nonpositional. Null for slot 0 or an entry with no press (<c>0x0052BDF6</c>, <c>0x0052CAD0</c>).</summary>
    public static SoundRequest? Press(GuiSoundSlot slot, GuiSoundPart part = GuiSoundPart.Thumb)
    {
        return Request(slot, part, PressOf((byte)slot + (byte)part));
    }

    /// <summary>The release of the same entry; null where it has none.</summary>
    public static SoundRequest? Release(GuiSoundSlot slot, GuiSoundPart part = GuiSoundPart.Thumb)
    {
        return Request(slot, part, ReleaseOf((byte)slot + (byte)part));
    }

    private static SoundRequest? Request(GuiSoundSlot slot, GuiSoundPart part, uint sound)
    {
        return slot == GuiSoundSlot.None || sound == 0 ? null
            : new SoundRequest(CategoryOf((GuiSoundSlot)((byte)slot + (byte)part)), new SoundId(sound));
    }

    /// <summary>Adds <paramref name="request"/> when there is one.</summary>
    public static void AddIfAny(this SoundRequests requests, SoundRequest? request)
    {
        if (request is SoundRequest sound)
        {
            requests.Add(sound);
        }
    }

    /// <summary>The tab of a bottom-panel category (tabs carry slots 1 to 4: Rooms, Spells, Workshop, Creatures).</summary>
    public static GuiSoundSlot OfTab(BottomPanelCategory category)
    {
        return category switch
        {
            BottomPanelCategory.Rooms => GuiSoundSlot.TabRooms,
            BottomPanelCategory.Spells => GuiSoundSlot.TabSpells,
            BottomPanelCategory.Workshop => GuiSoundSlot.TabWorkshop,
            BottomPanelCategory.Creatures => GuiSoundSlot.TabCreature,
            _ => GuiSoundSlot.None,
        };
    }

    /// <summary>An in-game Options page widget's slot (menus 25 to 32, record <c>+0x4C</c>): rows 21, sliders 16, the key list
    /// 22, Continue and Back 23, labels and titles 0. The records' exceptions: the Root page's Controls row (menu 25 index 3,
    /// <c>0x00694CF8</c>) and Advanced Sound's Back (menu 28 index 1, <c>0x00695A68</c>) are 0, and the second graphics slider
    /// (menu 26 index 8, <c>0x00695108</c>) is 21.</summary>
    public static GuiSoundSlot OfOptionsWidget(InGameOptionsPage page, InGameOptionsWidget widget)
    {
        ArgumentNullException.ThrowIfNull(widget);
        if (page == InGameOptionsPage.Root && widget.NativeIndex == 3 || page == InGameOptionsPage.AdvancedSound && widget.NativeIndex == 1)
        {
            return GuiSoundSlot.None;
        }

        if (page == InGameOptionsPage.Graphics && widget.NativeIndex == 8)
        {
            return GuiSoundSlot.OptionsRow;
        }

        return widget.Kind switch
        {
            InGameOptionsWidgetKind.Navigate or InGameOptionsWidgetKind.Value or InGameOptionsWidgetKind.Unavailable => GuiSoundSlot.OptionsRow,
            InGameOptionsWidgetKind.Slider => GuiSoundSlot.OptionsSlider,
            InGameOptionsWidgetKind.KeyboardList => GuiSoundSlot.OptionsList,
            InGameOptionsWidgetKind.Continue or InGameOptionsWidgetKind.Back => GuiSoundSlot.OptionsExit,
            _ => GuiSoundSlot.None,
        };
    }
}
