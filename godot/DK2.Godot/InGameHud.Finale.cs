// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.


using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Data.Text;
using DK2.Presentation;
using DK2.Simulation;
using Godot;

namespace DK2.GodotAdapter;

public partial class InGameHud
{
    private WinScreen? _winScreen;
    private ClassicTabletCanvas? _rewardCanvas;
    private BitmapTextItem? _rewardText;

    private void OpenWinScreen(string install, LevelDef? level, TabletMesh? mesh)
    {
        if (level == null || _world == null || _scriptedView == null || _resultFlow == null)
        {
            return;
        }

        var layer = new CanvasLayer { Name = "WinScreenLayer", Layer = SubtitleLayer - 1 };
        AddChild(layer);
        if (mesh != null)
        {
            _rewardCanvas = new ClassicTabletCanvas(layer.GetCanvas(), mesh, _world.TabletTexture);
        }

        _rewardText = new BitmapTextItem(layer.GetCanvas()) { ReplacementFont = _subtitleFace };

        string path = Path.Combine(LevelSubtitles.TextFolder(install), "Speech.str");
        Dk2StringTable? speech = null;
        try
        {
            if (File.Exists(path))
            {
                speech = Dk2StringTable.Open(path);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            GD.PushWarning("DK2.Godot: reward text unavailable: " + ex.Message);
        }

        // Under the tablet (102) and the prompt (103), over the world and the HUD (100).
        var blackoutLayer = new CanvasLayer { Name = "WinBlackoutLayer", Layer = SubtitleLayer - 2 };
        AddChild(blackoutLayer);
        _winBlackout = new ColorRect { Color = new Color(0, 0, 0, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        _winBlackout.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        blackoutLayer.AddChild(_winBlackout);

        _winScreen = new WinScreen(WinScreen.RewardsOf(level),
            id => speech != null && speech.TryResolve(id, out string text) ? text : null, mesh?.Points);
        _winScreen.SpeechRequested += QueueRewardSpeech;
        _resultFlow.WinScreen = _winScreen;
        _scriptedView.WinScreenRequested += StartWinScreen;
    }

    /// <summary>How long the world takes to go black after the pickup's camera path, measured from the owner's recording of
    /// DK2's Level 1 win (2026-12-06): the mean brightness falls about linearly from 1:39.6 to 1:49 and stays black through
    /// the rewards and the title card (Q907). What draws DK2's fade is unread.</summary>
    private const double WinBlackoutSeconds = 9.5;

    private ColorRect? _winBlackout;
    private double? _winBlackoutStart;
    /// <summary>The pickup path's progress when the blackout started under it, or null when no path played then.</summary>
    private double? _winBlackoutPathFrom;

    /// <summary>Once the Reaper has taken the gem and no camera path plays, the world fades to black and stays black until
    /// the player continues (action 134) or leaves; the tablet and the prompt draw above it.</summary>
    private void UpdateWinBlackout()
    {
        if (_winBlackout == null || _simulation == null || _scriptedView == null)
        {
            return;
        }

        ref PlayerState player = ref _simulation.World.Player(_viewer);
        bool active = player.Status == PlayerStatus.Won && player.Finale.PickupTick > 0
            && (player.Finale.Flags & FinaleRules.Continued) == 0;
        // It starts when the pickup's path ends or the win screen starts (a turn after effect 258), whichever is first: our
        // path 101 can outlast effect 258, whose beams darken the view, and the world must not come back between the two.
        if (!active || (_winBlackoutStart == null && _scriptedView.PathPlaying && _winScreen?.Started != true))
        {
            // Held already while the pickup's path plays, so the first frame after it cannot start a reward before the fade.
            if (_winScreen != null)
            {
                _winScreen.Held = active;
            }

            _winBlackoutStart = null;
            _winBlackoutPathFrom = null;
            _winBlackout.Color = new Color(0, 0, 0, 0);
            return;
        }

        if (_winBlackoutStart == null)
        {
            _winBlackoutStart = _elapsed;
            _winBlackoutPathFrom = _scriptedView.PathProgress;
            GD.Print("DK2.Godot: the finale's blackout starts at tick ", _simulation.World.CurrentTick.Value);
        }

        _winBlackout.Position = Vector2.Zero;
        _winBlackout.Size = GetViewport().GetVisibleRect().Size;
        float alpha = (float)Math.Clamp((_elapsed - _winBlackoutStart.Value) / WinBlackoutSeconds, 0d, 1d);
        // Started while the pickup's path still plays: black by the path's end, which then cuts to the keeper camera, so the
        // world the path's own falling view distance has darkened never comes back (the owner's choice; DK2 starts its fade
        // after the cut, Q907). Once black it stays black.
        if (_winBlackoutPathFrom is double from)
        {
            double progress = _scriptedView.PathProgress ?? 1d;
            alpha = Math.Max(alpha, from >= 1d ? 1f : (float)Math.Clamp((progress - from) / (1d - from), 0d, 1d));
        }

        alpha = Math.Max(alpha, _winBlackout.Color.A);
        _winBlackout.Color = new Color(0, 0, 0, alpha);
        // DK2's world is black before the first reward shows (the owner's recording: black at 1:49, the tablet at 1:55).
        if (_winScreen != null)
        {
            _winScreen.Held = alpha < 1f;
        }
    }

    /// <summary>The finale's landing and pickup paths aimed at the drawn Reaper with the eye kept out of rock
    /// (<see cref="FinaleCameraFraming"/>); any other path, or no drawn Reaper, plays as authored.</summary>
    private CameraPathPose FrameFinalePath(CameraPathPose path)
    {
        if (_simulation == null || _world == null || !FinaleCameraFraming.Frames(_scriptedView?.PathId))
        {
            _finaleEye = null;
            return path;
        }

        WorldState world = _simulation.World;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.OwnerPlayerId != _viewer || creature.ReaperHidden
                || creature.Dk2StateId is < FinaleRules.VanishState or > FinaleRules.WalkState
                || !_world.TryGetCreaturePosition(new CreatureQueryTarget(creature.Id), out System.Numerics.Vector3 feet))
            {
                continue;
            }

            GameDatabase database = _simulation.Database;
            bool Solid(int x, int y)
            {
                var tile = new DK2.Core.TilePos(x, y);
                return !world.Contains(tile) || database.TerrainById(world.Tile(tile).TerrainId).IsSolid;
            }

            // A drawn point follows the body where a clip carries it away from the creature's point (the pickup clip
            // steps him forward and has no head point): the head less half a tile, else the gem in his hands (8000),
            // else the point above the feet.
            System.Numerics.Vector3 aim = _world.TryGetCreaturePoint(creature.Id, DK2.Art.Kmf.KmfControlPoint.Head, out System.Numerics.Vector3 head)
                ? head - new System.Numerics.Vector3(0, FinaleCameraFraming.HeadToChest, 0)
                : _world.TryGetCreaturePoint(creature.Id, DK2.Art.Kmf.KmfControlPoint.HeldGem, out System.Numerics.Vector3 gem)
                    ? gem
                    : FinaleCameraFraming.AimAt(feet);
            System.Numerics.Vector3 target = FinaleCameraFraming.PlaceEye(path.Position, aim, Solid);
            System.Numerics.Vector3 eye = target;
            // Eased from the last frame's eye on the same path, so a changing obstruction does not make it jump; an eased
            // point too near rock takes the clear one at once.
            if (_finaleEye is System.Numerics.Vector3 previous && _finaleEyePath == _scriptedView!.PathId)
            {
                System.Numerics.Vector3 eased = FinaleCameraFraming.Ease(previous, target, (float)(_elapsed - _finaleEyeAt));
                eye = FinaleCameraFraming.StandsClear(eased, Solid) ? eased : target;
            }

            _finaleEye = eye;
            _finaleEyePath = _scriptedView!.PathId;
            _finaleEyeAt = _elapsed;
            CameraPathPose framed = FinaleCameraFraming.Aim(path, eye, aim);
            return framed;
        }

        _finaleEye = null;
        return path;
    }

    private System.Numerics.Vector3? _finaleEye;
    private int? _finaleEyePath;
    private double _finaleEyeAt;

    private void QueueRewardSpeech(uint id)
    {
        _mixer?.QueueSpeech(SoundCategory.Mentor, new SoundId(id + 1));
    }

    private void StartWinScreen()
    {
        long now = (long)(_elapsed * 1000);
        _mixer?.StopSpeech(now);
        _winScreen?.Start(now);
    }

    private void DrawWinScreen(bool visible, int width, int height)
    {
        if (_rewardText == null)
        {
            return;
        }

        string? text = null;
        if (visible && _winScreen?.Current is RewardItem item)
        {
            _rewardCanvas?.Show(_winScreen.Tablet, item.Id, width * RewardTablet.CentreX, height * RewardTablet.CentreY, height);
            if (_mixer?.SpeechEnabled != true)
            {
                text = _winScreen.Text;
            }
        }
        else
        {
            _rewardCanvas?.Hide();
        }
        _rewardText.Show(text == null ? null : SubtitleFont(height), text, SubtitleLayout.WinScreenBox(width, height), 1f);
    }

    private void CloseWinScreen()
    {
        if (_scriptedView != null)
        {
            _scriptedView.WinScreenRequested -= StartWinScreen;
        }

        if (_winScreen != null)
        {
            _winScreen.SpeechRequested -= QueueRewardSpeech;
        }

        _rewardCanvas?.Dispose();
        _rewardCanvas = null;
        _rewardText?.Dispose();
        _rewardText = null;
        _winScreen = null;
    }
}
