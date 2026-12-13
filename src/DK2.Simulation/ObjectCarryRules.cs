// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>DK2's imp task kind 8: carry a loose object to the room it belongs in — a book back to
/// a library, a crate back to a workshop. Kinds 13 and 12 carry creatures instead, the unconscious
/// to a bed or a cell and the dead to a graveyard (ADR-0063, ADR-0064).</summary>
/// <remarks>
/// <para>It sits second in DK2's Tier A table, <c>14, 8, 9, 1, 3, 13, 12</c> (imp-task-priority.md
/// §4), above marked excavation and above claiming: a keeper who marks a wall and knocks a book
/// onto the floor gets the book put away first.</para>
/// <para>DK2 keeps the carry slot separate from the drag slot — its creature dump names
/// <c>CarryingId</c> at <c>0x3c3</c> and <c>DraggingId</c> at <c>0x3c5</c>, an object being carried
/// and a creature dragged. Reproduced as <see cref="CreatureState.CarriedObjectId"/> and
/// <see cref="CreatureState.CarriedCreatureId"/>, so an imp cannot hold a book and a body at once.</para></remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/objects.md")]
public static class ObjectCarryRules
{
    /// <summary>The room an object of this type belongs in, or null when it belongs nowhere.
    /// <b>By the object's own flags</b>, in the order DK2's destination helper <c>0x0046E480</c>
    /// tests them (ADR-0183): <see cref="ObjectFlags.TypeSpellBook"/> and then
    /// <see cref="ObjectFlags.TypeSpecial"/> go to the Library, <see cref="ObjectFlags.TypeCrate"/>
    /// to the Workshop, and anything else is not carried.</summary>
    /// <remarks>This used to walk each room's <c>ObjectIds</c> list (Q120), which is the room's
    /// furniture: book cases, anvils, tombstones. None of those has a carry flag, and none of the
    /// spell book, the fifteen Specials or the eighteen crates is on any list, so the old rule
    /// carried what DK2 leaves alone and never carried what DK2 carries.</remarks>
    public static RoomTypeId? HomeRoomFor(GameDatabase database, byte objectTypeId)
    {
        if (database.ObjectById(objectTypeId) is not { } definition)
        {
            return null;
        }

        if (((definition.Flags & ObjectFlags.TypeSpellBook) == ObjectFlags.TypeSpellBook))
        {
            return RoomTypeId.Library;
        }

        if (((definition.Flags & ObjectFlags.TypeSpecial) == ObjectFlags.TypeSpecial))
        {
            return RoomTypeId.Library;
        }

        if (((definition.Flags & ObjectFlags.TypeCrate) == ObjectFlags.TypeCrate))
        {
            return RoomTypeId.Workshop;
        }

        return null;
    }

    /// <summary>Whether this object is lying loose and belongs somewhere — what kind 8 looks for.
    /// DK2 tests the neutral owner, standing on the imp's own floor or on water. This separates
    /// a loose object from one already shelved, and it is why a bed and a
    /// treasury's gold are never candidates: a bed belongs to the creature that put it down, and a
    /// floor pile is owned by the level's floor-gold id, which is kind 7's business (Q144). An object
    /// in a keeper's hand is not on the map in DK2, so no tile scan meets it; ours keeps its tile, so
    /// tests <see cref="ObjectState.InHand"/>.</summary>
    public static bool IsLoose(GameDatabase database, ObjectState thing)
    {
        // Authored specials use DK2's neutral owner (0x0046B9C0, 0x00466BC0).
        // Books and crates still use this implementation's legacy loose-owner representation.
        byte looseOwner = database.ObjectById(thing.ObjectTypeId)?.IsSpecial == true
            ? PlayerIds.Neutral : PlayerIds.Unowned;
        return !thing.InHand
        && thing.OwnerPlayerId == looseOwner
        && thing.CarriedByCreatureId < 0
        && thing.CreatureId == 0
        && thing.GoldHeld == 0
        && HomeRoomFor(database, thing.ObjectTypeId) is not null;
    }

    /// <summary>Whether <paramref name="worker"/> may pick <paramref name="thing"/> up. The same
    /// shape and the same one-slot rule as <see cref="CarryRules.CanCarry"/>: a worker already
    /// carrying an object is not offered another, and one carrying gold or a body is doing
    /// something else.</summary>
    public static bool CanCarry(
        GameDatabase database, CreatureDef definition, CreatureState worker, ObjectState thing)
    {
        if (!((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker))
        {
            return false;
        }

        if (worker.CarriedObjectId >= 0)
        {
            return false;
        }

        if (worker.CarriedCreatureId >= 0)
        {
            return false;
        }

        if (worker.GoldHeld > 0)
        {
            return false;
        }

        if (HandRules.IsHeld(worker) || CreatureDeathRules.IsDown(worker))
        {
            return false;
        }

        if (PrisonRules.IsImprisoned(worker))
        {
            return false;
        }

        return IsLoose(database, thing);
    }

    /// <summary>A tile with nothing standing on it in <paramref name="playerId"/>'s nearest room of
    /// the right kind, or -1 when there is nowhere to put it. Chosen before the walk starts, like a
    /// bed, a cell and a graveyard tile, so an imp with nowhere to put a book does not cross the
    /// dungeon first. One object per tile is ours, the same occupancy rule every room here uses
    /// (Q166): DK2 stores <c>UsedObjectCapacity</c> on the room and each object definition carries
    /// its own <c>RoomCapacity</c>, so the original's accounting is finer and has not been read.</summary>
    public static int FreeTileFor(
        WorldState world, GameDatabase database, PlayerId playerId, RoomTypeId type, TilePos from)
    {
        int best = -1;
        long bestDistance = long.MaxValue;

        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (room.OwnerPlayerId != playerId)
            {
                continue;
            }

            if (room.Definition.TypeId != type)
            {
                continue;
            }

            foreach (int tileIndex in room.TileIndices)
            {
                if (ObjectOn(world, tileIndex) is not null)
                {
                    continue;
                }

                long dx = (tileIndex % world.Width) - from.X;
                long dy = (tileIndex / world.Width) - from.Y;
                long distance = (dx * dx) + (dy * dy);
                if (distance >= bestDistance)
                {
                    continue;
                }

                bestDistance = distance;
                best = tileIndex;
            }
        }

        return best;
    }

    /// <summary>The object standing on one tile, or null. Ties go to the lower id.</summary>
    public static ObjectState? ObjectOn(WorldState world, int tileIndex)
    {
        ObjectState? best = null;
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.TileIndex != tileIndex)
            {
                continue;
            }
            // A held object is unlinked from its tile in DK2 (0x004B4F60), so it occupies none.
            if (thing.CarriedByCreatureId >= 0 || thing.InHand)
            {
                continue;
            }

            if (best is null || thing.Id < best.Id)
            {
                best = thing;
            }
        }
        return best;
    }

    /// <summary>Where <paramref name="thing"/> has to go, as a tile index, or -1. A crate goes to
    /// the first crate tile of <see cref="WorkshopFor"/>; the carry itself picks a random one
    /// (ADR-0214).</summary>
    public static int TryDestinationFor(
        WorldState world, GameDatabase database, CreatureState worker, ObjectState thing)
    {
        if (HomeRoomFor(database, thing.ObjectTypeId) is not { } type)
        {
            return -1;
        }

        if (type != RoomTypeId.Workshop)
        {
            return FreeTileFor(world, database, worker.OwnerPlayerId, type, worker.Tile);
        }

        if (WorkshopFor(world, database, worker) is not { } workshop)
        {
            return -1;
        }

        var tiles = new List<int>();
        CrateRules.CrateTiles(world, database, workshop, tiles);
        return tiles.Count == 0 ? -1 : tiles[0];
    }

    /// <summary><c>0x004C6610</c> for a crate: the worker's keeper's Workshop nearest to it that has
    /// space (<see cref="RoomCapacityRules.HasRoom"/> for a crate's places, none), or null. Ours
    /// measures to the room's first tile rather than its position word, and leaves the
    /// reachability test to the walk.</summary>
    public static RoomInstance? WorkshopFor(WorldState world, GameDatabase database, CreatureState worker)
    {
        RoomInstance? best = null;
        long bestDistance = long.MaxValue;
        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (room.OwnerPlayerId != worker.OwnerPlayerId || room.Definition.TypeId != RoomTypeId.Workshop)
            {
                continue;
            }

            if (room.TileIndices.Count == 0 || !RoomCapacityRules.HasRoom(world, database, room, units: 0))
            {
                continue;
            }

            long distance = EatingRules.DistanceSquared(world, worker.Tile, room.TileIndices[0]);
            if (distance >= bestDistance)
            {
                continue;
            }

            best = room;
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>Puts <paramref name="thing"/> into <paramref name="worker"/>'s arms.</summary>
    public static void PickUp(CreatureState worker, ObjectState thing)
    {
        worker.CarriedObjectId = thing.Id;
        thing.CarriedByCreatureId = worker.Id;
    }

    /// <summary>Takes it back out, wherever it happens to be standing: the ids only. <see cref="Drop"/> is
    /// <c>Creature_DropDraggedThing</c> (<c>0x0048B500</c>), which also puts the thing at the carrier.</summary>
    public static void PutDown(CreatureState worker, ObjectState thing)
    {
        worker.CarriedObjectId = -1;
        thing.CarriedByCreatureId = -1;
        thing.BeingDragged = false;
    }

    /// <summary><c>Creature_DropDraggedThing</c> (<c>0x0048B500</c>): the thing is set at the carrier's own point
    /// (<c>0x0048B52F</c>-<c>0x0048B535</c>, through the position setter), keeps its heading, and is let go. A loose
    /// thing therefore lies where the imp stood, not on its tile's centre. The Portal Gem is held through
    /// <c>0x0048B350</c>, and its drop twin <c>0x0048B3A0</c> sets an object of type 28 on the carrier's tile
    /// centre at height 0 (<c>0x0048B3E3</c>-<c>0x0048B41F</c>).</summary>
    public static void Drop(WorldState world, CreatureState worker, ObjectState thing)
    {
        thing.TileIndex = (worker.Tile.Y * world.Width) + worker.Tile.X;
        if (IsAttachable(thing))
        {
            thing.PosX = worker.PosX;
            thing.PosY = worker.PosY;
            thing.PosZ = FloorHeightRules.Ordinary + worker.PosZ;
        }
        else
        {
            thing.PosX = CreatureState.CentreOf(worker.Tile.X);
            thing.PosY = CreatureState.CentreOf(worker.Tile.Y);
            thing.PosZ = 0;
        }

        PutDown(worker, thing);
    }

    /// <summary>The imp jobs' take-hold (<c>Creature_TakeHoldOfThing</c>, <c>0x0048B4A0</c>): a book,
    /// crate or Special in the arms, attached to the carrier at once. <see cref="PickUp"/> is the
    /// Portal Gem's route (<c>0x0048B350</c>), which never attaches.</summary>
    public static void TakeHold(CreatureState worker, ObjectState thing)
    {
        PickUp(worker, thing);
        thing.BeingDragged = true;
        Attach(worker, thing);
    }

    /// <summary>Whether a thing a creature holds is the take-hold's (<c>0x0048B4A0</c>, attached by
    /// <c>0x0048B5F0</c> every update) and not the Portal Gem, held through <c>0x0048B350</c>.</summary>
    public static bool IsAttachable(ObjectState thing)
    {
        return thing.ObjectTypeId != TriggerExecutor.PortalGemObjectId;
    }

    /// <summary>A held thing that follows its carrier: carried, and not the Portal Gem.</summary>
    public static bool IsAttached(ObjectState thing)
    {
        return thing.CarriedByCreatureId >= 0 && thing.BeingDragged;
    }

    /// <summary>Attaches a carried object to its carrier, as <c>Creature_UpdateCarriedThing</c>
    /// (<c>0x0048B5F0</c>) does on every update of a creature holding one: the thing's position
    /// (<c>+0x1A/+0x1E</c>) becomes the carrier's own and its heading (<c>+0xF4</c>) the carrier's
    /// turned half a turn (<c>0x0048B63F</c>). The height is the carrier's; the view draws it there.</summary>
    public static void Attach(CreatureState worker, ObjectState thing)
    {
        thing.PosX = worker.PosX;
        thing.PosY = worker.PosY;
        thing.PosZ = FloorHeightRules.Ordinary + worker.PosZ;
        thing.Heading = (worker.Heading - CarriedHeadingTurn) & 0x7FF;
    }

    /// <summary>The half turn (0x400 of 0x800 to a turn) between a carrier's heading and its carried thing's
    /// (<c>0x0048B646</c>): the thing faces back along the carrier's heading.</summary>
    public const int CarriedHeadingTurn = 0x400;

    /// <summary>Attaches a carried object and moves it onto its carrier's tile, which the position
    /// setter (<c>0x004B5020</c>) does when the position crosses one.</summary>
    public static void FollowCarrier(WorldState world, CreatureState worker, ObjectState thing)
    {
        Attach(worker, thing);
        thing.TileIndex = (worker.Tile.Y * world.Width) + worker.Tile.X;
    }

    /// <summary>Whether a loose crate, book or Special is drawn at its own point and heading (DK2 draws every
    /// thing at <c>+0x1A</c>, object-drawing.md §4) and not on its tile's centre: a carrier set it down, which
    /// leaves its point, and that point still lies on its tile. A thing never held keeps none.</summary>
    public static bool StandsAtOwnPoint(GameDatabase database, int width, ObjectState thing)
    {
        return thing.CarriedByCreatureId < 0 && (thing.PosX != 0 || thing.PosY != 0)
        && HomeRoomFor(database, thing.ObjectTypeId) is not null
        && ((thing.PosY >> 12) * width) + (thing.PosX >> 12) == thing.TileIndex;
    }

    /// <summary>Makes <paramref name="worker"/> let go of whatever it was carrying, wherever it is
    /// standing, and says whether it was holding anything. Called wherever a worker stops being a
    /// worker mid-job — picked up by the keeper, killed, put in a cell. The object stays loose: it
    /// is on the floor where the imp was, and the next imp along will take it to the same
    /// room.</summary>
    public static bool DropWhatever(WorldState world, CreatureState worker)
    {
        worker.TargetObjectId = -1;
        if (worker.CarriedObjectId < 0)
        {
            return false;
        }

        ObjectState? thing = world.ObjectById(worker.CarriedObjectId);
        if (thing is null)
        {
            worker.CarriedObjectId = -1;
            return false;
        }

        Drop(world, worker, thing);
        return true;
    }

    /// <summary>Puts an object down in a room and makes it that room's: the object's owner becomes
    /// the keeper, which is what takes it out of <see cref="IsLoose"/> and stops it being fetched
    /// again for ever.</summary>
    public static void Deliver(
        CreatureState worker, ObjectState thing, PlayerId playerId, int tileIndex)
    {
        PutDown(worker, thing);
        thing.PosX = worker.PosX;
        thing.PosY = worker.PosY;
        thing.TileIndex = tileIndex;
        thing.OwnerPlayerId = playerId.Value;
    }
}
