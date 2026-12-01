// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Data.Campaign;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class PetDungeonLaunchTests
{
    [InstallFact]
    public void ShippedMpdBriefingsUseTheirOwnMapNamesAndLeaveTheCampaignLoaderIntact()
    {
        for (byte value = 1; value <= PetDungeonProgression.SelectableLevelCount; value++)
        {
            var level = new PetDungeonLevelId(value);
            CampaignBriefing briefing = CampaignBriefingLoader.LoadPetDungeon(Dk2InstallGate.Path, level);
            Assert.Equal(CampaignSlot.None, briefing.Slot);
            Assert.False(string.IsNullOrWhiteSpace(briefing.Name));
            Assert.Equal("Obj_Shots/mpd" + value + "-0", FrontEndBriefingImages.ShotArtName(level.LevelName, CampaignObjectiveShot.First));
        }
        CampaignBriefing campaign = CampaignBriefingLoader.Load(Dk2InstallGate.Path, new CampaignSlot(1));
        Assert.Equal(new CampaignSlot(1), campaign.Slot);
        Assert.Equal("Obj_Shots/level1-0", FrontEndBriefingImages.ShotArtName(campaign.Slot, CampaignObjectiveShot.First));
    }

    /// <summary>The six official choices are widgets 0x21B..0x220 (0x00541DF0), first to sixth; Back and the user-level
    /// choice 0x231 select no official level.</summary>
    [Theory]
    [InlineData(539, "mpd1")] [InlineData(540, "mpd2")] [InlineData(541, "mpd3")]
    [InlineData(542, "mpd4")] [InlineData(543, "mpd5")] [InlineData(544, "mpd6")]
    public void EachOfficialChoiceWidgetSelectsItsOwnLevel(int widget, string level)
    {
        Assert.True(PetDungeonWidgets.IsLevel(widget));
        Assert.Equal(level, PetDungeonWidgets.LevelOf(widget).LevelName);
    }

    [Theory]
    [InlineData(PetDungeonWidgets.Back)]
    [InlineData(PetDungeonWidgets.UserLevel)]
    public void BackAndTheUserLevelChoiceAreNoOfficialLevel(int widget)
    {
        Assert.False(PetDungeonWidgets.IsLevel(widget));
        Assert.Throws<ArgumentOutOfRangeException>(() => PetDungeonWidgets.LevelOf(widget));
    }

    [Fact]
    public void NativePetDungeonResultsAreAFrontEndSession()
    {
        Assert.True(SessionContext.StartedFromFrontEnd(GameSessionMode.MyPetDungeon, FrontEndPage.PetDungeonResults));
        Assert.False(SessionContext.StartedFromFrontEnd(GameSessionMode.MyPetDungeon, FrontEndPage.PetDungeon));
        Assert.False(SessionContext.StartedFromFrontEnd(GameSessionMode.Campaign, FrontEndPage.PetDungeonResults));
    }

    [Fact]
    public void OfficialSelectionPreparesBriefingBackIsDirectAndGoRequestsModeFour()
    {
        var session = new FrontEndSession(_ => [new KcsFrame(0, 0, -3, new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000)]);
        session.Update(TimeSpan.Zero);
        session.Update(TimeSpan.Zero);
        var store = new CampaignProfileStore(null, () => new DateTime(2026, 11, 30));
        CampaignProfile original = store.Adopt(new CampaignProfile { LevelNumber = 8, TransferCreatureId = 9, LastPetDungeonEvilRating = 99 });
        var mpd = new FrontEndPetDungeonController(session, store,
            id => new CampaignBriefing(CampaignSlot.None, id.LevelName, "tag", "goal", []));
        using var menu = new FrontEndMenuController(session, _ => new FrontEndRect(0, 0, 10, 10));
        menu.SetPetDungeon(mpd);
        Assert.True(menu.Activate(new FrontEndWidgetId(1)));
        Assert.True(menu.Activate(new FrontEndWidgetId(8)));
        Assert.False(menu.Activate(new FrontEndWidgetId(539)));
        session.Update(TimeSpan.FromSeconds(1));
        Assert.Equal(FrontEndPage.PetDungeon, menu.Page);
        Assert.False(menu.Activate(new FrontEndWidgetId(540)));
        Assert.False(menu.Activate(new FrontEndWidgetId(561)));
        Assert.True(menu.Activate(new FrontEndWidgetId(539)));
        Assert.Equal(FrontEndPage.Briefing, menu.Page);
        Assert.False(session.PathPlaying);
        Assert.Equal("mpd1", menu.BriefingLevelName);
        Assert.Equal(CampaignSlot.None, menu.Briefing!.Slot);
        Assert.Equal((uint)0, store.Profile!.LastPetDungeonEvilRating);
        Assert.Equal(original.LevelNumber, store.Profile.LevelNumber);
        Assert.Equal(original.TransferCreatureId, store.Profile.TransferCreatureId);
        Assert.Same(original.PlayerLevelStatus, store.Profile.PlayerLevelStatus);
        Assert.True(menu.Activate(new FrontEndWidgetId(169)));
        Assert.Equal(FrontEndPage.PetDungeon, menu.Page);
        Assert.Null(mpd.Briefing);
        Assert.False(session.PathPlaying);
        Assert.True(menu.Activate(new FrontEndWidgetId(539)));
        GameSessionRequest? launch = null;
        menu.LaunchRequested += request => launch = request;
        Assert.True(menu.Activate(new FrontEndWidgetId(170)));
        Assert.Equal(GameSessionMode.MyPetDungeon, launch!.Mode);
        Assert.Equal(FrontEndPage.PetDungeonResults, launch.ReturnPage);
        Assert.Equal("mpd1", launch.LevelName);
    }

    [Theory]
    [InlineData(true, false, 1u)]
    [InlineData(false, false, 0u)]
    [InlineData(true, true, 0u)]
    public void OfficialWinOpensTheNextStoredEntryWithoutChangingCampaign(bool won, bool custom, uint next)
    {
        var profile = new CampaignProfile { IsUserPetDungeon = custom, LevelNumber = 8, TransferCreatureId = 9 };
        CampaignProfile result = PetDungeonProgression.RecordResult(profile, new PetDungeonLevelId(1), won);
        Assert.Equal(next, result.PetDungeonLevelsCompleted[1]);
        Assert.Equal(profile.LevelNumber, result.LevelNumber);
        Assert.Equal(profile.TransferCreatureId, result.TransferCreatureId);
        Assert.Same(profile.PlayerLevelStatus, result.PlayerLevelStatus);
        Assert.Equal(0u, profile.PetDungeonLevelsCompleted[1]);
    }

    [Fact]
    public void SixthWinOpensSeventhEntryButNeverAddsASeventhOfficialChoice()
    {
        CampaignProfile result = PetDungeonProgression.RecordResult(new CampaignProfile(), new PetDungeonLevelId(6), true);
        Assert.Equal(1u, result.PetDungeonLevelsCompleted[6]);
        Assert.False(PetDungeonProgression.CanSelect(result, new PetDungeonLevelId(7)));
        Assert.False(PetDungeonProgression.CanSelect(result, PetDungeonLevelId.None));
        Assert.True(PetDungeonProgression.CanSelect(new CampaignProfile { PetDungeonLevelsCompleted = [2, 0, 0, 0, 0, 0, 0] }, new PetDungeonLevelId(1)));
    }
}
