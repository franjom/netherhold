// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>A torturer in its keeper's Torture Chamber: one turn of states 127, 128, 129 and
/// the walks between them (ADR-0196, <c>state-category-hooks.md</c> §3.3).</summary>
/// <remarks>127 walks in 6 to the first victim no torturer of the keeper's is whipping
/// (resuming 128), else onto a free device (resuming 130), else idles. 128 needs a victim on
/// its target tile and turns to face it (0x004B2AE0), then 1, 129 and action 63; 129 holds while
/// the whip plays, then 1, 128. The whip hurts nothing: it spawns the melee-hit effect <c>0xED</c>
/// at the victim (owner confirmed she turns toward it).
/// <para>Ours, stated: she walks onto the victim's tile rather than 0.6 of a tile off;
/// the action callback runs before the state and animation advances after it. The room capacity
/// test (<c>0x004E53B0</c>) is <c>RoomCapacityRules.HasRoom</c> (ADR-0205). DK2's needs routine can
/// pull her out of 127–129; ours, like every job's, does not.</para></remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/state-category-hooks.md")]
public static class TorturerStep
{
    /// <summary>One original turn. Returns false when the torturer drops to idle, which ends
    /// the job.</summary>
    public static bool Turn(SimulationContext context, string system, CreatureState creature)
    {
        if (StateShadow.IsTravelling(creature))
        {
            if (creature.HasRoute)
            {
                return true;
            }
            // State 6's arrival sets the resume state and returns 1 (0x00470DE6-0x00470E18); the dispatcher
            // makes one handler call a turn (0x004772AA), so 128's or 130's own handler runs the next turn.
            creature.StopMoving();
            return StateShadow.Arrive(context, system, creature);
        }

        return creature.Dk2StateId switch
        {
            TortureRules.TorturerChoosingState => Choose(context, system, creature),
            TortureRules.TorturerFacingState => Face(context, system, creature),
            TortureRules.TorturerWhippingState => Whip(context, system, creature),
            TortureRules.StrappingState => StrapSelf(context, system, creature),   // 0x00484110
            _ => false,
        };
    }

    /// <summary>The keeper's victim nearest the start of the creature list in this chamber
    /// that no torturer of the keeper's is whipping, if any.</summary>
    public static CreatureState? UnattendedVictim(WorldState world, GameDatabase database, CreatureState torturer)
    {
        RoomInstance? room = ChamberUnder(world, database, torturer);
        if (room is null)
        {
            return null;
        }

        foreach (CreatureState victim in world.Creatures)
        {
            if (victim.Id == torturer.Id || !TortureRules.IsBeingTortured(victim) || HandRules.IsHeld(victim))
            {
                continue;
            }

            int at = TileOf(world, victim);
            if (!EatingRules.Contains(room, at) || TortureRules.KeeperOf(victim) != torturer.OwnerPlayerId)
            {
                continue;
            }

            if (!IsWhipped(world, torturer.OwnerPlayerId, at))
            {
                return victim;
            }
        }

        return null;
    }

    private static bool Choose(SimulationContext context, string system, CreatureState creature)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;

        CreatureState? victim = UnattendedVictim(world, database, creature);
        if (victim is not null && context.Navigation.TryRoute(creature, victim.Tile, Navigation.MoveOptions.TortureApproach))
        {
            creature.TortureTargetTile = TileOf(world, victim);
            CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, TortureRules.TorturerFacingState);
            context.Emit(system, "torturer_to_victim",
                $"creature={creature.Id} victim={victim.Id} at=({victim.Tile.X},{victim.Tile.Y})");
            return true;
        }

        ObjectState? device = FreeDevice(world, database, creature);
        if (device is not null
            && context.Navigation.TryRoute(creature, TilePosOf(world, device.TileIndex), Navigation.MoveOptions.Loose))
        {
            CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, TortureRules.StrappingState);
            creature.TortureVoluntary = true; // 0x00483E65, once the walk has started
            context.Emit(system, "torturer_to_device",
                $"creature={creature.Id} device={device.Id} type={device.ObjectTypeId}");
            return true;
        }

        return false;
    }

    private static bool Face(SimulationContext context, string system, CreatureState creature)
    {
        CreatureState? victim = VictimAt(context.World, creature.TortureTargetTile);
        while (victim is not null)
        {
            if (Steering.CreatureTurn.Toward(context.Database, creature, victim.PosX, victim.PosY) != 0)
            {
                return true;
            }
            if (CreatureCurrentAction.IsRunning(creature, context.Tick))
            {
                CreatureStateMachine.EndActionKeepingArt(creature);
            }
            StateShadow.Move(context, system, creature, CreatureStateMachine.Idle);
            if (!StateShadow.TryMove(context, system, creature, TortureRules.TorturerWhippingState))
            {
                victim = VictimAt(context.World, creature.TortureTargetTile, victim.TileLink.Order);
                continue;
            }
            WhipActionRules.Begin(context, creature, new NativeCreatureTag(victim.NativeSlotTag));
            context.Emit(system, "whip_started", $"creature={creature.Id} victim={victim.Id}");
            return true;
        }
        return false;
    }

    private static bool Whip(SimulationContext context, string system, CreatureState creature)
    {
        uint stateAgeTicks = ++creature.ReaperStateAgeTicks;
        if (stateAgeTicks > 1 && (creature.PosX != creature.WaitPosX || creature.PosY != creature.WaitPosY)
            && CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            CreatureStateMachine.EndActionKeepingArt(creature);
        }
        creature.WaitPosX = creature.PosX;
        creature.WaitPosY = creature.PosY;
        CreatureState? victim = VictimAt(context.World, creature.TortureTargetTile);
        if (victim is not null)
        {
            Steering.CreatureTurn.Toward(context.Database, creature, victim.PosX, victim.PosY);
            if (CreatureCurrentAction.IsRunning(creature, context.Tick))
            {
                return true;
            }
        }
        StateShadow.Move(context, system, creature, CreatureStateMachine.Idle);
        return StateShadow.TryMove(context, system, creature, TortureRules.TorturerFacingState);
    }

    private static bool StrapSelf(SimulationContext context, string system, CreatureState creature)
    {
        if (!TortureRules.TryStrapSelf(context.Hooks, creature))
        {
            return false;
        }

        context.Emit(system, "torturer_strapped",
            $"creature={creature.Id} at=({creature.Tile.X},{creature.Tile.Y})");
        return true;
    }

    /// <summary>0x004F2180: the nearest device in the chamber no creature is on.</summary>
    private static ObjectState? FreeDevice(WorldState world, GameDatabase database, CreatureState creature)
    {
        RoomInstance? room = ChamberUnder(world, database, creature);
        if (room is null)
        {
            return null;
        }

        ObjectState? best = null;
        long bestDistance = long.MaxValue;
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.InHand || !TortureRules.IsDevice(thing.ObjectTypeId) || !EatingRules.Contains(room, thing.TileIndex))
            {
                continue;
            }

            if (TortureRules.FreeDeviceAt(world, database, creature.OwnerPlayerId, thing.TileIndex, creature.Id) is null)
            {
                continue;
            }

            long distance = EatingRules.DistanceSquared(world, creature.Tile, thing.TileIndex);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = thing;
            }
        }

        return best;
    }

    private static bool IsWhipped(WorldState world, byte keeper, int tileIndex)
    {
        foreach (CreatureState other in world.Creatures)
        {
            if (other.OwnerPlayerId == keeper && other.Dk2StateId == TortureRules.TorturerWhippingState
                && other.TortureTargetTile == tileIndex)
            {
                return true;
            }
        }

        return false;
    }

    private static CreatureState? VictimAt(WorldState world, int tileIndex, int beforeLinkOrder = int.MaxValue)
    {
        if (tileIndex < 0)
        {
            return null;
        }
        CreatureState? first = null;
        foreach (CreatureState other in world.Creatures)
        {
            if (other.TileLink.TileIndex == tileIndex && other.TileLink.Order < beforeLinkOrder
                && !CreatureDeathRules.IsCorpse(other)
                && (other.Dk2StateId == TortureRules.ReleasedState
                    || CreatureStateMachine.UpdatingCategory(other) == CreatureStateCategory.Torture)
                && (first is null || other.TileLink.Order > first.TileLink.Order))
            {
                first = other;
            }
        }
        return first;
    }

    private static RoomInstance? ChamberUnder(WorldState world, GameDatabase database, CreatureState creature)
    {
        RoomInstance? room = RoomIndex.RoomAt(world, database, TileOf(world, creature));
        return room is not null && room.Definition.TypeId == RoomTypeId.TortureChamber
            && room.OwnerPlayerId == creature.OwnerPlayerId ? room : null;
    }

    private static int TileOf(WorldState world, CreatureState creature)
    {
        return (creature.Tile.Y * world.Width) + creature.Tile.X;
    }

    private static TilePos TilePosOf(WorldState world, int tileIndex)
    {
        return new TilePos(tileIndex % world.Width, tileIndex / world.Width);
    }
}
