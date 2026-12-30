// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>Which points are a panel's (0x0052C0A0): the whole rectangle of each visible menu, its bare stone included. No shipped
/// menu sets the flag at +0x66 that would let a press beside the widgets through (0x0052C1F3).</summary>
public sealed class HudPanelAreaTests
{
    private const float Wide = 1920f * 16 / 9;
    private static readonly HudScreen FullHd = new HudScreen(1920, 1080);

    /// <summary>Menus 18, 39 and 43 (tabs, messages, Battle tab) at y 1460, 1 to 4 and 41 (categories, Reaper) from y 1600 down.</summary>
    [Theory]
    [InlineData(BottomPanelCategory.Rooms)]
    [InlineData(BottomPanelCategory.Creatures)]
    public void TheBottomPanelTakesItsMenusWhole(BottomPanelCategory category)
    {
        BottomPanelHud hud = Panel();
        hud.SelectCategory(category);
        hud.Build(Wide, 0, new HudFrame());
        Assert.True(hud.ContainsPointer(604, 1470));      // between two tabs
        Assert.True(hud.ContainsPointer(1500, 1500));     // beside the message icons
        Assert.True(hud.ContainsPointer(Wide - 100, 1500));   // beside the Battle tab
        Assert.True(hud.ContainsPointer(Wide - 10, 1700));    // the stone right of the Reaper
        Assert.True(hud.ContainsPointer(Wide - 200, 1900));   // and below it
        Assert.False(hud.ContainsPointer(1500, 1459));
        Assert.True(hud.ContainsPointer(480, 1650));      // beside a page arrow's hit strip
        Assert.True(hud.ContainsPointer(1500, 1700));     // bare stone
        Assert.True(hud.ContainsPointer(1500, 1910));
        Assert.False(hud.ContainsPointer(471, 1700));
    }

    /// <summary>Collapsed, only menus 18, 39 and 43 are left, at y 1772 (0x0041719B).</summary>
    [Fact]
    public void ACollapsedPanelTakesItsStripOnly()
    {
        BottomPanelHud hud = Panel();
        hud.SelectCategory(BottomPanelCategory.Rooms);
        hud.Build(Wide, 0, new HudFrame());
        Assert.True(hud.PointerDown(1030, 1500, 0));      // Resize
        Assert.True(hud.PointerUp(1030, 1500, 0, false, false, false));
        Assert.True(hud.Collapsed);
        hud.Build(Wide, 0, new HudFrame());
        Assert.False(hud.ContainsPointer(1500, 1771));
        Assert.False(hud.ContainsPointer(Wide - 100, 1700));
        Assert.True(hud.ContainsPointer(1500, 1773));
        Assert.True(hud.ContainsPointer(Wide - 10, 1800));
    }

    /// <summary>Menu 21 is (0,20) 1020 x 88: the strip's first 20 units and what hangs below it are the world's.</summary>
    [Theory]
    [InlineData(10, 60, true)]
    [InlineData(520, 60, true)]
    [InlineData(1018, 107, true)]
    [InlineData(1021, 60, false)]
    [InlineData(300, 10, false)]
    [InlineData(60, 109, false)]
    public void TheResourceStripTakesItsMenuWhole(float x, float y, bool taken)
    {
        Assert.Equal(taken, new KeeperResourceHud().ContainsPointer(FullHd, x, y));
    }

    /// <summary>The Heart's art hangs below its menu, which cuts its widget off (0x0052C1D2 to 0x0052C1E4).</summary>
    [Theory]
    [InlineData(107, KeeperResourceKind.Heart)]
    [InlineData(109, KeeperResourceKind.None)]
    public void AResourceWidgetEndsAtItsMenusEdge(float y, KeeperResourceKind expected)
    {
        Assert.Equal(expected, new KeeperResourceHud().ResourceAt(FullHd, 60, y));
    }

    private sealed class Art : IBottomPanelArt
    {
        public string? Icon(BottomPanelChoiceKey key) { return "icon"; }
        public string Text(uint id) { return ""; }
    }

    private static BottomPanelHud Panel()
    {
        return new BottomPanelHud(new Art(), new BottomPanelView(new GameDatabase([], [], [], new GlobalVariables()), PlayerIds.FirstKeeper, (_, name) => name));
    }
}
