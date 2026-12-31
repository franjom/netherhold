// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation.Navigation;

namespace DK2.Simulation;

/// <summary>What a worker may pick up off the floor, and where it takes it.</summary>
/// <remarks>
/// <para>The two halves of the owner's death pipeline (Q99,
/// <see cref="CreatureDeathRules"/>): a collapsed creature to its own bed inside
/// <c>CreatureDyingStateDurationSeconds</c> (60), where it heals; a corpse to a
/// graveyard inside <c>DeadBodyDiesAfterSeconds</c> (also 60).</para>
/// <para>DK2's imp task table has one kind for each (imp-task-priority.md §4): kind 13, carry an
/// unconscious creature — its keeper's own to a Lair, an enemy's to a Prison — and kind 12, carry a
/// corpse to the Graveyard. They are the last two entries of Tier A, below claiming and above
/// everything found by distance.</para></remarks>
public static class CarryRules
{
    /// <summary>Whether <paramref name="body"/> is something a worker could pick up at all —
    /// collapsed and rescuable, or dead and carryable. Says nothing about whether there is anywhere
    /// to take it; that is <see cref="TryDestinationFor"/>, kept separate because a body with
    /// nowhere to go is a body nobody should walk to.</summary>
    public static bool IsCarryable(CreatureState body)
    {
        return !body.InHand
        && body.CarriedByCreatureId < 0
        && !body.HeldPlace.IsHeld
        && (CreatureDeathRules.IsDying(body) || CreatureDeathRules.IsCorpse(body));
    }

    /// <summary>Whether <paramref name="worker"/> may carry <paramref name="body"/>. A carrier
    /// carries one thing, DK2's imp having one carry slot (<c>+0x3C5</c>, <c>0x0048B4A0</c>): a worker already holding a
    /// body is not offered another. Gold is its purse and stops nothing: only the gold kinds 7 and 15 ask
    /// about it (<c>0x00468610</c>, <c>0x0046874A</c>; Q1409).</summary>
    public static bool CanCarry(CreatureDef definition, CreatureState worker, CreatureState body)
    {
        if (!((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker))
        {
            return false;
        }

        if (worker.Id == body.Id)
        {
            return false;
        }

        if (worker.CarriedCreatureId >= 0)
        {
            return false;
        }

        if (HandRules.IsHeld(worker) || CreatureDeathRules.IsDown(worker))
        {
            return false;
        }

        return IsCarryable(body);
    }

    /// <summary>Where <paramref name="body"/> goes, as a tile index, or -1 for nowhere.
    /// <list type="bullet">
    /// <item>Collapsed, the carrier's keeper's own — its own bed, not any free lair tile; it kept
    /// that bed through the collapse so this walk would have a destination
    /// (<see cref="CreatureDeathRules.Collapse"/>).</item>
    /// <item>Collapsed, somebody else's — the door tile of the worker's keeper's nearest reachable Prison
    /// with space (<see cref="PrisonRules.GateTileIn"/>, ADR-0681), the reach asked with
    /// <paramref name="prisonReach"/>: <c>0x80</c> at the pick-up (<c>0x0046E610</c>), 0 in state 43;
    /// none when every Prison is full (ADR-0354).</item>
    /// <item>A corpse — the keeper's nearest Graveyard tile.</item></list></summary>
    public static int TryDestinationFor(
        SimulationContext context, CreatureState worker, CreatureState body, MoveOptions prisonReach)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (CreatureDeathRules.IsCorpse(body))
        {
            return NearestGraveyardTile(world, database, worker);
        }

        // A collapsed enemy goes to the WORKER's keeper's prison, not the
        // body's (kind 13's other branch). A keeper with no prison, or whose
        // prisons are all full, leaves it lying where it fell: the rescue
        // selector 0x0046D810 raises no task without a place (ADR-0354). One that
        // fills during the walk refuses at the door, onto the rim (ADR-0148).
        if (body.OwnerPlayerId != worker.OwnerPlayerId)
        {
            return PrisonRules.GateTileIn(context, worker, body, prisonReach);
        }

        return LairRules.BedTileIndex(world, database, body);
    }

    /// <summary>The keeper's nearest Graveyard tile by straight-line distance, or -1. Straight-line
    /// rather than walked, which is how the original measures rooms everywhere else this project has
    /// read it — the lair finder does the same (ADR-0060). Whether a route exists is settled by the
    /// pathfinder afterwards, at the one place that can answer it.</summary>
    public static int NearestGraveyardTile(
        WorldState world, GameDatabase database, CreatureState worker)
    {
        int best = -1;
        long bestDistance = long.MaxValue;

        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (room.OwnerPlayerId != worker.OwnerPlayerId)
            {
                continue;
            }

            if (room.Definition.TypeId != RoomTypeId.Graveyard || !GraveyardRules.HasPlace(world, room))
            {
                continue;
            }

            foreach (int tileIndex in room.TileIndices)
            {
                long dx = (tileIndex % world.Width) - worker.Tile.X;
                long dy = (tileIndex / world.Width) - worker.Tile.Y;
                long distance = (dx * dx) + (dy * dy);

                // Ties go to the lower tile index (row-major), the order RoomInstance keeps its
                // tiles in and every other room walk here uses.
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

    /// <summary>Puts <paramref name="body"/> into <paramref name="worker"/>'s arms. The dying and
    /// corpse windows pause while it is carried (Q164; CreatureHealthSystem).</summary>
    public static void PickUp(CreatureState worker, CreatureState body)
    {
        worker.CarriedCreatureId = body.Id;
        body.CarriedByCreatureId = worker.Id;

        // Corpses reuse a creature record; keep their leftover route cleanup (ADR-0206).
        // Native live take-hold sets the drag flag only, retaining the steering body (0x0048B4A0).
        if (CreatureDeathRules.IsCorpse(body))
        {
            body.StopMoving();
        }
    }

    /// <summary>Takes <paramref name="body"/> out of <paramref name="worker"/>'s arms.</summary>
    public static void PutDown(CreatureState worker, CreatureState body)
    {
        worker.CarriedCreatureId = -1;
        body.CarriedByCreatureId = -1;
    }

    /// <summary>Releases a dragged creature at its carrier's current position on cleanup.</summary>
    public static void DropWhatever(WorldState world, CreatureState worker)
    {
        if (worker.CarriedCreatureId < 0)
        {
            return;
        }

        CreatureState? body = world.CreatureById(worker.CarriedCreatureId);
        if (body is not null)
        {
            FollowCarrier(worker, body);
            PutDown(worker, body);
        }
        else
        {
            worker.CarriedCreatureId = -1;
        }
    }

    /// <summary>Moves a carried body to wherever its carrier is. Called after the mover has run, so
    /// a body is never a tick behind the arms holding it — which matters because <c>LairRules</c>
    /// and the graveyard both ask what tile it is standing on.</summary>
    public static void FollowCarrier(CreatureState worker, CreatureState body)
    {
        // 0x0048B663 sets the entity only. State 217 retains its steering position (ADR-0745),
        // which separation reads even while dragged; do not synchronize Body.Pos here.
        body.PosX = worker.PosX;
        body.PosY = worker.PosY;
        // Creature_UpdateCarriedThing (0x0048B5F0) turns what it holds half a turn from the carrier;
        // a creature's vtable +0x38 test passes as an object's does.
        body.Heading = (worker.Heading - ObjectCarryRules.CarriedHeadingTurn) & 0x7FF;
    }
}
