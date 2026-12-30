// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>What stops while the window has no focus (0x00526654-0x00526666, 0x005108F0; Q2426).</summary>
public sealed class WindowFocusTests
{
    [Fact]
    public void ASinglePlayerGameStopsWithItsSoundUntilTheFocusReturns()
    {
        var focus = new WindowFocus(unattended: false);
        Assert.False(focus.StopsGame(GameMode.Campaign));

        focus.Changed(focused: false);
        Assert.True(focus.PausesSound);
        Assert.True(focus.StopsGame(GameMode.Campaign));
        Assert.True(focus.StopsGame(GameMode.Skirmish));

        focus.Changed(focused: true);
        Assert.False(focus.PausesSound);
        Assert.False(focus.StopsGame(GameMode.Campaign));
    }

    [Fact]
    public void ANetworkGameGoesOnButIsSilent()
    {
        var focus = new WindowFocus(unattended: false);
        focus.Changed(focused: false);
        Assert.True(focus.PausesSound);
        Assert.False(focus.StopsGame(GameMode.Multiplayer));
    }

    [Fact]
    public void AnUnattendedRunNeverStops()
    {
        var focus = new WindowFocus(unattended: true);
        focus.Changed(focused: false);
        Assert.False(focus.PausesSound);
        Assert.False(focus.StopsGame(GameMode.Campaign));
    }
}
