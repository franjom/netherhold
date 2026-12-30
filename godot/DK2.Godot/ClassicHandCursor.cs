// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Presentation;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>Draws the hand cursor from the Sprite.WAD frames for the current cursor kind and animation time.</summary>
public partial class ClassicHandCursor : Node
{
    /// <summary>Above the panels and the placement cursor's layer.</summary>
    public const int CanvasLayerIndex = 101;

    private readonly HudFrame _frame = new HudFrame();
    private readonly HandCursorAnimation _animation = new HandCursorAnimation();
    private CanvasLayer? _layer;
    private HudCanvas? _canvas;
    private HandCursorKind _kind;
    private int _sheetFrame;
    private bool _ownsPointer;

    /// <summary>The HUD scale percent, which scales the hand about the pointer.</summary>
    public int UiScale { get; set; } = 100;

    /// <summary>Whether the OS pointer is hidden while the hand, or no pointer, shows.</summary>
    public bool ManageSystemPointer { get; set; } = true;

    /// <summary>Opens the cursor over <paramref name="sheets"/>, which the caller disposes, and decodes every kind's sheet
    /// now so no frame decodes one on first use (ADR-0688); call before it enters the tree.</summary>
    public void Open(InstallHandCursorSheets sheets)
    {
        if (_canvas != null)
        {
            throw new InvalidOperationException("The hand cursor is already open.");
        }

        if (sheets is null)
        {
            throw new ArgumentNullException(nameof(sheets));
        }

        var layer = new CanvasLayer { Name = "Layer", Layer = CanvasLayerIndex };
        var canvas = new HudCanvas { Name = "HudCanvas", Load = sheets.Load, Visible = false };
        layer.AddChild(canvas);
        try
        {
            foreach (HandCursorKind kind in Enum.GetValues<HandCursorKind>())
            {
                if (kind != HandCursorKind.Default)
                {
                    canvas.Preload(HandCursorHud.Sheet(kind));
                }
            }
        }
        catch { layer.Free(); throw; }
        _canvas = canvas;
        _layer = layer;
        AddChild(layer);
    }

    /// <summary>Puts <paramref name="item"/> on the hand's own layer, drawn before the hand so the hand covers it (the held
    /// creature under DK2's software cursor, see HeldCreatureDangle). A CanvasLayer of the same number elsewhere would not do: Godot orders
    /// equal layer numbers by each CanvasLayer's index in its own parent, so a sibling of this node can land over the hand.</summary>
    public void AddUnderlay(CanvasItem item)
    {
        if (_layer == null)
        {
            throw new InvalidOperationException("The hand cursor is not open.");
        }

        _layer.AddChild(item);
        _layer.MoveChild(item, 0);
    }

    /// <summary>Shows <paramref name="kind"/> at its animation frame when <paramref name="pointer"/> is the Hand. Otherwise, or
    /// for the default kind, hides the hand and gives the pointer back, or keeps it hidden too for <see cref="HandPointer.None"/>.
    /// A new <paramref name="clip"/> (<see cref="HoverFeedback.Clip"/>) starts the animation over.</summary>
    public void Update(HandCursorKind kind, HandPointer pointer, long milliseconds, int clip = 0)
    {
        if (_canvas == null)
        {
            return;
        }

        if (pointer != HandPointer.Hand || kind == HandCursorKind.Default)
        {
            _kind = HandCursorKind.Default;
            _canvas.Visible = false;
            _animation.Reset();
            if (pointer == HandPointer.None)
            {
                HidePointer();
            }
            else
            {
                RestorePointer();
            }

            return;
        }
        _kind = kind;
        _sheetFrame = _animation.Advance(kind, milliseconds, clip);
        _canvas.Visible = true;
        HidePointer();
    }

    /// <summary>Places the shown frame with its anchor on <paramref name="pointer"/> (screen pixels from the top left).</summary>
    public void Draw(Vector2 pointer)
    {
        if (_canvas == null || _kind == HandCursorKind.Default)
        {
            return;
        }

        Vector2 size = GetViewport().GetVisibleRect().Size;
        int width = (int)size.X, height = (int)size.Y;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var screen = new HudScreen(width, height);
        _frame.Clear();
        HandCursorHud.Draw(_frame, _kind, _sheetFrame, new System.Numerics.Vector2(pointer.X, pointer.Y), screen,
            new HudScaleLayout(width, height, UiScale).Factor);
        _canvas.Present(_frame, Vector2.Zero, screen.Scale, 1);
    }

    private void HidePointer()
    {
        if (ManageSystemPointer && Input.MouseMode == Input.MouseModeEnum.Visible)
        {
            Input.MouseMode = Input.MouseModeEnum.Hidden;
            _ownsPointer = true;
        }
    }

    private void RestorePointer()
    {
        if (!_ownsPointer)
        {
            return;
        }

        if (Input.MouseMode == Input.MouseModeEnum.Hidden)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }

        _ownsPointer = false;
    }

    public override void _Notification(int what)
    {
        // Freed, not merely removed from the tree: the pointer is given back.
        if (what != NotificationPredelete)
        {
            return;
        }

        RestorePointer();
        _canvas = null;
        _layer = null;
    }
}
