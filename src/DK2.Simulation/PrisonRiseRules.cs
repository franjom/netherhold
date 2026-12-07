// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>The walk a creature raised in a Prison makes out of the cell: states 123, 124 and 125,
/// which <c>0x004E30F0</c> starts by setting 1 and then 123 on the creature it made. The three are in
/// the Prison category, so 123's entry claims a place in the room and 125's move to 1 gives it back.</summary>
/// <remarks>The door opens and shuts through <see cref="JailBreakRules.OpenOrShut"/> (<c>0x004E35C0</c>) and
/// unlocks through <see cref="JailBreakRules.ToggleLock"/> (<c>0x004E3680</c>), each with its sound.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/prison.md")]
public static class PrisonRiseRules
{
    /// <summary>123 (<c>0x00473DF0</c>): on a Prison tile, walk to the centre of the tile south of the
    /// door inside the cell (option <c>0x68</c>), resuming 124; off a Prison or with no route, idle.</summary>
    public const int RisenState = 123;

    /// <summary>124 (<c>0x00473E80</c>): on a Prison tile, open the door, unlock the room if it is
    /// locked, and walk to the door tile's centre across the cell's edge (option <c>0x6C</c>), resuming
    /// 125. It stays in 124 whatever the walk's request returns.</summary>
    public const int AtTheDoorState = 124;

    /// <summary>125 (<c>0x00473F20</c>): on a Prison tile with the door open, close it; then idle.</summary>
    public const int OutsideState = 125;

    /// <summary>123's option word <c>0x68</c>: snap to the spot, arrive tightly, no door rule and no
    /// crossing of the cell's edge.</summary>
    private const Navigation.MoveOptions InsideTheCell = Navigation.MoveOptions.SnapToSpot | Navigation.MoveOptions.TightArrival;

    /// <summary><c>0x004E31DB..0x004E31E8</c>: the made creature is set to 1, then to 123.</summary>
    public static void Begin(SimulationContext context, string system, CreatureState raised)
    {
        StateShadow.ToIdle(context, system, raised);
        StateShadow.Move(context, system, raised, RisenState);
    }

    /// <summary>Whether the creature is in one of the three states or walking toward one.</summary>
    public static bool IsLeaving(CreatureState creature)
    {
        if (!CreatureStateMachine.HasState(creature))
        {
            return false;
        }

        int state = StateShadow.IsTravelling(creature) ? creature.UtilityNewState : creature.Dk2StateId;
        return state is AtTheDoorState or OutsideState || creature.Dk2StateId == RisenState;
    }

    /// <summary>One turn of whichever of the three states the creature is in. A Prison freed or
    /// changed under its place sends it to 126 first, as it does every holder
    /// (<see cref="RoomEvictRules"/>).</summary>
    public static void Step(SimulationContext context, string system, CreatureState creature)
    {
        if (RoomEvictRules.Evict(context, system, creature, RoomTypeId.Prison))
        {
            return;
        }

        if (StateShadow.IsTravelling(creature))
        {
            if (!creature.HasRoute)
            {
                creature.StopMoving();
                StateShadow.Arrive(context, system, creature);
            }

            return;
        }

        WorldState world = context.World;
        int w = world.Width;
        RoomInstance? room = RoomIndex.RoomAt(world, context.Database, (creature.Tile.Y * w) + creature.Tile.X);
        if (room is not null && room.Definition.TypeId != RoomTypeId.Prison)
        {
            room = null;
        }

        int door = room is null ? -1 : JailBreakRules.DoorTile(world, room);
        switch (creature.Dk2StateId)
        {
            case RisenState:
                // A Prison with no door has door tile (0, 0) in DK2, and the walk is asked to (0, 1).
                // Ours treats it as the failed request.
                if (room is null || door < 0
                    || !Walk(context, creature, door + w, InsideTheCell, AtTheDoorState))
                {
                    StateShadow.ToIdle(context, system, creature);
                }

                break;
            case AtTheDoorState:
                if (room is null)
                {
                    break;
                }

                ref byte flags = ref JailBreakRules.DoorOf(world, room);
                if ((flags & JailBreakRules.Open) == 0)
                {
                    JailBreakRules.OpenOrShut(context, system, room);
                }

                if ((flags & JailBreakRules.Activated) == 0)
                {
                    JailBreakRules.ToggleLock(context, system, room);
                }

                if (door >= 0)
                {
                    Walk(context, creature, door, Navigation.MoveOptions.CaptiveSpot, OutsideState);
                }

                break;
            case OutsideState:
                if (room is not null && (JailBreakRules.DoorOf(world, room) & JailBreakRules.Open) != 0)
                {
                    JailBreakRules.OpenOrShut(context, system, room);
                }

                StateShadow.ToIdle(context, system, creature);
                break;
        }
    }

    /// <summary><c>0x00471890(point, resume, options)</c> to a tile's centre.</summary>
    private static bool Walk(SimulationContext context, CreatureState creature, int tile, Navigation.MoveOptions options, int resume)
    {
        int w = context.World.Width;
        if (!context.Navigation.TryRoute(creature, new TilePos(tile % w, tile / w), options))
        {
            return false;
        }

        CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, resume);
        return true;
    }
}
