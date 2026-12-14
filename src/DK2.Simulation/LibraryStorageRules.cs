// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;

namespace DK2.Simulation;

/// <summary>Library destination, admission and pair positioning; see004C6610/004E1D60/004E12A0.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/specials.md#library-storage-hashsave608")]
public static class LibraryStorageRules
{
    public const int ObjectsPerShelf = 2;
    private const byte BookcaseObjectType = 64;
    private const int PairOffset = 682;
    private const int MessageGraceSeconds = 4;

    public static TilePos? FindDestination(SimulationContext context, CreatureState worker, ObjectState thing)
    {
        RoomInstance? nearest = null;
        uint best = uint.MaxValue;
        ObjectDef definition = context.Database.ObjectById(thing.ObjectTypeId)!;
        var from = new FpPosition3(new Fp32(worker.PosX), new Fp32(worker.PosY), default);
        foreach (RoomInstance room in RoomLists.Of(context.World, context.Database, worker.OwnerPlayerId))
        {
            if (room.Definition.TypeId != RoomTypeId.Library
                || !RoomCapacityRules.HasRoom(context.Hooks, room, units: definition.RoomCapacity))
            {
                continue;
            }
            FpPosition3 target = Centre(RoomNavigationRules.Position(context.World, room));
            uint distance = DistanceKey(from, target);
            if (distance >= best || !CanReach(context, worker, from, target))
            {
                continue;
            }
            nearest = room;
            best = distance;
        }
        return nearest is null ? null : NearestShelf(context.World, context.Database, nearest, thing);
    }

    public static TilePos? NearestShelf(WorldState world, GameDatabase database, RoomInstance room, ObjectState thing)
    {
        TilePos? nearest = null;
        uint best = uint.MaxValue;
        var from = new FpPosition3(new Fp32(thing.PosX), new Fp32(thing.PosY), default);
        HashSet<int> slots = AutoFurnitureRules.FloorSlotPredicateSet(world, room);
        foreach (int index in SlabChain.Order(world, room))
        {
            if (!HasSpace(world, database, room, index, slots, includeDragged: false))
            {
                continue;
            }
            TilePos tile = world.TilePosition(index);
            uint distance = DistanceKey(from, Centre(tile));
            if (distance < best)
            {
                nearest = tile;
                best = distance;
            }
        }
        return nearest;
    }

    public static bool CanStoreAt(WorldState world, GameDatabase database, RoomInstance room, TilePos tile)
    {
        return world.Contains(tile.X, tile.Y)
            && HasSpace(world, database, room, world.TileIndex(tile),
                AutoFurnitureRules.FloorSlotPredicateSet(world, room), includeDragged: false);
    }

    internal static bool HasCapacityPoint(WorldState world, GameDatabase database, RoomInstance room,
        TilePos tile, HashSet<int> slots)
    {
        return HasSpace(world, database, room, world.TileIndex(tile), slots, includeDragged: true);
    }

    private static bool HasSpace(WorldState world, GameDatabase database, RoomInstance room, int tile,
        HashSet<int> slots, bool includeDragged)
    {
        if (room.Definition.TypeId != RoomTypeId.Library || !room.Contains(tile) || !slots.Contains(tile))
        {
            return false;
        }
        int count = 0;
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.TileLink.TileIndex == tile && room.Contains(thing.StoredRoomAnchorTileIndex)
                && (includeDragged || !thing.BeingDragged) && IsStoredKind(database, thing))
            {
                count++;
            }
        }
        return count < ObjectsPerShelf;
    }

    public static bool HasFurnitureSpace(WorldState world, GameDatabase database, RoomInstance room)
    {
        int stored = 0, bookcases = 0;
        foreach (ObjectState thing in world.Objects)
        {
            if (room.Contains(thing.StoredRoomAnchorTileIndex) && IsStoredKind(database, thing))
            {
                stored++;
            }
            if (thing.AutoPlaced && thing.ObjectTypeId == BookcaseObjectType
                && thing.OwnerPlayerId == room.OwnerPlayerId && room.Contains(thing.TileIndex))
            {
                bookcases++;
            }
        }
        if (stored < ObjectsPerShelf * bookcases)
        {
            return true;
        }
        PostFurnitureRefusal(world, room);
        return false;
    }

    private static void PostFurnitureRefusal(WorldState world, RoomInstance room)
    {
        // Both stamps use the engine's native-turn-minus-one convention (004E3800/004E4480).
        // Native dword elapsed time wraps at turn-counter rollover.
        uint elapsedTicks = unchecked((uint)(world.CurrentTick.Value - SlabChain.SizeChangedTick(world, room)));
        if (elapsedTicks <= SimulationTiming.TicksFromSeconds(MessageGraceSeconds))
        {
            return;
        }
        for (int slot = 0; slot < RoomBuildWaveRules.SlotsPerPlayer; slot++)
        {
            if (world.RoomBuildWave(room.OwnerPlayerId, (RoomBuildSlot)slot).HasValue
                || world.RoomSellWave(room.OwnerPlayerId, slot).HasValue)
            {
                return;
            }
        }
        // DK2-086 deliberately retains room in Data1 and zero Data2, so the warning has no goto.
        world.Messages.Post(world, room.OwnerPlayerId, PlayerMessageKind.LibraryStorageUnavailable,
            SlabChain.FirstSlab(world, room), 0);
    }

    public static void PositionPair(WorldState world, GameDatabase database, RoomInstance room, TilePos tile)
    {
        ObjectState? first = null, second = null;
        int count = 0, index = world.TileIndex(tile);
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.TileLink.TileIndex != index || thing.BeingDragged
                || !room.Contains(thing.StoredRoomAnchorTileIndex) || !IsStoredKind(database, thing))
            {
                continue;
            }
            count++;
            if (first is null || thing.TileLink.Order > first.TileLink.Order)
            {
                second = first;
                first = thing;
            }
            else if (second is null || thing.TileLink.Order > second.TileLink.Order)
            {
                second = thing;
            }
        }
        if (count == ObjectsPerShelf && first is not null && second is not null)
        {
            Position(first, new Fp32(PairOffset));
            Position(second, new Fp32(-PairOffset));
        }

        void Position(ObjectState thing, Fp32 offset)
        {
            thing.PosX = CreatureState.CentreOf(tile.X) + offset.Raw;
            thing.PosY = CreatureState.CentreOf(tile.Y) + offset.Raw;
            thing.PosZ = FloorHeightRules.At(world, database, thing.PosX, thing.PosY);
        }
    }

    private static bool IsStoredKind(GameDatabase database, ObjectState thing)
    {
        return thing.ObjectTypeId == ResearchTreeRules.BookObjectTypeId
            || database.ObjectById(thing.ObjectTypeId)?.IsSpecial == true;
    }

    private static bool CanReach(SimulationContext context, CreatureState worker, FpPosition3 from, FpPosition3 target)
    {
        return context.Navigation.Route(Fixed16Vector.FromWorldPoint(from), Fixed16Vector.FromWorldPoint(target),
            WorldSteering.ProfileOf(context.Database.CreatureById(worker.CreatureTypeId), worker.OwnerPlayerId, MoveOptions.Plain),
            [], refresh: false);
    }

    private static uint DistanceKey(FpPosition3 from, FpPosition3 to)
    {
        long dx = (long)to.X.Raw - from.X.Raw, dy = (long)to.Y.Raw - from.Y.Raw;
        return (uint)(dx * dx / Fp32.One + dy * dy / Fp32.One);
    }

    private static FpPosition3 Centre(TilePos tile)
    {
        return new FpPosition3(new Fp32(CreatureState.CentreOf(tile.X)),
            new Fp32(CreatureState.CentreOf(tile.Y)), default);
    }
}
