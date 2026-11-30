// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Campaign;
using DK2.Data.Model;

namespace DK2.Presentation;

/// <summary>The shipped MPD choices prepare a briefing directly; its Go starts mode 4.</summary>
public sealed class FrontEndPetDungeonController
{
    private readonly FrontEndSession _session;
    private readonly CampaignProfileStore _profiles;
    private readonly Func<PetDungeonLevelId, CampaignBriefing> _loadBriefing;
    private readonly CampaignBriefing?[] _briefings = new CampaignBriefing?[PetDungeonProgression.SelectableLevelCount];

    public FrontEndPetDungeonController(FrontEndSession session, CampaignProfileStore profiles,
        Func<PetDungeonLevelId, CampaignBriefing> loadBriefing)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _loadBriefing = loadBriefing ?? throw new ArgumentNullException(nameof(loadBriefing));
    }

    public PetDungeonLevelId Selected { get; private set; }
    public CampaignBriefing? Briefing { get; private set; }
    public bool CanLaunch
    {
        get { return Briefing is not null && Selected != PetDungeonLevelId.None; }
    }
    public event Action<GameSessionRequest>? LaunchRequested;

    public bool CanSelect(PetDungeonLevelId level)
    {
        return _profiles.Profile is CampaignProfile profile && PetDungeonProgression.CanSelect(profile, level);
    }

    public string LevelTitle(PetDungeonLevelId level)
    {
        int index = level.Value - 1;
        if (index < 0 || index >= _briefings.Length) { throw new ArgumentOutOfRangeException(nameof(level)); }
        return (_briefings[index] ??= _loadBriefing(level)).Name;
    }

    public bool Select(PetDungeonLevelId level)
    {
        if (_session.PathPlaying || _session.Page != FrontEndPage.PetDungeon || !CanSelect(level)) { return false; }
        CampaignBriefing briefing = _briefings[level.Value - 1] ??= _loadBriefing(level);
        Selected = level;
        Briefing = briefing;
        _profiles.Profile = _profiles.Profile! with
        {
            PetDungeonLevelNumber = level.Value, IsUserPetDungeon = false, LastPetDungeonEvilRating = 0,
        };
        _profiles.Save();
        return _session.TryShowPage(FrontEndPage.Briefing);
    }

    public bool BackToSelection()
    {
        if (_session.Page != FrontEndPage.Briefing || !CanLaunch || !_session.TryShowPage(FrontEndPage.PetDungeon)) { return false; }
        Selected = PetDungeonLevelId.None;
        Briefing = null;
        return true;
    }

    public bool Launch()
    {
        if (_session.PathPlaying || _session.Page != FrontEndPage.Briefing || !CanLaunch) { return false; }
        LaunchRequested?.Invoke(GameSessionRequest.PetDungeon(Selected));
        return true;
    }

    public bool AcceptResults()
    {
        if (_session.Page != FrontEndPage.PetDungeonResults) { return false; }
        Selected = PetDungeonLevelId.None;
        Briefing = null;
        return _session.TryShowPage(FrontEndPage.PetDungeon);
    }
}
