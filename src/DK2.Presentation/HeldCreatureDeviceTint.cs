// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The torture device the Hand tints while it holds a creature (<c>0x0040AE80</c> at
/// <c>0x0040B042..0x0040B0E8</c>): with a creature on top of the hand over a tile of any Torture
/// Chamber, the device <c>0x004F2000</c> finds becomes the Hand's hover id (<c>+0x10BC</c>), which
/// Presentation_Update tints like any hovered thing (<see cref="HoverTint"/>). It replaces the id
/// the pick published. The store is made whether or not the drop is allowed there.</summary>
/// <remarks><c>0x004F2000</c> returns the room's first wheel (8) or Electric Chair (61) on the hovered
/// tile whose tile holds no creature in state 131, else the nearest such device; the caller keeps it
/// only within a squared distance of 0x800 of the tile's centre, which a device on the hovered tile
/// always is and one on another Torture Chamber tile never is (furniture-placement.md), so ours
/// takes the hovered tile's. DK2 tests a creature still on its way into the hand before the hand's
/// top; ours reads the top only, as the drop cage does.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hand-cursor-rendering.md")]
public static class HeldCreatureDeviceTint
{
    /// <summary>The device to tint for <paramref name="player"/>'s hand over <paramref name="hovered"/>,
    /// or null: the hand's top item is not a creature, the tile is no Torture Chamber's, or it has
    /// no free device.</summary>
    public static WorldHoverHit? For(WorldState world, GameDatabase database, PlayerId player, TilePos hovered)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        List<HandItem> hand = world.Player(player).Hand;
        if (hand.Count == 0 || hand[hand.Count - 1].Kind != HandItemKind.Creature || !world.Contains(hovered))
        {
            return null;
        }

        int tile = world.TileIndex(hovered);
        if (RoomIndex.RoomAt(world, database, tile) is not { } room || room.Definition.TypeId != RoomTypeId.TortureChamber)
        {
            return null;
        }

        foreach (CreatureState creature in world.Creatures)
        {
            if (!creature.InHand && creature.Dk2StateId == TortureRules.TorturedState && world.TileIndex(creature.Tile) == tile)
            {
                return null;
            }
        }

        foreach (ObjectState device in world.Objects)
        {
            if (!device.InHand && device.TileIndex == tile && TortureRules.IsDevice(device.ObjectTypeId))
            {
                return new WorldHoverHit(WorldHoverKind.Object, hovered, device.Id);
            }
        }

        return null;
    }
}
