// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The room navigation point at +0x2B/+0x2C, produced by 004E4590.
/// It is an owned tile rejected by the floor-furniture-slot predicate.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-position-parity.md")]
public static class RoomNavigationRules
{
    private static readonly TilePos[] SearchDirections =
        [new TilePos(0, 1), new TilePos(-1, 0), new TilePos(0, -1), new TilePos(1, 0)];

    public static TilePos Position(WorldState world, RoomInstance room)
    {
        RoomTypeId? type = room.Definition.TypeId;
        if (type is RoomTypeId.Portal or RoomTypeId.HeroPortal or RoomTypeId.DungeonHeart
            || type is >= RoomTypeId.HeroGateFinal and <= RoomTypeId.MercenaryGate)
        {
            TilePos first = world.TilePosition(SlabChain.FirstSlab(world, room));
            return type == RoomTypeId.DungeonHeart ? first + new TilePos(1, 1) : first;
        }

        int sumX = 0, sumY = 0;
        foreach (int index in room.Tiles)
        {
            TilePos tile = world.TilePosition(index);
            sumX += tile.X;
            sumY += tile.Y;
        }
        var centroid = new TilePos(sumX / room.TileCount, sumY / room.TileCount);
        bool IsOwned(TilePos tile)
        {
            return world.Contains(tile) && room.Contains(world.TileIndex(tile));
        }
        bool IsNavigationTile(TilePos tile)
        {
            return IsOwned(tile) && !AutoFurnitureRules.IsFloorSlot(world, room, world.TileIndex(tile));
        }
        if (IsNavigationTile(centroid))
        {
            return centroid;
        }

        // 004E495A reloads the saved centroid X + 1, independently of the centre search.
        TilePos point = centroid + new TilePos(1, 0);
        for (int leg = 0; ; leg++)
        {
            TilePos step = SearchDirections[leg % SearchDirections.Length];
            int length = (leg + 3) / 2;
            for (int i = 0; i < length; i++)
            {
                if (IsNavigationTile(point))
                {
                    return point;
                }
                point += step;
            }
        }
    }
}
