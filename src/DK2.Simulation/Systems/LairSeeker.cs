// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;

namespace DK2.Simulation.Systems;

/// <summary>Shared ordinary Lair eligibility and room selection
/// (<c>FUN_0046f390</c>; docs/research/lair-acquisition.md §5, §8).</summary>
/// <remarks>The shared attempt avoids duplicate finder rules in the need and mood callers.
/// Callers own their scheduling: the sleep need has its retry, while state89 asks
/// before jobs without a retry gate. The implemented eligibility subset is below.
/// Failures are reported under the calling system's name.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/lair-acquisition.md")]
public sealed class LairSeeker
{
    private readonly IPathfinder _pathfinder;
    private readonly List<TilePos> _route = [];
    private readonly List<TilePos> _fallbackRoute = [];

    public LairSeeker(IPathfinder pathfinder)
    {
        _pathfinder = pathfinder ?? throw new ArgumentNullException(nameof(pathfinder));
    }

    /// <summary>The implemented eligibility subset of <c>FUN_0046f390</c> (Q104, Q150).</summary>
    /// <remarks>Checks sleeping capability, the prisoner and dying test of <c>0x00491880</c>,
    /// the busy gate, bed ownership and activity exclusions.
    /// Stored resume80 refuses acquisition even outside travel (lair-resume-gate.md, ADR-0703).
    /// Leaving is an adapter that prevents a departing creature from acquiring a new bed.</remarks>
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

        if (IsBusy(world, creature, now))
        {
            return false;
        }

        if (creature.Activity is CreatureActivity.SeekingLair
            or CreatureActivity.Leaving)
        {
            return false;
        }

        return !LairRules.HasBed(world, database, creature);
    }

    /// <summary>The attempt's busy gate, <c>0x00477B40</c> through <c>0x0048F380</c> (called at
    /// <c>0x0046F3B7</c>): a group-1 state, combat (resolved category 22), a stunned state
    /// (<c>0x0048F350</c>), a rebel, and <see cref="NeedRules.IsBusy"/>'s pit fighter, follower,
    /// Call to Arms and drop grace, and the Casino's big-winner countdown (<c>+0x3F2</c>).
    /// Nothing about the hand. Its alert timer <c>+0x45B</c> is unbuilt; leaving is the
    /// activity test below.</summary>
    private static bool IsBusy(WorldState world, CreatureState creature, long now)
    {
        return (CreatureStateMachine.HasState(creature)
                && CreatureStateTable.Get(creature.Dk2StateId).Group == NeedRules.BusyGroup)
            || NeedRules.ResolvedCategory(creature) == CreatureStateCategory.Combat
            || Combat.StatusEffectRules.IsStunned(creature)
            || creature.RebelActive
            || creature.CasinoBigWinnerTicks != 0
            || NeedRules.IsBusy(world, creature, now);
    }

    /// <summary>The implemented attempt: <see cref="CanAttempt"/>
    /// then <see cref="TrySetOutForALair"/>. A creature that fails the preconditions
    /// fails silently — it is not a lair failure because it
    /// was never a lair question.</summary>
    public bool TryGoForALair(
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
    /// <remarks>DK2 walks the owner's room list, keeping two minima measured to each
    /// lair's centred first slab (004E0470, Q1824): the nearest reachable one with a free
    /// slot, and the nearest such that also holds no bed of the other alignment (Q151),
    /// which wins when it exists. Ours sorts free-slot lairs by that same first-slab
    /// distance, full precision, ties to the lowest tile index; it tests room type, owner,
    /// reach, a free slot, distance and bed alignment — nothing about size or function.
    /// Reach is an approximation (Q1825): a route over this creature's own
    /// <see cref="WorldPathGrid"/>, without the door rules of DK2's own route (0x00471740);
    /// a lair behind water is reachable for a goblin and not for a vampire. Tie and
    /// precision order differ from the original's (Q1828). A failure posts the original's
    /// message, 41, 42 or 43, by its own gates (<see cref="RoomNeedRules.NoLairFor"/>).</remarks>
    public bool TrySetOutForALair(
        SimulationContext context, string systemName,
        CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;

        var candidates = new List<(long Distance, int FirstTile, RoomInstance Room)>();
        int lairs = 0;
        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (room.OwnerPlayerId != creature.OwnerPlayerId)
            {
                continue;
            }

            if (!LairRules.IsLairRoom(database, room))
            {
                continue;
            }

            lairs++;

            if (!LairRules.HasFreeSlot(world, database, room))
            {
                continue;
            }

            candidates.Add((
                LairRules.DistanceToFirstSlabSquared(world, room, creature), room.TileIndices[0], room));
        }

        candidates.Sort((a, b) =>
            a.Distance != b.Distance
                ? a.Distance.CompareTo(b.Distance)
                : a.FirstTile.CompareTo(b.FirstTile));

        var grid = new WorldPathGrid(database, world, definition);
        RoomInstance? chosen = null;
        RoomInstance? fallback = null;
        bool preferred = false;
        int reachable = 0;

        foreach ((_, _, RoomInstance room) in candidates)
        {
            int arrival = LairRules.ArrivalTile(world, room);
            var at = new TilePos(arrival % world.Width, arrival / world.Width);
            if (!_pathfinder.TryFindPath(grid, creature.Tile, at, _route))
            {
                continue;
            }

            reachable++;

            if (!LairRules.HoldsBedOfOtherAlignment(world, database, room, definition))
            {
                chosen = room;
                preferred = true;
                break;
            }

            if (fallback is null)
            {
                fallback = room;
                _fallbackRoute.Clear();
                _fallbackRoute.AddRange(_route);
            }
        }

        if (chosen is null && fallback is not null)
        {
            chosen = fallback;
            _route.Clear();
            _route.AddRange(_fallbackRoute);
        }

        if (chosen is null)
        {
            string reason = lairs == 0 ? "no_lair"
                : candidates.Count == 0 ? "lair_full"
                : "lair_unreachable";
            context.Emit(systemName, "lair_attempt_failed",
                $"creature={creature.Id} type={definition.Name} " +
                $"player={creature.OwnerPlayerId} at=({creature.Tile.X},{creature.Tile.Y}) " +
                $"reason={reason} lairs={lairs} with_slot={candidates.Count} reachable={reachable}");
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
            $"to=({target % world.Width},{target / world.Width}) steps={_route.Count} " +
            $"{(preferred ? "preferred" : "fallback")} candidates={candidates.Count}");
        return accepted;
    }
}
