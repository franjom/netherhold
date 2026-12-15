// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int TakeRouteRefreshTicks = 16;
    private const int TakeRouteScoutRetryTicks = 120;
    private const int UnsafeClaimRetryTicks = 2 * TakeRouteScoutRetryTicks;
    private const int TakeRouteBridgeRetryTicks = 400;
    private const int TakeRouteDetourTiles = 12;
    private const int TakeRouteDigAheadTiles = 8;
    private static readonly (int X, int Y)[] RouteDirections = [(0, -1), (-1, 0), (1, 0), (0, 1)];

    private sealed record TakeRoute(TilePos Goal, TilePos Landing, IReadOnlyList<TilePos> Steps, bool SurveyOnly = false);
    private sealed record RouteImpOrder(TilePos Tile, IReadOnlyList<TilePos>? ClaimPath, (GameTick Sent, int Fog)? Survey,
        TilePos? ClaimStep = null);

    private TilePos? _routedTake, _takeRouteFrom, _seenTakeRouteGoal;
    private TakeRoute? _takeRoute;
    private GameTick? _takeRouteAt;
    private RouteImpOrder? _routeImpDrop;
    private GameTick? _lastRouteImpWithdrawal;
    private readonly Dictionary<TilePos, (GameTick Sent, int Fog)> _routeScouted = [];
    private readonly Dictionary<TilePos, (int Failures, GameTick Last)> _unsafeClaimSteps = [];
    private readonly HashSet<TilePos> _routeGroundGained = [];
    private bool _pendingRouteGain;

    private bool GainedTerrainOnTakeRoute(PlayerObservation observation)
    {
        return _takeRoute is { SurveyOnly: false } route && observation.Tiles.Contains(route.Steps[0])
            && PlayerActionRoutines.IsOwnFloor(observation.Tiles[route.Steps[0]], observation.Stamp.Player)
            && _routeGroundGained.Add(route.Steps[0]);
    }
    private readonly Dictionary<TilePos, GameTick> _routeBridgeOrders = [];

    /// <summary>Follow the named route after the earlier takes are reached. Each order needs a visible local next
    /// step. Unknown ground can guide exploration but only gets an Imp on visible owned ground.</summary>
    private void PlanTakeRoute(PlayerObservation observation)
    {
        if (_lastDrop is { Tile: TilePos landed, Hand: int held } && observation.HandCount < held
            && _routeImpDrop is RouteImpOrder order && order.Tile == landed)
        {
            if (order.Survey is { } survey)
            {
                _routeScouted[landed] = survey;
            }
            if (order.ClaimStep is TilePos claimed)
            {
                _unsafeClaimSteps.Remove(claimed);
            }
        }

        int index = _strategy.RouteTake - 1;
        if (index < 0 || index >= _strategy.TakeAt.Count)
        {
            _routedTake = null;
            _takeRoute = null;
            return;
        }

        PlayerTileGrid grid = observation.Tiles;
        PlayerId self = observation.Stamp.Player;
        TilePos goal = _strategy.TakeAt[index];
        if (grid.Contains(goal) && grid[goal].Room != default && _seenTakeRouteGoal != goal)
        {
            _seenTakeRouteGoal = goal;
            _thoughts.Add(new PlayerThought("route", false, $"saw {grid[goal].Room} at {goal}"));
        }
        if (!grid.Contains(goal) || grid[goal].Owner == self)
        {
            _routedTake = null;
            _takeRoute = null;
            return;
        }
        for (int i = 0; i < index; i++)
        {
            TilePos earlier = _strategy.TakeAt[i];
            if (!grid.Contains(earlier) || i == 0 && grid[earlier].Owner != self
                && !PlayerActionRoutines.BesideOwnFloor(grid, earlier, self))
            {
                _routedTake = null;
                _takeRoute = null;
                return;
            }
            if (i > 0 && grid[earlier].Owner != self)
            {
                index = i;
                goal = earlier;
                break;
            }
        }

        GameTick now = observation.Stamp.Tick;
        if (_routedTake == goal && _takeRouteAt is GameTick last && now.Value - last.Value < TakeRouteRefreshTicks
            && (_takeRoute is not TakeRoute existing || grid.Contains(existing.Steps[0])
                && (grid[existing.Steps[0]].Owner != self
                    // A route out of the Heart or the Portal starts through the room's own wall.
                    || (grid[existing.Steps[0]].Flags & PlayerTileFlags.Solid) != 0 && NativeRouteRoot(observation, existing.Landing))
                && (!existing.SurveyOnly || !grid[existing.Steps[0]].IsKnown)
                && grid.Contains(existing.Landing) && (CanLandOnRoute(observation, existing.Landing) || NativeRouteRoot(observation, existing.Landing))))
        {
            return;
        }
        _routedTake = goal;
        _takeRouteAt = now;
        TilePos? from = index > 0 ? _strategy.TakeAt[index - 1] : null;
        _takeRouteFrom = from;
        List<(TakeRoute Route, long Cost)> routes = [];
        // In the closed layout the way to the playbook's target may start out of the Heart or the Portal through its wall, as
        // the plan connector's does: a dungeon of rooms and their walls has no corridor floor on the outside to start from
        // (Level 5 seed 5, hash 606: "no way found toward (24,42)" at tick 1769, the water beyond the Heart's east wall open).
        _takeRoute = FindTakeRoute(observation, goal, from, routes, allowNativeRoomRoot: ClosedLayout) ?? FindTakeSurvey(observation, goal, from, routes);
        LogRoutePlan(observation, goal, from, routes);
    }

    /// <summary>Search backward from a named goal through the player's map. A known obstacle can be detoured;
    /// costs favour known open ground over work and fog. The bot orders only the next step from owned ground.</summary>
    /// <param name="ownGoal">The closed dungeon's own gold field across the water (<see cref="OwnGoal"/>): no search onward
    /// from own room floor. Every other goal keeps the plain search (2026-12-12, seeds 1-6: applied to every goal, Level 6b
    /// won 1 against 4 without it; applied to the explore goals too, Level 4 seed 3 lost its win).</param>
    private TakeRoute? FindTakeRoute(PlayerObservation observation, TilePos goal, TilePos? corridorStart,
        List<(TakeRoute Route, long Cost)> options, bool allowNativeRoomRoot = false, bool ownGoal = false)
    {
        PlayerTileGrid grid = observation.Tiles;
        PlayerId self = observation.Stamp.Player;
        var doors = observation.Doors.Where(d => d.Owner != self || d.Locked).ToDictionary(d => d.Tile);
        var costs = new Dictionary<TilePos, int> { [goal] = 0 };
        var next = new Dictionary<TilePos, TilePos>();
        var search = new PriorityQueue<TilePos, (int Cost, int Tile)>();
        if (TerrainCost(goal) == int.MaxValue)
        {
            return null;
        }
        TakeRoute? first = null;
        search.Enqueue(goal, (0, goal.Y * grid.Width + goal.X));
        while (search.TryDequeue(out TilePos at, out (int Cost, int Tile) priority))
        {
            if (costs[at] != priority.Cost)
            {
                continue;
            }
            // In the closed layout the way out may start through the dungeon's own reinforced wall, as the owner's Level 2
            // Portal corridor did at (15,38).
            if (next.TryGetValue(at, out TilePos step) && (grid[step].Owner != self || ClosedLayout && (grid[step].Flags & PlayerTileFlags.Solid) != 0) && (CanLandOnRoute(observation, at) || ClosedLayout && allowNativeRoomRoot && PlayerActionRoutines.IsOwnFloor(grid[at], self)
                    && grid[at].Room is RoomTypeId.DungeonHeart or RoomTypeId.Portal && RoomConnectionAllowed(observation, at))
                && (!_unsafeClaimSteps.TryGetValue(step, out (int Failures, GameTick Last) rejected) || rejected.Failures < 2
                    || observation.Stamp.Tick.Value - rejected.Last.Value >= UnsafeClaimRetryTicks)
                && !DigRaidPaused(step)
                && (doors.ContainsKey(step) || !PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1))
                // A fogged tile beside own floor can be tagged as a human does (the Level 2 Portal corridor, R87).
                && (grid[step].IsKnown || ClosedLayout && FogBesideOwnFloor(grid, step, self)
                    || RouteScoutLanding(observation, step, goal) is not null))
            {
                var steps = new List<TilePos> { step };
                while (next.TryGetValue(step, out step))
                {
                    steps.Add(step);
                }
                var found = new TakeRoute(goal, at, steps);
                if (!options.Any(pair => pair.Route.Steps[0] == found.Steps[0]))
                {
                    options.Add((found, priority.Cost));
                }
                first ??= found;
                if (options.Count >= 2)
                {
                    return first;
                }
            }

            // Do not search onward from the player's own room floor (bridges, walls and the goal excepted): a room tile is no
            // landing and a floor tile whose next step is room floor is none either, so a cheaper path through a room only
            // hid the real exits (Level 5 seed 3, 2026-12-12: every floor tile led through the Portal toward the north gold,
            // and the west corridor onto the water was never tried). A landing reached only through a room and out over
            // unowned ground beyond it is given up.
            if (ownGoal && at != goal && grid[at].Owner == self && (grid[at].Flags & PlayerTileFlags.Solid) == 0
                && grid[at].Room is not (default(RoomTypeId) or RoomTypeId.WoodenBridge or RoomTypeId.StoneBridge))
            {
                continue;
            }
            int cost = priority.Cost + TerrainCost(at);
            foreach ((int dx, int dy) in RouteDirections)
            {
                var from = new TilePos(at.X + dx, at.Y + dy);
                if (!grid.Contains(from) || DigRaidPaused(from) || !InTakeCorridor(from, goal, corridorStart) || TerrainCost(from) == int.MaxValue
                    || costs.TryGetValue(from, out int old) && old <= cost)
                {
                    continue;
                }
                costs[from] = cost;
                next[from] = at;
                search.Enqueue(from, (cost, from.Y * grid.Width + from.X));
            }
        }
        return first;

        int TerrainCost(TilePos at)
        {
            if (RoadCastleClosed(at) || _covered.Contains(at) || ClosedLayout && !RoomPathAllowed(observation, at, connection: new DigPurpose(DigPurposeKind.TakeConnector, goal)))
            {
                return int.MaxValue;
            }
            if (doors.TryGetValue(at, out PlayerVisibleDoor door))
            {
                return door.Owner == self ? int.MaxValue : 8;
            }
            PlayerTile tile = grid[at];
            if (!tile.IsKnown)
            {
                return 8;
            }
            if (tile.Owner == self && tile.Room is RoomTypeId.WoodenBridge or RoomTypeId.StoneBridge)
            {
                return 1;
            }
            if ((tile.Flags & PlayerTileFlags.Solid) != 0)
            {
                return (tile.Flags & PlayerTileFlags.Diggable) != 0 && !_abandoned.Contains(at) ? TakeTerrainTravelCost(tile, self) : int.MaxValue;
            }
            if ((tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) != 0)
            {
                RoomTypeId room = (tile.Flags & PlayerTileFlags.Water) != 0 ? RoomTypeId.WoodenBridge : RoomTypeId.StoneBridge;
                return Price(observation, room) is null ? int.MaxValue : 10;
            }
            return TakeTerrainTravelCost(tile, self);
        }
    }

    /// <summary>Whether <paramref name="at"/> is own Heart or Portal floor a closed dungeon's take route may start from.</summary>
    private bool NativeRouteRoot(PlayerObservation observation, TilePos at)
    {
        PlayerTile tile = observation.Tiles[at];
        return ClosedLayout && PlayerActionRoutines.IsOwnFloor(tile, observation.Stamp.Player) && tile.Room is RoomTypeId.DungeonHeart or RoomTypeId.Portal;
    }

    private static int TakeTerrainTravelCost(PlayerTile tile, PlayerId self)
    {
        return (tile.Flags & PlayerTileFlags.Solid) != 0 ? 5 : tile.Owner == self ? 1 : 2;
    }

    private bool CanLandOnRoute(PlayerObservation observation, TilePos at)
    {
        PlayerTile tile = observation.Tiles[at];
        PlayerId self = observation.Stamp.Player;
        return !_noDrop.Contains(at) && (PlayerActionRoutines.IsOwnFloor(tile, self) && tile.Room == default
            || tile.Owner == self && tile.Room is RoomTypeId.WoodenBridge or RoomTypeId.StoneBridge)
            && !observation.Doors.Any(door => door.Tile == at);
    }

    private static bool InTakeCorridor(TilePos at, TilePos goal, TilePos? corridorStart)
    {
        return corridorStart is not TilePos from
            || at.X >= Math.Min(from.X, goal.X) - TakeRouteDetourTiles && at.X <= Math.Max(from.X, goal.X) + TakeRouteDetourTiles
            && at.Y >= Math.Min(from.Y, goal.Y) - TakeRouteDetourTiles && at.Y <= Math.Max(from.Y, goal.Y) + TakeRouteDetourTiles;
    }

    /// <summary>A known dead end does not justify a new route across the rest of the map. Survey the next usable owned edge.</summary>
    private TakeRoute? FindTakeSurvey(PlayerObservation observation, TilePos goal, TilePos? corridorStart, List<(TakeRoute Route, long Cost)> options)
    {
        PlayerTileGrid grid = observation.Tiles;
        TakeRoute? best = null;
        long bestScore = long.MaxValue;
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var at = new TilePos(x, y);
                if (!InTakeCorridor(at, goal, corridorStart) || !CanLandOnRoute(observation, at))
                {
                    continue;
                }
                int distance = RouteDistance(at, goal);
                if (corridorStart is TilePos from && distance > RouteDistance(from, goal) + 2)
                {
                    continue;
                }
                (int exposure, TilePos? nearest, _) = TakeExposure(grid, at, goal);
                long score = 2L * distance - exposure;
                if (nearest is TilePos fog && CanSurveyFrom(observation, at, goal))
                {
                    var found = new TakeRoute(goal, at, [fog], SurveyOnly: true);
                    options.Add((found, score));
                    if (score < bestScore)
                    {
                        best = found;
                        bestScore = score;
                    }
                }
            }
        }
        return best;
    }

    private void LogRoutePlan(PlayerObservation observation, TilePos goal, TilePos? from, List<(TakeRoute Route, long Cost)> options)
    {
        PlayerTileGrid grid = observation.Tiles;
        string ways = string.Join(";", options.OrderBy(pair => pair.Cost).Take(2).Select(pair =>
            $"{pair.Route.Landing}>{pair.Route.Steps[0]}:{pair.Cost}:{(pair.Route.SurveyOnly ? "survey" : "path")}"));
        string workers = string.Join(";", observation.Things.Where(thing => IsOwnScoutWorker(observation, thing)).Select(thing => thing.Tile));
        byte[] known = new byte[(grid.Width * grid.Height + 7) / 8];
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                int bit = y * grid.Width + x;
                if (grid[new TilePos(x, y)].IsKnown)
                {
                    known[bit / 8] |= (byte)(1 << (bit % 8));
                }
            }
        }
        _thoughts.Add(new PlayerThought("route-plan", false,
            $"t={observation.Stamp.Tick} goal={goal} from={from} gold={observation.Gold} options={ways} imps={workers} known={grid.Width}x{grid.Height}:{Convert.ToBase64String(known)}"));
    }

    private bool CanSurveyFrom(PlayerObservation observation, TilePos at, TilePos goal)
    {
        if (_routeScouted.TryGetValue(at, out (GameTick Sent, int Fog) previous))
        {
            long elapsed = observation.Stamp.Tick.Value - previous.Sent.Value;
            // Repeating the same landing only helps once there is new ground to look from or into.
            if (elapsed < TakeRouteScoutRetryTicks || previous.Fog == TakeExposure(observation.Tiles, at, goal).Fog)
            {
                return false;
            }
        }
        return !PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1);
    }

    private static int RouteDistance(TilePos at, TilePos goal)
    {
        return Math.Abs(at.X - goal.X) + Math.Abs(at.Y - goal.Y);
    }

    private static (int Exposure, TilePos? Nearest, int Fog) TakeExposure(PlayerTileGrid grid, TilePos at, TilePos goal)
    {
        int count = 0;
        int fog = 0;
        int forward = RouteDistance(at, goal) + 1;
        long distance = PlayerActionRoutines.DistanceSquared(at, goal);
        TilePos? nearest = null;
        long best = long.MaxValue;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                var sample = new TilePos(at.X + dx, at.Y + dy);
                if (grid.Contains(sample) && !grid[sample].IsKnown)
                {
                    fog |= 1 << ((dy + 1) * 3 + dx + 1);
                    long fromGoal = PlayerActionRoutines.DistanceSquared(sample, goal);
                    count += fromGoal < distance ? 2 : 1;
                    if (fromGoal < best && RouteDistance(sample, goal) <= forward)
                    {
                        nearest = sample;
                        best = fromGoal;
                    }
                }
            }
        }
        return (count, nearest, fog);
    }

    private static bool FogBesideOwnFloor(PlayerTileGrid grid, TilePos fog, PlayerId self)
    {
        return RouteDirections.Any(direction => grid.Contains(new TilePos(fog.X + direction.X, fog.Y + direction.Y))
            && PlayerActionRoutines.IsOwnFloor(grid[new TilePos(fog.X + direction.X, fog.Y + direction.Y)], self));
    }

    private TilePos? RouteScoutLanding(PlayerObservation observation, TilePos fog, TilePos goal)
    {
        PlayerTileGrid grid = observation.Tiles;
        TilePos? best = null;
        int bestCount = 0;
        for (int y = fog.Y - 1; y <= fog.Y + 1; y++)
        {
            for (int x = fog.X - 1; x <= fog.X + 1; x++)
            {
                var at = new TilePos(x, y);
                if (!grid.Contains(at) || !CanLandOnRoute(observation, at) || !CanSurveyFrom(observation, at, goal))
                {
                    continue;
                }
                (int count, _, _) = TakeExposure(grid, at, goal);
                if (count > bestCount)
                {
                    best = at;
                    bestCount = count;
                }
            }
        }
        return best;
    }

    private bool? ReachTakeRoute(PlayerObservation observation, TilePos home, List<PlayerAction> actions)
    {
        if (_routedTake is TilePos target && WithdrawExposedRouteImp(observation, home, target, actions))
        {
            return true;
        }
        if (_takeRoute is not TakeRoute route)
        {
            return null;
        }
        TilePos step = route.Steps[0];
        PlayerTile tile = observation.Tiles[step];
        if (RoadCastleClosed(step) || _covered.Contains(step))
        {
            Note($"route to {route.Goal}: the step at {step} is closed or covered");
            return false;
        }
        if (observation.Doors.Any(d => d.Tile == step && d.Owner != observation.Stamp.Player))
        {
            if (RoadCastleClosed(step) || DigRaidPaused(step) || !CanLandOnRoute(observation, route.Landing)
                || _reachSent.TryGetValue(step, out GameTick party) && observation.Stamp.Tick.Value - party.Value < ReachRetryTicks)
            {
                Note($"route to {route.Goal}: wait for the door at {step}");
                return false;
            }
            return SendReachParty(observation, actions, route.Goal, route.Landing, step);
        }
        const PlayerTileFlags excavation = PlayerTileFlags.Solid | PlayerTileFlags.Diggable | PlayerTileFlags.Tagged;
        bool digging = tile.IsKnown && (tile.Flags & excavation) == excavation;
        if (tile.IsKnown && ((tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) != 0
            || (tile.Flags & PlayerTileFlags.Solid) != 0 && !digging))
        {
            return null;
        }

        bool scouting = !tile.IsKnown;
        TilePos? landing = scouting && !route.SurveyOnly ? RouteScoutLanding(observation, step, route.Goal) : route.Landing;
        List<TilePos>? claimPath = null;
        if (scouting && landing is TilePos ownedEdge && DelayingTorture)
        {
            claimPath = ScoutFromNeutralEdge(observation, ownedEdge, route.Goal);
            if (claimPath is not null)
            {
                landing = claimPath[^1];
            }
        }
        if (!scouting && !digging)
        {
            foreach (TilePos along in route.Steps.Take(TakeRouteDigAheadTiles))
            {
                if (!CanLandToClaim(observation, along) || PlayerActionRoutines.ThreatNear(observation, along, _options.EngagedTiles + 1))
                {
                    break;
                }
                landing = along;
                (claimPath ??= [route.Landing]).Add(along);
            }
        }
        if (landing is not TilePos at || claimPath is null && !CanLandOnRoute(observation, at)
            || scouting && !CanSurveyFrom(observation, at, route.Goal)
            || PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1)
            || !scouting && _reachSent.TryGetValue(step, out GameTick sent) && observation.Stamp.Tick.Value - sent.Value < TakeRouteScoutRetryTicks)
        {
            Note($"route to {route.Goal}: waiting to {(digging ? "excavate" : "see or claim")} {step}");
            return false;
        }
        PlayerVisibleThing? imp = null;
        long nearest = long.MaxValue;
        foreach (PlayerVisibleThing worker in observation.Things)
        {
            if (worker.Kind != PlayerThingKind.Creature || worker.Owner != observation.Stamp.Player || worker.CreatureType is not CreatureTypeId type
                || !_options.IsWorker(type) || (worker.Actions & PlayerThingActions.PickUp) == 0 || worker.Tile == at || worker.Tile == step
                || digging && Chebyshev(worker.Tile, step) <= 2 || DownOn(observation, worker.Tile)
                || !CanSpareMiningWorker(observation, worker.Tile))
            {
                continue;
            }
            long distance = PlayerActionRoutines.DistanceSquared(worker.Tile, at);
            if (distance < nearest)
            {
                imp = worker;
                nearest = distance;
            }
        }
        if (imp is not PlayerVisibleThing picked)
        {
            Note($"route to {route.Goal}: no liftable Imp for {at}");
            return false;
        }
        actions.Add(new PlayerAction.PickUp(picked.Handle));
        _routeImpDrop = new RouteImpOrder(at, claimPath, scouting
            ? (observation.Stamp.Tick, TakeExposure(observation.Tiles, at, route.Goal).Fog) : null,
            ClaimStep: !scouting && !digging ? step : null);
        _reachSent[step] = observation.Stamp.Tick;
        string work = scouting ? "survey" : digging ? "excavate" : "claim";
        Note($"route to {route.Goal}: lift an Imp for {at} to {work} toward {step}");
        return true;
    }

    private List<TilePos>? ScoutFromNeutralEdge(PlayerObservation observation, TilePos origin, TilePos goal)
    {
        // The informant stays in Prison. Survey from visible dry ground connected to the route instead.
        TilePos at = origin;
        List<TilePos> trail = [origin];
        for (int advance = 0; advance < 2; advance++)
        {
            TilePos? next = null;
            int distance = RouteDistance(at, goal);
            foreach ((int dx, int dy) in RouteDirections)
            {
                var step = new TilePos(at.X + dx, at.Y + dy);
                if (observation.Tiles.Contains(step) && RouteDistance(step, goal) < distance && !RoadCastleClosed(step)
                    && CanLandToClaim(observation, step) && CanSurveyFrom(observation, step, goal))
                {
                    next = step;
                    distance = RouteDistance(step, goal);
                }
            }
            if (next is not TilePos frontier)
            {
                break;
            }
            trail.Add(frontier);
            at = frontier;
        }
        return trail.Count > 1 ? trail : null;
    }

    private bool WithdrawExposedRouteImp(PlayerObservation observation, TilePos home, TilePos goal, List<PlayerAction> actions)
    {
        if (_covered.Count == 0 || _lastRouteImpWithdrawal is GameTick last
            && observation.Stamp.Tick.Value - last.Value < TakeRouteScoutRetryTicks)
        {
            return false;
        }

        // An Imp can choose a claim job on its own after a safe drop. Pull it back once it is seen in trap reach.
        foreach (PlayerVisibleThing worker in observation.Things)
        {
            if (_covered.Contains(worker.Tile) && !DigRaidPaused(worker.Tile) && InTakeCorridor(worker.Tile, goal, _takeRouteFrom)
                && IsOwnScoutWorker(observation, worker) && (worker.Actions & PlayerThingActions.PickUp) != 0
                && !DownOn(observation, worker.Tile))
            {
                actions.Add(new PlayerAction.PickUp(worker.Handle));
                _routeImpDrop = new RouteImpOrder(home, ClaimPath: null, Survey: null);
                _lastRouteImpWithdrawal = observation.Stamp.Tick;
                Note($"lift the route Imp at {worker.Tile} out of visible trap reach");
                return true;
            }
        }
        return false;
    }

    private bool DropRouteImp(PlayerObservation observation, TilePos home, List<PlayerAction> actions)
    {
        if (_routeImpDrop is not RouteImpOrder order)
        {
            return false;
        }
        if (observation.HandCount == 0)
        {
            _routeImpDrop = null;
            return false;
        }
        if ((observation.Offers.Actions & PlayerActionKinds.DropAt) == 0 || !Fits(actions, 1))
        {
            Note("holding the route Imp until a drop is offered");
            return true;
        }
        TilePos at = order.Tile;
        TilePos? landing = Safe(at) || order.ClaimPath is { } path && Safe(path[0]) && path.Skip(1).All(StillOpen) ? at : null;
        if (landing is null)
        {
            PlayerTileGrid grid = observation.Tiles;
            long best = long.MaxValue;
            for (int y = 0; y < grid.Height; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    var floor = new TilePos(x, y);
                    long distance = PlayerActionRoutines.DistanceSquared(floor, home);
                    if (distance < best && Safe(floor))
                    {
                        landing = floor;
                        best = distance;
                    }
                }
            }
        }
        if (landing is not TilePos drop)
        {
            Note("holding the route Imp until there is a safe owned landing");
            return true;
        }
        actions.Add(new PlayerAction.DropAt(drop));
        if (drop != at && order.ClaimStep is TilePos step)
        {
            GameTick now = observation.Stamp.Tick;
            (int failures, GameTick last) = _unsafeClaimSteps.GetValueOrDefault(step);
            failures = now.Value - last.Value < _options.StallWindowTicks ? failures + 1 : 1;
            _unsafeClaimSteps[step] = (failures, now);
            _routeImpDrop = order with { ClaimStep = null };
            if (failures >= 2)
            {
                _takeRouteAt = null;
            }
        }
        _lastDrop = (drop, observation.HandCount);
        Note(drop == at ? $"drop an Imp at {drop} on the route" : $"return the route Imp to safe ground at {drop}");
        return true;

        bool Safe(TilePos tile)
        {
            return observation.Tiles.Contains(tile) && CanLandOnRoute(observation, tile)
                && !PlayerActionRoutines.ThreatNear(observation, tile, _options.EngagedTiles + 1);
        }

        bool StillOpen(TilePos tile)
        {
            return observation.Tiles.Contains(tile) && (CanLandOnRoute(observation, tile) || CanLandToClaim(observation, tile))
                && !PlayerActionRoutines.ThreatNear(observation, tile, _options.EngagedTiles + 1);
        }
    }

    /// <summary>Existing hand rules allow a worker on neutral roomless dry floor. A claiming worker can start at the end
    /// of a visible connected stretch. Survey orders, fighters and fallback drops still use owned ground.</summary>
    private bool CanLandToClaim(PlayerObservation observation, TilePos at)
    {
        PlayerTile tile = observation.Tiles[at];
        return tile.IsKnown && tile.Owner.Value == PlayerIds.Neutral && tile.Room == default
            && (tile.Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Water | PlayerTileFlags.Lava)) == 0
            && !_noDrop.Contains(at) && !observation.Doors.Any(door => door.Tile == at);
    }

    private PlayerAction.BuildRoom? BridgeTakeRoute(PlayerObservation observation, long keep)
    {
        return _takeRoute is TakeRoute route ? BridgeAlong(observation, route, keep) : null;
    }

    /// <summary>The bridge span where <paramref name="route"/> leaves its landing onto water or lava: straight, at most
    /// <see cref="MaxBridgeTiles"/>, outside trap cover, affordable with <paramref name="keep"/> left; null otherwise.</summary>
    private PlayerAction.BuildRoom? BridgeAlong(PlayerObservation observation, TakeRoute route, long keep)
    {
        if (!CanLandOnRoute(observation, route.Landing))
        {
            return null;
        }
        PlayerTileGrid grid = observation.Tiles;
        TilePos first = route.Steps[0];
        PlayerTileFlags hazard = grid[first].Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava);
        if (hazard is not (PlayerTileFlags.Water or PlayerTileFlags.Lava))
        {
            return null;
        }
        RoomTypeId room = hazard == PlayerTileFlags.Water ? RoomTypeId.WoodenBridge : RoomTypeId.StoneBridge;
        if (Price(observation, room) is not long price
            || _routeBridgeOrders.TryGetValue(first, out GameTick laid) && observation.Stamp.Tick.Value - laid.Value < TakeRouteBridgeRetryTicks)
        {
            return null;
        }
        int dx = first.X - route.Landing.X, dy = first.Y - route.Landing.Y;
        TilePos last = first;
        int count = 0;
        foreach (TilePos step in route.Steps)
        {
            if (step.X != first.X + dx * count || step.Y != first.Y + dy * count
                || (grid[step].Flags & hazard) == 0 || grid[step].Room != default || RoadCastleClosed(step) || _covered.Contains(step)
                || observation.Doors.Any(d => d.Tile == step)
                || count >= MaxBridgeTiles || observation.Gold.Value - price * (count + 1) < keep)
            {
                break;
            }
            last = step;
            count++;
        }
        if (count == 0)
        {
            return null;
        }
        _routeBridgeOrders[first] = observation.Stamp.Tick;
        return new PlayerAction.BuildRoom(room, first, last);
    }

    /// <summary>Whether <paramref name="target"/> is the gold field across the water the closed dungeon chose itself (R105), not a
    /// goal the playbook named or the unseen enemy (R104).</summary>
    private bool OwnGoal(TilePos target)
    {
        return target == _goldAcross;
    }

    /// <summary>The last take target no route reached, so its thought is told once.</summary>
    private TilePos? _noTakeRoute;

    /// <summary>The last take target not reached out of the Heart or the Portal either, and when that was searched.</summary>
    private (TilePos Target, GameTick At)? _nativeRouteMiss;

    private int MarkTakeRoute(PlayerObservation observation, List<PlayerAction> actions, ref int remainingMarks)
    {
        TakeRoute? planned = _takeRoute;
        if (ClosedLayout && planned is null && TakeTarget(observation, PlayerActionRoutines.Home(observation)) is TilePos target)
        {
            // With no corridor floor to start from, out of the Heart or the Portal through its wall: Level 5's Portal stands
            // two tiles north of the Heart, and the dungeon stood idle until tick 2000 with "no way found toward (16,21)".
            // A miss searches the whole map, so that second search is not repeated on every decision.
            planned = FindTakeRoute(observation, target, null, [], ownGoal: OwnGoal(target));
            GameTick now = observation.Stamp.Tick;
            if (planned is null && !(_nativeRouteMiss is (TilePos missed, GameTick at) && missed == target && now.Value - at.Value < TakeRouteRefreshTicks))
            {
                planned = FindTakeRoute(observation, target, null, [], allowNativeRoomRoot: true, ownGoal: OwnGoal(target));
                _nativeRouteMiss = planned is null ? (target, now) : null;
            }
            ExploreRouted(target, planned is not null);
            if (planned is null)
            {
                if (_noTakeRoute != target)
                {
                    _thoughts.Add(new PlayerThought("take route", false, $"no way found toward {target}"));
                }
                _noTakeRoute = target;
            }
        }
        if (planned is not TakeRoute route)
        {
            return 0;
        }
        int marked = 0;
        foreach (TilePos tile in route.Steps.Take(TakeRouteDigAheadTiles))
        {
            PlayerTile ground = observation.Tiles[tile];
            if (RoadCastleClosed(tile) || DigRaidPaused(tile) || _covered.Contains(tile) || _abandoned.Contains(tile)
                || (ground.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) != 0 || observation.Doors.Any(d => d.Tile == tile))
            {
                break;
            }
            if (!ground.IsKnown)
            {
                if (ClosedLayout && _takeRoute is null && remainingMarks > 0 && Fits(actions, 1)
                    && PlayerActionRoutines.BesideOwnFloor(observation.Tiles, tile, observation.Stamp.Player))
                {
                    if (!MarkForPurpose(observation, actions, tile, tile, new DigPurpose(DigPurposeKind.TakeConnector, route.Goal), route.Steps)) { break; }
                    remainingMarks--;
                    marked++;
                }
                break;
            }
            if ((ground.Flags & PlayerTileFlags.Solid) == 0)
            {
                continue;
            }
            if ((ground.Flags & PlayerTileFlags.Diggable) == 0)
            {
                break;
            }
            if ((ground.Flags & PlayerTileFlags.Tagged) == 0 && !actions.Contains(new PlayerAction.TagArea(tile, tile)))
            {
                if (remainingMarks == 0 && marked == 0 && Fits(actions, 2)
                    && ReleaseDistantMark(observation, actions, route.Goal, route.Landing, route.Steps))
                {
                    remainingMarks++;
                }
                if (remainingMarks <= 0 || marked >= TakeMarks || !Fits(actions, 1))
                {
                    break;
                }
                if (!MarkForPurpose(observation, actions, tile, tile, new DigPurpose(DigPurposeKind.TakeConnector, route.Goal), route.Steps)) { break; }
                remainingMarks--;
                marked++;
            }
        }
        return marked;
    }

    /// <summary>Guarantee one route mark when ordinary dig orders occupy every slot. Keep gold, room and route work.</summary>
    private bool ReleaseDistantMark(PlayerObservation observation, List<PlayerAction> actions,
        TilePos goal, TilePos landing, IReadOnlyList<TilePos> keep)
    {
        PlayerTileGrid grid = observation.Tiles;
        TilePos? drop = null;
        long distant = PlayerActionRoutines.DistanceSquared(landing, goal);
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var at = new TilePos(x, y);
                long distance = PlayerActionRoutines.DistanceSquared(at, goal);
                if (distance <= distant || (grid[at].Flags & (PlayerTileFlags.Tagged | PlayerTileFlags.GoldSeam)) != PlayerTileFlags.Tagged
                    || keep.Contains(at) || _takeRoute?.Steps.Contains(at) == true
                    || _guardExcavationMarks.Contains(at) || IsMiningMark(at)
                    || actions.Contains(new PlayerAction.TagArea(at, at, Untag: true))
                    || _site is Site site && (InsideRoom(at, site) || ClosedLayout && (site.Connector.Contains(at) || at == site.Entrance)))
                {
                    continue;
                }
                drop = at;
                distant = distance;
            }
        }
        if (drop is not TilePos old)
        {
            return false;
        }
        actions.Add(new PlayerAction.TagArea(old, old, Untag: true));
        return true;
    }
}
