// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>An idle worker's rest and wander (imp-idle-and-wandering.md, ADR-0224): state 10 finding
/// nothing hands over to 12 with a deadline; 12 plays an idle action or sets out on a trip in 87;
/// the trip resumes 1, which sends a worker back to 10 to look again.</summary>
public sealed partial class ImpTaskSystem
{
    /// <summary>State 10's "nothing found" arm: 12's deadline is now + 240 + rand(240), 60–120 s.</summary>
    public const int RestBaseTicks = 240;
    public const int RestRandomTicks = 240;

    /// <summary>Idle actions 43 and 44 play art slots 20 and 31 once (<c>0x004950C0</c>'s records;
    /// begun counted by <c>0x00464240</c> through <c>0x004969D0</c>). Their length is the clip's
    /// (animation-clock.md, idle actions): the Imp's 24 or 25 turns, or 19 when the install's coin
    /// flip swaps in IMP-Idle4.</summary>
    private const byte IdleAction43Art = 20, IdleAction44Art = 31;

    /// <summary>The legacy idle estimate; ordinary idle actions now use their stored clip.</summary>
    public const int IdleActionGuessTicks = 8;

    /// <summary>A worker in state 12 playing its counted idle clip (installed, loop bit clear); a
    /// looping work clip carried into 12 is not one, and the step clears it.</summary>
    private static bool PlaysIdleAction(CreatureState creature)
    {
        return creature.Dk2StateId == ImpStates.Resting && creature.ActionArtSlot != 0
        && (creature.ActionAnimationFlags & ActionAnimationFlags.Loop) == 0;
    }

    /// <summary><c>0x00480A00</c>'s room branch: the room types a wander may go to.</summary>
    private static readonly RoomTypeId[] WanderRooms =
    [
        RoomTypeId.Treasury, RoomTypeId.Lair, RoomTypeId.Hatchery, RoomTypeId.Library, RoomTypeId.TrainingRoom,
        RoomTypeId.GuardRoom, RoomTypeId.Workshop, RoomTypeId.Prison, RoomTypeId.TortureChamber, RoomTypeId.Temple, RoomTypeId.Graveyard,
        RoomTypeId.Casino, RoomTypeId.CombatPit, RoomTypeId.Crypt,
    ];

    /// <summary>The wander's states, ahead of the activity switch. True when this tick was theirs.</summary>
    private bool UpdateWander(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        if (StateShadow.IsTravelling(creature))
        {
            if (creature.UtilityNewState != CreatureStateMachine.Idle || creature.TargetTileIndex >= 0)
            {
                return false;
            }

            if (Steering.FollowPathRules.Progress(creature.Body) != Steering.Fixed16.One)
            {
                return true;
            }
            // Native state 6 stops the body at the committed entity position with zero velocity.
            creature.StopMoving();
            StateShadow.Arrive(context, SystemName, creature);
            return true;
        }

        // State 1 requests 10 (0x004773D0); selection runs on its own next update.
        // Neither idle handover waits on the previous work countdown.
        switch (creature.Dk2StateId)
        {
            case ImpStates.AfterDrop:
                // 71's handler sets 11 earlier in this update; 11's own handler is the next turn's (Q759).
                if (context.Tick.Value <= creature.StateEnteredTick)
                {
                    return true;
                }

                creature.WorkerIdle = false;
                if (StateShadow.TryMove(context, SystemName, creature, ImpStates.TaskSelection))
                {
                    // State 11 (0x00463DB0): the kind just done is zeroed, the aimed kind kept.
                    creature.LastTaskKind = ImpTaskKind.None;
                    creature.JustDropped = true;
                }
                return true;
            case ImpStates.Resting:
                Rest(context, creature, definition);
                return true;
            case ImpStates.Wandering:
                if (!Wander(context, creature, definition))
                {
                    StateShadow.ToIdle(context, SystemName, creature);
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>State 10 found nothing: 12, with its deadline, unless the creature is the special
    /// owner's (<c>[0x006F2548]</c>, the neutral player), for whom none is written.</summary>
    private static void ToRest(SimulationContext context, CreatureState creature)
    {
        if (creature.OwnerPlayerId != PlayerIds.Neutral)
        {
            creature.StateDeadlineTick = context.Tick.Value + RestBaseTicks + context.Rng.NextInt(RestRandomTicks);
        }

        StateShadow.Move(context, SystemName, creature, ImpStates.Resting);
    }

    /// <summary>State 12 (<c>0x00464240</c>): wait out a playing action; at the deadline, 10; after a
    /// trip, roll: under 25 wander, 25–74 action 43, 75–99 action 44, each only when its art is
    /// available (<c>0x004966C0</c>); otherwise wander. An action plays its clip through once.</summary>
    private static void Rest(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        creature.WorkerIdle = true;
        long now = context.Tick.Value;
        if (now < creature.ActionUntilTick)
        {
            return;
        }

        if (PlaysIdleAction(creature))
        {
            if (!ActionAnimationClock.CountedActionEnded(creature))
            {
                return;
            }

            ActionAnimationClock.Clear(creature);
        }
        if (creature.StateDeadlineTick <= now)
        {
            if (StateShadow.TryMove(context, SystemName, creature, ImpStates.TaskSelection))
            {
                creature.WorkerIdle = false;
            }

            return;
        }
        if (creature.StateWord != 0)
        {
            int roll = context.Rng.NextInt(100);
            byte art = roll < 75 ? IdleAction43Art : IdleAction44Art;
            // 0x004966C0: the resolved record's present bit; the action names the unresolved slot.
            if (roll >= 25 && AnimationTimingRules.ResolvesPresent(definition, art))
            {
                creature.StoreStateWord(0);
                ActionAnimationClock.BeginCounted(creature, definition,
                    (byte)AnimationTimingRules.ResolveArtSlot(definition, art), ActionAnimationClock.SinglePlay, context.Rng);
                context.Emit(SystemName, "idle_action",
                    $"imp={creature.Id} action={(roll < 75 ? 43 : 44)} at=({creature.Tile.X},{creature.Tile.Y})");
                return;
            }
        }
        if (CreatureStateMachine.TrySetState(context.Hooks, creature, ImpStates.Wandering))
        {
            creature.StoreStateWord((int)(now + 32));
        }
    }

    /// <summary>State 87 (<c>0x004808E0</c>): a destination at ring radius 4–7, then each smaller one
    /// down to 1, else the creature's own position; a random sub-tile point in that tile; a walk with
    /// options <c>0x80</c> resuming 1 (238 for a Horny creature). One handler for every creature: a
    /// non-worker reaches it from state 3 (<see cref="CreatureJobSystem"/>, ADR-0228).</summary>
    internal static bool Wander(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        if (context.Tick.Value < creature.ActionUntilTick || creature.IdleAction != IdleActionId.None)
        {
            return true;
        }

        int x = creature.PosX, y = creature.PosY;
        int r = context.Rng.NextInt(4) + 4;
        (int X, int Y)? at = null;
        for (; r > 0; r--)
        {
            at = Destination(context, creature, r);
            if (at is not null)
            {
                break;
            }
        }
        if (at is { } d)
        {
            x = CreatureState.CentreOf(d.X);
            y = CreatureState.CentreOf(d.Y);
        }
        (int ox, int oy) = HeroJobRules.RandomSubTile(context);
        x = (x & ~0xFFF) | ox;
        y = (y & ~0xFFF) | oy;
        if (!context.Navigation.TryRouteToStance(creature, x, y, Navigation.MoveOptions.Loose))
        {
            return false;
        }

        int resume = ((definition.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny) ? 238 : CreatureStateMachine.Idle;
        CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, resume);
        return true;
    }

    /// <summary><c>0x00480A00(out, r)</c>: one time in eight a point in one of the keeper's rooms of
    /// <see cref="WanderRooms"/>; otherwise the square ring at radius <paramref name="r"/>, from a
    /// random start to its end without wrapping, the first tile in bounds, not solid, not a heart,
    /// the keeper's own and with no obstacle object (<c>0x00453600</c>).</summary>
    internal static (int X, int Y)? Destination(SimulationContext context, CreatureState creature, int r)
    {
        WorldState world = context.World;
        int cx = creature.PosX >> 12, cy = creature.PosY >> 12;
        if (context.Rng.NextInt(8) == 0 && RoomDestination(context, creature) is { } room)
        {
            return room;
        }

        int n = r * 8, side = n >> 2;
        int start = context.Rng.NextInt(n);
        int x = 0, y = 0;
        for (int k = start; k < n; k++)
        {
            int o = k % side;
            switch (k / side)
            {
                case 0: x = cx + o - r; y = cy - r; break;
                case 1: x = cx + r; y = cy + o - r; break;
                case 2: x = cx + o - r; y = cy + r; break;
                default: x = cx - r; y = cy + o - r; break;
            }
            if (Wanderable(context, creature, x, y, heartTest: true))
            {
                return (x, y);
            }
        }

        // DK2's fallback runs only when the last tile tried was (0, 0), and re-derives one ring tile
        // from the start index with its own arithmetic; the heart is not tested.
        if (x != 0 || y != 0)
        {
            return null;
        }

        int fx = 0, fy = 0;
        for (int k = 0; k < start; k++)
        {
            int o = k % side;
            switch (k / side)
            {
                case 0: fx = cx + o - r; fy = cy - r; break;
                case 1: fx = cx + r; fy = cy + o - r; break;
                case 2: fx = cx - r; fy = cy + o + r; break;
                default: fx = cx - r; fy = cy + o - r; break;
            }
        }
        return Wanderable(context, creature, fx, fy, heartTest: false) ? (fx, fy) : null;
    }

    /// <summary>The room branch: of the keeper's rooms in list order, the last eligible one, then any
    /// room after it, until one gives a point: <c>0x004E8430</c> draws among the room's tiles that are
    /// neither floor nor wall slots, and a tile with an obstacle (<c>Tile_FirstObstacle</c>) sends the
    /// search on to the next room (<c>0x00480AD9</c>, ADR-0676).</summary>
    public static (int X, int Y)? RoomDestination(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        IReadOnlyList<RoomInstance> all = RoomLists.Of(world, context.Database, new PlayerId(creature.OwnerPlayerId));
        var rooms = new List<RoomInstance>(all.Count);
        int remaining = 0;
        for (int i = 0; i < all.Count; i++)
        {
            RoomInstance room = all[i];
            if (room.OwnerPlayerId != creature.OwnerPlayerId)
            {
                continue;
            }

            rooms.Add(room);
            if (IsWanderRoom(room.Definition))
            {
                remaining++;
            }
        }
        if (remaining == 0)
        {
            return null;
        }

        foreach (RoomInstance room in rooms)
        {
            if (remaining != 0)
            {
                if (!IsWanderRoom(room.Definition))
                {
                    continue;
                }

                if (--remaining != 0)
                {
                    continue;
                }
            }
            if (RoomWalkRules.RoomPoint(world, context.Database, room, context.Rng) is not int pick
                || HasObstacle(world, context.Database, pick))
            {
                continue;
            }

            return (pick % world.Width, pick / world.Width);
        }
        return null;
    }

    private static bool IsWanderRoom(RoomDef room)
    {
        return room.TypeId is RoomTypeId t && Array.IndexOf(WanderRooms, t) >= 0;
    }

    private static bool Wanderable(SimulationContext context, CreatureState creature, int x, int y, bool heartTest)
    {
        WorldState world = context.World;
        if (!world.Contains(new TilePos(x, y)))
        {
            return false;
        }

        ref TileState tile = ref world.Tile(x, y);
        if (context.Database.TerrainById(tile.TerrainId).IsSolid)
        {
            return false;
        }

        if (heartTest && context.Database.RoomByTerrain(tile.TerrainId)?.TypeId == RoomTypeId.DungeonHeart)
        {
            return false;
        }

        // One marked as leaving takes anybody's ground (0x00480CDD, 0x00480E31).
        if (tile.OwnerPlayerId != creature.OwnerPlayerId && !creature.LeavingDungeon)
        {
            return false;
        }

        return !HasObstacle(context, (y * world.Width) + x);
    }

    /// <summary><c>0x00453600</c>: an object on the tile whose definition is an obstacle.</summary>
    private static bool HasObstacle(SimulationContext context, int tileIndex)
    {
        return HasObstacle(context.World, context.Database, tileIndex);
    }

    private static bool HasObstacle(WorldState world, GameDatabase database, int tileIndex)
    {
        foreach (ObjectState o in world.Objects)
        {
            if (o.TileIndex == tileIndex
                && database.Objects.TryGetValue(o.ObjectTypeId, out ObjectDef? def)
                && ((def.Flags & ObjectFlags.Obstacle) == ObjectFlags.Obstacle))
            {
                return true;
            }
        }

        return false;
    }
}
