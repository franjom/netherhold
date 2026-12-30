// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Campaign;
using DK2.Data.Model;
using DK2.Data.Text;
using DK2.TestSupport;

namespace DK2.Data.Tests;

public class CampaignBriefingTests
{
    [InstallFact]
    public void AllPlayableCampaignSlotsUseTheirOwnInstalledBriefingTable()
    {
        string install = Dk2InstallGate.Path;
        foreach (int value in Enumerable.Range(1, 30).Where(i => i != 25))
        {
            var slot = new CampaignSlot(value);
            CampaignBriefing briefing = CampaignBriefingLoader.Load(install, slot);
            Assert.Equal(slot, briefing.Slot);
            Assert.False(string.IsNullOrWhiteSpace(briefing.Name + briefing.Tagline), slot.LevelName);
            LevelDef definition = GameDatabaseLoader.LoadCampaignLevel(install, slot.LevelName!)!;
            string file = BriefingTextTable.FileName(definition.TextTableId)!;
            var strings = Dk2StringTable.Open(Path.Combine(install, "Data", "Text", "Default", file));
            uint nativeResource = slot.IsSecret ? (uint)(1005 + slot.Value) : (uint)(999 + slot.Value);
            Assert.Equal(nativeResource, strings.FileId);
            Assert.Equal(strings.Entries.Single(e => e.Id == 2).Value, briefing.MainObjective);
            Assert.Equal(definition.Flags, briefing.LevelFlags);
            Assert.Equal(slot.IsSecret, briefing.SpeechId == 0);
            Assert.True(slot.Value != 1 || (briefing.SpeechId, briefing.WonSpeechId, briefing.LostSpeechId) == (1200, 1201, 1202));
            Assert.Equal(slot.IsSecret, briefing.WonSpeechId == 0 && briefing.LostSpeechId == 0);
            // The shipped secret levels carry flag 0x20 or 0x40 and the campaign levels neither: one objective
            // shot each in the WAD's Obj_Shots run, two for the rest (front-end-assets.md §1.2).
            Assert.Equal(slot.IsSecret, briefing.IsSecretOrSpecial);
        }
    }

    [Theory]
    [InlineData(0x20)]
    [InlineData(0x40)]
    [InlineData(0x60)]
    public void ASecretOrSpecialLevelQuotesOnlyItsTagline(ushort flags)
    {
        var briefing = new CampaignBriefing(new CampaignSlot(1), "A realm", "A tagline", "An objective",
            Array.Empty<string>(), flags);

        Assert.Equal("\"A tagline\"", briefing.Heading);
    }

    [Fact]
    public void ASecretOrSpecialLevelWithAnEmptyNameStillQuotesOnlyItsTagline()
    {
        var briefing = new CampaignBriefing(new CampaignSlot(1), "", "A tagline", "An objective",
            Array.Empty<string>(), 0x60);

        Assert.Equal("\"A tagline\"", briefing.Heading);
    }

    [Fact]
    public void AnOrdinaryLevelKeepsTheQuotedNameDashTaglineHeading()
    {
        var briefing = new CampaignBriefing(new CampaignSlot(1), "A realm", "A tagline", "An objective",
            Array.Empty<string>());

        Assert.Equal("\"A realm\" - A tagline", briefing.Heading);
    }

    [Fact]
    public void AnOrdinaryLevelWithAnEmptyNameKeepsTheQuotedNameDashTaglineHeading()
    {
        var briefing = new CampaignBriefing(new CampaignSlot(1), "", "A tagline", "An objective",
            Array.Empty<string>());

        Assert.Equal("\"\" - A tagline", briefing.Heading);
    }

    [Fact]
    public void TheHeadingFollowsTheLevelFlagsNotTheSlot()
    {
        var flaggedCampaignSlot = new CampaignBriefing(new CampaignSlot(1), "A realm", "A tagline", "An objective",
            Array.Empty<string>(), 0x20);
        var unflaggedSecretSlot = new CampaignBriefing(new CampaignSlot(26), "A realm", "A tagline", "An objective",
            Array.Empty<string>());

        Assert.Equal("\"A tagline\"", flaggedCampaignSlot.Heading);
        Assert.Equal("\"A realm\" - A tagline", unflaggedSecretSlot.Heading);
    }
}
