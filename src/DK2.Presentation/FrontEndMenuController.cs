// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <param name="OtherHeld">The right or the middle button is down.</param>
public readonly record struct FrontEndPointer(float X, float Y, bool PrimaryHeld, bool OtherHeld = false);
public readonly record struct FrontEndSoundRequest(int Id);

/// <summary>The front end's one-shot atmosphere (<c>0x00537290</c>, from the front-end branch of <c>GameSession_Run</c>): group
/// <c>0x2EA</c> in <c>ONE_SHOT_ATMOS</c>, nonpositional, asked once while its handle is zero, its handle kept and never stopped by
/// the front end. The group is a delay chain (flags <c>0x0204</c>): one sample at a time, the next 250 ms plus a drawn 8 to 20 s
/// delay after the last starts (docs/research/sound-effects-interface.md section 9).</summary>
public static class FrontEndAtmosphere
{
    public static SoundVoiceId Voice { get; } = new SoundVoiceId(0x7F000003);

    public static SoundRequest Request { get; } = new SoundRequest(new SoundCategory("one_shot_atmos"), new SoundId(0x2EA), Voice: Voice);
}
public enum FrontEndDialogKind { Quit, ResetCampaign }
public sealed record FrontEndDialog(uint TitleTextId, uint BodyTextId, FrontEndPage ReturnPage,
    FrontEndDialogKind Kind = FrontEndDialogKind.Quit, uint SecondaryTextId = 0);
public readonly record struct FrontEndWidgetState(bool Enabled, bool Hovered, bool Pressed, int GlowFrame);

/// <summary>Front-end widget input and shell navigation. Later phases supply campaign and media actions.</summary>
public sealed class FrontEndMenuController : IDisposable
{
    private sealed class HoverState { public int Fade = -1; public bool SoundPlayed; }
    private readonly FrontEndSession _session;
    public CampaignMapController? Campaign { get; }
    public OptionsPagesController? Options { get; }
    public FrontEndPetDungeonController? PetDungeon { get; private set; }
    public CampaignBriefing? Briefing
    {
        get { return PetDungeon?.Briefing ?? Campaign?.Briefing; }
    }
    public string? BriefingLevelName
    {
        get { return PetDungeon?.Briefing is not null ? PetDungeon.Selected.LevelName : Campaign?.Briefing?.Slot.LevelName; }
    }
    public event Action<GameSessionRequest>? LaunchRequested;
    private readonly Func<FrontEndWidget, FrontEndRect> _hitBounds;
    private readonly Dictionary<FrontEndWidgetId, HoverState> _hover = new Dictionary<FrontEndWidgetId, HoverState>();
    private FrontEndWidgetId? _underPointer;
    private bool _held;
    private bool _otherHeld;
    private FrontEndWidgetId? _pressedWidget;
    public FrontEndMenuController(FrontEndSession session, Func<FrontEndWidget, FrontEndRect> hitBounds, CampaignMapController? campaign = null, OptionsPagesController? options = null)
    {
        Campaign = campaign; Options = options;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _hitBounds = hitBounds ?? throw new ArgumentNullException(nameof(hitBounds));
        _session.PageChanged += PageChanged;
    }

    public void SetPetDungeon(FrontEndPetDungeonController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (PetDungeon is not null) { PetDungeon.LaunchRequested -= ForwardLaunch; }
        PetDungeon = controller;
        controller.LaunchRequested += ForwardLaunch;
    }

    private void ForwardLaunch(GameSessionRequest request)
    {
        LaunchRequested?.Invoke(request);
    }
    public FrontEndPage Page
    {
        get
        {
            return _session.Page;
        }
    }

    public FrontEndDialog? Dialog { get; private set; }
    public IReadOnlyList<FrontEndWidget> Widgets
    {
        get
        {
            return FrontEndPages.Find(Page)?.Widgets ?? Array.Empty<FrontEndWidget>();
        }
    }

    public event Action? QuitRequested;
    public event Action<FrontEndSoundRequest>? SoundRequested;
    public SoundRequests Sounds { get; } = new SoundRequests();

    private void RequestSound(int id, SoundCategory category)
    {
        Sounds.Add(new SoundRequest(category, new SoundId((uint)id)));
        SoundRequested?.Invoke(new FrontEndSoundRequest(id));
    }
    public FrontEndMovieGallery? Movies { get; private set; }
    public event Action<string>? MovieRequested;
    public void SetMovieGallery(FrontEndMovieGallery gallery)
    {
        Movies = gallery;
    }

    public event Action<string>? LoadRequested;
    public SaveSlotsView? Saves { get; private set; }
    public void SetSaveBrowser(SaveSlotsView view)
    {
        Saves = view;
    }

    public bool IsEnabled(FrontEndWidget widget)
    {
        if (_session.PathPlaying)
        {
            return false;
        }

        ushort id = widget.Id.Value;
        return Page switch
        {
            FrontEndPage.Main => id is 1 or 3 or 4 or 5 || id == 10 && PetDungeon is not null,
            FrontEndPage.SinglePlayer => id == 9 || id == 7 && Saves is not null || Campaign is not null && id is 6 or 567,
            FrontEndPage.Load => id == 74 || id == 73 && Saves?.Selected is not null && LoadRequested is not null,
            FrontEndPage.CampaignMap => Campaign is not null && id == 534,
            FrontEndPage.Briefing => PetDungeon?.Briefing is not null
                ? id == 169 || id == 170 && PetDungeon.CanLaunch
                : Campaign is not null && (id == 169 || id == 170 && Campaign.CanLaunch),
            FrontEndPage.CampaignResults => Campaign is not null && id == 181,
            FrontEndPage.PetDungeonResults => PetDungeon is not null && id == 181,
            FrontEndPage.PetDungeon => PetDungeon is not null && (id == PetDungeonWidgets.Back
                || PetDungeonWidgets.IsLevel(id) && PetDungeon.CanSelect(PetDungeonWidgets.LevelOf(id))),
            // Outside name entry page 18 is Today's Top Keepers, and its accept goes back to Extras
            // (DK2's static D0x41; after an entry DK2 may keep the entry's D0x68, Q657).
            FrontEndPage.HighScores => id == 47 || IsEntryField(id),
            FrontEndPage.Options => id is 110 or 111 or 112 or 113,
            FrontEndPage.Graphics => id is 129 or 130 || Options?.Supports(id) == true,
            FrontEndPage.Sound => id is 146 or 147 || Options?.Supports(id) == true,
            FrontEndPage.Controls => id is 159 or 160 || Options?.Supports(id) == true,
            FrontEndPage.Extras => id is 19 or 24 || id == 22 && Movies is not null || id == 21 && MovieRequested is not null,
            FrontEndPage.Movies => id == 65 || Movies is not null && id is >= 53 and <= 57
                && Movies.Entries[Movies.FirstRow + id - 53].Available && MovieRequested is not null,
            FrontEndPage.Dialog => Dialog is not null && id is 667 or 668,
            _ => false,
        };
    }

    public FrontEndWidgetState State(FrontEndWidget widget)
    {
        int fade = _hover.TryGetValue(widget.Id, out HoverState? state) ? state.Fade : -1;
        return new FrontEndWidgetState(IsEnabled(widget), _underPointer == widget.Id, _pressedWidget == widget.Id,
            fade > 0 ? Math.Min(fade - 1, 3) : -1);
    }

    public void UpdatePointer(FrontEndPointer pointer)
    {
        _underPointer = null;
        var point = new FrontEndPoint(pointer.X, pointer.Y);
        // Loops, not foreach and LINQ: this runs every frame, and an enumerator and a closure here allocate each time.
        IReadOnlyList<FrontEndWidget> widgets = Widgets;
        for (int i = 0; i < widgets.Count; i++)
        {
            if (IsEnabled(widgets[i]) && _hitBounds(widgets[i]).Contains(point))
            { _underPointer = widgets[i].Id; break; }
        }

        if (_underPointer is FrontEndWidgetId hovered)
        {
            int first = 0;
            while (widgets[first].Id != hovered)
            {
                first++;
            }

            if (widgets[first].Draw is FrontEndDrawKind.Label or FrontEndDrawKind.PetDungeonLevel)
            {
                HoverState state = Hover(hovered);
                if (!state.SoundPlayed) { RequestSound(0x30f, SoundCategory.FrontEnd); state.SoundPlayed = true; }
                state.Fade = 8;
            }
        }
        bool pressed = pointer.PrimaryHeld && !_held;
        _held = pointer.PrimaryHeld;
        bool anyPressed = pressed || pointer.OtherHeld && !_otherHeld;
        _otherHeld = pointer.OtherHeld;
        if (anyPressed && Page == FrontEndPage.HighScores && Campaign is not null)
        {
            Campaign.PressNameFields(NameFieldAt(widgets, point));
        }

        // An open name edit drops the click (0x0052C17F-0x0052C184).
        if (pressed && !IsNameEditOpen && _underPointer is FrontEndWidgetId clicked)
        {
            // Widget +0x41: set by the press, kept until the release wherever the pointer goes (0x00528610, 0x00529DC0).
            _pressedWidget = clicked;
            Activate(clicked);
        }
        else if (!_held && _pressedWidget is FrontEndWidgetId released)
        {
            _pressedWidget = null;
            if (IsTickBox(released) && _underPointer == released)
            {
                Options!.SetWidget(released.Value, Options.Value(released.Value) == 0 ? 1 : 0);
            }
        }
    }

    public void AdvanceFrame()
    {
        foreach (HoverState state in _hover.Values)
        {
            if (state.Fade >= 0 && --state.Fade < 0)
            {
                state.SoundPlayed = false;
            }
        }
    }

    private bool IsNameEditOpen
    {
        get
        {
            return Page == FrontEndPage.HighScores && Campaign?.EntryEditing == true;
        }
    }

    private int NameFieldAt(IReadOnlyList<FrontEndWidget> widgets, FrontEndPoint point)
    {
        for (int i = 0; i < widgets.Count; i++)
        {
            if (widgets[i].Id.Value is >= FirstNameField and < FirstNameField + 10 && _hitBounds(widgets[i]).Contains(point))
            {
                return widgets[i].Id.Value - FirstNameField;
            }
        }

        return -1;
    }

    private const ushort FirstNameField = 37;

    /// <summary>Edit widgets 37 to 46 lie over page 18's ten names; only the entry's row shows its own (<c>0x0053DB60</c>).</summary>
    private bool IsEntryField(ushort id)
    {
        return Campaign is not null && Campaign.EntryRow >= 0 && id == FirstNameField + Campaign.EntryRow;
    }

    public bool Activate(FrontEndWidgetId id)
    {
        FrontEndWidget? widget = Widgets.FirstOrDefault(w => w.Id == id);
        if (widget is null || !IsEnabled(widget))
        {
            return false;
        }

        if (IsNameEditOpen)
        {
            return false;
        }

        if (Page == FrontEndPage.HighScores && IsEntryField(id.Value))
        {
            return Campaign!.ReopenEntryEdit();
        }

        int sound = widget.SoundSlot switch { 32 => 0x30a, 33 => 0x30b, 34 => 0x30c, 35 => 0x30d, 36 => 0x30e, _ => 0 };
        // Sound slot 32 is the FRONT_END record of the table 0x006AC8C4 and 33..36 are OBJECT_FE_PARCHMENT's (record k's name sits at +4 of its own 0x30 bytes).
        if (sound != 0)
        {
            RequestSound(sound, widget.SoundSlot == 32 ? SoundCategory.FrontEnd : SoundCategory.FrontEndClick);
        }

        if (Page == FrontEndPage.Dialog)
        {
            if (id.Value == 667)
            {
                if (Dialog!.Kind == FrontEndDialogKind.ResetCampaign)
                {
                    return Campaign!.StartNew();
                }

                QuitRequested?.Invoke();
            }
            else
            {
                _session.TryShowPage(Dialog!.ReturnPage);
            }

            return true;
        }
        if (Page == FrontEndPage.Movies)
        {
            if (id.Value == 65)
            {
                return _session.TryShowPage(FrontEndPage.Extras);
            }

            MovieRequested?.Invoke(Movies!.Entries[Movies.FirstRow + id.Value - 53].Path);
            return true;
        }
        if (Page == FrontEndPage.Extras && id.Value == 21)
        { MovieRequested?.Invoke("Data/Movies/Trailer.tgq"); return true; }
        if (Page == FrontEndPage.Load)
        {
            if (id.Value == 73) { LoadRequested?.Invoke(Saves!.Selected!.Path); return true; }
            return _session.TryTransition(new FrontEndTransition(FrontEndPath.MultiplayerToEntry, FrontEndState.ReturnSinglePlayer));
        }
        if (PetDungeon is not null)
        {
            if (Page == FrontEndPage.PetDungeon)
            {
                return id.Value == PetDungeonWidgets.Back
                    ? _session.TryTransition(new FrontEndTransition(FrontEndPath.PetDungeonToEntry, FrontEndState.ReturnMain))
                    : PetDungeon.Select(PetDungeonWidgets.LevelOf(id.Value));
            }
            if (Page == FrontEndPage.PetDungeonResults) { return PetDungeon.AcceptResults(); }
            if (Page == FrontEndPage.Briefing && PetDungeon.Briefing is not null)
            {
                return id.Value == 169 ? PetDungeon.BackToSelection() : PetDungeon.Launch();
            }
        }
        if (Campaign is not null)
        {
            if (Page == FrontEndPage.CampaignMap)
            {
                return Campaign.BackToMenu();
            }

            if (Page == FrontEndPage.Briefing)
            {
                return id.Value == 169 ? Campaign.BackToMap() : Campaign.Launch();
            }

            if (Page == FrontEndPage.CampaignResults)
            {
                return Campaign.AcceptResults();
            }
            // After a name entry the page's accept saves it (0x0053E520 gives it command 0x68).
            if (Page == FrontEndPage.HighScores && Campaign.EntryRow >= 0)
            {
                return Campaign.CommitEntry();
            }

            if (Page == FrontEndPage.SinglePlayer && id.Value == 567)
            {
                return Campaign.Continue();
            }

            if (Page == FrontEndPage.SinglePlayer && id.Value == 6)
            {
                if (!CampaignProgression.NeedsResetConfirmation(Campaign.Profile))
                {
                    return Campaign.StartNew();
                }

                Dialog = new FrontEndDialog(140, 2847, FrontEndPage.SinglePlayer, FrontEndDialogKind.ResetCampaign, 15);
                return _session.TryShowPage(FrontEndPage.Dialog);
            }
        }
        if (Page is FrontEndPage.Graphics or FrontEndPage.Sound or FrontEndPage.Controls && Options is not null)
        {
            if (IsTickBox(id))
            {
                return true;
            }

            Options.Activate(widget);
            if (widget.Draw is not FrontEndDrawKind.Accept and not FrontEndDrawKind.Cancel)
            {
                return true;
            }
        }
        FrontEndAction action = widget.Primary;
        if (action.Kind == FrontEndActionKind.SwapPage)
        {
            return _session.TryShowPage(action.Arguments.NextPage);
        }

        if (action.Kind == FrontEndActionKind.Station)
        {
            FrontEndTransition? transition = action.Arguments.Command switch
            {
                5 => new FrontEndTransition(FrontEndPath.EntryToOptions, FrontEndState.OptionsReady),
                6 => new FrontEndTransition(FrontEndPath.EntryToExtras, FrontEndState.ExtrasReady),
                7 when Saves is not null => new FrontEndTransition(FrontEndPath.EntryToMultiplayer, FrontEndState.LoadReady),
                11 when PetDungeon is not null => new FrontEndTransition(FrontEndPath.EntryToPetDungeon, FrontEndState.PetDungeonReady),
                15 => new FrontEndTransition(FrontEndPath.OptionsToEntry, FrontEndState.ReturnMain),
                16 => new FrontEndTransition(FrontEndPath.ExtrasToEntry, FrontEndState.ReturnMain),
                _ => null,
            };
            if (transition.HasValue)
            {
                return _session.TryTransition(transition.Value);
            }

            if (action.Arguments.Command == 8)
            {
                Dialog = new FrontEndDialog(28, 15, FrontEndPage.Main);
                return _session.TryShowPage(FrontEndPage.Dialog);
            }
        }
        if (action.Kind == FrontEndActionKind.Dispatch)
        {
            // D0x41 points widget 47's show-page (+0x59) at page 6, which the press then shows (0x00528610).
            if (Page == FrontEndPage.HighScores && action.Arguments.Command == 0x41)
            {
                return _session.TryShowPage(FrontEndPage.Extras);
            }

            if (Page is FrontEndPage.Graphics or FrontEndPage.Sound or FrontEndPage.Controls)
            {
                return _session.TryShowPage(FrontEndPage.Options);
            }

            if (action.Arguments.NextPage != FrontEndPage.None)
            {
                return _session.TryShowPage(action.Arguments.NextPage);
            }
        }
        return false;
    }

    /// <summary>Invert Mouse, the one tick box (widget type 6) this program can change: its value turns at a release over it, not at the press
    /// (<c>0x00529DC0</c>).</summary>
    private bool IsTickBox(FrontEndWidgetId id)
    {
        return Page == FrontEndPage.Controls && Options is not null && id.Value == 152;
    }

    private HoverState Hover(FrontEndWidgetId id)
    {
        if (!_hover.TryGetValue(id, out HoverState? state))
        {
            _hover.Add(id, state = new HoverState());
        }

        return state;
    }
    private void PageChanged(FrontEndPage page)
    {
        _underPointer = null; _pressedWidget = null; _hover.Clear();
        if (page is FrontEndPage.Graphics or FrontEndPage.Sound or FrontEndPage.Controls)
        {
            Options?.Enter(page);
        }

        if (page != FrontEndPage.Dialog)
        {
            Dialog = null;
        }
    }
    public void Dispose()
    {
        _session.PageChanged -= PageChanged;
        if (PetDungeon is not null) { PetDungeon.LaunchRequested -= ForwardLaunch; }
    }
}
