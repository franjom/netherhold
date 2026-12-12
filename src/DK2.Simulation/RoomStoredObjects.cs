// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Stored-object membership, distinct from a room's auto-placed furniture.</summary>
public static class RoomStoredObjects
{
    public static void Link(ObjectState thing, RoomInstance room)
    {
        thing.StoredRoomAnchorTileIndex = room.TileIndices[0];
        if (thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
        {
            thing.HatcheryRoomAnchorTileIndex = room.TileIndices[0];
            thing.ChickenCanEscape = false;
        }
    }

    public static int UsedCapacity(WorldState world, GameDatabase database, RoomInstance room)
    {
        int used = 0;
        foreach (ObjectState thing in world.Objects)
        {
            if (Contains(room, thing))
            {
                used += database.ObjectById(thing.ObjectTypeId)?.RoomCapacity ?? 0;
            }
        }
        return used;
    }

    /// <summary>0x004E0110 repeatedly invokes 0x004E6130. Membership releases its capacity;
    /// chickens also regain free-range eligibility through their existing unlink callback.</summary>
    public static void UnlinkAll(WorldState world, RoomInstance room)
    {
        foreach (ObjectState thing in world.Objects)
        {
            if (!Contains(room, thing))
            {
                continue;
            }
            Unlink(thing);
        }
    }

    public static void Unlink(ObjectState thing)
    {
        if (thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
        {
            ChickenMovementRules.UnlinkHatchery(thing);
        }
        thing.StoredRoomAnchorTileIndex = -1;
    }

    private static bool Contains(RoomInstance room, ObjectState thing)
    {
        return room.Contains(thing.StoredRoomAnchorTileIndex)
            || room.Contains(thing.HatcheryRoomAnchorTileIndex);
    }
}
