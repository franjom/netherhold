// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using Godot;
using NumericsVector2 = System.Numerics.Vector2;

namespace DK2.GodotAdapter;

/// <summary>Draws the last level's reward tablets as a campaign level opens (<see cref="StartRewards"/>).</summary>
public partial class InGameHud
{
    private StartRewards? _startRewards;
    private ClassicTabletCanvas? _startRewardCanvas;
    private bool _startRewardsDue;

    /// <summary>Only a campaign level seen from before the second turn has them, so a loaded save shows none.</summary>
    private void OpenStartRewards(LevelDef? level, TabletMesh? mesh)
    {
        if (level == null || mesh == null || _world == null || _context?.Mode != GameSessionMode.Campaign
            || _simulation!.World.CurrentTick.Value >= StartRewards.StartTurn)
        {
            return;
        }

        var layer = new CanvasLayer { Name = "StartRewardLayer", Layer = BattleFlyInLayer };
        AddChild(layer);
        _startRewardCanvas = new ClassicTabletCanvas(layer.GetCanvas(), mesh, _world.TabletTexture);
        _startRewards = new StartRewards(StartRewards.RewardsOf(level), mesh.Points);
        _startRewards.SpeechRequested += QueueRewardSpeech;
        _startRewardsDue = true;
    }

    private void DrawStartRewards(HudVisibility visibility, long now)
    {
        if (_startRewards == null || _simulation == null || _scriptedView == null || _panel == null)
        {
            return;
        }

        if (_startRewardsDue && _simulation.World.CurrentTick.Value >= StartRewards.StartTurn)
        {
            _startRewardsDue = false;
            _startRewards.Start();
        }

        if (_winScreen?.Started == true)
        {
            _startRewards.Close();
        }

        if (_startRewards.Current is not RewardItem item)
        {
            _startRewardCanvas?.Hide();
            return;
        }

        Vector2 size = GetViewport().GetVisibleRect().Size;
        var screen = new HudScreen((int)size.X, (int)size.Y);
        bool shown = visibility.ShowNormalHud && _scriptedView.LetterboxRequestCount == 0 && !_scriptedView.PathPlaying
            && !_hudControls.OptionsVisible;
        bool speaks = _mixer is { SpeechEnabled: true } && _mixer.Speaks(SoundCategory.Mentor, new SoundId(item.SpeechTextId + 1));
        if (_startRewards.Update(now, shown, speaks, screen, TabCentre) && _startRewards.Current is RewardItem drawn)
        {
            _startRewardCanvas?.Show(_startRewards.Tablet, drawn.Id, 0, 0, screen.Height);
        }
        else
        {
            _startRewardCanvas?.Hide();
        }
    }

    private NumericsVector2 TabCentre(BottomPanelCategory category)
    {
        Vector2 centre = _panel!.TabCentre(category);
        return new NumericsVector2(centre.X, centre.Y);
    }

    private void CloseStartRewards()
    {
        _startRewardCanvas?.Dispose();
        _startRewardCanvas = null;
        _startRewards = null;
    }
}
