// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The walk out, DK2's state handlers 194 to 196 (creature-leaving.md), one call a turn whatever the
/// creature's mood: 194 picks an entrance among every player's Portals and Hero Portals by straight line,
/// reachability untested, and walks to the tile east of its first slab; 195 walks on to a point in its hole; 196
/// removes the creature with its gold. With no entrance it goes idle and wanders (87). A route that fails leaves it
/// in 194 to ask again. Shared by the deserter (<see cref="Systems.CreatureAngerSystem"/>) and a fallen keeper's
/// creatures (<see cref="DefeatRules"/>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-leaving.md")]
public static class LeavingRules
{
    private const byte MaidenOfTheNestCreatureTypeId = 45;

    /// <summary>State 194: choose the entrance and walk to it.</summary>
    public const int ChoosingState = 194;

    /// <summary>State 195: at the entrance, walk to a point beside its centre.</summary>
    public const int AtTheEntranceState = 195;

    /// <summary>State 196: sacked, its gold gone, removed.</summary>
    public const int SackedState = 196;
    public const int PortalDropState = 197;

    public static bool IsDropCentre(WorldState world, GameDatabase database, TilePos tile, PlayerId owner)
    {
        if (!world.Contains(tile))
        {
            return false;
        }

        RoomInstance? room = RoomIndex.RoomAt(world, database, world.TileIndex(tile));
        return room is not null && room.OwnerPlayerId == owner
            && room.Definition.TypeId is RoomTypeId.Portal or RoomTypeId.HeroPortal
            && room.Width >= 3 && room.Height >= 3
            && PortalRules.EntranceTileIndex(world, room) == world.TileIndex(tile);
    }

    public static bool PortalDrop(SimulationContext context, CreatureState state, string system)
    {
        if (context.Tick.Value - state.StateEnteredTick == 1)
        {
            state.StopMoving();
        }

        if (!IsDropCentre(context.World, context.Database, state.Tile, state.OwnerPlayerId))
        {
            return false;
        }
        // DK2 fires 63 and 61 here (0x00459DB2, 0x00459DC3) and then calls 196's handler directly
        // (0x00459DCA), which fires both again: a creature thrown in is sacked twice in its trees. Kept.
        context.FireCreatureEvent(state, CreatureTriggerEvent.Sacked);
        context.FirePlayerEvent(state.OwnerPlayerId, PlayerTriggerEvent.CreatureSacked);
        Sack(context, context.Database.CreatureById(state.CreatureTypeId), state, system, "thrown_in");
        return true;
    }

    /// <summary>Sets 1, then 194, whose handler runs on the next turn (<c>0x00459FD0</c>). Returns whether the rule took it: it refuses 194 from
    /// the captive, device and pit states, and the creature then stays where it was.</summary>
    public static bool Start(SimulationContext context, CreatureState state, string systemName)
    {
        CreatureStateMachine.TrySetState(context.Hooks, state, CreatureStateMachine.Idle, context.Tick.Value);
        if (!Systems.StateShadow.TryMove(context, systemName, state, ChoosingState))
        {
            return false;
        }

        if (state.HasRoute)
        {
            state.StopMoving();
        }

        return true;
    }

    /// <summary>The entrance state 194 picks (<c>0x00459E0C-0x00459F32</c>), null with none on the map. Two measures, as
    /// in DK2: of one player's rooms the nearest first slab (<c>0x004C61C0</c>), then of the players' the nearest room
    /// centre, a Portal's hole; the first met wins a tie in both.</summary>
    public static RoomInstance? NearestEntrance(WorldState world, GameDatabase database, CreatureState state)
    {
        RoomInstance? best = null;
        long bestCentre = long.MaxValue;
        foreach (PlayerId player in world.PlayerIds)
        {
            RoomInstance? nearest = null;
            long nearestSlab = long.MaxValue;
            foreach (RoomInstance room in RoomLists.Of(world, database, player))
            {
                if (!PortalRules.IsEntrance(room.Definition))
                {
                    continue;
                }

                int slab = SlabChain.FirstSlab(world, room);
                long distance = Distance(state, slab % world.Width, slab / world.Width);
                if (distance < nearestSlab)
                {
                    (nearest, nearestSlab) = (room, distance);
                }
            }

            if (nearest is not null && Distance(state, nearest.CentreFieldX, nearest.CentreFieldY) is var centre && centre < bestCentre)
            {
                (best, bestCentre) = (nearest, centre);
            }
        }

        return best;
    }

    /// <summary>Squared distance to a tile's centre in 12-bit fixed point, each axis truncated on its own.</summary>
    private static long Distance(CreatureState state, int x, int y)
    {
        long dx = state.PosX - CreatureState.CentreOf(x);
        long dy = state.PosY - CreatureState.CentreOf(y);
        return ((dx * dx) >> 12) + ((dy * dy) >> 12);
    }

    /// <summary>One turn of a leaver's state handler, after the needs routine. A state set earlier in the same update
    /// waits for the next turn.</summary>
    public static void Turn(SimulationContext context, CreatureState state, string systemName)
    {
        if (state.Possessed || CreatureEligibility.IsExcluded(state, CreatureGuards.Held | CreatureGuards.Down))
        {
            return;
        }

        if (Systems.StateShadow.IsTravelling(state))
        {
            if (state.UtilityNewState is AtTheEntranceState or SackedState && !state.HasRoute)
            {
                state.StopMoving();
                Systems.StateShadow.Arrive(context, systemName, state);
            }

            return;
        }

        if (context.UpdateStartStateId != state.Dk2StateId || context.TremorMoodDispatchedThisTick.Contains(state))
        {
            return;
        }

        switch (state.Dk2StateId)
        {
            case ChoosingState:
                Choose(context, state, systemName);
                break;
            case AtTheEntranceState when !WalkIntoTheHole(context, state):
                Systems.StateShadow.ToIdle(context, systemName, state);   // 0 returned: 0x004772B0
                break;
            case SackedState:
                Sack(context, context.Database.CreatureById(state.CreatureTypeId), state, systemName, "portal");
                break;
            default:
                break;
        }
    }

    /// <summary>State 194 (<c>0x00459DE0</c>).</summary>
    private static void Choose(SimulationContext context, CreatureState state, string systemName)
    {
        state.LeavingDungeon = true;
        WorldState world = context.World;
        bool first = context.Tick.Value - state.StateEnteredTick <= 1;
        string who = $"creature={state.Id} type={context.Database.CreatureById(state.CreatureTypeId).Name} " +
            $"player={state.OwnerPlayerId} at=({state.Tile.X},{state.Tile.Y}) anger={state.Anger}";
        if (NearestEntrance(world, context.Database, state) is not { } entrance)
        {
            context.Emit(systemName, "creature_leave_blocked", $"{who} reason=no_portal");
            Systems.StateShadow.ToIdle(context, systemName, state);
            Systems.StateShadow.Move(context, systemName, state, ImpStates.Wandering);
            return;
        }

        int slab = SlabChain.FirstSlab(world, entrance);
        if (Walk(context, state, CreatureState.CentreOf((slab % world.Width) + 1), CreatureState.CentreOf(slab / world.Width),
            Navigation.MoveOptions.TightArrival, AtTheEntranceState))
        {
            context.Emit(systemName, "creature_leaving", $"{who} portal=({entrance.CentreFieldX},{entrance.CentreFieldY})");
        }
        else if (first)
        {
            context.Emit(systemName, "creature_leave_blocked", $"{who} reason=no_route");
        }
    }

    /// <summary>State 195 (<c>0x0045A000</c>): a quarter tile short of the centre of the room it stands in, on the side
    /// it comes from. The room's type is not asked: the test passes for any creature 194 marked as leaving.</summary>
    private static bool WalkIntoTheHole(SimulationContext context, CreatureState state)
    {
        if (RoomIndex.RoomAt(context.World, context.Database, context.World.TileIndex(state.Tile)) is not { } room)
        {
            return false;   // DK2 reads through a null room here
        }

        int y = CreatureState.CentreOf(room.CentreFieldY);
        y += y > state.PosY ? -QuarterTile : QuarterTile;
        return Walk(context, state, CreatureState.CentreOf(room.CentreFieldX), y, Navigation.MoveOptions.Leaving, SackedState);
    }

    private const int QuarterTile = 0x400;

    private static bool Walk(SimulationContext context, CreatureState state, int x, int y, Navigation.MoveOptions options, int resume)
    {
        if (!context.Navigation.TryRouteTo(state, x, y, options))
        {
            return false;
        }

        CreatureStateMachine.BeginTravel(context.Hooks, state, Systems.StateShadow.TravelToPoint, resume);
        return true;
    }

    private static void Sack(SimulationContext context, CreatureDef creature, CreatureState state, string systemName, string via)
    {
        context.FireCreatureEvent(state, CreatureTriggerEvent.Sacked);
        context.FirePlayerEvent(state.OwnerPlayerId, PlayerTriggerEvent.CreatureSacked);
        ref PlayerState player = ref context.World.Player(state.OwnerPlayerId);
        player.LastSackedCreatureTypeId = state.CreatureTypeId;
        for (int i = 0; i < player.EntranceInfo.Count; i++)
        {
            if (player.EntranceInfo[i].CreatureTypeId == state.CreatureTypeId)
            {
                player.EntranceInfo[i] = player.EntranceInfo[i] with { Block = PortalChoiceRules.Fresh };
            }
        }

        ThingSoundRules.Request(context, systemName, state, ThingSoundEvent.Sacked);
        if (state.CreatureTypeId != MaidenOfTheNestCreatureTypeId)
        {
            context.World.Messages.Post(context.World, state.OwnerPlayerId, PlayerMessageKind.CreatureLeft, state.CreatureTypeId, 0);
        }

        ushort effect = context.Database.Room(RoomTypeId.Portal).CreatedObjectEffectId;
        if (effect != 0)
        {
            context.RequestEffect(systemName, new ViewEffectRequest(new EffectId(effect), state.OwnerPlayerId,
                new FpPosition3(new Fp32(state.PosX), new Fp32(state.PosY), new Fp32(state.PosZ)), new Dk2Angle((ushort)state.Heading)));
        }

        int gold = PurseRules.Spend(state, state.GoldHeld);
        context.Emit(systemName, "creature_left",
            $"creature={state.Id} type={creature.Name} player={state.OwnerPlayerId} " +
            $"at=({state.Tile.X},{state.Tile.Y}) gold_lost={gold} via={via}");
        Systems.CreatureHealthSystem.EndWithoutBody(context, systemName, state); // 0x0045A1DC, 0x0045A1EA
    }
}
