// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The sale of a placed door (<c>0x004C3670</c>) or trap (<c>0x004C3A20</c>), built or still waiting for its
/// crate (door-trap-sales.md).</summary>
/// <remarks>The sale only sets the thing's health to 0 (slot <c>+0x20</c>, <c>0x004B2AD0</c>), so it dies in its own
/// update later this turn, death effect included, and a second sale of it in the same turn pays again (suspected DK2
/// defect, built).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/door-trap-sales.md")]
public static class ThingSaleRules
{
    private const string SystemName = "Sale";

    /// <summary>The keeper's door on the tile, or null (<c>0x00453700(4, player)</c>).</summary>
    public static DoorState? DoorOf(WorldState world, TilePos tile, PlayerId player)
    {
        return world.Contains(tile) && world.DoorAt(tile.X, tile.Y) is { } door && door.PlayerId == player ? door : null;
    }

    /// <summary>The keeper's trap on the tile, or null (<c>0x00453700(3, player)</c>).</summary>
    public static TrapState? TrapOf(WorldState world, TilePos tile, PlayerId player)
    {
        return world.Contains(tile) ? world.TrapAt(tile.X, tile.Y, player) : null;
    }

    /// <summary><c>0x004A77E0</c>, <c>0x004AABB0</c>: the cost times the ROOM sale rate, whatever its health,
    /// ammunition or construction; the sale keeps the low 16 bits.</summary>
    public static int Refund(GameDatabase database, int goldCost)
    {
        return (goldCost * database[VariableTypeId.RoomSellValuePercentageOfCost] / 100) & 0xFFFF;
    }

    public static void SellDoor(SimulationContext context, PlayerId player, TilePos tile)
    {
        WorldState world = context.World;
        if (DoorOf(world, tile, player) is not { } door || !context.Database.Doors.TryGetValue(door.DoorId, out DoorDef? definition))
        {
            return;
        }

        // The sounds 0xF4 and 0xF5 (0x004C3705, 0x004C3825) are in no door's category.
        if (door.UnderConstruction)
        {
            CancelOrder(world, player, CrateRules.DoorKind, door.DoorId, door.Id);
        }

        Pay(context, player, tile, Refund(context.Database, definition.GoldCost));
        if ((definition.Flags & DoorFlags.Secret) == DoorFlags.Secret)
        {
            // 0x004C37E9 and 0x004C37F2: unhidden, and floor to every route and sight line from now on. The door itself stays
            // shut (+0x10D is not written): its plate still stops a body and it still pushes creatures off.
            world.Tile(tile).SecretDoor = false;
            door.SoldAsFloor = true;
        }

        door.Health = 0;
        context.Emit(SystemName, "door_sold", $"door={door.Id} type={door.DoorId} player={player} at={tile.X},{tile.Y}");
    }

    public static void SellTrap(SimulationContext context, PlayerId player, TilePos tile)
    {
        WorldState world = context.World;
        if (TrapOf(world, tile, player) is not { } trap || !context.Database.Traps.TryGetValue(trap.TrapId, out TrapDef? definition))
        {
            return;
        }

        // 0x004C3A99 asks 0xF4, as the cleanup does again when the trap goes; 0xF5 (0x004C3B2A) is in no trap's category.
        ThingSoundRules.Request(context, SystemName, trap, ThingSoundEvent.TrapDestroyed);
        Pay(context, player, tile, Refund(context.Database, definition.GoldCost));
        if (trap.UnderConstruction)
        {
            CancelOrder(world, player, CrateRules.TrapKind, trap.TrapId, trap.Id);
        }

        trap.Health = 0;
        context.Emit(SystemName, "trap_sold", $"trap={trap.Id} type={trap.TrapId} player={player} at={tile.X},{tile.Y}");
    }

    /// <summary>The number at the thing's own point (<c>0x0050FB70</c>), then the gold at its tile with flag 0
    /// (<c>0x004BA420</c>).</summary>
    private static void Pay(SimulationContext context, PlayerId player, TilePos tile, int refund)
    {
        FpPosition3 centre = CostNumberRules.TileCentre(tile, 0);
        CostNumberRules.Show(context, SystemName, player,
            CostNumberRules.TileCentre(tile, FloorHeightRules.At(context.World, context.Database, centre.X.Raw, centre.Y.Raw)), refund);
        GoldStore.DepositRoomTransaction(context, player, tile, refund);
    }

    /// <summary>An unbuilt thing's sale takes the first order of its type off the queue, not one tied to it, drops the
    /// points when that was the order being made, and takes the thing off the blueprint list (<c>0x004C3715</c>,
    /// <c>0x004C3AD3</c>).</summary>
    private static void CancelOrder(WorldState world, PlayerId player, byte kind, byte typeId, int thingId)
    {
        if (PlayerIds.IsKeeper(player.Value) && world.HasPlayer(player))
        {
            ref PlayerState keeper = ref world.Player(player);
            if (ManufactureRules.RemoveFirstOfType(ref keeper, kind, typeId))
            {
                keeper.ManufacturePoints = 0;
            }
        }

        CrateRules.Unregister(world, player, new BlueprintRef(kind, thingId));
    }
}
