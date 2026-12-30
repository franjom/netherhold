// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.


using DK2.Presentation;
using DK2.Simulation;
using Godot;
using NumericsVector2 = System.Numerics.Vector2;
using NumericsVector3 = System.Numerics.Vector3;

namespace DK2.GodotAdapter;

public partial class InGameHud
{
    private readonly HudFrame _ringsFrame = new HudFrame();
    private BattleNoticeTriggers? _noticeTriggers;
    private (int X, int Y)? _callRaisedAt;
    private BattleNotice? _ringsNotice, _callNotice;
    private AlarmRings? _alarmRings;
    private HudCanvas? _ringsCanvas;
    private ClassicTabletCanvas? _callCanvas;

    private void OpenBattleNotices(TabletMesh? mesh, AlarmRings? rings)
    {
        _noticeTriggers = new BattleNoticeTriggers(_viewer);
        _ringsNotice = new BattleNotice(0);
        _callNotice = new BattleNotice(mesh?.Points.Length ?? 0);
        _alarmRings = rings;
        var layer = new CanvasLayer { Name = "BattleNoticeLayer", Layer = BattleFlyInLayer };
        AddChild(layer);
        _ringsCanvas = new HudCanvas { Name = "AlarmRings", Load = _sources!.Texture };
        layer.AddChild(_ringsCanvas);
        if (mesh != null)
        {
            _callCanvas = new ClassicTabletCanvas(layer.GetCanvas(), mesh, _world!.TabletTexture);
        }
    }

    /// <summary>The alarm's rings and the Call to Arms tablet (<see cref="BattleNotice"/>), after the battle fly-in as in
    /// <c>0x0042C390</c>.</summary>
    private void DrawBattleNotices(HudVisibility visibility, bool collapsed, long now)
    {
        if (_noticeTriggers == null || _battleTab == null || _scriptedView == null || _simulation == null || _world == null)
        {
            return;
        }

        Vector2 size = GetViewport().GetVisibleRect().Size;
        var screen = new HudScreen((int)size.X, (int)size.Y);
        _noticeTriggers.Capture(_simulation.World, _simulation.Database);
        if (_noticeTriggers.AlarmFired)
        {
            _ringsNotice!.StartRings(now, screen, Centre(BattleTabButton.Alarm));
        }

        if (_callRaisedAt is { } flag)
        {
            _callRaisedAt = null;
            // On the floor (0x0042C210).
            NumericsVector2? from = _world.TryScreenPoint(new NumericsVector3(flag.X / 4096f, TileHeights.Floor, -flag.Y / 4096f), out Vector2 at)
                && new Rect2(Vector2.Zero, size).HasPoint(at) ? new NumericsVector2(at.X, at.Y) : null;
            _callNotice!.StartCallToArms(now, screen, from, Centre(BattleTabButton.CallToArms));
        }

        bool letterboxed = _scriptedView.LetterboxBar > 0, paused = _hudControls.OptionsVisible;
        _ringsFrame.Clear();
        if (_ringsNotice!.BeginFrame(now, visibility.ShowNormalHud, letterboxed, paused, [], _battleFlyInRandom))
        {
            _alarmRings?.Draw(_ringsNotice.Tablet, now, screen.Height, _ringsFrame);
            _ringsNotice.EndFrame(now);
        }

        _ringsCanvas!.Present(_ringsFrame, Vector2.Zero, 1, 1);
        if (_callNotice!.BeginFrame(now, visibility.ShowNormalHud, letterboxed, paused, _battlePoints, _battleFlyInRandom))
        {
            _callCanvas?.Show(_callNotice.Tablet, BattleNotice.CallToArmsItem, 0, 0, screen.Height);
            _callNotice.EndFrame(now);
        }
        else
        {
            _callCanvas?.Hide();
        }

        NumericsVector2 Centre(BattleTabButton button)
        {
            Vector2 centre = _battleTab!.ButtonCentre(button, collapsed);
            return new NumericsVector2(centre.X, centre.Y);
        }
    }

    private void CallToArmsRaised(int x, int y)
    {
        _callRaisedAt = (x, y);
    }

    private void CloseBattleNotices()
    {
        _callCanvas?.Dispose();
        _callCanvas = null; _ringsCanvas = null;
        _callRaisedAt = null; _noticeTriggers = null; _ringsNotice = null; _callNotice = null; _alarmRings = null;
    }
}
