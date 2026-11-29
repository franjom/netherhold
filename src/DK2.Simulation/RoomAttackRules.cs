// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>A hero knocking down the rooms it walks across: the creature update's arm
/// <c>0x00488F61</c>–<c>0x0048902E</c>, the walk <c>0x004585C0</c> and state 267's handler
/// <c>0x00458620</c>, which runs action 11 (<see cref="TileWorkKind.AttackRoom"/>) on the tile
/// underfoot until it is no room (room-health.md §5, ADR-0342).</summary>
/// <remarks>Also runs job 11's states 179–181; shared route limits remain in room-health.md §7 (Q523).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-health.md")]
public static class RoomAttackRules
{
    /// <summary>State 267, "destroying rooms" (<c>0x00458620</c>).</summary>
    public const int DestroyingRoomsState = 267;

    /// <summary>
    /// The creature update's arm: a creature that has just entered a new tile, of the Good player,
    /// with <see cref="CreatureState.DestroysRooms"/>, allowed to look for a fight
    /// (<c>0x0045A6D0(0)</c>) and not a pit fighter, standing on a room of a player who is neither
    /// Good nor Neutral whose definition is <c>Buildable</c> and <c>PlaceableOnLand</c>, walks to
    /// the tile's centre and resumes in 267. Returns whether it set off.
    /// </summary>
    public static bool TryBegin(SimulationContext context, string system, CreatureState creature)
    {
        if (creature.OwnerPlayerId != PlayerIds.Good || !creature.DestroysRooms || creature.CombatPitFighter)
        {
            return false;
        }

        TilePos at = creature.Tile;
        (int lastX, int lastY) = creature.TileEntryLastPos;
        if (at.X == lastX >> 12 && at.Y == lastY >> 12)
        {
            return false;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;
        ref TileState tile = ref world.Tile(at);
        if (tile.OwnerPlayerId is PlayerIds.Good or PlayerIds.Neutral)
        {
            return false;
        }

        if (database.RoomByTerrain(tile.TerrainId) is not { IsBuildable: true, PlaceableOnLand: true })
        {
            return false;
        }

        if (!Combat.CombatRules.MayLookForAFight(world, database, creature, force: false))
        {
            return false;
        }

        int x = CreatureState.CentreOf(at.X), y = CreatureState.CentreOf(at.Y);
        if (!TunnelRules.RouteOrTunnel(context, system, creature, x, y, Systems.StateShadow.TravelToPoint,
                DestroyingRoomsState, options: 0, at.X, at.Y))
        {
            return false;
        }

        context.Emit(system, "room_attack_begun", $"creature={creature.Id} at=({at.X},{at.Y})");
        return true;
    }

    private const Navigation.MoveOptions FeasibilityOptions = (Navigation.MoveOptions)3;
    private const Navigation.MoveOptions RoomApproachOptions = (Navigation.MoveOptions)1;
    private const Navigation.MoveOptions LairApproachOptions = (Navigation.MoveOptions)0x61;
    private const byte PartyLeaderFlag = 2;

    public const int SelectingRoomState = 179;
    public const int ArrivingAtRoomState = 180;
    public const int AttackingRoomState = 181;

    public static bool Arm(SimulationContext context, string system, CreatureState creature)
    {
        PlayerId? player = HeroJobRules.TargetPlayer(context.World, context.Database, creature);
        if (player is not PlayerId target || NearestBuildableRoom(context, target, creature) is not RoomInstance room
            || StealGoldRules.FirstStandable(context.World, context.Database,
                context.Database.CreatureById(creature.CreatureTypeId), room) is not int tile) { return false; }
        var scratch = new List<Steering.Fixed16Vector>();
        if (!Combat.CombatTargetRules.CanReach(context.Navigation, creature,
            context.Database.CreatureById(creature.CreatureTypeId), CreatureState.CentreOf(tile % context.World.Width),
            CreatureState.CentreOf(tile / context.World.Width), int.MaxValue, scratch, FeasibilityOptions)
            && !TunnelRules.CouldTunnel(context, creature)) { return false; }
        return Systems.StateShadow.TryMove(context, system, creature, SelectingRoomState);
    }

    public static RoomInstance? NearestBuildableRoom(SimulationContext context, PlayerId player, CreatureState creature)
    {
        RoomInstance? best = null;
        uint bestDistance = uint.MaxValue;
        foreach (RoomInstance room in RoomLists.Of(context.World, context.Database, player))
        {
            if (!room.Definition.IsBuildable)
            {
                continue;
            }
            long dx = (long)CreatureState.CentreOf(room.CentreFieldX) - creature.PosX;
            long dy = (long)CreatureState.CentreOf(room.CentreFieldY) - creature.PosY;
            uint distance = NativeSquaredDistance(dx, dy);
            if (distance >= bestDistance)
            {
                continue;
            }
            bestDistance = distance;
            best = room;
        }
        return best;
    }

    // Native room ranking truncates each square separately and wraps the unsigned sum on large maps.
    private static uint NativeSquaredDistance(long dx, long dy)
    {
        return unchecked((uint)(dx * dx / Fp32.One) + (uint)(dy * dy / Fp32.One));
    }

    public static bool SelectRoom(SimulationContext context, string system, CreatureState creature)
    {
        PlayerId? player = HeroJobRules.TargetPlayer(context.World, context.Database, creature);
        if (player is not PlayerId target || NearestBuildableRoom(context, target, creature) is not RoomInstance room)
        {
            return false;
        }
        Navigation.MoveOptions options = room.Definition.TypeId == RoomTypeId.Lair ? LairApproachOptions : RoomApproachOptions;
        return StealGoldRules.ToRoom(context, system, creature, room, ArrivingAtRoomState, options);
    }

    public static bool Arrive(SimulationContext context, string system, CreatureState creature)
    {
        if (CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            return true;
        }
        ClaimActionRules.BeginRoomAttack(context, creature, counted: false);
        if (!Systems.StateShadow.TryMove(context, system, creature, AttackingRoomState))
        {
            return false;
        }
        if ((creature.Flags & PartyLeaderFlag) == 0)
        {
            return true;
        }
        foreach (CreatureState follower in context.World.OwnedCreatures(creature.OwnerPlayerId))
        {
            if (follower.OwnerPlayerId != creature.OwnerPlayerId || follower.PartyId != creature.PartyId || !HeroJobRules.IsFollower(follower))
            {
                continue;
            }
            if (follower.Dk2StateId != HeroJobRules.FollowingState
                && follower.UtilityNewState != HeroJobRules.FollowingState) { continue; }
            follower.GoodJob = JobType.DestroyEnemyRooms;
            follower.GoodJobPlayerId = creature.GoodJobPlayerId;
            follower.GoodJobActionPointId = 0;
            Systems.StateShadow.Move(context, system, follower, StealGoldRules.RunTheJobState);
        }
        return true;
    }

    public static bool AttackRoom(SimulationContext context, string system, CreatureState creature)
    {
        if (CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            return true;
        }
        if (context.Database.RoomByTerrain(context.World.Tile(creature.Tile).TerrainId) is not null)
        {
            ClaimActionRules.BeginRoomAttack(context, creature, counted: false);
            return false; // 004585B2 releases the state while its independent action continues.
        }
        PlayerId? player = HeroJobRules.TargetPlayer(context.World, context.Database, creature);
        if (player is not PlayerId target || NearestBuildableRoom(context, target, creature) is not RoomInstance room)
        {
            return false;
        }
        IReadOnlyList<int> tiles = SlabChain.Order(context.World, room);
        int tile = tiles[context.Rng.NextInt(tiles.Count)];
        if (!context.Navigation.TryRouteTo(creature, CreatureState.CentreOf(tile % context.World.Width),
            CreatureState.CentreOf(tile / context.World.Width), Navigation.MoveOptions.Plain)) { return false; }
        CreatureStateMachine.BeginTravel(context.Hooks, creature, Systems.StateShadow.TravelToPoint, ArrivingAtRoomState);
        return true;
    }

    public static bool KeeperTurn(SimulationContext context, string system, CreatureState creature)
    {
        if (Systems.StateShadow.IsTravelling(creature))
        {
            if (creature.UtilityNewState is not (SelectingRoomState or ArrivingAtRoomState or AttackingRoomState))
            {
                return false;
            }
            if (!creature.HasRoute)
            {
                creature.StopMoving();
                Systems.StateShadow.Arrive(context, system, creature);
            }
            return true;
        }
        bool stays;
        switch (creature.Dk2StateId)
        {
            case SelectingRoomState: stays = SelectRoom(context, system, creature); break;
            case ArrivingAtRoomState: stays = Arrive(context, system, creature); break;
            case AttackingRoomState: stays = AttackRoom(context, system, creature); break;
            default: return false;
        }
        if (!stays)
        {
            Systems.StateShadow.ToIdle(context, system, creature);
        }
        return true;
    }

    public static bool DestroyRoomTile(SimulationContext context, CreatureState creature)
    {
        if (CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            return true;
        }
        if (context.Database.RoomByTerrain(context.World.Tile(creature.Tile).TerrainId) is null)
        {
            return false;
        }
        ClaimActionRules.BeginRoomAttack(context, creature, counted: true);
        return true;
    }
}
