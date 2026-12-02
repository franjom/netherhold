// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int GoldApproachMaxCost = 30;
    private const int GoldApproachRefreshTicks = 24;
    private readonly record struct GoldApproach(TilePos Seam, TilePos Dig, IReadOnlyList<TilePos> Path);
    private GameTick? _goldApproachAt;
    private GoldApproach? _goldApproach;
    private TilePos? _goldApproachMark;
    private TilePos? _goldApproachGoal;

    private GoldApproach? GoldApproachFor(PlayerObservation observation, TilePos? take)
    {
        if (!_strategy.PlanGoldRoutes || _strategy.Dig != DigMode.GoldFirst)
        {
            return null;
        }

        if (_goldApproachAt is not GameTick last || observation.Stamp.Tick.Value - last.Value >= GoldApproachRefreshTicks || take != _goldApproachGoal
            || _goldApproach is GoldApproach old && (!IsGold(observation.Tiles[old.Seam]) || !GoldPathClear(observation, old.Path)))
        {
            _goldApproachAt = observation.Stamp.Tick;
            _goldApproachGoal = take;
            _goldApproach = FindGoldApproach(observation, take);
        }

        return _goldApproach;
    }

    private GoldApproach? FindGoldApproach(PlayerObservation observation, TilePos? take,
        GoldApproach? separateFrom = null, bool preferMarked = false)
    {
        PlayerTileGrid grid = observation.Tiles;
        PlayerId self = observation.Stamp.Player;
        HashSet<TilePos> blocked = [.. observation.Doors.Where(door => door.Owner != self || door.Locked).Select(door => door.Tile)];
        var costs = new Dictionary<TilePos, int>();
        var sources = new Dictionary<TilePos, (TilePos Land, TilePos? Dig, bool SharesTake)>();
        var previous = new Dictionary<TilePos, TilePos>();
        var search = new PriorityQueue<TilePos, (int Cost, int Order)>();
        HashSet<TilePos> takeSteps = _takeRoute is TakeRoute route ? [.. route.Steps] : [];
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var at = new TilePos(x, y);
                if (!PlayerActionRoutines.IsOwnFloor(grid[at], self) || blocked.Contains(at)
                    || !RouteDirections.Any(d => grid.Contains(new TilePos(x + d.X, y + d.Y))
                        && !PlayerActionRoutines.IsOwnFloor(grid[new TilePos(x + d.X, y + d.Y)], self))
                    || !GoldSafe(observation, at))
                {
                    continue;
                }
                costs[at] = 0;
                sources[at] = (at, null, false);
                search.Enqueue(at, (0, y * grid.Width + x));
            }
        }

        (TilePos Seam, TilePos Dig)? best = null;
        bool bestOnTake = false, bestMarked = false;
        int bestCost = 1, bestYield = 0;
        while (search.TryDequeue(out TilePos at, out (int Cost, int Order) priority))
        {
            if (costs[at] != priority.Cost)
            {
                continue;
            }

            (TilePos land, TilePos? dig, bool sharesTake) = sources[at];
            if (dig is TilePos mark && IsGold(grid[at]) && (separateFrom is not GoldApproach primary
                || Chebyshev(primary.Seam, at) >= SecondGoldSeparation && Chebyshev(primary.Path[^1], land) >= SecondGoldSeparation))
            {
                if (separateFrom is null && priority.Cost == TakeTerrainTravelCost(grid[at], self)
                    && (grid[at].Flags & PlayerTileFlags.Tagged) != 0 && !_secondGoldMarks.Contains(at))
                {
                    return new GoldApproach(at, mark, [at, land]);
                }

                // The view shows gold, with no assay of its amount. Adjacent visible slabs add yield.
                int yield = 1;
                foreach ((int dx, int dy) in RouteDirections)
                {
                    var beside = new TilePos(at.X + dx, at.Y + dy);
                    if (grid.Contains(beside) && IsGold(grid[beside]) && GoldSafe(observation, beside))
                    {
                        yield++;
                    }
                }
                bool onTake = sharesTake || takeSteps.Count == 0 && take is TilePos goal
                    && RouteDistance(land, goal) == RouteDistance(land, at) + RouteDistance(at, goal);
                bool marked = preferMarked && (grid[mark].Flags & PlayerTileFlags.Tagged) != 0;
                if (best is null || marked && !bestMarked || marked == bestMarked && (onTake && !bestOnTake
                    || onTake == bestOnTake && yield * bestCost > bestYield * priority.Cost))
                {
                    best = (at, mark);
                    bestOnTake = onTake;
                    bestMarked = marked;
                    bestCost = priority.Cost;
                    bestYield = yield;
                }
            }

            foreach ((int dx, int dy) in RouteDirections)
            {
                var next = new TilePos(at.X + dx, at.Y + dy);
                if (!grid.Contains(next) || blocked.Contains(next) || !GoldSafe(observation, next))
                {
                    continue;
                }
                PlayerTile ground = grid[next];
                if (!ground.IsKnown || (ground.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) != 0
                    || ground.Owner != self && ground.Owner.Value is not (PlayerIds.Neutral or PlayerIds.Unowned))
                {
                    continue;
                }
                bool solid = (ground.Flags & PlayerTileFlags.Solid) != 0;
                if (solid && ((ground.Flags & PlayerTileFlags.Diggable) == 0 || _abandoned.Contains(next)))
                {
                    continue;
                }
                int cost = priority.Cost + TakeTerrainTravelCost(ground, self);
                bool shares = sharesTake || takeSteps.Contains(next);
                if (cost > (separateFrom is null ? GoldApproachMaxCost : SecondGoldRouteCost) || costs.TryGetValue(next, out int oldCost)
                    && (oldCost < cost || oldCost == cost && (!shares || sources[next].SharesTake)))
                {
                    continue;
                }
                costs[next] = cost;
                previous[next] = at;
                sources[next] = (land, dig ?? (solid ? next : null), shares);
                search.Enqueue(next, (cost, next.Y * grid.Width + next.X));
            }
        }
        if (best is not { } selected)
        {
            return null;
        }

        List<TilePos> path = [selected.Seam];
        TilePos step = selected.Seam;
        while (previous.TryGetValue(step, out step))
        {
            path.Add(step);
        }
        return new GoldApproach(selected.Seam, selected.Dig, path);
    }

    private bool GoldPathClear(PlayerObservation observation, IReadOnlyList<TilePos> path)
    {
        PlayerId self = observation.Stamp.Player;
        return PlayerActionRoutines.IsOwnFloor(observation.Tiles[path[^1]], self)
            && path.All(at => GoldSafe(observation, at)
                && (observation.Tiles[at].Owner == self || observation.Tiles[at].Owner.Value is PlayerIds.Neutral or PlayerIds.Unowned)
                && !observation.Doors.Any(door => door.Tile == at && (door.Locked || door.Owner != self)));
    }

    private bool GoldSafe(PlayerObservation observation, TilePos at)
    {
        return !_covered.Contains(at) && !RoadCastleClosed(at) && !DigRaidPaused(at)
            && !PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1);
    }

    private static bool IsGold(PlayerTile tile)
    {
        return (tile.Flags & (PlayerTileFlags.GoldSeam | PlayerTileFlags.Diggable))
            == (PlayerTileFlags.GoldSeam | PlayerTileFlags.Diggable);
    }

    private TilePos? FirstTakeMark(PlayerObservation observation, TilePos target, List<PlayerAction> actions)
    {
        foreach (TilePos at in PlayerActionRoutines.Frontier(observation, target, preferGold: false, _abandoned,
            breach: true, avoid: _covered))
        {
            if (!RoadCastleClosed(at) && !actions.Contains(new PlayerAction.TagArea(at, at)))
            {
                return at;
            }
        }
        return null;
    }

    private bool WorkersForParallelDigging(PlayerObservation observation)
    {
        int workers = observation.Creatures.Count(creature => _options.IsWorker(creature.Type));
        return workers >= Math.Max(3, (_strategy.MinImps + 1) / 2);
    }

    private bool MarkGoldApproach(PlayerObservation observation, TilePos? take,
        List<PlayerAction> actions, ref int room)
    {
        if (_goldApproachMark is TilePos previous && !GoldSafe(observation, previous) && Fits(actions, 1))
        {
            _goldApproachMark = null;
            if ((observation.Tiles[previous].Flags & PlayerTileFlags.Tagged) != 0)
            {
                actions.Add(new PlayerAction.TagArea(previous, previous, Untag: true));
                room++;
            }
        }

        if (GoldApproachFor(observation, take) is not GoldApproach plan || !Fits(actions, 1)
            || (observation.Tiles[plan.Dig].Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Diggable | PlayerTileFlags.Tagged))
            != (PlayerTileFlags.Solid | PlayerTileFlags.Diggable)
            || _goldApproachMark is TilePos active && (observation.Tiles[active].Flags & PlayerTileFlags.Tagged) != 0
            || actions.Contains(new PlayerAction.TagArea(plan.Dig, plan.Dig))
            || plan.Dig == plan.Seam && PlayerActionRoutines.BesideOwnFloor(observation.Tiles, plan.Seam, observation.Stamp.Player)
            || take is not null && !IsGold(observation.Tiles[plan.Dig]) && !WorkersForParallelDigging(observation))
        {
            return false;
        }

        if (room == 1 && take is TilePos named && _takeRoute?.Steps.Contains(plan.Dig) != true
            && FirstTakeMark(observation, named, actions) is TilePos reserved && reserved != plan.Dig)
        {
            return false;
        }

        if (room <= 0)
        {
            bool canShare = take is null || _strategy.MaxOutstandingTags > 1 && WorkersForParallelDigging(observation);
            if (room < 0 || !canShare || !Fits(actions, 2) || !ReleaseDistantMark(observation, actions, plan.Seam, plan.Dig, plan.Path))
            {
                return false;
            }
            room++;
        }

        actions.Add(new PlayerAction.TagArea(plan.Dig, plan.Dig));
        _goldApproachMark = plan.Dig;
        room--;
        return true;
    }
}
