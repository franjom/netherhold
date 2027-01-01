// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Object state 1 (<c>0x0049EF90</c>), set by the hand's drop (<c>0x004BC881</c>) and by a shot's gold
/// (<c>0x004ADFAF</c>): the object falls by its physical pass (<see cref="ObjectPhysicsRules"/>) and lands on the
/// first update that finds it at its floor. Each room state it takes there runs from the next update.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/0049EF90.md")]
public static class ObjectLandingRules
{
    public const byte FallingState = 1, PrisonState = 3, TempleState = 4, StoreState = 5, HatcheryState = 6, HeldState = 22, PortalState = 52;

    private const string SystemName = "object landing";

    /// <summary>State 1's update.</summary>
    public static void Update(SimulationContext context, ObjectState thing)
    {
        WorldState world = context.World;
        thing.ProcessAgeTicks++;
        if (IsAboveFloor(world, context.Database, thing))
        {
            return;
        }

        CreatureState? recipient = thing.DropRecipientId > 0 ? world.CreatureById(thing.DropRecipientId) : null;
        thing.DropRecipientId = 0;
        if (recipient is not null && CreatureDeathRules.IsCorpse(recipient))
        {
            recipient = null;
        }

        ThingSoundRules.Request(context, SystemName, thing, ThingSoundEvent.DropLanded); // 0x0049F00D
        bool gold = FloorGoldLandingRules.Handles(thing);
        if (recipient is not null)
        {
            if (gold || thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
            {
                DropDeliveryRules.Land(context, thing, recipient);
            }
            else
            {
                Set(thing, 0);
            }

            return;
        }

        RoomTypeId? room = context.Database.RoomByTerrain(world.TileAtIndex(thing.TileIndex).TerrainId)?.TypeId;
        byte state = StateIn(room);
        // 0x0049F07F-0x0049F097: gold takes a Temple's state and a store's, no other.
        if (gold && state is not (TempleState or StoreState))
        {
            state = 0;
        }

        if (state != 0)
        {
            Set(thing, state);
        }
        else if (gold)
        {
            FloorGoldLandingRules.Land(context, thing);
        }
        else if (thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
        {
            Set(thing, (byte)ChickenProcess.Loose);
        }
        else
        {
            // The flag goes back to its recall (0x0049F373); the default arm returns 0, and the next update
            // picks the start state (0x0049EED0).
            Set(thing, thing.ObjectTypeId == CallToArmsRules.ObjectTypeId ? CallToArmsRules.Activated : (byte)0);
        }
    }

    /// <summary>The update of a room's state for an object without its own handler for it: true when it ran, which
    /// ends in state 0 unless the object is gone. A Temple's offers it in the pool (<c>0x0049F632</c>), a store's banks
    /// gold (<c>0x0049F730</c>), a Portal's removes it from the centre of its owner's or an ally's
    /// (<c>0x004A3D50</c>); the rest pass it by.</summary>
    public static bool RunRoomState(SimulationContext context, ObjectState thing)
    {
        switch (thing.ProcessState)
        {
            case TempleState when OfferInPool(context, thing):
            case StoreState when FloorGoldLandingRules.Handles(thing) && FloorGoldLandingRules.Bank(context, thing):
            case PortalState when RemoveInPortal(context, thing):
                return true;
            case PrisonState or TempleState or StoreState or HatcheryState or PortalState:
                Set(thing, 0);
                return true;
            default:
                return false;
        }
    }

    /// <summary>In the air on its way down: above its floor and with the mass that pulls it there.</summary>
    public static bool IsFalling(WorldState world, GameDatabase database, ObjectState thing)
    {
        return IsAboveFloor(world, database, thing) && (short)(database.ObjectById(thing.ObjectTypeId)?.Mass.Raw ?? 0) != 0;
    }

    public static bool IsAboveFloor(WorldState world, GameDatabase database, ObjectState thing)
    {
        return thing.PosZ != 0 && thing.PosZ > FloorHeightRules.At(world, database, thing.PosX, thing.PosY);
    }

    /// <summary>The object state a room gives what lands in it, 0 for none (room record <c>+0x21</c>, <c>0x004E6CD0</c>).</summary>
    private static byte StateIn(RoomTypeId? room)
    {
        return room switch
        {
            RoomTypeId.Treasury or RoomTypeId.DungeonHeart => StoreState,
            RoomTypeId.Portal or RoomTypeId.HeroPortal => PortalState,
            RoomTypeId.Hatchery => HatcheryState,
            RoomTypeId.Prison => PrisonState,
            RoomTypeId.Temple => TempleState,
            _ => 0,
        };
    }

    private static void Set(ObjectState thing, byte state)
    {
        thing.ProcessState = state;
        thing.ProcessAgeTicks = 0;
    }

    /// <summary>Object state 4 on a pool tile (<c>0x0049F621</c>-<c>0x0049F6AA</c>): the Temple takes the object and answers
    /// its own keeper, no owner asked; for gold it only answers, and the pile lies in the pool (<c>0x0049F64B</c>).</summary>
    private static bool OfferInPool(SimulationContext context, ObjectState thing)
    {
        WorldState world = context.World;
        int tile = thing.TileIndex;
        if (RoomIndex.RoomAt(world, context.Database, tile) is not { } temple || !TempleStep.InThePool(world, temple, tile))
        {
            return false;
        }

        byte type = thing.ObjectTypeId;
        TempleSacrificeRules.Reconcile(world, context.Database);
        SacrificeResult result = TempleSacrificeRules.OfferObject(world, context.Database, context.Rng, temple, thing);
        Systems.HandSystem.EmitSacrifice(context, temple.OwnerPlayerId, "object", type,
            new TilePos(tile % world.Width, tile / world.Width), 0, result);
        return thing.LinkWorld is null;
    }

    /// <summary>Room type 3 only (<c>0x004A3D6F</c>): a Hero Gate gives the same state and takes nothing.</summary>
    private static bool RemoveInPortal(SimulationContext context, ObjectState thing)
    {
        WorldState world = context.World;
        TilePos at = world.TilePosition(thing.TileIndex);
        if (!world.AreAllied(thing.OwnerPlayerId, world.Tile(at).OwnerPlayerId)
            || context.Database.RoomByTerrain(world.Tile(at).TerrainId)?.TypeId != RoomTypeId.Portal
            || !LeavingRules.IsDropCentre(world, context.Database, at, world.Tile(at).OwnerPlayerId))
        {
            return false;
        }

        world.RemoveObject(thing.Id);
        context.Emit(SystemName, "object_left", $"object={thing.Id} type={thing.ObjectTypeId} at=({at.X},{at.Y})");
        return true;
    }
}
