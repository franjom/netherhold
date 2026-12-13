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
    /// Object hauling currently represents dragging by its carrier link (Q925).</summary>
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

        return definition.IsSpecial && definition.CanBePickedUp
            && box.CarriedByCreatureId < 0
            && (box.OwnerPlayerId == viewer.Value || box.OwnerPlayerId == PlayerIds.Neutral)
            && world.TileAtIndex(box.TileIndex).OwnerPlayerId == viewer.Value;
    }
}
