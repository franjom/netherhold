// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The special-box use predicate for the contextual finger, distinct from arms pickup permission.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/specials.md")]
public static class SpecialHover
{
    /// <summary>Special arm of 0x0049C160: flag0x100, not dragged, viewer/neutral ownership and own floor.
    /// Only the native dragged flag gates this arm; generic arms identity is separate.</summary>
    public static bool CanUse(WorldState world, ObjectDef definition, ObjectState box, PlayerId viewer)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }
        if (definition is null)
        {
            throw new ArgumentNullException(nameof(definition));
        }
        if (box is null)
        {
            throw new ArgumentNullException(nameof(box));
        }

        return definition.IsSpecial && MayUseObject(world, definition, box, viewer);
    }

    /// <summary>0x0049C160 for any object but the Call to Arms flag (type 10) and a definition whose byte <c>+0x113</c> is
    /// 0x82, neither built: flag 0x100, not dragged, the viewer's or the neutral player's, on the viewer's own tile. Hand_Click
    /// asks it before a non-special object's arms (0x00407BD1), the Casino lever's among them.</summary>
    public static bool MayUseObject(WorldState world, ObjectDef definition, ObjectState thing, PlayerId viewer)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (definition is null)
        {
            throw new ArgumentNullException(nameof(definition));
        }

        if (thing is null)
        {
            throw new ArgumentNullException(nameof(thing));
        }

        return definition.CanBePickedUp && !thing.BeingDragged
            && (thing.OwnerPlayerId == viewer.Value || thing.OwnerPlayerId == PlayerIds.Neutral)
            && world.TileAtIndex(thing.TileIndex).OwnerPlayerId == viewer.Value;
    }
}
