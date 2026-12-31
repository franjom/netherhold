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
    private HudCanvas? _dangleCanvas;

    /// <summary>The creature, Chicken or flag on top of the hand, hanging from the pointer under the hand's own sprite
    /// (<see cref="HeldCreatureDangle"/> has the rule and the mesh; this only blits it).</summary>
    private void DrawHeldDangle(bool shown, long milliseconds)
    {
        if (_sources == null || _world == null || _simulation == null || _handCursor == null)
        {
            return;
        }

        if (_dangleCanvas == null)
        {
            // On the hand's own layer, under the hand (above the placement icons' layer): DK2's hand is a software cursor
            // over the frame (HeldCreatureDangle has the reading and its open step).
            _dangleCanvas = new HudCanvas { Name = "HeldDangle", Load = _sources.ModelTexture };
            _handCursor.AddUnderlay(_dangleCanvas);
        }

        _dangleFrame.Clear();
        if (shown)
        {
            Vector2 size = GetViewport().GetVisibleRect().Size;
            int width = (int)size.X, height = (int)size.Y;
            // The hand's own scale, so the creature keeps DK2's across-the-screen ratio to the hand (HeldCreatureDangle.Scale).
            float hudFactor = new HudScaleLayout(width, height, _handCursor.UiScale).Factor;
            _world.BuildHeldDangle(_dangle, _simulation.World, _simulation.Database, _viewer, _pointer.X, _pointer.Y, height,
                hudFactor, milliseconds, _dangleFrame);
        }

        _dangleCanvas.Present(_dangleFrame, Vector2.Zero, 1, 1);
    }
}
