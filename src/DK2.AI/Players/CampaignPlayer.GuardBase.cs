// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    // R82, this player's tuning: a short walk is at most 24 open steps.
    private const int GuardHomeWalk = 24;
    private const int GuardBaseSide = 3;
    private const int GuardBedWaitTicks = 96;
    private const int GuardRoomBuildTicks = 16;

    private readonly record struct GuardBase(TilePos Post, TilePos Hatchery, TilePos Lair);
    private readonly record struct GuardBaseStage(CreatureTypeId Type, ObjectTypeId Bed, TilePos Landing,
        int BedsBefore, GameTick Lifted, GameTick? Dropped = null);

    private enum GuardBaseAction
    {
        NoSites,
        Waiting,
        Acted,
    }

    private GuardBase? _guardBase;
    private GuardBaseStage? _guardBaseStage;
    private (RoomTypeId Room, TilePos From, GameTick Tick)? _guardRoomOrdered;

    private bool GuardBaseBuilding(PlayerObservation observation)
    {
        // A room can still be spending after the excavation is abandoned.
        return _guardRoomOrdered is { Room: var room, From: var corner, Tick: var ordered }
            && observation.Stamp.Tick.Value - ordered.Value < GuardRoomBuildTicks
            && (!GuardSquareBuilt(observation, corner, room)
                || _guardBase is GuardBase plan && plan.Post == RoadPost
                && (!GuardSquareBuilt(observation, plan.Hatchery, RoomTypeId.Hatchery)
                    || !GuardSquareBuilt(observation, plan.Lair, RoomTypeId.Lair)));
    }

    private bool NeedsGuardBase(PlayerObservation observation, TilePos post)
    {
        if (_guardBase is GuardBase existing && existing.Post == post)
        {
            return true;
        }
        bool lair = false, hatchery = false;
        foreach (TilePos at in GuardWalk(observation, post, GuardHomeWalk))
        {
            PlayerTile tile = observation.Tiles[at];
            if (tile.Owner == observation.Stamp.Player)
            {
                lair |= tile.Room == RoomTypeId.Lair;
                hatchery |= tile.Room == RoomTypeId.Hatchery;
                if (lair && hatchery)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private GuardBaseAction PrepareGuardBase(PlayerObservation observation, List<PlayerAction> actions, TilePos post,
        PlayerVisibleThing guard, CreatureTypeId type, ObjectTypeId bed, bool canAct)
    {
        if (_guardExcavation is { Site.Post: var digging } && digging == post)
        {
            return GuardBaseAction.NoSites;
        }
        if (_guardBase is GuardBase pending && pending.Post == post && _guardRoomOrdered is { Room: var pendingRoom, Tick: var ordered }
            && observation.Stamp.Tick.Value - ordered.Value < GuardRoomBuildTicks
            && !GuardSquareBuilt(observation, pendingRoom == RoomTypeId.Hatchery ? pending.Hatchery : pending.Lair, pendingRoom))
        {
            return GuardBaseAction.Waiting;
        }
        if (_guardBase is not GuardBase plan || plan.Post != post
            || !CanUseGuardSquare(observation, plan.Hatchery, RoomTypeId.Hatchery)
            || !CanUseGuardSquare(observation, plan.Lair, RoomTypeId.Lair))
        {
            _guardBase = FindGuardBase(observation, post);
            if (_guardBase is not GuardBase found)
            {
                PlanGuardExcavation(observation, post);
                return GuardBaseAction.NoSites;
            }
            plan = found;
            _guardRoomOrdered = null;
        }
        if (!canAct)
        {
            return GuardBaseAction.Waiting;
        }
        bool hasHatchery = GuardSquareBuilt(observation, plan.Hatchery, RoomTypeId.Hatchery);
        bool hasLair = GuardSquareBuilt(observation, plan.Lair, RoomTypeId.Lair);
        if (!hasHatchery || !hasLair)
        {
            return BuyGuardBaseRoom(observation, actions, plan, hasHatchery, hasLair) ? GuardBaseAction.Acted : GuardBaseAction.Waiting;
        }

        HashSet<TilePos> lairTiles = GuardLairTiles(observation, plan.Lair);
        foreach (TilePos at in GuardSquare(plan.Lair))
        {
            if (!IsSafeDefenceLanding(observation, at, allowsRoom: true)
                || observation.Things.Any(thing => thing.Tile == at && thing.ObjectType is ObjectTypeId objectType
                    && _options.LairBeds.Values.Contains(objectType)))
            {
                continue;
            }
            actions.Add(new PlayerAction.PickUp(guard.Handle));
            _guardBaseStage = new GuardBaseStage(type, bed, at, GuardBedCount(observation, lairTiles, bed), observation.Stamp.Tick);
            Note($"lift {_options.NameOf(type)} to move its bed to the Lair near {post}");
            return GuardBaseAction.Acted;
        }
        return GuardBaseAction.Waiting;
    }

    private bool BuyGuardBaseRoom(PlayerObservation observation, List<PlayerAction> actions, GuardBase plan, bool hasHatchery, bool hasLair)
    {
        long? hatchery = hasHatchery ? 0L : Price(observation, RoomTypeId.Hatchery);
        long? lair = hasLair ? 0L : Price(observation, RoomTypeId.Lair);
        if (hatchery is not long foodPrice || lair is not long bedPrice || !Fits(actions, 1)
            || _pendingRooms.Count > 0 || (observation.Offers.Actions & PlayerActionKinds.BuildRoom) == 0
            || observation.Gold.Value - (foodPrice + bedPrice) * GuardBaseSide * GuardBaseSide < GoldNeed(observation))
        {
            return false;
        }
        RoomTypeId room = hasHatchery ? RoomTypeId.Lair : RoomTypeId.Hatchery;
        TilePos from = hasHatchery ? plan.Lair : plan.Hatchery;
        actions.Add(new PlayerAction.BuildRoom(room, from, GuardSquareEnd(from)));
        _guardRoomOrdered = (room, from, observation.Stamp.Tick);
        Note($"build a 3x3 {room} for the guard post at {plan.Post} for {(hasHatchery ? bedPrice : foodPrice) * GuardBaseSide * GuardBaseSide} gold");
        return true;
    }

    private bool? FinishGuardBaseStage(PlayerObservation observation, List<PlayerAction> actions, bool dangerAtHome)
    {
        if (_guardBaseStage is not GuardBaseStage stage || _guardBase is not GuardBase plan)
        {
            return null;
        }
        if (dangerAtHome || _roadReady || CastleTargetInFlight(observation) || RoadPost != plan.Post
            || !RoadPostOwned(observation, plan.Post) || !GuardSquareBuilt(observation, plan.Lair, RoomTypeId.Lair)
            || !GuardSquareBuilt(observation, plan.Hatchery, RoomTypeId.Hatchery))
        {
            _guardBaseStage = null;
            return null;
        }
        if (stage.Dropped is null)
        {
            if (observation.HandCount != 1 || (observation.Offers.Actions & PlayerActionKinds.DropAt) == 0
                || !IsSafeDefenceLanding(observation, stage.Landing, allowsRoom: true))
            {
                _guardBaseStage = null;
                return null;
            }
            actions.Add(new PlayerAction.DropAt(stage.Landing));
            _guardBaseStage = stage with { Dropped = observation.Stamp.Tick };
            _lastDrop = (stage.Landing, observation.HandCount);
            Note($"drop {_options.NameOf(stage.Type)} in the new Lair at {stage.Landing}");
            return true;
        }
        if (observation.Stamp.Tick.Value - stage.Lifted.Value >= GuardBedWaitTicks)
        {
            _guardBaseStage = null;
            _roadGuardSent = observation.Stamp.Tick;
            return null;
        }
        // Stage one guard at a time. Its type needs one more visible bed in this Lair than before the drop.
        if (observation.HandCount == 0)
        {
            HashSet<TilePos> lairTiles = GuardLairTiles(observation, plan.Lair);
            if (GuardBedCount(observation, lairTiles, stage.Bed) > stage.BedsBefore)
            {
                foreach (PlayerCreatureSummary creature in observation.Creatures)
                {
                    if (creature.Type != stage.Type || creature.Handle is not PlayerThingHandle handle
                        || creature.Tile is not TilePos at || !lairTiles.Contains(at) || !RoadFighter(creature)
                        || !IsSafeDefenceLanding(observation, at, allowsRoom: true)
                        || !observation.Things.Any(t => t.Handle == handle && (t.Actions & PlayerThingActions.PickUp) != 0))
                    {
                        continue;
                    }
                    actions.Add(new PlayerAction.PickUp(handle));
                    _guardBaseStage = null;
                    _roadGuardDrop = plan.Post;
                    Note($"lift {_options.NameOf(stage.Type)} to post at {plan.Post} after seeing its type's new bed");
                    return true;
                }
            }
            NoteMore($"wait for a new {_options.NameOf(stage.Type)} bed in the guard Lair at {plan.Lair}");
        }
        return null;
    }

    private bool GuardHasLocalBedUnderfoot(PlayerObservation observation, TilePos at, ObjectTypeId bed)
    {
        return _guardBase is GuardBase plan
            && observation.Tiles.Contains(at) && observation.Tiles[at].Room == RoomTypeId.Lair
            && GuardSquareBuilt(observation, plan.Hatchery, RoomTypeId.Hatchery)
            && GuardSquareBuilt(observation, plan.Lair, RoomTypeId.Lair)
            && observation.Things.Any(thing => thing.Tile == at && IsGuardBed(observation, thing, bed))
            && GuardLairTiles(observation, plan.Lair).Contains(at);
    }

    private GuardBase? FindGuardBase(PlayerObservation observation, TilePos post)
    {
        TilePos[] corners = [.. GuardWalk(observation, post, GuardHomeWalk)
            .Where(at => CanUseGuardSquare(observation, at, RoomTypeId.Hatchery)
                || CanUseGuardSquare(observation, at, RoomTypeId.Lair))];
        foreach (TilePos hatchery in corners)
        {
            if (!CanUseGuardSquare(observation, hatchery, RoomTypeId.Hatchery))
            {
                continue;
            }
            foreach (TilePos lair in corners)
            {
                if ((Math.Abs(hatchery.X - lair.X) >= GuardBaseSide || Math.Abs(hatchery.Y - lair.Y) >= GuardBaseSide)
                    && CanUseGuardSquare(observation, lair, RoomTypeId.Lair))
                {
                    return new GuardBase(post, hatchery, lair);
                }
            }
        }
        return null;
    }

    private bool CanUseGuardSquare(PlayerObservation observation, TilePos from, RoomTypeId room)
    {
        return GuardSquareBuilt(observation, from, room)
            || PlayerActionRoutines.SquareFree(observation, from, GuardBaseSide)
            && (!ClosedLayout || TryCreateWalledSite(observation, room, from, GuardBaseSide, GuardBaseSide,
                ReservedRoom(room, from), out _))
            && GuardSquare(from).All(at => !AtRoadPost(at) && (observation.Tiles[at].Flags & PlayerTileFlags.OwnTrap) == 0
                && IsSafeDefenceLanding(observation, at));
    }

    private static bool GuardSquareBuilt(PlayerObservation observation, TilePos from, RoomTypeId room)
    {
        return GuardSquare(from).All(at => observation.Tiles.Contains(at)
            && observation.Tiles[at] is var tile && tile.IsKnown && tile.Owner == observation.Stamp.Player && tile.Room == room);
    }

    private static int GuardBedCount(PlayerObservation observation, HashSet<TilePos> lair, ObjectTypeId bed)
    {
        return observation.Things.Count(thing => lair.Contains(thing.Tile) && IsGuardBed(observation, thing, bed));
    }

    private static bool IsGuardBed(PlayerObservation observation, PlayerVisibleThing thing, ObjectTypeId bed)
    {
        return thing.Kind == PlayerThingKind.Object && thing.ObjectType == bed && thing.Owner == observation.Stamp.Player;
    }

    private static HashSet<TilePos> GuardLairTiles(PlayerObservation observation, TilePos from)
    {
        return [.. GuardWalk(observation, from, int.MaxValue, RoomTypeId.Lair)];
    }

    private static TilePos GuardSquareEnd(TilePos from)
    {
        return new TilePos(from.X + GuardBaseSide - 1, from.Y + GuardBaseSide - 1);
    }

    private static IEnumerable<TilePos> GuardSquare(TilePos from)
    {
        for (int y = from.Y; y < from.Y + GuardBaseSide; y++)
        {
            for (int x = from.X; x < from.X + GuardBaseSide; x++)
            {
                yield return new TilePos(x, y);
            }
        }
    }

    private static IEnumerable<TilePos> GuardWalk(PlayerObservation observation, TilePos post, int steps, RoomTypeId? room = null)
    {
        return GuardPaths(observation, post, steps, room).Select(p => p.Tile);
    }

    private static IEnumerable<(TilePos Tile, int Distance)> GuardPaths(PlayerObservation observation, TilePos post, int steps,
        RoomTypeId? room = null, bool ownOnly = false, Func<TilePos, bool>? safe = null)
    {
        var closed = observation.Doors.Where(door => door.Locked || door.Owner != observation.Stamp.Player)
            .Select(door => door.Tile).ToHashSet();
        var visited = new HashSet<TilePos> { post };
        var queue = new Queue<(TilePos Tile, int Distance)>();
        queue.Enqueue((post, 0));
        while (queue.TryDequeue(out (TilePos Tile, int Distance) here))
        {
            yield return here;
            if (here.Distance >= steps)
            {
                continue;
            }
            TilePos[] neighbours =
            [
                new TilePos(here.Tile.X, here.Tile.Y - 1), new TilePos(here.Tile.X - 1, here.Tile.Y),
                new TilePos(here.Tile.X + 1, here.Tile.Y), new TilePos(here.Tile.X, here.Tile.Y + 1),
            ];
            foreach (TilePos next in neighbours)
            {
                if (observation.Tiles.Contains(next) && !closed.Contains(next) && visited.Add(next)
                    && observation.Tiles[next] is var tile && tile.IsKnown
                    && (!ownOnly || tile.Owner == observation.Stamp.Player)
                    && (room is null || tile.Room == room && tile.Owner == observation.Stamp.Player)
                    && (tile.Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Water | PlayerTileFlags.Lava)) == 0
                    && (safe is null || safe(next)))
                {
                    queue.Enqueue((next, here.Distance + 1));
                }
            }
        }
    }
}
