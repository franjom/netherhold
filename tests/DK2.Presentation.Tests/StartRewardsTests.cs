// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;

namespace DK2.Presentation.Tests;

/// <summary>The last level's reward tablets at a level's start (0x0042BC20, 0x0042BC70, the +0x4CDE arm of 0x0042C390).</summary>
public sealed class StartRewardsTests
{
    private static readonly HudScreen Screen = new HudScreen(1920, 1080);

    private static Vector2 Tab(BottomPanelCategory category)
    {
        return new Vector2(100 * (int)category, 1000);
    }

    [Fact]
    public void EachRewardIsNamedAndShrinksFromTheMiddleIntoItsTab()
    {
        var spoken = new List<uint>();
        var rewards = new StartRewards([24, 37, 0, 0, 0]);
        rewards.SpeechRequested += spoken.Add;
        rewards.Start();
        Assert.True(rewards.Update(0, shown: true, linePlaying: false, Screen, Tab));
        Assert.Equal(new uint[] { 1395 }, spoken);
        Assert.InRange(rewards.Tablet.Scale, .7f, .75f);

        double now = 0;
        for (; !rewards.Tablet.Done; now += 10)
        {
            rewards.Update(now, true, linePlaying: true, Screen, Tab);
        }

        float unit = 1080 / TabletDrawList.ReferenceHeight;
        Assert.Equal(0, rewards.Tablet.Scale);
        Assert.Equal(100, rewards.Tablet.X * unit, .01f);
        Assert.Equal(1000, rewards.Tablet.Y * unit, .01f);
        Assert.Equal(24, rewards.Current!.Value.Id);

        rewards.Update(now, true, linePlaying: false, Screen, Tab);
        Assert.Equal(37, rewards.Current!.Value.Id);
        rewards.Update(now + 10, true, linePlaying: false, Screen, Tab);
        Assert.Equal(new uint[] { 1395, 1382 }, spoken);
        for (now += 20; rewards.Current != null; now += 10)
        {
            rewards.Update(now, true, linePlaying: false, Screen, Tab);
        }

        Assert.False(rewards.Update(now, true, linePlaying: false, Screen, Tab));
    }

    // The words at 0x0068EB70, items 0 to 48: 1 rooms, 2 spells, 3 workshop; 0 names no tab, and DK2 then takes the first (0x00426D04).
    [Fact]
    public void EveryItemFliesToTheTabOfItsTable()
    {
        const string table = "0333311212221233231131221231212033233201211132031";
        for (int item = 1; item < table.Length; item++)
        {
            if (table[item] != '0')
            {
                Assert.Equal((item, table[item] - '0'), (item, StartRewards.TabOf((byte)item) switch
                {
                    BottomPanelCategory.Rooms => 1,
                    BottomPanelCategory.Spells => 2,
                    _ => 3,
                }));
            }
        }
    }

    [Fact]
    public void NothingShowsOrSpeaksWhileTheHudIsHidden()
    {
        var spoken = new List<uint>();
        var rewards = new StartRewards([24, 0, 0, 0, 0]);
        rewards.SpeechRequested += spoken.Add;
        rewards.Start();
        for (double now = 0; now < 20_000; now += 100)
        {
            Assert.False(rewards.Update(now, shown: false, linePlaying: false, Screen, Tab));
        }

        Assert.Empty(spoken);
        Assert.True(rewards.Update(20_000, shown: true, linePlaying: false, Screen, Tab));
        Assert.Single(spoken);
        Assert.InRange(rewards.Tablet.Scale, .7f, .75f);
    }

    [Theory]
    [InlineData(24, BottomPanelCategory.Rooms)]
    [InlineData(28, BottomPanelCategory.Spells)]
    [InlineData(36, BottomPanelCategory.Workshop)]
    [InlineData(20, BottomPanelCategory.Workshop)]
    public void AnItemFliesToItsKindsTab(byte item, BottomPanelCategory tab)
    {
        Assert.Equal(tab, StartRewards.TabOf(item));
    }
}
