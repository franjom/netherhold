// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public class CampaignMapTests
{
    private static FrontEndSession Session()
    {
        var session = new FrontEndSession(_ => new[] { new KcsFrame(0, 0, -3, new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000) });
        session.Update(TimeSpan.Zero); session.Update(TimeSpan.FromSeconds(1));
        return session;
    }

    [Fact]
    public void TheMentorReadsTheBriefingAsItsPageOpensAndStopsWhenItIsLeft()
    {
        FrontEndSession session = Session();
        var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>(), SpeechId: 1200));
        var speech = new List<string>();
        map.SpeechRequested += line => speech.Add(line.Value.ToString());
        map.SpeechStopped += () => speech.Add("stop");
        Assert.True(map.Continue());
        session.Update(TimeSpan.FromSeconds(2));
        Assert.True(map.Select(new CampaignSlot(1)));
        Assert.Equal(["stop"], speech);
        session.Update(TimeSpan.FromSeconds(3));
        Assert.Equal(FrontEndPage.Briefing, session.Page);
        Assert.Equal(["stop", "1200"], speech);
        Assert.True(map.BackToMap());
        Assert.Equal(["stop", "1200", "stop"], speech);
    }

    /// <summary>Q2374: the statistics page speaks the level's second line after a win, else its third (0x0053C7E3-0x0053C81C); its
    /// accept stops the speech (0x00531934-0x00531948).</summary>
    [Theory]
    [InlineData(true, "1201")]
    [InlineData(false, "1202")]
    public void TheMentorSpeaksOnTheStatisticsPageByTheResult(bool won, string line)
    {
        var frame = new KcsFrame(0, 0, -3, new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000);
        KcsFrame[] frames = [frame, frame, frame];
        var session = new FrontEndSession(_ => frames, FrontEndPage.CampaignResults);
        uint[] statistics = [.. new CampaignProfile().PlayerStatistics];
        new LevelStatisticsBlock { LevelWon = won }.ToDwords().CopyTo(statistics, PlayerIds.FirstKeeper * LevelStatisticsBlock.Dwords);
        using var map = new CampaignMapController(session, new CampaignProfile { LevelNumber = 1, PlayerStatistics = statistics }, false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>(), SpeechId: 1200, WonSpeechId: 1201, LostSpeechId: 1202));
        var speech = new List<string>();
        map.SpeechRequested += id => speech.Add(id.Value.ToString());
        map.SpeechStopped += () => speech.Add("stop");
        session.Update(TimeSpan.Zero);
        session.Update(TimeSpan.FromMilliseconds(10));
        Assert.Equal([line], speech);
        session.Update(TimeSpan.FromSeconds(2));
        Assert.True(map.AcceptResults());
        Assert.Equal([line, "stop"], speech);
    }

    [Fact]
    public void PickingCannotBypassLocksAndTheStationFinishesBeforeBriefing()
    {
        FrontEndSession session = Session();
        var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "A realm", "A description", "Keep the Heart alive.", Array.Empty<string>()));
        int saves = 0; map.ProfileChanged += _ => saves++;
        Assert.True(map.Continue());
        Assert.False(map.Select(new CampaignSlot(1)));
        session.Update(TimeSpan.FromSeconds(2));
        Assert.Equal(FrontEndPage.CampaignMap, session.Page);
        Assert.False(map.Select(new CampaignSlot(2)));
        Assert.False(map.Select(new CampaignSlot(25)));
        Assert.True(map.Select(new CampaignSlot(1)));
        Assert.Equal(FrontEndPath.TableToBriefing, session.Path);
        Assert.Null(map.Briefing);
        session.Update(TimeSpan.FromSeconds(3));
        Assert.Equal(FrontEndPage.Briefing, session.Page);
        Assert.Equal(new CampaignSlot(1), map.Briefing!.Slot);
        Assert.Equal(string.Concat((char)34, "A realm", (char)34, " - A description"), map.Briefing.Heading);
        Assert.Equal(1, map.Profile.LevelNumber);
        Assert.Equal(0u, map.Profile.SecretLevelNumber);
        Assert.True(saves > 0);
        Assert.False(map.CanLaunch);
        CampaignSlot launched = CampaignSlot.None;
        map.LaunchRequested += slot => launched = slot;
        Assert.True(map.Launch()); Assert.Equal(new CampaignSlot(1), launched);
        Assert.True(map.BackToMap()); session.Update(TimeSpan.FromSeconds(4));
        Assert.Equal(FrontEndPage.CampaignMap, session.Page);
        Assert.True(map.BackToMenu()); session.Update(TimeSpan.FromSeconds(5));
        Assert.Equal(FrontEndPage.SinglePlayer, session.Page);
    }

    [Fact]
    public void SecretFiveUsesTheStartupGateAndClosedBranchCannotBeHovered()
    {
        FrontEndSession session = Session();
        CampaignProfile p = CampaignProgression.CompleteMap(new CampaignProfile(), new CampaignSlot(6));
        var map = new CampaignMapController(session, p, false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        map.Continue(); session.Update(TimeSpan.FromSeconds(2));
        map.Hover(new CampaignSlot(7)); Assert.Equal(CampaignSlot.None, map.Hovered);
        map.Hover(new CampaignSlot(6)); Assert.Equal(new CampaignSlot(6), map.Hovered);
        Assert.Equal(0xfff, map.MarkerVisual(new CampaignSlot(6)).TexturePhase.Raw);
        Assert.Equal(0x55a, map.LandVisual(new CampaignSlot(6)).TexturePhase.Raw);
        map.Hover(CampaignSlot.None);
        Assert.Equal(0x55a, map.LandVisual(new CampaignSlot(6)).TexturePhase.Raw);
        Assert.False(map.LandVisual(new CampaignSlot(30)).Visible);
        Assert.False(map.Select(new CampaignSlot(30)));
    }
    [Fact]
    public void MenuResetConfirmationCancelsWithoutChangingProgressAndYesStartsANewMap()
    {
        FrontEndSession session = Session();
        CampaignProfile profile = CampaignProgression.CompleteMap(
            CampaignProgression.CompleteMap(new CampaignProfile(), new CampaignSlot(1)), new CampaignSlot(5));
        using var map = new CampaignMapController(session, profile, false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        using var menu = new FrontEndMenuController(session, _ => new FrontEndRect(0, 0, 10, 10), map);
        menu.Activate(new FrontEndWidgetId(1));
        Assert.Equal(FrontEndPage.SinglePlayer, session.Page);
        Assert.True(menu.IsEnabled(menu.Widgets.First(w => w.Id.Value == 567)));
        menu.Activate(new FrontEndWidgetId(6));
        Assert.Equal(FrontEndPage.Dialog, session.Page);
        Assert.Equal(140u, menu.Dialog!.TitleTextId);
        menu.Activate(new FrontEndWidgetId(668));
        Assert.Equal(FrontEndPage.SinglePlayer, session.Page);
        Assert.Equal(CampaignLevelStatus.Won, map.Profile.PlayerLevelStatus[4]);
        menu.Activate(new FrontEndWidgetId(6)); menu.Activate(new FrontEndWidgetId(667));
        session.Update(TimeSpan.FromSeconds(2));
        Assert.Equal(FrontEndPage.CampaignMap, session.Page);
        Assert.Equal(CampaignLevelStatus.Open, map.Profile.PlayerLevelStatus[0]);
        Assert.Equal(CampaignLevelStatus.Locked, map.Profile.PlayerLevelStatus[4]);
        Assert.True(menu.Activate(new FrontEndWidgetId(534)));
    }

    [Fact]
    public void OpenMarkersBlinkAfterTheRouteIntroAndHoldOtherMarkersWhileHovering()
    {
        FrontEndSession session = Session();
        var states = new CampaignLevelStatus[40]; states[0] = states[1] = CampaignLevelStatus.Open;
        using var map = new CampaignMapController(session, new CampaignProfile { PlayerLevelStatus = states }, false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        map.Continue(); session.Update(TimeSpan.FromSeconds(2));
        session.Update(TimeSpan.FromSeconds(2.201)); session.Update(TimeSpan.FromSeconds(2.202));
        Assert.Equal(0xfff, map.MarkerVisual(new CampaignSlot(2)).TexturePhase.Raw);
        map.Hover(new CampaignSlot(1));
        session.Update(TimeSpan.FromSeconds(2.401)); session.Update(TimeSpan.FromSeconds(2.402));
        Assert.Equal(0xfff, map.MarkerVisual(new CampaignSlot(2)).TexturePhase.Raw);
        Assert.True(map.LandVisual(new CampaignSlot(1)).Lift > 0);
        map.Hover(CampaignSlot.None);
        session.Update(TimeSpan.FromSeconds(2.403));
        Assert.Equal(0, map.MarkerVisual(new CampaignSlot(2)).TexturePhase.Raw);
    }

    [Fact]
    public void HoverRiseUsesTheUnclampedCreationHeightAndStopsSeventyTwoUnitsAboveFloorThenLowersAtTheRiseSpeedByOwnersChoice()
    {
        FrontEndSession session = Session();
        using var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        map.Continue(); session.Update(TimeSpan.FromSeconds(2)); map.Hover(new CampaignSlot(1));
        for (int i = 1; i <= 20; i++)
        {
            session.Update(TimeSpan.FromSeconds(2 + i * .05));
        }

        Assert.Equal(72, map.LandVisual(new CampaignSlot(1)).Lift);
        // Ours lowers at the rise's speed, 8 a frame (owner's choice; DK2 lowers 8 an object tick).
        map.Hover(CampaignSlot.None);
        for (int i = 1; i <= 8; i++)
        {
            session.Update(TimeSpan.FromSeconds(3 + i * .05));
        }

        Assert.Equal(8, map.LandVisual(new CampaignSlot(1)).Lift);
        session.Update(TimeSpan.FromSeconds(3.5));
        Assert.Equal(0, map.LandVisual(new CampaignSlot(1)).Lift);
    }

    [Fact]
    public void LeavingTheMapKeepsReturningTheRaisedLandDuringTheCameraFlightAndBriefing()
    {
        FrontEndSession session = Session();
        using var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        map.Continue(); session.Update(TimeSpan.FromSeconds(2)); map.Hover(new CampaignSlot(1));
        for (int i = 1; i <= 20; i++)
        {
            session.Update(TimeSpan.FromSeconds(2 + i * .05));
        }

        Assert.Equal(72, map.LandVisual(new CampaignSlot(1)).Lift);
        map.Select(new CampaignSlot(1)); session.Update(TimeSpan.FromSeconds(3.5));
        Assert.InRange(map.LandVisual(new CampaignSlot(1)).Lift, 1, 71);
        for (int i = 1; i <= 8; i++)
        {
            session.Update(TimeSpan.FromSeconds(3.5 + i * .05));
        }

        session.Update(TimeSpan.FromSeconds(5.5));
        Assert.Equal(FrontEndPage.Briefing, session.Page);
        Assert.Equal(0, map.LandVisual(new CampaignSlot(1)).Lift);
    }


    [Fact]
    public void TheStatisticsPageShowsThePlayedBriefingAndAcceptFliesBackToTheMap()
    {
        var frame = new KcsFrame(0, 0, -3, new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000);
        KcsFrame[] frames = [frame, frame, frame];
        var session = new FrontEndSession(_ => frames, FrontEndPage.CampaignResults);
        CampaignProfile profile = CampaignProgression.RecordResult(new CampaignProfile { LevelNumber = 6, PlayerLevelStatus =
            CampaignProgression.CompleteMap(new CampaignProfile(), new CampaignSlot(5)).PlayerLevelStatus }, new CampaignSlot(6), won: true);
        using var map = new CampaignMapController(session, profile, false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        using var menu = new FrontEndMenuController(session, _ => new FrontEndRect(0, 0, 10, 10), map);
        session.Update(TimeSpan.Zero);
        Assert.Equal(FrontEndPage.CampaignResults, session.Page);
        session.Update(TimeSpan.FromMilliseconds(10));
        Assert.Equal(FrontEndPath.Spare, session.Path);
        Assert.Equal(FrontEndPage.CampaignResults, session.Page);
        Assert.Equal(new CampaignSlot(6), map.Briefing!.Slot);
        Assert.False(menu.Activate(new FrontEndWidgetId(181)));
        session.Update(TimeSpan.FromSeconds(2));
        Assert.True(menu.Activate(new FrontEndWidgetId(181)));
        Assert.Equal(FrontEndPath.BriefingToTable, session.Path);
        Assert.Equal(8, map.Profile.LevelNumber);
        Assert.Null(map.Briefing);
        session.Update(TimeSpan.FromSeconds(4));
        session.Update(TimeSpan.FromSeconds(5));
        Assert.Equal(FrontEndPage.CampaignMap, session.Page);
    }
}
