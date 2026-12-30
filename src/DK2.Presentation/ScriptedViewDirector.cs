// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.Concurrent;
using DK2.Core;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>Plays what the level script asks of the viewer's own view (actions 24, 31 and 38,
/// ADR-0496): the camera path on the drawn world's tick, which the script's condition 72 counts
/// too, and the letterbox and the Mentor's subtitles on the wall clock, as DK2's camera and
/// speech system run on theirs. Other keepers' requests are
/// dropped, as DK2 runs those arms for its local player only.</summary>
/// <remarks>Requests arrive during a tick, possibly off the main thread, and are applied by
/// <see cref="Update"/>.</remarks>
public sealed class ScriptedViewDirector : ISimulationEventSink
{
    private readonly PlayerId _viewer;
    private readonly Func<int, IReadOnlyList<KcsFrame>?> _loadPath;
    private readonly Func<int, string?> _subtitle;
    private readonly ISimulationEventSink? _downstream;

    public ScriptedViewDirector(
        PlayerId viewer,
        Func<int, IReadOnlyList<KcsFrame>?> loadPath,
        Func<int, string?> subtitle,
        ISimulationEventSink? downstream = null)
    {
        _viewer = viewer;
        _loadPath = loadPath;
        _subtitle = subtitle;
        _downstream = downstream;
    }

    private readonly ConcurrentQueue<ScriptedViewRequest> _requests = new ConcurrentQueue<ScriptedViewRequest>();
    private readonly CinematicLetterbox _letterbox = new CinematicLetterbox();
    private readonly SubtitleQueue _subtitles = new SubtitleQueue();
    // Bridge +0x72 is separate from world randomness. Other bridge consumers are not yet shared.
    private readonly Dk2Lcg _bridgeRandom = new Dk2Lcg(1);
    public int PendingCameraJitters { get; private set; }
    public FpPosition3 CameraJitter { get; private set; }
    /// <summary>One render frame's horizontal offset in the shared world frame; paths suppress shake.</summary>
    public System.Numerics.Vector3 RenderCameraJitter
    {
        get
        {
            return PathPlaying ? default : new System.Numerics.Vector3(
        CameraJitter.X.Raw / (float)Fp32.One, 0, -CameraJitter.Y.Raw / (float)Fp32.One);
        }
    }

    private CameraPathPlayback? _path;
    private TilePos? _move;
    private double _now;
    private double _renderTick;
    private HudFlashRequest? _flash;
    private uint _flashStartedAt;
    private bool _speechAudioEnabled;
    private CameraModeId _mode;
    // A steady adapter sample must not undo action 15's selected mode on the next render.
    private CameraModeId _sampledMode;
    private bool _hasMode;
    private CameraModeId? _deferredMode;
    private SpeechLineId? _speechLine;

    public bool ReadsDetail
    {
        get
        {
            return _downstream?.ReadsDetail ?? false;
        }
    }

    public void Emit(in SimEvent simEvent)
    {
        // The kinds DK2 sends to no keeper in particular (the flash descriptor, the Mentor countdown,
        // a creature tree's camera glide) reach every viewer when addressed to no keeper
        // (ADR-0767, ADR-0768); any other kind only its own keeper.
        if (simEvent.ScriptedView is { } request && (request.Player == _viewer
                || request.Player == PlayerIds.Unowned
                    && request.Kind is ScriptedViewKind.FlashButton or ScriptedViewKind.MentorSpeech or ScriptedViewKind.CameraMove))
        {
            _requests.Enqueue(request);
        }

        _downstream?.Emit(simEvent);
    }

    public bool PathPlaying
    {
        get
        {
            return _path is not null;
        }
    }

    /// <summary>A script's camera mode (game action 15), once no path holds it back.</summary>
    public event Action<CameraModeId>? CameraModeRequested;
    public event Action<bool>? GuiVisibilityRequested;

    /// <summary>The win screen asked for (interface slot <c>+0x40</c>).</summary>
    public event Action? WinScreenRequested;
    public event Action<int, bool>? SpeechRequested;
    /// <summary>A Mentor-bank line (sound event id, clear the queue first): the time-limit countdown,
    /// which DK2 queues without a subtitle.</summary>
    public event Action<int, bool>? MentorSpeechRequested;
    public event Action? SpeechSkipped;

    /// <summary>Game action 6: zoom to the first value over the second's milliseconds.</summary>
    public event Action<int, int>? ZoomRequested;

    /// <summary>The keeper's Call to Arms was cast with no flag standing, at this point in map units.</summary>
    public event Action<int, int>? CallToArmsRaised;

    /// <summary>The creature game action 17 has the camera follow, 0 for none.</summary>
    public int FollowedCreatureId { get; private set; }
    public int LetterboxRequestCount
    {
        get
        {
            return _letterbox.RequestCount;
        }
    }

    public HudFlashTarget? ActiveFlashTarget
    {
        get
        {
            return _flash?.Target;
        }
    }

    public KeeperResourceFlash ResourceFlash
    {
        get
        {
            return _flash?.Target == HudFlashTarget.Mana ? KeeperResourceFlash.Mana
                : _flash?.Target == HudFlashTarget.Gold ? KeeperResourceFlash.Gold : KeeperResourceFlash.None;
        }
    }

    public void ClearFlash(HudFlashTarget target)
    {
        if (_flash?.Target == target)
        {
            _flash = null;
        }
    }
    public HudVisibility HudFor(ClassicCameraMode normalMode)
    {
        return HudVisibilityRules.ForCamera(
        PathPlaying ? CameraModeId.ScriptedPath : new CameraModeId((ushort)normalMode), _letterbox.RequestCount);
    }

    /// <summary>The visibility of the game's HUD during a scripted view: this view's camera visibility
    /// (<see cref="HudFor"/>: hidden while a path plays or the letterbox is asked for) under the HUD's own gates.</summary>
    public HudVisibility PlayedHud(ClassicHudControls controls, ClassicCameraMode normalMode)
    {
        return (controls ?? throw new ArgumentNullException(nameof(controls))).Visibility(HudFor(normalMode));
    }

    /// <summary>FLASH_BUTTON on the bottom panel (tab-alerts.md), once per drawn frame: the flash is dropped once its
    /// item is in use (<see cref="BottomPanelFlash.ClearedByUse"/>), and the target left is the one to draw.</summary>
    public HudFlashTarget? PanelFlash(HudToolState tools, BottomPanelOpenSet open)
    {
        if (tools is null)
        {
            throw new ArgumentNullException(nameof(tools));
        }

        if (ActiveFlashTarget is HudFlashTarget flash
            && BottomPanelFlash.ClearedByUse(flash, tools.ActiveTool, tools.SelectedRoomId, tools.PanelChoice, open))
        {
            ClearFlash(flash);
        }

        return ActiveFlashTarget;
    }

    /// <summary>The path on screen, or null.</summary>
    public int? PathId
    {
        get
        {
            return _path?.PathId;
        }
    }

    /// <summary>How far through its frames the path on screen is (<see cref="CameraPathPlayback.Progress"/>), or null.</summary>
    public double? PathProgress
    {
        get
        {
            return _path?.Progress;
        }
    }

    /// <summary>A path started with <c>plain</c> 0 is on screen: DK2 draws the possession roof (camera flag <c>0x20</c>,
    /// <c>0x0044AB60</c>).</summary>
    public bool RoofPathPlaying
    {
        get
        {
            return _path is { Plain: false };
        }
    }

    /// <summary>The path's camera this frame, or null when the ordinary camera has the view.</summary>
    public CameraPathPose? Pose
    {
        get
        {
            return _path?.Pose();
        }
    }

    /// <summary>Each letterbox bar's height as a fraction of the screen's.</summary>
    public float LetterboxBar
    {
        get
        {
            return _letterbox.Bar(_now);
        }
    }

    /// <summary>The subtitle to draw: DK2 draws one only while the camera is on a path
    /// (<c>0x00403FB0</c>), in the bottom bar.</summary>
    public string? Subtitle
    {
        get
        {
            int line = _speechAudioEnabled ? _speechLine?.Value ?? -1 : _subtitles.Current;
            return _path is not null && line >= 0 ? _subtitle(line) : null;
        }
    }
    public void SetSpeechPlayback(bool enabled, SpeechLineId? line)
    {
        _speechAudioEnabled = enabled; _speechLine = line;
    }

    /// <summary>Takes the latest action 26 glide target, if one came since the last call.</summary>
    public bool TryTakeCameraMove(out TilePos tile)
    {
        tile = _move.GetValueOrDefault();
        bool any = _move.HasValue;
        _move = null;
        return any;
    }

    /// <summary><c>0x0044A270(0)</c>: a move lasts a tenth of the summed squares of its
    /// quarter-unit offsets, 25.6 ms per square tile, and at most 500 ms.</summary>
    public static double GlideMilliseconds(float tilesX, float tilesY)
    {
        return Math.Min(25.6 * (tilesX * tilesX + tilesY * tilesY), 500);
    }

    /// <param name="nowMilliseconds">The wall clock, for the letterbox and the subtitles.</param>
    /// <param name="renderTick">The drawn world's tick plus its fraction toward the next, for
    /// the camera path (<see cref="CameraPathPlayback.Seek"/>).</param>
    public void Update(double nowMilliseconds, double renderTick, CameraModeId mode = default)
    {
        if (!_hasMode)
        {
            _mode = mode;
            _letterbox.SetInitialMode(mode);
            _hasMode = true;
        }
        else if (mode != _sampledMode)
        {
            _letterbox.ChangeMode(_mode, mode, nowMilliseconds);
            _mode = mode;
        }
        _sampledMode = mode;
        _now = nowMilliseconds;
        _renderTick = renderTick;
        if (_flash is { DurationSeconds: > 0 } flash
            && unchecked(_flashStartedAt + flash.DurationSeconds * 1000) < unchecked((uint)_now))
        {
            _flash = null;
        }
        // The path that has run out ends before the requests, so the next one the script
        // started on that tick follows it.
        SeekPath();
        while (_requests.TryDequeue(out ScriptedViewRequest request))
        {
            Apply(request);
        }

        CameraJitter = default;
        if (PendingCameraJitters > 0)
        {
            PendingCameraJitters--;
            CameraJitter = new FpPosition3(new Fp32(_bridgeRandom.NextInt(200) - 100), new Fp32(_bridgeRandom.NextInt(200) - 100), new Fp32(0));
        }
        SeekPath();
        _subtitles.Update(_now);
        _ = _letterbox.Bar(_now);
    }

    private void SeekPath()
    {
        if (_path is null)
        {
            return;
        }

        _path.Seek(_renderTick);
        if (_path.Finished)
        {
            EndPath();
        }
    }

    /// <summary>Places the camera on the clock used to draw the creatures, without consuming requests.</summary>
    public void SeekCamera(double renderTick)
    {
        _renderTick = renderTick;
        SeekPath();
    }

    /// <summary>Escape or Space (<c>0x00405362</c>): with a path playing, end it. Returns whether
    /// there was one, so the caller tells the simulation. Our choice: the subtitles stand in for
    /// the speech and are cleared, the line on screen with them, because the owner sees DK2 show
    /// the next line, the Lord's, at once after a skip (2026-10-20). What <c>0x00568140</c>
    /// does to a playing line is unread (camera-paths.md).</summary>
    public bool Skip()
    {
        if (_path is null)
        {
            return false;
        }

        _subtitles.Clear(endShown: true);
        _speechLine = null;
        SpeechSkipped?.Invoke();
        EndPath();
        return true;
    }

    private void Apply(ScriptedViewRequest request)
    {
        switch (request.Kind)
        {
            case ScriptedViewKind.CameraJitter:
                PendingCameraJitters = unchecked(PendingCameraJitters + request.Value);
                break;
            case ScriptedViewKind.FlashButton:
                _flash = request.FlashButton is { Enabled: true } active && active.Target.Category != byte.MaxValue
                    ? active : null;
                _flashStartedAt = unchecked((uint)_now);
                break;
            case ScriptedViewKind.CameraPath:
                // The simulation refuses a start while a path plays (CameraPathRules.TryStart), so
                // a request it sent is the path the script now has; one still drawn gives way.
                if (_loadPath(request.Value) is not { Count: > 0 } frames)
                {
                    return;
                }

                if (_path is not null)
                {
                    EndPath();
                }

                _path = new CameraPathPlayback(request.Value, frames, request.Tile, request.Tick, plain: request.Flag);
                _letterbox.ChangeMode(_mode, CameraModeId.ScriptedPath, _now);
                // Every in-game start leaves camera flag 0x8 clear, so 0x0044A370 raises the letterbox.
                _letterbox.Raise(_now);
                break;
            case ScriptedViewKind.CameraPathSkipped:
                if (_path is not null)
                {
                    EndPath();
                }

                break;
            case ScriptedViewKind.Letterbox:
                GuiVisibilityRequested?.Invoke(!request.Flag);
                bool animate = !_mode.IsPossession;
                if (request.Flag)
                {
                    _letterbox.Raise(_now, animate);
                }
                else if (request.Value == 2)
                {
                    _letterbox.ForceOff(_now, animate);
                }
                else
                {
                    _letterbox.Lower(_now, animate);
                }

                break;
            case ScriptedViewKind.CameraMove:
                if (!_mode.BlocksScriptedMove)
                {
                    _move = request.Tile;
                }

                break;
            case ScriptedViewKind.CameraZoom:
                ZoomRequested?.Invoke(request.Value, request.Value2);
                break;
            case ScriptedViewKind.CallToArmsRaised:
                CallToArmsRaised?.Invoke(request.Value, request.Value2);
                break;
            case ScriptedViewKind.CameraFollow:
                FollowedCreatureId = request.Value;
                break;
            case ScriptedViewKind.WinScreen:
                WinScreenRequested?.Invoke();
                break;
            case ScriptedViewKind.HideGui:
                GuiVisibilityRequested?.Invoke(false);
                break;
            case ScriptedViewKind.CameraMode:
                RequestMode(new CameraModeId(unchecked((ushort)request.Value)));
                break;
            // Action 0x84 empties the view once the path is over. A lost level is left on that frame, before the world is
            // drawn again; after a won one the adapter's blackout covers the world (Q907). Not built: a player who had won
            // and carried on sees the world until Space, where DK2 shows nothing (Q1779).
            case ScriptedViewKind.ViewFlag84:
                break;
            case ScriptedViewKind.MentorSpeech:
                MentorSpeechRequested?.Invoke(request.Value, request.Flag);
                break;
            case ScriptedViewKind.Speech:
                SpeechRequested?.Invoke(request.Value, request.Flag);
                // The parallel timer queue supplies speech-off subtitles; its introduction/skip
                // clear retains ADR-0535's presentation choice (camera-paths.md section9).
                if (request.Flag)
                {
                    _subtitles.Clear(endShown: true);
                }

                int line = request.Value - 1;
                if (_subtitle(line) is { } text)
                {
                    _subtitles.Enqueue(line, text.Length);
                }

                break;
        }
    }

    /// <summary><c>0x0044D8F0</c> without flag 0x8: the saved mode comes back, the keeper camera
    /// where it was, and the letterbox is lowered.</summary>
    private void EndPath()
    {
        _path = null;
        _letterbox.Lower(_now);
        if (_deferredMode is CameraModeId mode)
        {
            _deferredMode = null;
            RequestMode(mode);
        }
    }

    private void RequestMode(CameraModeId mode)
    {
        if (_path is not null)
        {
            _deferredMode = mode;
        }
        else
        {
            _letterbox.ChangeMode(_mode, mode, _now);
            _mode = mode;
            CameraModeRequested?.Invoke(mode);
        }
    }
}
