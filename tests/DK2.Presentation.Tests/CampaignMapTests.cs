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

    /// <summary>DK2 clears the hover marks before it asks a land's state (<c>0x00538F12</c>, <c>0x00539010</c>), so a
    /// locked land does not hold the blink.</summary>
    [Fact]
    public void ALockedLandUnderThePointerLeavesTheOpenFlagsBlinking()
    {
        FrontEndSession session = Session();
        var states = new CampaignLevelStatus[40]; states[0] = CampaignLevelStatus.Open;
        using var map = new CampaignMapController(session, new CampaignProfile { PlayerLevelStatus = states }, false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        map.Continue(); session.Update(TimeSpan.FromSeconds(2));
        session.Update(TimeSpan.FromSeconds(2.201)); session.Update(TimeSpan.FromSeconds(2.202));
        Assert.Equal(0xfff, map.MarkerVisual(new CampaignSlot(1)).TexturePhase.Raw);
        map.Hover(new CampaignSlot(9));
        session.Update(TimeSpan.FromSeconds(2.401)); session.Update(TimeSpan.FromSeconds(2.402));
        Assert.Equal(0, map.MarkerVisual(new CampaignSlot(1)).TexturePhase.Raw);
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
        map.Hover(new CampaignSlot(2));   // picking another land, here a locked one, lets it go
        for (int i = 1; i <= 8; i++)
        {
            session.Update(TimeSpan.FromSeconds(3 + i * .05));
        }

        Assert.Equal(8, map.LandVisual(new CampaignSlot(1)).Lift);
        session.Update(TimeSpan.FromSeconds(3.5));
        Assert.Equal(0, map.LandVisual(new CampaignSlot(1)).Lift);
    }

    /// <summary>The hover word +0x180 of a land is cleared only when another land or flag is picked (0x00538DE8-0x00538EA7).</summary>
    [Theory]
    [InlineData(3, 24)]
    [InlineData(20, 72)]
    public void ALandKeepsItsHeightWhenThePointerLeavesTheLandsAndDropsWhenALockedOneIsPicked(int frames, int height)
    {
        FrontEndSession session = Session();
        using var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        map.Continue(); session.Update(TimeSpan.FromSeconds(2)); map.Hover(new CampaignSlot(1));
        for (int i = 1; i <= frames; i++)
        {
            session.Update(TimeSpan.FromSeconds(2 + i * .01));
        }

        map.Hover(CampaignSlot.None);
        Assert.Equal(CampaignSlot.None, map.Hovered);
        session.Update(TimeSpan.FromSeconds(3)); session.Update(TimeSpan.FromSeconds(3.05));
        Assert.Equal(height, map.LandVisual(new CampaignSlot(1)).Lift);
        map.Hover(new CampaignSlot(2));
        session.Update(TimeSpan.FromSeconds(3.1));
        Assert.Equal(height - 8, map.LandVisual(new CampaignSlot(1)).Lift);
        Assert.Equal(0, map.LandVisual(new CampaignSlot(2)).Lift);
    }

    /// <summary>A session whose every camera path takes a second and more.</summary>
    private static FrontEndSession FlyingSession()
    {
        KcsFrame[] frames = [.. Enumerable.Repeat(new KcsFrame(0, 0, -3, new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000), 40)];
        var session = new FrontEndSession(_ => frames);
        Fly(session);
        return session;
    }

    private static void Fly(FrontEndSession session)
    {
        for (int i = 0; i < 10; i++)
        {
            session.Update(session.Now + TimeSpan.FromSeconds(1));
        }

        Assert.False(session.PathPlaying);
    }

    [Fact]
    public void AChosenLandStaysRaisedThroughTheFlightTheBriefingAndTheWayBack()
    {
        FrontEndSession session = FlyingSession();
        using var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        var land = new CampaignSlot(1);
        map.Continue(); Fly(session); map.Hover(land);
        for (int i = 1; i <= 20; i++)
        {
            session.Update(session.Now + TimeSpan.FromSeconds(.05));
        }

        Assert.True(map.Select(land)); map.Hover(CampaignSlot.None);
        session.Update(session.Now + TimeSpan.FromSeconds(.1));
        Assert.True(session.PathPlaying);
        Assert.Equal(72, map.LandVisual(land).Lift);
        Fly(session);
        Assert.Equal(FrontEndPage.Briefing, session.Page);
        Assert.Equal(72, map.LandVisual(land).Lift);
        Assert.True(map.BackToMap()); Fly(session);
        Assert.True(map.IsAtMap);
        Assert.Equal(72, map.LandVisual(land).Lift);
    }

    [Fact]
    public void ALandLetGoKeepsLoweringThroughTheFlightAndTheBriefing()
    {
        FrontEndSession session = FlyingSession();
        var status = new CampaignLevelStatus[40];
        status[0] = status[1] = CampaignLevelStatus.Open;
        using var map = new CampaignMapController(session, new CampaignProfile { PlayerLevelStatus = Array.AsReadOnly(status) }, false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        var left = new CampaignSlot(1);
        var chosen = new CampaignSlot(2);
        map.Continue(); Fly(session); map.Hover(left);
        for (int i = 1; i <= 20; i++)
        {
            session.Update(session.Now + TimeSpan.FromSeconds(.05));
        }

        map.Hover(chosen);
        Assert.True(map.Select(chosen)); map.Hover(CampaignSlot.None);
        session.Update(session.Now + TimeSpan.FromSeconds(.1));
        Assert.True(session.PathPlaying);
        Assert.Equal(64, map.LandVisual(left).Lift);
        Fly(session);
        Assert.Equal(FrontEndPage.Briefing, session.Page);
        Assert.Equal(0, map.LandVisual(left).Lift);
        Assert.Equal(0, map.LandVisual(chosen).Lift);
    }

    /// <summary>0x005395A0 shows the open lands' flags with the map's entry; only 0x005396B0, on leaving for a menu, hides them.</summary>
    [Fact]
    public void AnOpenLandsFlagStandsThroughTheFlightsAndTheBriefingUntilTheMapIsLeft()
    {
        FrontEndSession session = FlyingSession();
        using var map = new CampaignMapController(session, new CampaignProfile(), false,
            slot => new CampaignBriefing(slot, "", "", "", Array.Empty<string>()));
        var open = new CampaignSlot(1);
        Assert.True(map.Continue());
        Assert.True(session.PathPlaying);
        Assert.True(map.MarkerVisual(open).Visible);
        Assert.False(map.MarkerVisual(new CampaignSlot(2)).Visible);
        Fly(session);
        Assert.True(map.Select(open));
        Assert.True(session.PathPlaying);
        Assert.True(map.MarkerVisual(open).Visible);
        Fly(session);
        Assert.Equal(FrontEndPage.Briefing, session.Page);
        Assert.True(map.MarkerVisual(open).Visible);
        Assert.True(map.BackToMap()); Fly(session);
        Assert.True(map.BackToMenu());
        Assert.False(map.MarkerVisual(open).Visible);
        Fly(session);
        Assert.True(map.Continue());
        Assert.True(map.MarkerVisual(open).Visible);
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
