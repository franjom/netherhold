// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Pathfinding;
using DK2.Data.Model;
using DK2.Simulation.Steering;

namespace DK2.Simulation;

public static class WallAttackRules
{
    public const int RetargetingState = 182;
    public const int SelectingWallState = 183;
    public const int ArrivingAtWallState = 184;
    public const int AttackingWallState = 185;
    private const Navigation.MoveOptions ApproachOptions = (Navigation.MoveOptions)1;
    private const int WallSearchRadius = 3;

    /// <summary>Job 12's wrapper (0x00458690) reports success even when state 183 refuses.</summary>
    public static bool Arm(SimulationContext context, string system, CreatureState creature)
    {
        Systems.StateShadow.TryMove(context, system, creature, SelectingWallState);
        return true;
    }

    public static bool SelectWall(SimulationContext context, string system, CreatureState creature)
    {
        return HeroJobRules.TargetPlayer(context.World, context.Database, creature) is PlayerId target
            && Select(context, system, creature, target, maskOrigin: true);
    }

    public static bool Retarget(SimulationContext context, string system, CreatureState creature)
    {
        return Select(context, system, creature, creature.GoodJobPlayerId, maskOrigin: false);
    }

    private static bool Select(SimulationContext context, string system, CreatureState creature, PlayerId target, bool maskOrigin)
    {
        RoomInstance? room = RoomLists.RandomNonBridgeRoom(RoomLists.Of(context.World, context.Database, target), context.Rng);
        if (room is null) { return false; }
        IReadOnlyList<int> tiles = SlabChain.Order(context.World, room);
        int index = tiles[context.Rng.NextInt(tiles.Count)];
        int x = index % context.World.Width, y = index / context.World.Width;
        if (maskOrigin) { x &= byte.MaxValue; y &= byte.MaxValue; }
        TilePos? wall = FindWall(context, new TilePos(x, y));
        // Native selection treats a valid wall in column zero as its failure sentinel (0x004586B0).
        if (wall is not TilePos at || at.X == 0) { return false; }
        creature.WallAttackTarget = at;
        context.Navigation.Refresh();
        TilePos[] neighbours = [new TilePos(at.X, at.Y + 1), new TilePos(at.X, at.Y - 1), new TilePos(at.X + 1, at.Y), new TilePos(at.X - 1, at.Y)];
        foreach (TilePos approach in neighbours)
        {
            if (!context.World.Contains(approach) || context.World.Tile(approach).OwnerPlayerId != target
                || (context.Navigation.NavByte(approach.X, approach.Y) & NavBytes.Solid) != 0) { continue; }
            return TunnelRules.RouteOrTunnel(context, system, creature,
                CreatureState.CentreOf(approach.X), CreatureState.CentreOf(approach.Y),
                Systems.StateShadow.TravelToPoint, ArrivingAtWallState, ApproachOptions, approach.X, approach.Y);
        }
        return false;
    }

    // Both native selectors test before stepping along alternating legs: 49 cells in a 7-by-7 square.
    private static TilePos? FindWall(SimulationContext context, TilePos origin)
    {
        int x = origin.X, y = origin.Y;
        if (IsAttackableWall(context, origin)) { return origin; }
        x++;
        for (int length = 1; length <= 2 * WallSearchRadius; length++)
        {
            int direction = (length & 1) == 1 ? 1 : -1;
            for (int step = 0; step < length; step++, y += direction)
            {
                var candidate = new TilePos(x, y);
                if (IsAttackableWall(context, candidate)) { return candidate; }
            }
            for (int step = 0; step < length + 1; step++, x -= direction)
            {
                var candidate = new TilePos(x, y);
                if (IsAttackableWall(context, candidate)) { return candidate; }
            }
        }
        return null;
    }

    public static bool Arrive(SimulationContext context, string system, CreatureState creature)
    {
        const byte partyLeaderFlag = 2;
        if ((creature.Flags & partyLeaderFlag) != 0)
        {
            foreach (CreatureState follower in context.World.OwnedCreatures(creature.OwnerPlayerId))
            {
                if (follower.PartyId != creature.PartyId || !HeroJobRules.IsFollower(follower)
                    || (follower.Dk2StateId != HeroJobRules.FollowingState && follower.UtilityNewState != HeroJobRules.FollowingState)) { continue; }
                follower.GoodJob = JobType.DestroyWalls;
                follower.GoodJobPlayerId = creature.GoodJobPlayerId;
                follower.GoodJobActionPointId = 0;
                Systems.StateShadow.Move(context, system, follower, StealGoldRules.RunTheJobState);
            }
        }
        Systems.StateShadow.TryMove(context, system, creature, AttackingWallState);
        return true;
    }

    public static bool AttackWall(SimulationContext context, string system, CreatureState creature)
    {
        if (CreatureCurrentAction.IsRunning(creature, context.Tick)) { return true; }
        TilePos at = creature.WallAttackTarget;
        if (!IsAttackableWall(context, at)) { return Systems.StateShadow.TryMove(context, system, creature, RetargetingState); }
        if (CasinoStep.TurnTo(context, creature, CreatureState.CentreOf(at.X), CreatureState.CentreOf(at.Y)) != 0) { return true; }
        return ClaimActionRules.BeginWallAttack(context, creature, at)
            || Systems.StateShadow.TryMove(context, system, creature, RetargetingState);
    }

    public static bool KeeperTurn(SimulationContext context, string system, CreatureState creature)
    {
        if (Systems.StateShadow.IsTravelling(creature))
        {
            if (creature.UtilityNewState != ArrivingAtWallState) { return false; }
            if (FollowPathRules.Progress(creature.Body) == Fixed16.One)
            {
                creature.StopMoving();
                Systems.StateShadow.Arrive(context, system, creature);
            }
            return true;
        }
        bool stays;
        switch (creature.Dk2StateId)
        {
            case SelectingWallState: stays = SelectWall(context, system, creature); break;
            case RetargetingState: stays = Retarget(context, system, creature); break;
            case ArrivingAtWallState: stays = Arrive(context, system, creature); break;
            case AttackingWallState: stays = AttackWall(context, system, creature); break;
            default: return false;
        }
        if (!stays) { Systems.StateShadow.ToIdle(context, system, creature); }
        return true;
    }

    public static bool IsAttackableWall(SimulationContext context, TilePos at)
    {
        if (!context.World.Contains(at)) { return false; }
        ref TileState tile = ref context.World.Tile(at);
        TerrainDef terrain = context.Database.TerrainById(tile.TerrainId);
        return tile.OwnerPlayerId != PlayerIds.Neutral && terrain.IsSolid && terrain.GoldValue == 0;
    }
}


