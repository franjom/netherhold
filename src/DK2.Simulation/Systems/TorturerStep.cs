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
/// <para>Ours, stated: the action callback runs before the state and animation advances after it.</para></remarks>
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
            TortureRules.StrappingState => true, // TortureSystem runs 130 for every job.
            _ => false,
        };
    }

    /// <summary>The next victim 127 offers her: the chamber's holders, newest claim first (list <c>+0xA</c>, <c>0x00483BDB</c>),
    /// passing over one a torturer of her keeper's is whipping. <paramref name="beforeClaim"/> is the last one refused.</summary>
    public static CreatureState? UnattendedVictim(WorldState world, GameDatabase database, CreatureState torturer, long beforeClaim = long.MaxValue)
    {
        RoomInstance? room = ChamberUnder(world, database, torturer);
        if (room is null)
        {
            return null;
        }

        CreatureState? next = null;
        foreach (CreatureState holder in world.Creatures)
        {
            if (holder.HeldPlace.In(room) && holder.HeldPlaceSerial < beforeClaim
                && (next is null || holder.HeldPlaceSerial > next.HeldPlaceSerial)
                && !IsWhipped(world, torturer.OwnerPlayerId, TileOf(world, holder)))
            {
                next = holder;
            }
        }

        return next;
    }

    /// <summary>127 (<c>0x00483B90</c>): a walk to the first victim the route takes, resuming 128; else, with room for two more
    /// in the chamber, one to a free device, resuming 130; else idle.</summary>
    private static bool Choose(SimulationContext context, string system, CreatureState creature)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (ChamberUnder(world, database, creature) is not { } chamber)
        {
            return false;
        }

        long claim = long.MaxValue;
        while (UnattendedVictim(world, database, creature, claim) is { } victim)
        {
            claim = victim.HeldPlaceSerial;
            creature.TortureTargetTile = TileOf(world, victim);
            (int x, int y) = BesideVictim(context, chamber, creature.TortureTargetTile);
            if (context.Navigation.TryRouteToStance(creature, x, y, Navigation.MoveOptions.TortureApproach))
            {
                CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, TortureRules.TorturerFacingState);
                context.Emit(system, "torturer_to_victim",
                    $"creature={creature.Id} victim={victim.Id} at=({victim.Tile.X},{victim.Tile.Y})");
                return true;
            }
        }

        // 0x00483DD4: twice the places she would take.
        if (!RoomCapacityRules.HasRoom(world, database, chamber, units: 2 * RoomCapacityRules.Units))
        {
            return false;
        }

        ObjectState? device = FreeDevice(world, database, creature);
        if (device is not null
            && context.Navigation.TryRoute(creature, TilePosOf(world, device.TileIndex),
                Navigation.MoveOptions.SnapToSpot | Navigation.MoveOptions.TightArrival))
        {
            CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, TortureRules.StrappingState);
            creature.TortureVoluntary = true; // 0x00483E65, once the walk has started
            context.Emit(system, "torturer_to_device",
                $"creature={creature.Id} device={device.Id} type={device.ObjectTypeId}");
            return true;
        }

        return false;
    }

    /// <summary>Where she stands to whip (<c>0x00483CBD</c>-<c>0x00483D95</c>): round a victim on the floor 2457/4096 of a tile
    /// from its tile's centre at a random angle, one draw; by a wall a quarter tile in from it.</summary>
    private static (int X, int Y) BesideVictim(SimulationContext context, RoomInstance chamber, int victimTile)
    {
        const int reach = 2457;
        WorldState world = context.World;
        int x = CreatureState.CentreOf(victimTile % world.Width), y = CreatureState.CentreOf(victimTile / world.Width);
        if (AutoFurnitureRules.IsFloorSlot(world, chamber, victimTile))
        {
            int angle = context.Rng.NextInt(0x800);
            return (x + ((TrapRules.Cosine(angle) * reach) >> 16), y + ((TrapRules.Sine(angle) * reach) >> 16));
        }

        // The side away from the wall; without one, 0x00454230 leaves -1 and it is east.
        const int quarter = Fp32.One / 4;
        return ((AutoFurnitureRules.WallSide(world, context.Database, chamber, victimTile) + 2) & 3) switch
        {
            0 => (x, y - quarter),
            1 => (x + quarter, y),
            2 => (x, y + quarter),
            _ => (x - quarter, y),
        };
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

    /// <summary><c>0x004F2180</c>: along the room's furniture, newest first (<c>0x004E6220</c> pushes onto the head), a
    /// free device on her own tile at once; else the strictly nearest to her by position.</summary>
    private static ObjectState? FreeDevice(WorldState world, GameDatabase database, CreatureState creature)
    {
        RoomInstance? room = ChamberUnder(world, database, creature);
        if (room is null)
        {
            return null;
        }

        ObjectState? best = null;
        uint bestDistance = uint.MaxValue;
        int here = TileOf(world, creature);
        for (int i = world.Objects.Count - 1; i >= 0; i--)
        {
            ObjectState thing = world.Objects[i];
            if (thing.InHand || !TortureRules.IsDevice(thing.ObjectTypeId) || !EatingRules.Contains(room, thing.TileIndex))
            {
                continue;
            }

            if (TortureRules.FreeDeviceAt(world, database, thing.TileIndex, creature.Id) is null)
            {
                continue;
            }

            if (thing.TileIndex == here)
            {
                return thing;
            }

            (int x, int y) = AutoFurnitureRules.FurniturePosition(world, database, room, thing);
            long dx = (long)x - creature.PosX, dy = (long)y - creature.PosY;
            uint distance = unchecked((uint)((dx * dx) >> 12) + (uint)((dy * dy) >> 12));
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
