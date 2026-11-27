// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int RoadGuardTiles = 3;
    private const int RoadTrapLimit = 2;
    private const int RoadRoomSide = 4;
    private const int RoadRoomRetryTicks = 60;
    private const int RoadRoomFundingTicks = AttackCooldownTicks;
    private bool _roadReady, _roadOpened;
    private readonly HashSet<TilePos> _roadGuardGround = [];
    private TilePos? _roadGuardDrop;
    private GameTick? _lastRoadRoom, _roadOwnedSince;

    private TilePos? RoadPost
    {
        get
        {
            return _followUpAttack && _strategy.RoadHoldParty > 0 && _strategy.TakeAt.Count > 0 ? _strategy.TakeAt[^1] : null;
        }
    }

    private TilePos? ClosedRoadCastle
    {
        get
        {
            if (_roadReady || _strategy.RoadHoldParty <= 0 || _strategy.TakeAt.Count == 0)
            {
                return null;
            }
            return _followUpAttack ? _strategy.AttackAt : _strategy.AttackThen.Count > 0 ? _strategy.AttackThen[0] : null;
        }
    }

    private bool RoadCastleClosed(TilePos tile)
    {
        // Keep a moat or a door on the castle side intact while deploying the road guard.
        return ClosedRoadCastle is TilePos castle
            && Chebyshev(tile, castle) <= AttackFieldTiles
            && PlayerActionRoutines.DistanceSquared(tile, castle) <= PlayerActionRoutines.DistanceSquared(tile, _strategy.TakeAt[^1]);
    }

    private bool ClearCastleMarks(PlayerObservation observation, List<PlayerAction> actions)
    {
        if (ClosedRoadCastle is not TilePos castle || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0)
        {
            return false;
        }
        int removed = 0;
        for (int y = castle.Y - AttackFieldTiles; y <= castle.Y + AttackFieldTiles && Fits(actions, 1); y++)
        {
            for (int x = castle.X - AttackFieldTiles; x <= castle.X + AttackFieldTiles && Fits(actions, 1); x++)
            {
                var at = new TilePos(x, y);
                if (observation.Tiles.Contains(at) && (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0
                    && RoadCastleClosed(at) && !actions.Contains(new PlayerAction.TagArea(at, at, Untag: true)))
                {
                    actions.Add(new PlayerAction.TagArea(at, at, Untag: true));
                    removed++;
                }
            }
        }
        if (removed > 0)
        {
            Note($"clear {removed} castle marks while posting the road guard");
        }
        return removed > 0;
    }

    private bool AtRoadPost(TilePos tile)
    {
        return _roadGuardGround.Contains(tile);
    }

    private bool RoadFighter(PlayerCreatureSummary creature)
    {
        return !creature.InHand && creature.FlowerKnown && creature.Petals >= 5
            && !_options.IsWorker(creature.Type) && _options.StyleOf(creature.Type) != FightStyle.NonFighter;
    }

    private bool RoadPostOwned(PlayerObservation observation, TilePos post)
    {
        return observation.Tiles.Contains(post) && PlayerActionRoutines.IsOwnFloor(observation.Tiles[post], observation.Stamp.Player);
    }

    private void CheckRoadHold(PlayerObservation observation)
    {
        if (RoadPost is not TilePos post)
        {
            _roadGuardGround.Clear();
            return;
        }
        bool ownsPost = RoadPostOwned(observation, post);
        _roadOwnedSince = ownsPost ? _roadOwnedSince ?? observation.Stamp.Tick : null;
        if (_attackDropping && _lastDrop is { Hand: int before } && observation.HandCount < before)
        {
            _roadOpened = true;
        }
        _roadGuardGround.Clear();
        bool staffedRoom = ownsPost && observation.Tiles[post].Room == RoomTypeId.GuardRoom;
        for (int y = post.Y - RoadGuardTiles; y <= post.Y + RoadGuardTiles; y++)
        {
            for (int x = post.X - RoadGuardTiles; x <= post.X + RoadGuardTiles; x++)
            {
                var at = new TilePos(x, y);
                if (RoadPostOwned(observation, at) && (staffedRoom ? observation.Tiles[at].Room == RoomTypeId.GuardRoom : Chebyshev(at, post) <= 1))
                {
                    _roadGuardGround.Add(at);
                }
            }
        }
        if (_roadOpened)
        {
            return;
        }
        bool heldLast = _roadReady;
        _roadReady = false;
        if (!ownsPost || WaitingForRoadRoom(observation, post))
        {
            return;
        }
        int[] levels = [.. observation.Creatures.Where(c => RoadFighter(c) && c.Tile is TilePos tile && AtRoadPost(tile)).Select(c => c.Level)];
        int traps = RoadTraps(observation);
        if (levels.Length < _strategy.RoadHoldParty || traps == 0 && RoadTrap(observation, RoadTrapReserve(observation)) is not null)
        {
            return;
        }
        _roadReady = true;
        if (!heldLast)
        {
            RoomTypeId room = observation.Tiles[post].Room;
            _thoughts.Add(new PlayerThought("hold", true, $"road held at {post}: {room}, {levels.Length} fit fighters (levels {string.Join(",", levels)}), {traps} road traps or blueprints"));
        }
    }

    private bool? PostRoadGuard(PlayerObservation observation, List<PlayerAction> actions, bool dangerAtHome)
    {
        if (observation.HandCount > 0 && _roadGuardDrop is TilePos drop)
        {
            _roadGuardDrop = null;
            if (!_failedDrops.Contains(drop) && RoadPostOwned(observation, drop)
                && (observation.Offers.Actions & PlayerActionKinds.DropAt) != 0)
            {
                actions.Add(new PlayerAction.DropAt(drop));
                _lastDrop = (drop, observation.HandCount);
                Note($"post a fighter at {drop} to hold the road");
                return true;
            }
        }
        if (observation.HandCount != 0 || dangerAtHome || _roadReady || RoadPost is not TilePos post
            || !RoadPostOwned(observation, post) || WaitingForRoadRoom(observation, post)
            || PlayerActionRoutines.ThreatNear(observation, post, 2)
            || (observation.Offers.Actions & PlayerActionKinds.PickUp) == 0)
        {
            return null;
        }
        _roadGuardDrop = null;
        if (observation.Creatures.Count(c => RoadFighter(c) && c.Tile is TilePos tile && AtRoadPost(tile)) >= _strategy.RoadHoldParty)
        {
            return null;
        }
        PlayerVisibleThing? fighter = null;
        foreach (PlayerVisibleThing thing in observation.Things)
        {
            if (thing.Kind == PlayerThingKind.Creature && thing.Owner == observation.Stamp.Player && !AtRoadPost(thing.Tile)
                && thing.CreatureType.HasValue && (thing.Actions & PlayerThingActions.PickUp) != 0
                && observation.Creatures.Any(c => c.Handle == thing.Handle && RoadFighter(c) && !c.Hungry && c.Mood is null or PlayerCreatureMood.Happy)
                && !PlayerActionRoutines.ThreatNear(observation, thing.Tile, _options.EngagedTiles)
                && (fighter is not PlayerVisibleThing next || Fearless(thing) && !Fearless(next)
                    || Fearless(thing) == Fearless(next) && thing.Level > next.Level))
            {
                fighter = thing;
            }
        }
        if (fighter is not PlayerVisibleThing guard)
        {
            return null;
        }
        actions.Add(new PlayerAction.PickUp(guard.Handle));
        _roadGuardDrop = post;
        Note($"lift a level {guard.Level} {_options.NameOf(guard.CreatureType)} for the road at {post}");
        return true;
    }

    private long RoadGoldReserve(PlayerObservation observation)
    {
        return _strategy.GoldBudget == 1 ? GoldNeed(observation) : 0;
    }

    private long RoadTrapReserve(PlayerObservation observation)
    {
        return Math.Max(_strategy.UseRoomMinGold, RoadGoldReserve(observation));
    }

    private static bool RoadRoomAvailable(PlayerObservation observation, TilePos post)
    {
        return observation.Tiles[post].Room == default && (observation.Tiles[post].Flags & PlayerTileFlags.OwnTrap) == 0
            && Price(observation, RoomTypeId.GuardRoom).HasValue;
    }

    private bool WaitingForRoadRoom(PlayerObservation observation, TilePos post)
    {
        return RoadRoomAvailable(observation, post) && (Price(observation, RoomTypeId.GuardRoom) is long price
            && observation.Gold.Value - price >= RoadGoldReserve(observation)
            || _roadOwnedSince is GameTick since && observation.Stamp.Tick.Value - since.Value < RoadRoomFundingTicks);
    }

    private bool BuildRoadRoom(PlayerObservation observation, List<PlayerAction> actions)
    {
        if (_roadReady || RoadPost is not TilePos post || !RoadPostOwned(observation, post) || !RoadRoomAvailable(observation, post)
            || !Fits(actions, 1) || (observation.Offers.Actions & PlayerActionKinds.BuildRoom) == 0
            || _lastRoadRoom is GameTick last && observation.Stamp.Tick.Value - last.Value < RoadRoomRetryTicks)
        {
            return false;
        }
        long price = Price(observation, RoomTypeId.GuardRoom)!.Value;
        for (int side = RoadRoomSide; side >= 1; side--)
        {
            if (observation.Gold.Value - price * side * side < RoadGoldReserve(observation))
            {
                continue;
            }
            for (int y = post.Y; y > post.Y - side; y--)
            {
                for (int x = post.X; x > post.X - side; x--)
                {
                    var from = new TilePos(x, y);
                    var to = new TilePos(x + side - 1, y + side - 1);
                    if (!observation.Tiles.Contains(from) || !observation.Tiles.Contains(to)
                        || !PlayerActionRoutines.SquareFree(observation, from, side))
                    {
                        continue;
                    }
                    actions.Add(new PlayerAction.BuildRoom(RoomTypeId.GuardRoom, from, to));
                    _lastRoadRoom = observation.Stamp.Tick;
                    Note($"build a {side}x{side} Guard Room for the road at {post}");
                    return true;
                }
            }
        }
        return false;
    }

    private IEnumerable<TilePos> RoadTrapTiles()
    {
        if (RoadPost is not TilePos post || _strategy.AttackAt is not TilePos castle)
        {
            yield break;
        }
        int dx = castle.X - post.X, dy = castle.Y - post.Y;
        int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
        for (int step = Math.Min(4, distance - 1); step > 0; step--)
        {
            int x = post.X + Math.Sign(dx) * ((Math.Abs(dx) * step + distance - 1) / distance);
            int y = post.Y + Math.Sign(dy) * ((Math.Abs(dy) * step + distance - 1) / distance);
            var at = new TilePos(x, y);
            yield return at;
            bool horizontal = Math.Abs(dx) >= Math.Abs(dy);
            yield return new TilePos(at.X + (horizontal ? 0 : 1), at.Y + (horizontal ? 1 : 0));
            yield return new TilePos(at.X - (horizontal ? 0 : 1), at.Y - (horizontal ? 1 : 0));
        }
    }

    private int RoadTraps(PlayerObservation observation)
    {
        return RoadTrapTiles().Count(at => observation.Tiles.Contains(at)
            && observation.Tiles[at].Owner == observation.Stamp.Player && (observation.Tiles[at].Flags & PlayerTileFlags.OwnTrap) != 0);
    }

    private PlayerAction.PlaceTrap? RoadTrap(PlayerObservation observation, long keep)
    {
        if (_strategy.MaxTraps <= 0 || RoadPost is not TilePos post || !RoadPostOwned(observation, post)
            || (observation.Offers.Actions & PlayerActionKinds.PlaceTrap) == 0
            || PlayerTrapRoutines.OwnTraps(observation.Tiles) >= _strategy.MaxTraps || RoadTraps(observation) >= RoadTrapLimit)
        {
            return null;
        }
        foreach (TilePos site in RoadTrapTiles())
        {
            if (!observation.Tiles.Contains(site) || RoadCastleClosed(site) || _refusedTrapTiles.Contains(site)
                || !PlayerActionRoutines.IsOwnFloor(observation.Tiles[site], observation.Stamp.Player)
                || observation.Tiles[site].Room != default || (observation.Tiles[site].Flags & PlayerTileFlags.OwnTrap) != 0
                || PlayerActionRoutines.ThreatNear(observation, site, 1))
            {
                continue;
            }
            if (PlayerTrapRoutines.Choose(observation, site, keep) is PlayerWorkshopOffer trap)
            {
                return new PlayerAction.PlaceTrap(trap.Id, site);
            }
        }
        return null;
    }
}
