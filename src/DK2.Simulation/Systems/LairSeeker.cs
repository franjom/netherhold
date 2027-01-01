// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>Shared ordinary Lair eligibility and room selection
/// (<c>FUN_0046f390</c>; docs/research/lair-acquisition.md §5, §8).</summary>
/// <remarks>The shared attempt avoids duplicate finder rules in the need and mood callers.
/// Callers own their scheduling: the sleep need has its retry, while state89 asks
/// before jobs without a retry gate. The implemented eligibility subset is below.
/// Failures are reported under the calling system's name.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/lair-acquisition.md")]
public static class LairSeeker
{
    /// <summary>The implemented eligibility subset of <c>FUN_0046f390</c> (Q104, Q150).</summary>
    /// <remarks>Checks sleeping capability, the prisoner and dying test of <c>0x00491880</c>,
    /// the busy gate and bed ownership.
    /// Stored resume80 refuses acquisition even outside travel (lair-resume-gate.md, ADR-0703).</remarks>
    public static bool CanAttempt(
        WorldState world, GameDatabase database,
        CreatureState creature, CreatureDef definition, long now)
    {
        if (!LairRules.NeedsBed(definition))
        {
            return false;
        }

        if (creature.UtilityNewState == LairRules.MakingAHomeState)
        {
            return false;
        }

        // 0x00491880, the attempt's first test (0x0046F397): no prison owner (+0x3CB) and not
        // dying (+0x3E6 bit 0x200000). DK2 sets the bit inside the damage call (0x0048B839);
        // ours collapses a step later, so a collapse still due counts as the bit.
        if (PrisonRules.IsImprisoned(creature) || CreatureDeathRules.IsDying(creature) || creature.CollapseDue)
        {
            return false;
        }

        // 0x0048F380, called at 0x0046F3B7.
        if (NeedRules.IsBusy(world, creature, now))
        {
            return false;
        }

        return !LairRules.HasBed(world, database, creature);
    }

    /// <summary>The implemented attempt: <see cref="CanAttempt"/>
    /// then <see cref="TrySetOutForALair"/>. A creature that fails the preconditions
    /// fails silently — it is not a lair failure because it
    /// was never a lair question.</summary>
    public static bool TryGoForALair(
        SimulationContext context, string systemName,
        CreatureState creature, CreatureDef definition)
    {
        if (!CanAttempt(context.World, context.Database, creature, definition, context.Tick.Value))
        {
            return false;
        }

        return TrySetOutForALair(context, systemName, creature, definition);
    }

    /// <summary>The attempt: choose a room and set off for it, or report why not.</summary>
    /// <remarks>The finder <c>0x004E0470</c> walks the owner's room list, newest first, and keeps two minima of the
    /// distance to each Lair's centred first slab: the nearest with a free slot that the creature's own route with its
    /// door rules reaches (<c>0x004E04D9</c>, options 0x80), and the nearest such that also holds no bed of the other
    /// alignment (Q151), which wins when it exists. An equal distance keeps the newer Lair. A failure posts message
    /// 41, 42 or 43 by its own gates (<see cref="RoomNeedRules.NoLairFor"/>).</remarks>
    public static bool TrySetOutForALair(
        SimulationContext context, string systemName,
        CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;

        int lairs = 0, withSlot = 0, reachable = 0;
        long nearest = long.MaxValue, nearestPreferred = long.MaxValue;
        RoomInstance? chosen = null, fallback = null;
        foreach (RoomInstance room in RoomLists.Of(world, database, creature.OwnerPlayerId))
        {
            if (!LairRules.IsLairRoom(database, room))
            {
                continue;
            }

            lairs++;
            if (!LairRules.HasFreeSlot(world, database, room))
            {
                continue;
            }

            withSlot++;
            if (!RoomNeedRules.CanReachRoom(context, creature, definition, room, Navigation.MoveOptions.Loose))
            {
                continue;
            }

            reachable++;
            long distance = LairRules.DistanceToFirstSlabSquared(world, room, creature);
            if (distance < nearest)
            {
                (nearest, fallback) = (distance, room);
            }

            if (distance < nearestPreferred && !LairRules.HoldsBedOfOtherAlignment(world, database, room, definition))
            {
                (nearestPreferred, chosen) = (distance, room);
            }
        }

        bool preferred = chosen is not null;
        chosen ??= fallback;
        if (chosen is null)
        {
            string reason = lairs == 0 ? "no_lair"
                : withSlot == 0 ? "lair_full"
                : "lair_unreachable";
            context.Emit(systemName, "lair_attempt_failed",
                $"creature={creature.Id} type={definition.Name} " +
                $"player={creature.OwnerPlayerId} at=({creature.Tile.X},{creature.Tile.Y}) " +
                $"reason={reason} lairs={lairs} with_slot={withSlot} reachable={reachable}");
            RoomNeedRules.NoLairFor(context, creature, definition);
            return false;
        }

        int target;
        bool accepted;
        int here = creature.Tile.Y * world.Width + creature.Tile.X;
        // 00471A70 takes its inside-room shortcut before drawing a point or ending an action.
        if (world.Contains(creature.Tile) && chosen.Contains(here))
        {
            target = here;
            StateShadow.Move(context, systemName, creature, CreatureStateMachine.Idle);
            accepted = StateShadow.TryMove(context, systemName, creature, LairRules.MakingAHomeState);
        }
        else
        {
            // 0046F422 supplies E8; 00471AE8 obtains one random room point through 004E4C10.
            if (RoomWalkRules.ArrivalTile(context, chosen) is not int point)
            {
                return false;
            }

            target = point;
            if (!context.Navigation.TryRoute(creature, new TilePos(target % world.Width, target / world.Width), Navigation.MoveOptions.ExactSpot))
            {
                return false;
            }

            creature.TimerTicks = 0;
            CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToRoom, LairRules.MakingAHomeState);
            accepted = true;
        }

        TilePos centre = LairRules.CentreTile(chosen);
        context.Emit(systemName, "lair_sought",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} at=({creature.Tile.X},{creature.Tile.Y}) " +
            $"room_centre=({centre.X},{centre.Y}) tiles={chosen.TileCount} " +
            $"free={LairRules.Capacity(chosen) - LairRules.Occupied(world, database, chosen)} " +
            $"to=({target % world.Width},{target / world.Width}) steps={creature.Body.PathTotalCount} " +
            $"{(preferred ? "preferred" : "fallback")} candidates={withSlot}");
        return accepted;
    }
}
