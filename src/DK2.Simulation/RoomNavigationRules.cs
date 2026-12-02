// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The room navigation point at <c>+0x2B</c>/<c>+0x2C</c>, produced by <c>0x004E4590</c>:
/// an owned tile the floor-slot predicate <c>0x00454110</c> rejects. Derived on demand; DK2 keeps
/// the value written when the room's tiles change (<c>0x004E4480</c>), and whether that can differ
/// is a HYPOTHESIS (room-position-parity.md).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-position-parity.md")]
public static class RoomNavigationRules
{
    /// <summary>The spiral's leg directions from <c>0x004E495E</c>: south, west, north, east.</summary>
    private static readonly TilePos[] SearchDirections =
        [new TilePos(0, 1), new TilePos(-1, 0), new TilePos(0, -1), new TilePos(1, 0)];

    /// <summary><c>0x004E495A</c> starts the spiral one tile east of the centroid.</summary>
    private static readonly TilePos SearchStartOffset = new TilePos(1, 0);

    /// <summary>The Heart's arm (<c>0x004E45D0</c>) writes its first slab plus one on each axis.</summary>
    private static readonly TilePos HeartOffset = new TilePos(1, 1);

    /// <summary>Leg <c>n</c> is <c>(n + 3) / 2</c> steps long: 1, 2, 2, 3, 3, ...</summary>
    private const int LegLengthBias = 3;
    private const int LegsPerLength = 2;

    public static TilePos Position(WorldState world, RoomInstance room)
    {
        RoomTypeId? type = room.Definition.TypeId;
        if (type is RoomTypeId.Portal or RoomTypeId.HeroPortal or RoomTypeId.DungeonHeart
            || type is >= RoomTypeId.HeroGateFinal and <= RoomTypeId.MercenaryGate)
        {
            TilePos first = world.TilePosition(SlabChain.FirstSlab(world, room));
            return type == RoomTypeId.DungeonHeart ? first + HeartOffset : first;
        }

        int sumX = 0, sumY = 0;
        foreach (int index in room.Tiles)
        {
            TilePos tile = world.TilePosition(index);
            sumX += tile.X;
            sumY += tile.Y;
        }

        var centroid = new TilePos(sumX / room.TileCount, sumY / room.TileCount);
        HashSet<int> slots = AutoFurnitureRules.FloorSlotPredicateSet(world, room);
        if (IsNavigationTile(world, room, slots, centroid))
        {
            return centroid;
        }

        // Unbounded, as DK2's is: every room has a rim tile that is not a slot, so it ends.
        TilePos point = centroid + SearchStartOffset;
        for (int leg = 0; ; leg++)
        {
            TilePos step = SearchDirections[leg % SearchDirections.Length];
            int length = (leg + LegLengthBias) / LegsPerLength;
            for (int i = 0; i < length; i++)
            {
                if (IsNavigationTile(world, room, slots, point))
                {
                    return point;
                }

                point += step;
            }
        }
    }

    private static bool IsNavigationTile(WorldState world, RoomInstance room, HashSet<int> slots, TilePos tile)
    {
        if (!world.Contains(tile))
        {
            return false;
        }

        int index = world.TileIndex(tile);
        return room.Contains(index) && !slots.Contains(index);
    }
}
