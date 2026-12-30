// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

public readonly record struct CampaignMapVisual(bool Visible, Fp32 TexturePhase, int Lift);

/// <summary>Campaign station selection and native texture/height presentation over an immutable profile.</summary>
public sealed class CampaignMapController : IDisposable
{
    private readonly FrontEndSession _session;
    private readonly Func<CampaignSlot, CampaignBriefing> _loadBriefing;
    private readonly int[] _lift = new int[30];
    /// <summary>Each land's arming word (<c>+0x184</c>): set by every update that has no hover on it (<c>0x004A35E0</c>), cleared by the sound it arms.</summary>
    private readonly bool[] _armed = [.. Enumerable.Repeat(true, 30)];
    /// <summary>The land sound, <c>0x32A</c> in <c>OBJECT_FE_MAP</c> (<c>0x00538D00</c>): nonpositional, no handle (docs/research/sound-effects-interface.md section 5).</summary>
    public SoundRequests Sounds { get; } = new SoundRequests();
    /// <summary>The Mentor's line as the briefing (<c>0x0053A24F</c>-<c>0x0053A266</c>) or the statistics page opens.</summary>
    public event Action<SoundId>? SpeechRequested;
    /// <summary>All speech stops: a land is chosen (<c>0x0053942C</c>), the briefing left for the map (<c>0x005307B1</c>) or the
    /// statistics accepted (<c>0x00531934</c>-<c>0x00531948</c>).</summary>
    public event Action? SpeechStopped;
    private const int LiftLimit = 0x40;
    private readonly int[] _landPhases = new int[30], _markerPhases = new int[24];
    /// <summary>Each marker's visible bit, set from the open lands with the land phases (<c>0x005395A0</c>) and cleared
    /// only when the map is left for a menu (<c>0x005396B0</c>), so it holds through the flights and the briefing.</summary>
    private readonly bool[] _markerShown = new bool[24];
    /// <summary>The land that keeps the hover word <c>+0x180</c>: the last one picked, until another land or flag is
    /// picked (<c>0x00538DE8</c>-<c>0x00538EA7</c>). Nothing under the pointer, a click or a flight does not take it.</summary>
    private CampaignSlot _raised;
    private bool _introPending;
    private CampaignSlot _selected;
    private TimeSpan _entered;
    private bool _held;
    private int _blink;
    public CampaignMapController(FrontEndSession session, CampaignProfile profile, bool secretFiveAvailable,
        Func<CampaignSlot, CampaignBriefing> loadBriefing, IReadOnlyList<HiScoreEntry>? hiScores = null)
    {
        HiScores = hiScores ?? HiScoreTable.Empty;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _loadBriefing = loadBriefing ?? throw new ArgumentNullException(nameof(loadBriefing));
        Profile = CampaignProgression.EnsureOpenMap(profile ?? throw new ArgumentNullException(nameof(profile)));
        SecretFiveAvailable = secretFiveAvailable;
        _session.OperationRequested += OnOperation;
        _session.Updated += AdvanceVisuals;
        ApplyLandPhases(); // 0x005395A0 also runs once the front-end level has loaded.
    }
    public CampaignProfile Profile { get; private set; }
    public bool SecretFiveAvailable { get; }
    public CampaignBriefing? Briefing { get; private set; }
    /// <summary>The statistics page's rows, null outside it or with no recorded block.</summary>
    public CampaignResults? Results { get; private set; }
    public IReadOnlyList<HiScoreEntry> HiScores { get; private set; }
    /// <summary>The hi-score row that takes a name, or -1: from the statistics page's accept to page 18's.</summary>
    public int EntryRow { get; private set; } = -1;
    /// <summary>The name's edit is open (<c>+0x10</c>): it takes the typed text and drops the clicks that reach it
    /// (<c>0x0052C17F</c>); <see cref="PressNameFields"/> may close it first.</summary>
    public bool EntryEditing { get; private set; }
    /// <summary>The name field's own text (<c>+0x180</c>), which the accept saves, and the edit's (<c>+0xDC</c>), which
    /// Enter or a press outside gives to it.</summary>
    private string _entryName = "", _entryTyped = "";
    /// <summary>The row whose name field was pressed last (<c>0x0073ED9C</c>), or -1.</summary>
    private int _pressedField = -1;
    public event Action<IReadOnlyList<HiScoreEntry>>? HiScoresChanged;
    public CampaignSlot Hovered { get; private set; }
    public int Revision { get; private set; }
    public bool IsAtMap
    {
        get
        {
            return _session.Page == FrontEndPage.CampaignMap && !_session.PathPlaying;
        }
    }

    public event Action<CampaignProfile>? ProfileChanged;
    public event Action<CampaignSlot>? LaunchRequested;

    public bool Continue()
    {
        return BeginMap(Profile);
    }

    public bool StartNew()
    {
        return BeginMap(CampaignProgression.NewCampaign(Profile));
    }

    private bool BeginMap(CampaignProfile profile)
    {
        if (_session.PathPlaying || !_session.TryTransition(new FrontEndTransition(FrontEndPath.EntryToTable, FrontEndState.CampaignMap)))
        {
            return false;
        }

        if (!ReferenceEquals(profile, Profile))
        {
            ChangeProfile(profile);
        }

        EnterMap(); return true;
    }
    public void Hover(CampaignSlot slot)
    {
        CampaignSlot next = IsAtMap && CampaignProgression.CanSelect(Profile, slot, SecretFiveAvailable) ? slot : CampaignSlot.None;
        if (IsAtMap && slot != CampaignSlot.None)
        {
            _raised = next; // A locked land takes the word from the last one and does not get it.
        }

        if (Hovered == next)
        {
            return;
        }

        if (Hovered.IsCampaign)
        {
            _markerPhases[Hovered.Value - 1] = 0;
        }

        if (next.IsCampaign)
        {
            _markerPhases[next.Value - 1] = 0xfff;
        }

        Hovered = next; Revision++;
        // A hovered land still below its top (z <= creation z + 0x1040) that was armed asks the sound once and disarms (0x00538D00 at 0x00538FA1 and 0x005390AE).
        if (next != CampaignSlot.None && _armed[next.Value - 1] && _lift[next.Value - 1] <= LiftLimit)
        {
            Sounds.Add(new SoundRequest(new SoundCategory("object_fe_map"), new SoundId(0x32A)));
            _armed[next.Value - 1] = false;
        }
    }
    public void UpdatePointer(CampaignSlot slot, bool primaryHeld)
    {
        Hover(slot);
        bool pressed = primaryHeld && !_held;
        _held = primaryHeld;
        if (pressed && Hovered != CampaignSlot.None)
        {
            Select(Hovered);
        }
    }
    public bool Select(CampaignSlot slot)
    {
        if (!IsAtMap || !CampaignProgression.CanSelect(Profile, slot, SecretFiveAvailable))
        {
            return false;
        }

        if (!_session.TryTransition(new FrontEndTransition(FrontEndPath.TableToBriefing, FrontEndState.PrepareCampaign)))
        {
            return false;
        }

        _selected = slot; Briefing = null; Hovered = CampaignSlot.None;
        SpeechStopped?.Invoke();
        ChangeProfile(Profile with { SecretLevelNumber = slot.IsSecret ? (uint)(slot.Value - 25) : 0 });
        Revision++; return true;
    }
    public bool BackToMap()
    {
        if (_session.Page != FrontEndPage.Briefing)
        {
            return false;
        }

        SpeechStopped?.Invoke();
        Briefing = null; _selected = CampaignSlot.None;
        return _session.TryTransition(new FrontEndTransition(FrontEndPath.BriefingToTable, FrontEndState.CampaignMap));
    }
    public bool BackToMenu()
    {
        if (!IsAtMap)
        {
            return false;
        }

        bool changed = _session.TryTransition(new FrontEndTransition(FrontEndPath.TableToEntry, FrontEndState.SinglePlayerReady));
        if (changed) { Hovered = CampaignSlot.None; Array.Clear(_markerShown); Revision++; }
        return changed;
    }
    public bool Launch()
    {
        if (_session.Page != FrontEndPage.Briefing || Briefing is null || LaunchRequested is null)
        {
            return false;
        }

        LaunchRequested.Invoke(Briefing.Slot); return true;
    }
    public bool CanLaunch
    {
        get
        {
            return LaunchRequested is not null && Briefing is not null;
        }
    }

    /// <summary>The statistics page's accept, dispatcher 0x55: Level Number moves on after a win; a
    /// won map whose Total Evil Rating qualifies opens name entry on page 18 (0x0053E320), else
    /// path 254 returns to the map (state 0x12).</summary>
    public bool AcceptResults()
    {
        if (_session.Page != FrontEndPage.CampaignResults || _session.PathPlaying)
        {
            return false;
        }

        SpeechStopped?.Invoke();
        CampaignSlot played = _selected;
        CampaignProfile advanced = CampaignProgression.AdvanceAfterResults(Profile);
        if (!ReferenceEquals(advanced, Profile))
        {
            ChangeProfile(advanced);
        }

        uint rating = played == CampaignSlot.None ? 0 : Profile.TotalEvilRating[played.Value - 1];
        bool won = PlayedWon;
        if (played != CampaignSlot.None && won && HiScoreTable.Qualifies(HiScores, rating))
        {
            EntryRow = HiScoreTable.Position(HiScores, rating);
            EntryEditing = true; _entryName = ""; _entryTyped = ""; _pressedField = -1; // 0x0053E551-0x0053E56A, 0x005321AE
            HiScores = HiScoreTable.Insert(HiScores, EntryRow, new HiScoreEntry(rating, "",
                HiScoreTable.Label(played, Briefing?.Tagline ?? "")));
            Revision++;
            return _session.TryShowPage(FrontEndPage.HighScores);
        }
        return FlyBackToMap();
    }

    public bool TypeEntry(char character)
    {
        if (!EntryEditing || char.IsControl(character) || _entryTyped.Length >= HiScoreTable.MaxTypedName)
        {
            return false;
        }

        _entryTyped += character;
        ShowEntryName(); return true;
    }

    public bool EraseEntry()
    {
        if (!EntryEditing || _entryTyped.Length == 0)
        {
            return false;
        }

        _entryTyped = _entryTyped.Substring(0, _entryTyped.Length - 1);
        ShowEntryName(); return true;
    }

    /// <summary>Enter: the field takes the typed name and the edit ends; the page stays (<c>0x0052C33D</c>-<c>0x0052C398</c>).</summary>
    public bool EndEntryEdit()
    {
        if (!EntryEditing)
        {
            return false;
        }

        _entryName = _entryTyped;
        CloseEntryEdit(); return true;
    }

    /// <summary>Escape: the edit ends without giving the field its text (<c>0x0052C38C</c>), so the row shows the field's
    /// old text again (<c>0x0053006F</c>).</summary>
    public bool AbandonEntryEdit()
    {
        if (!EntryEditing)
        {
            return false;
        }

        CloseEntryEdit(); return true;
    }

    /// <summary>A press on the name field opens the edit again on the field's text (<c>0x0052A97B</c>-<c>0x0052A995</c>).</summary>
    public bool ReopenEntryEdit()
    {
        if (EntryRow < 0 || EntryEditing || _session.PathPlaying)
        {
            return false;
        }

        EntryEditing = true; _entryTyped = _entryName;
        ShowEntryName(); return true;
    }

    /// <summary>A press of any button on page 18, before a widget gets it (<c>0x0052FC5D</c>-<c>0x0052FDDD</c>): once a name field was
    /// pressed, the next press outside that field gives it the edit's text and closes the edit, so the press goes on to its
    /// widget. The fields of the other rows are hidden and count too: DK2 does not ask (perhaps an oversight), and the text
    /// then goes to the hidden field.</summary>
    /// <param name="field">The row whose name field is under the pointer, or -1.</param>
    public void PressNameFields(int field)
    {
        if (EntryRow < 0)
        {
            return;
        }

        if (_pressedField >= 0 && field != _pressedField)
        {
            if (_pressedField == EntryRow)
            {
                _entryName = _entryTyped;
            }

            CloseEntryEdit();
        }

        _pressedField = field;
    }

    private void CloseEntryEdit()
    {
        EntryEditing = false;
        ShowEntryName();
    }

    /// <summary>Page 18's accept (dispatcher <c>0x00531BE5</c>): the row takes the field's text, the table is saved
    /// (<c>0x0053E610</c>) and path 254 returns to the map. Refused while the edit is open: DK2 drops the click.</summary>
    public bool CommitEntry()
    {
        if (EntryRow < 0 || EntryEditing || _session.PathPlaying)
        {
            return false;
        }

        EntryRow = -1;
        HiScoresChanged?.Invoke(HiScores);
        return FlyBackToMap();
    }

    private void ShowEntryName()
    {
        HiScoreEntry[] rows = [.. HiScores];
        rows[EntryRow] = rows[EntryRow] with { Name = EntryEditing ? _entryTyped : _entryName };
        HiScores = Array.AsReadOnly(rows); Revision++;
    }

    private bool FlyBackToMap()
    {
        if (!_session.TryTransition(new FrontEndTransition(FrontEndPath.BriefingToTable, FrontEndState.CampaignMapEnter)))
        {
            return false;
        }

        Briefing = null; Results = null; _selected = CampaignSlot.None;
        Revision++; return true;
    }

    public CampaignMapVisual LandVisual(CampaignSlot slot)
    {
        bool visible = slot.IsCampaign || slot.Value == 25 || slot.IsSecret && CampaignProgression.CanSelect(Profile, slot, SecretFiveAvailable);
        int phase = IsMapStation && slot.Value != 0 ? _landPhases[slot.Value - 1] : 0;
        return new CampaignMapVisual(visible, new Fp32(phase), slot.Value == 0 ? 0 : _lift[slot.Value - 1]);
    }
    public CampaignMapVisual MarkerVisual(CampaignSlot slot)
    {
        bool visible = slot.IsCampaign && _markerShown[slot.Value - 1];
        int phase = slot.IsCampaign ? _markerPhases[slot.Value - 1] : 0;
        return new CampaignMapVisual(visible, new Fp32(phase), 0);
    }
    private bool IsMapStation
    {
        get
        {
            return IsAtMap || _session.Page is FrontEndPage.Briefing or FrontEndPage.CampaignResults
        || _session.Path is FrontEndPath.EntryToTable or FrontEndPath.TableToBriefing or FrontEndPath.BriefingToTable;
        }
    }

    private void EnterMap()
    {
        _entered = _session.Now; _blink = 0xfff; _introPending = true; Hovered = CampaignSlot.None;
        Array.Clear(_markerPhases, 0, _markerPhases.Length);
        ApplyLandPhases();
        Revision++;
    }
    private void ApplyLandPhases()
    {
        for (int i = 0; i < 30; i++)
        {
            _landPhases[i] = i < 25 && Profile.PlayerLevelStatus[i]
            is CampaignLevelStatus.Won or CampaignLevelStatus.ClosedBranch ? 0x55a : 0;
        }

        for (int i = 0; i < _markerShown.Length; i++)
        {
            _markerShown[i] = Profile.PlayerLevelStatus[i] == CampaignLevelStatus.Open;
        }
    }
    private void OnOperation(FrontEndOperation operation)
    {
        if (operation == FrontEndOperation.EnterCampaignMap)
        {
            EnterMap();
        }

        if (operation is FrontEndOperation.CampaignMapFrame or FrontEndOperation.EnterCampaignMap)
        {
            _session.TryShowPage(FrontEndPage.CampaignMap);
        }
        if (operation == FrontEndOperation.ResultsFourth)
        {
            // 0x0053C3C0 case 4 reloads the played map's briefing (0x0053AC60) for the statistics page.
            _selected = CampaignProgression.PlayedSlot(Profile);
            Briefing = _selected == CampaignSlot.None ? null : _loadBriefing(_selected);
            Results = CampaignResults.Build(Profile, _selected);
            Revision++;
            RequestSpeech(PlayedWon ? Briefing?.WonSpeechId : Briefing?.LostSpeechId); // 0x0053C7E3-0x0053C81C
        }
        if (operation == FrontEndOperation.PrepareCampaign && Briefing is null && _selected != CampaignSlot.None)
        {
            Briefing = _loadBriefing(_selected);
            ChangeProfile(Profile with { LevelNumber = _selected.Value });
            _session.TryShowPage(FrontEndPage.Briefing); Revision++;
            RequestSpeech(Briefing.SpeechId);
        }
    }

    private void RequestSpeech(ushort? line)
    {
        if (line is ushort id && id != 0)
        {
            SpeechRequested?.Invoke(new SoundId(id));
        }
    }

    /// <summary>Byte <c>+0x30</c> of profile block 3: the last map played was won.</summary>
    private bool PlayedWon
    {
        get
        {
            return LevelStatisticsBlock.FromDwords(Profile.PlayerStatistics, PlayerIds.FirstKeeper).LevelWon;
        }
    }

    private void AdvanceVisuals(TimeSpan now)
    {
        if (IsAtMap)
        {
        long elapsed = (long)(_session.Now - _entered).TotalMilliseconds;
            IReadOnlyList<int> routes = RouteSlots(Profile.LevelNumber);
        if (elapsed < 10000)
        {
            if (routes.Count == 0)
                {
                    _entered = _session.Now - TimeSpan.FromSeconds(10);
                }
                else
                {
                    foreach (int slot in routes)
                    {
                        SetPhase(_landPhases, slot - 1, _blink);
                    }
                }
            }
        else
        {
            if (_introPending)
            {
                if (_blink == 0)
                    {
                        foreach (int slot in routes)
                        {
                            SetPhase(_landPhases, slot - 1, 0);
                        }
                    }
                    else
                    {
                        _blink = 0;
                    }

                    _introPending = false;
            }
            if (Hovered == CampaignSlot.None)
                {
                    for (int i = 0; i < 24; i++)
                    {
                        if (Profile.PlayerLevelStatus[i] == CampaignLevelStatus.Open)
                        {
                            SetPhase(_markerPhases, i, _blink);
                        }
                    }
                }
            }
        _blink = ((long)(_session.Now - _entered).TotalMilliseconds / 200 & 1) != 0 ? 0xfff : 0;
        }
        // 0x00538D00 raises the land under the pointer 8 units a frame; 0x004A35E0 lowers and arms every land
        // without the hover word (_raised) 8 units an object tick, 2.25 s from the top if the front end ticks at the game's four a second (its rate is unread).
        // Owner's choice (2026-10-26): ours lowers at the rise's speed, a frame at a time, so both depend
        // on the frame rate.
        for (int i = 0; i < _lift.Length; i++)
        {
            bool hovered = IsAtMap && Hovered.Value == i + 1;
            if (!hovered && _raised.Value == i + 1)
            {
                continue;
            }

            if (!hovered)
            {
                _armed[i] = true;
            }

            int lift = hovered ? Math.Min(0x48, _lift[i] + 8) : Math.Max(0, _lift[i] - 8);
            if (lift != _lift[i]) { _lift[i] = lift; Revision++; }
        }
    }
    private void ChangeProfile(CampaignProfile profile)
    { Profile = profile; ProfileChanged?.Invoke(profile); Revision++; }
    private void SetPhase(int[] phases, int index, int value)
    { if (phases[index] != value) { phases[index] = value; Revision++; } }
    private static readonly IReadOnlyDictionary<byte, int[]> Routes = new Dictionary<byte, int[]>
    {
        [6] = [8, 9], [7] = [8, 9, 11], [8] = [8, 9, 11], [9] = [9, 11, 15],
        [10] = [11, 13, 15], [11] = [13, 15], [12] = [12, 13, 14, 15, 20],
        [13] = [20], [14] = [20], [15] = [20], [16] = [16, 20],
        [21] = [21, 22], [22] = [22],
    };
    private static IReadOnlyList<int> RouteSlots(byte level)
    {
        return Routes.TryGetValue(level, out int[]? slots) ? slots : [];
    }

    public void Dispose()
    { _session.OperationRequested -= OnOperation; _session.Updated -= AdvanceVisuals; }
}
