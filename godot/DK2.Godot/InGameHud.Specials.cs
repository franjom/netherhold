// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Presentation;
using Godot;

namespace DK2.GodotAdapter;

public partial class InGameHud
{
    /// <summary>One hover resolve for <paramref name="refreshes"/> host refreshes: the inputs do not change between them.</summary>
    private void RefreshSpecialHover(Vector2 at, int refreshes)
    {
        if (_simulation == null || _world == null || _worldView == null || _scriptedView == null
            || !Focused || !_pointerInWindow || PossessionPointerHeld || _world.View == null)
        {
            return;
        }
        HudVisibility menu = _scriptedView.PlayedHud(_hudControls, ClassicCameraMode.Dungeon);
        HudVisibility visibility = PossessionHud.OrdinaryVisibility(menu, _possession);
        if (!visibility.AllowOrdinaryInput || !GetViewport().GetVisibleRect().HasPoint(at)
            || PointerOverHud(at, visibility) || PointerTile(at, visibility) is not TilePos tile)
        {
            return;
        }
        _world.RefreshSpecialHover(ResolveWorldHover(at, tile, visibility), _simulation.Database, refreshes);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (RefreshesSpecialHover(@event) && @event is InputEventMouse mouse)
        {
            RefreshSpecialHover(mouse.Position, 1);
        }
    }

    internal static bool RefreshesSpecialHover(InputEvent @event)
    {
        return @event is InputEventMouseButton
        {
            ButtonIndex: MouseButton.Left or MouseButton.Right or MouseButton.Middle or MouseButton.Xbutton1,
        };
    }
}
