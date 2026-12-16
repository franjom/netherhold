// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The end of a room build (<c>0x004F04F0</c>) or sale (<c>0x004F09B0</c>) runs <c>0x004EDF20</c> on each
/// tile of its rectangle, the sale's grown by one: every thing there has its floor taken afresh, so one that lay
/// on the old floor lies on the new one. Digging, claiming and a burnt bridge do not.</summary>
/// <remarks>Only what ours keeps a height for and does not ask again: a Special, book or crate, and a dead body.
/// A living creature reads its floor every turn (<see cref="CreaturePhysicsRules"/>). Over a lower floor DK2
/// lowers only the thing's floor word; ours puts the thing on the floor at once. Not built: a creature caught in
/// the air over a floor that is no lower is grounded, and the close a room attack runs (<c>0x00497EF2</c>).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-height.md")]
public static class FloorSettleRules
{
    /// <summary>A build over the tiles between two corners, both inclusive, has ended.</summary>
    public static void BuildClosed(WorldState world, GameDatabase database, TilePos a, TilePos b)
    {
        Settle(world, database, a, b, 0);
    }

    /// <summary>A sale over the tiles between two corners, both inclusive, has ended.</summary>
    public static void SaleClosed(WorldState world, GameDatabase database, TilePos a, TilePos b)
    {
        Settle(world, database, a, b, 1);
    }

    private static void Settle(WorldState world, GameDatabase database, TilePos a, TilePos b, int grow)
    {
        int left = Math.Min(a.X, b.X) - grow, right = Math.Max(a.X, b.X) + grow;
        int top = Math.Min(a.Y, b.Y) - grow, bottom = Math.Max(a.Y, b.Y) + grow;
        foreach (ObjectState thing in world.Objects)
        {
            if ((uint)thing.TileIndex < (uint)world.TileCount && Inside(world.TilePosition(thing.TileIndex))
                && thing.CarriedByCreatureId < 0 && !thing.InHand
                && database.ObjectById(thing.ObjectTypeId) is { } definition && ObjectAppearanceRules.IsFloatingPickup(definition))
            {
                thing.PosZ = FloorHeightRules.At(world, database, thing.PosX, thing.PosY);
            }
        }

        foreach (CreatureState body in world.Creatures)
        {
            if (CreatureDeathRules.IsCorpse(body) && body.CarriedByCreatureId < 0 && Inside(body.Tile))
            {
                body.PosZ = FloorHeightRules.RelativeAt(world, database, body.PosX, body.PosY);
            }
        }

        bool Inside(TilePos at)
        {
            return at.X >= left && at.X <= right && at.Y >= top && at.Y <= bottom;
        }
    }
}
