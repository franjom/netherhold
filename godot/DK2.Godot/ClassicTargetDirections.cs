// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using System.Collections.Generic;
using DK2.Art.Textures;
using DK2.Core;
using DK2.Presentation;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>Draws the icons pointing to marked targets (<see cref="TargetDirectionHud"/>) under every panel, which take
/// their presses first.</summary>
public partial class ClassicTargetDirections : Node
{
    private readonly HudFrame _frame = new HudFrame();
    private readonly TargetDirectionHud _hud = new TargetDirectionHud();
    private HudCanvas? _canvas;
    private HudScaleLayout _layout;
    /// <summary>Screen pixel of the canvas's local (0, 0), rounded as drawn; the pointer is measured from it.</summary>
    private Vector2 _origin;

    /// <summary>Whether a drag begun in the world is running, which keeps presses from the HUD (0x004065CB).</summary>
    public Func<bool>? WorldDragging { get; set; }

    /// <summary>The HUD scale percent.</summary>
    public int UiScale { get; set; } = 100;

    /// <summary>The tile a right press asks the camera to glide to.</summary>
    public event Action<TilePos>? Glide
    {
        add { _hud.Glide += value; }
        remove { _hud.Glide -= value; }
    }

    /// <summary>Makes the canvas; call before it enters the tree.</summary>
    /// <param name="image">A HUD catalogue image by name.</param>
    public void Open(Func<string, RgbaImage> image)
    {
        if (_canvas != null)
        {
            throw new InvalidOperationException("The target directions are already open.");
        }

        var canvas = new HudCanvas { Name = "HudCanvas", Load = image, Visible = false };
        // Decode the art before keeping the canvas so a failed decode leaves no partial panel.
        try
        {
            foreach (HudImage art in TargetDirectionHud.Images())
            {
                canvas.Preload(art);
            }
        }
        catch { canvas.Free(); throw; }
        _canvas = canvas;
        AddChild(_canvas);
    }

    /// <summary>Whether a screen pixel (top-left origin) is on an icon taking input, so a host keeps it from the world.</summary>
    public bool ContainsPointer(Vector2 screenPosition)
    {
        (float x, float y) = ToVirtual(screenPosition);
        return _hud.ContainsPointer(x, y);
    }

    /// <summary>Places the icons for this frame's camera and presents them.</summary>
    public void Draw(HudVisibility visibility, bool collapsed, IReadOnlyList<FpPosition3> targets, FpPosition3 focus, MinimapCameraView? view)
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        int width = (int)size.X, height = (int)size.Y;
        if (_canvas == null || width <= 0 || height <= 0)
        {
            return;
        }

        _layout = new HudScaleLayout(width, height, UiScale);
        _origin = new Vector2(0, _layout.BottomOriginPixels);
        _frame.Clear();
        _hud.Build(_layout, view is null ? new HudVisibility(false, false) : visibility, collapsed, targets, focus,
            view ?? default, _frame);
        _canvas.Visible = _frame.Count > 0;
        _canvas.Present(_frame, _origin, _layout.Screen.Scale, _layout.Factor);
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { Pressed: true } button || WorldDragging?.Invoke() == true)
        {
            return;
        }

        int index = button.ButtonIndex switch { MouseButton.Left => 0, MouseButton.Right => 1, MouseButton.Middle => 2, _ => -1 };
        (float x, float y) = ToVirtual(button.Position);
        if (index >= 0 && _hud.PointerDown(x, y, index))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>A screen pixel in virtual units, from the same rounded origin the drawing uses.</summary>
    private (float X, float Y) ToVirtual(Vector2 screen)
    {
        float unit = _layout.Height <= 0 ? 1 : _layout.Factor * _layout.Screen.Scale;
        return ((screen.X - _origin.X) / unit, (screen.Y - _origin.Y) / unit);
    }
}
