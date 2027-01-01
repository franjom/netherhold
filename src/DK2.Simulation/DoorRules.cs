// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Navigation;

namespace DK2.Simulation;

/// <summary>A door's life past its opening (door-blocking.md): the blow taken flat, the recovery
/// at the head of its update (<c>0x004A55F0</c>), the two kills that update makes, an owner change
/// under it and a missing support wall, and the removal the world's thing pass makes of a door
/// whose death query (<c>0x004B5C30</c>, health 0 or below) answers yes (<c>0x004B7830</c>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/door-blocking.md")]
public static class DoorRules
{
    private const string SystemName = "doors";

    /// <summary>The health routine's door arm (<c>0x004B2CE0</c>): the signed delta applied flat, no
    /// multiplier and no refusal. <paramref name="source"/> is the striker's owner, which DK2 stamps
    /// at <c>+0x36</c> and nothing here reads.</summary>
    public static void Damage(SimulationContext context, DoorState door, int delta, byte source)
    {
        door.Health += delta;
    }

    /// <summary>Whether DK2's death query would say the door is dead.</summary>
    public static bool IsDead(DoorState door)
    {
        return door.Health <= 0;
    }

    /// <summary>What loading a saved game does to the doors: each one's after-load hook (<c>0x004A55B0</c>, from
    /// <c>0x004B7690</c>) writes its tile's navigation byte as a shut door's when it is built, whether it stands open or
    /// not. The byte then stays until the open state next changes, as for a Secret Door that was seen.</summary>
    internal static void AsLoaded(WorldState world)
    {
        foreach (DoorState door in world.Doors)
        {
            if (door.Open && !door.UnderConstruction)
            {
                door.SeenWhileOpen = true;
            }
        }
    }

    /// <summary>Whether a creature at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) is
    /// inside a closed, completed door's body (<c>0x004529A0</c>): a barricade fills its tile below a
    /// height of <c>0x1801</c>; another door is a plate across the passage, the middle <c>0xC00</c> of
    /// the tile on the axis its orientation names (0 on x, 1 on y, 2 both). The door on the tile, if any,
    /// is returned whether or not it blocks. DK2 reads only the first door on the tile's chain.</summary>
    public static bool BlocksAt(SimulationContext context, int x, int y, int z, out DoorState? door)
    {
        door = null;
        WorldState world = context.World;
        if (world.Doors.Count == 0 || !world.Contains(x >> 12, y >> 12))
        {
            return false;
        }

        door = world.DoorAt(x >> 12, y >> 12);
        if (door is null || door.UnderConstruction || door.Open)
        {
            return false;
        }

        if (context.Database.Doors.TryGetValue(door.DoorId, out DoorDef? definition) && ((definition.Flags & DoorFlags.Barricade) == DoorFlags.Barricade))
        {
            return z < 0x1801;
        }

        bool acrossX = Math.Abs((x & 0xFFF) - 0x800) <= 0x600, acrossY = Math.Abs((y & 0xFFF) - 0x800) <= 0x600;
        return door.Orientation switch
        {
            0 => acrossX,
            1 => acrossY,
            2 => acrossX && acrossY,
            _ => true,
        };
    }

    /// <summary>The recovery (<c>0x004A55F0</c>'s head): a live door on the turn past its deadline gains
    /// the definition's signed <c>HealthGain</c> (<c>def+0x93</c>), capped by what it is missing, and the
    /// deadline moves on one game second whenever that gain is defined — gained or not. The deadline is in
    /// DK2's turns, which are the managed tick plus one (00517490, ADR-0119); it starts at 0, so a door
    /// made late recovers on consecutive turns until it catches up.</summary>
    public static void Recover(SimulationContext context, DoorState door, DoorDef definition)
    {
        // DK2's turn is our tick plus one (ADR-0119).
        long turn = context.Tick.Value + 1;
        if (IsDead(door) || turn <= door.RecoveryDeadline)
        {
            return;
        }

        int rate = definition.HealthGain;
        if (rate == 0)
        {
            return;
        }

        int gain = Math.Min(rate, definition.Health - door.Health);
        if ((short)gain != 0)
        {
            Damage(context, door, (short)gain, door.PlayerId);
        }

        door.RecoveryDeadline += SimulationTiming.OriginalTicksPerGameSecond;
    }

    /// <summary>The update's owner test: a door whose tile no longer belongs to its owner has its
    /// health set to 0, and an unbuilt one leaves its keeper's blueprint list (<c>0x005056E0</c>).</summary>
    public static bool OwnerLost(WorldState world, DoorState door)
    {
        if (!world.Contains(door.X, door.Y) || world.Tile(door.X, door.Y).OwnerPlayerId == door.PlayerId)
        {
            return false;
        }

        if (door.UnderConstruction)
        {
            CrateRules.Unregister(world, door.PlayerId, new BlueprintRef(CrateRules.DoorKind, door.Id));
        }

        door.Health = 0;
        return true;
    }

    /// <summary>The support test after the barricade return (<c>0x004A5A41</c>–<c>0x004A5B0F</c>):
    /// both walls the stored orientation names must be solid in the navigation grid (world slot
    /// <c>+0x208</c>, <c>0x00509200</c>), north and south for 0, west and east otherwise. Either
    /// one missing calls the door's <c>+0x20</c>, <c>0x004B2AD0</c>, which sets health to 0.</summary>
    public static bool SupportLost(WorldSteering navigation, DoorState door)
    {
        bool northSouth = door.Orientation == 0;
        int ax = northSouth ? door.X : door.X - 1, ay = northSouth ? door.Y - 1 : door.Y;
        int bx = northSouth ? door.X : door.X + 1, by = northSouth ? door.Y + 1 : door.Y;
        if (NavBytes.IsSolid(navigation.NavByte(ax, ay)) && NavBytes.IsSolid(navigation.NavByte(bx, by)))
        {
            return false;
        }

        door.Health = 0;
        return true;
    }

    /// <summary>The removal (<c>0x004A66A0</c> → <c>0x004B7BD0</c> → cleanup <c>0x004A5290</c>): the
    /// door leaves the world, and with it its blueprint; the navigation byte goes to floor on the
    /// steering's next refresh, whatever the terrain: <c>0x004A66F0(0)</c> writes 0 over any byte
    /// carrying a door owner, so a door that dies on water or lava leaves floor there until the
    /// terrain changes (<see cref="WorldState.NavStamps"/>, Q600). DK2 skips that write for a door
    /// that never wrote its byte, one placed in play and still under construction, and for an owner
    /// whose number (<c>player+0x10FC</c>) is 0; the first stands on its keeper's claimed floor
    /// and the one shipped door off floor is the Good player's, so ours stamps every door off floor. The
    /// cleanup's sound and linked objects are presentation or unbuilt. The destruction
    /// effect belongs to the update's dead arm, not this cleanup.</summary>
    public static void Remove(SimulationContext context, DoorState door)
    {
        WorldState world = context.World;
        CrateRules.Unregister(world, door.PlayerId, new BlueprintRef(CrateRules.DoorKind, door.Id));
        world.RemoveDoor(door);
        if (world.Contains(door.X, door.Y))
        {
            if (((context.Database.Doors.GetValueOrDefault(door.DoorId)?.Flags & DoorFlags.Secret) == DoorFlags.Secret) == true)
            {
                world.Tile(door.X, door.Y).SecretDoor = false;
            }

            TerrainDef terrain = context.Database.TerrainById(world.Tile(door.X, door.Y).TerrainId);
            if (!terrain.IsSolid && (terrain.IsWater || terrain.IsLava))
            {
                world.Stamp((door.Y * world.Width) + door.X, NavBytes.Floor);
            }
        }
        context.Emit(SystemName, "door_destroyed", $"door={door.Id} type={door.DoorId} player={door.PlayerId} at={door.X},{door.Y}");
    }
}
