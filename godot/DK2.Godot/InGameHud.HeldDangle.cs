// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Presentation;
using Godot;

namespace DK2.GodotAdapter;

public partial class InGameHud
{
    private readonly HeldCreatureDangle _dangle = new HeldCreatureDangle();
    private readonly HudFrame _dangleFrame = new HudFrame();
    private CanvasLayer? _dangleLayer;
    private HudCanvas? _dangleCanvas;

    /// <summary>The creature on top of the hand, hanging from the pointer under the hand's own sprite
    /// (<see cref="HeldCreatureDangle"/> has the rule and the mesh; this only blits it).</summary>
    private void DrawHeldDangle(bool shown, long milliseconds)
    {
        if (_sources == null || _world == null || _simulation == null)
        {
            return;
        }

        if (_dangleCanvas == null)
        {
            // Above the placement icons, below the hand cursor.
            _dangleLayer = new CanvasLayer { Name = "HeldDangle", Layer = ClassicHandCursor.CanvasLayerIndex };
            _dangleCanvas = new HudCanvas { Name = "Canvas", Load = _sources.Texture };
            _dangleLayer.AddChild(_dangleCanvas);
            AddChild(_dangleLayer);
            MoveChild(_dangleLayer, _handCursor!.GetIndex());
        }

        _dangleFrame.Clear();
        if (shown)
        {
            Vector2 size = GetViewport().GetVisibleRect().Size;
            _world.BuildHeldDangle(_dangle, _simulation.World, _simulation.Database, _viewer, _pointer.X, _pointer.Y, (int)size.X,
                milliseconds, _dangleFrame);
        }

        _dangleCanvas.Present(_dangleFrame, Vector2.Zero, 1, 1);
    }
}
