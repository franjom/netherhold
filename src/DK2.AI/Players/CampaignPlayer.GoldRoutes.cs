// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int GoldApproachRefreshTicks = 24;
    private sealed class GoldApproach
    {
        public GoldApproach(TilePos seam, TilePos dig, IReadOnlyList<TilePos> path, int cost)
        {
            Seam = seam;
            Dig = dig;
            Path = path;
            Cost = cost;
        }

        public TilePos Seam { get; }
        public TilePos Dig { get; }
        public IReadOnlyList<TilePos> Path { get; }
        public int Cost { get; }
    }

    private GameTick? _goldApproachAt;
    private readonly List<GoldApproach> _rankedGold = [];

    /// <summary>R102: every known gold tile lies under enemy trap cover, so covered gold is mined too.</summary>
    private bool _onlyCoveredGoldLeft;
    private readonly List<GoldApproach> _rankedSurveys = [];
    private GoldApproach? _miningSurvey;

    private void RefreshGoldRoutes(PlayerObservation observation)
    {
        if (!_strategy.PlanGoldRoutes || _strategy.Dig != DigMode.GoldFirst)
        {
            _rankedGold.Clear();
            _rankedSurveys.Clear();
            _miningSurvey = null;
            return;
        }

        bool invalid = _miningFronts.Any(front => !IsGold(observation.Tiles[front.Seam])
            || !GoldPathClear(observation, front.Path))
            || _miningSurvey is GoldApproach survey && (!GoldPathClear(observation, survey.Path)
                || (observation.Tiles[survey.Seam].Flags & PlayerTileFlags.Solid) == 0);
        if (!invalid && _goldApproachAt is GameTick searched
            && observation.Stamp.Tick.Value - searched.Value < GoldApproachRefreshTicks)
        {
            return;
        }
        _goldApproachAt = observation.Stamp.Tick;
        FindGoldRoutes(observation);
    }

    private void FindGoldRoutes(PlayerObservation observation)
    {
        PlayerTileGrid grid = observation.Tiles;
        PlayerId self = observation.Stamp.Player;
        HashSet<TilePos> blocked = [.. observation.Doors.Where(door => door.Owner != self || door.Locked).Select(door => door.Tile)];
        var costs = new Dictionary<TilePos, int>();
        var previous = new Dictionary<TilePos, TilePos>();
        var firstDig = new Dictionary<TilePos, TilePos?>();
        var search = new PriorityQueue<TilePos, (int Cost, int Order)>();
        _rankedGold.Clear();
        _rankedSurveys.Clear();
        _miningSurvey = null;
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var at = new TilePos(x, y);
                if (PlayerActionRoutines.IsOwnFloor(grid[at], self) && !blocked.Contains(at) && GoldTerrainAllowed(observation, at))
                {
                    costs[at] = 0;
                    firstDig[at] = null;
                    search.Enqueue(at, (0, y * grid.Width + x));
                }
            }
        }

        while (search.TryDequeue(out TilePos at, out (int Cost, int Order) priority))
        {
            if (costs[at] != priority.Cost)
            {
                continue;
            }
            if (firstDig[at] is TilePos dig)
            {
                bool gold = IsGold(grid[at]);
                bool survey = _strategy.FrontierScouting && !gold
                    && RouteDirections.Any(d => grid.Contains(new TilePos(at.X + d.X, at.Y + d.Y))
                        && !grid[new TilePos(at.X + d.X, at.Y + d.Y)].IsKnown);
                if (gold || survey)
                {
                    List<TilePos> path = [at];
                    TilePos step = at;
                    while (previous.TryGetValue(step, out TilePos parent))
                    {
                        path.Add(parent);
                        step = parent;
                    }
                    var route = new GoldApproach(at, dig, path, priority.Cost);
                    if (gold)
                    {
                        _rankedGold.Add(route);
                    }
                    else if (survey && !path.Any(step => BuiltRoomWall(observation, step))
                        // R95 (owner, 2026-12-08: "why TF did it dig this tile???"): a look into the fog never breaks
                        // the player's own wall; Level 2 seed 1 dug one-tile pockets into its walls at (16,36) and (15,39).
                        && !(ClosedLayout && path.Any(step => grid[step].Owner == self && (grid[step].Flags & PlayerTileFlags.Solid) != 0)))
                    {
                        // A survey never opens a built room's wall: that gap is for a known vein (R83).
                        _rankedSurveys.Add(route);
                    }
                }
            }

            foreach ((int dx, int dy) in RouteDirections)
            {
                var next = new TilePos(at.X + dx, at.Y + dy);
                if (!grid.Contains(next) || blocked.Contains(next) || !GoldTerrainAllowed(observation, next))
                {
                    continue;
                }
                int cost = priority.Cost + TakeTerrainTravelCost(grid[next], self);
                if (costs.TryGetValue(next, out int oldCost) && oldCost <= cost)
                {
                    continue;
                }
                costs[next] = cost;
                previous[next] = at;
                firstDig[next] = firstDig[at] ?? ((grid[next].Flags & PlayerTileFlags.Solid) != 0 ? next : null);
                search.Enqueue(next, (cost, next.Y * grid.Width + next.X));
            }
        }
        // R102: when every known gold tile lies under enemy trap cover, the Imps mine it anyway (the owner mined Level 3's
        // last gold within a Hero Sentry Trap's reach); re-read at every refresh, so new uncovered gold ends it.
        if (ClosedLayout)
        {
            bool covered = false, open = false;
            for (int y = 0; y < grid.Height && !open; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    var gold = new TilePos(x, y);
                    if (!grid[gold].IsKnown || !IsGold(grid[gold])) { continue; }
                    if (_covered.Contains(gold)) { covered = true; } else { open = true; break; }
                }
            }
            _onlyCoveredGoldLeft = covered && !open;
        }
        _rankedGold.Sort((left, right) =>
        {
            int cost = left.Cost.CompareTo(right.Cost);
            if (cost != 0) { return cost; }
            bool activeLeft = _miningFronts.Any(front => front.Seam == left.Seam);
            bool activeRight = _miningFronts.Any(front => front.Seam == right.Seam);
            if (activeLeft != activeRight) { return activeLeft ? -1 : 1; }
            int row = left.Seam.Y.CompareTo(right.Seam.Y);
            return row != 0 ? row : left.Seam.X.CompareTo(right.Seam.X);
        });
    }

    private bool GoldTerrainAllowed(PlayerObservation observation, TilePos at)
    {
        PlayerTile tile = observation.Tiles[at];
        bool solid = (tile.Flags & PlayerTileFlags.Solid) != 0;
        return tile.IsKnown && GoldSafe(observation, at) && (!ClosedLayout || RoomPathAllowed(observation, at, miningAccess: true))
            && (tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) == 0
            && (tile.Owner == observation.Stamp.Player || tile.Owner.Value is PlayerIds.Neutral or PlayerIds.Unowned)
            && (!solid || (tile.Flags & PlayerTileFlags.Diggable) != 0 && !_abandoned.Contains(at))
            && (!ClosedLayout || !WouldWidenMiningTunnel(observation, at));
    }

    private static bool WouldWidenMiningTunnel(PlayerObservation observation, TilePos at, IReadOnlyList<PlayerAction>? actions = null)
    {
        PlayerTile target = observation.Tiles[at];
        if (!target.IsKnown || (target.Flags & PlayerTileFlags.Solid) == 0 || IsGold(target)) { return false; }
        for (int offsetY = -1; offsetY <= 0; offsetY++)
        {
            for (int offsetX = -1; offsetX <= 0; offsetX++)
            {
                bool openSquare = true;
                for (int y = at.Y + offsetY; y <= at.Y + offsetY + 1; y++)
                {
                    for (int x = at.X + offsetX; x <= at.X + offsetX + 1; x++)
                    {
                        var other = new TilePos(x, y);
                        if (other == at) { continue; }
                        if (!observation.Tiles.Contains(other)) { openSquare = false; continue; }
                        PlayerTile tile = observation.Tiles[other];
                        bool opening = (tile.Flags & PlayerTileFlags.Tagged) != 0
                            || IsPendingDig(actions, other);
                        if (!tile.IsKnown || (tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) != 0
                            || (tile.Flags & PlayerTileFlags.Solid) != 0 && (!opening || (tile.Flags & PlayerTileFlags.Diggable) == 0))
                        {
                            openSquare = false;
                        }
                    }
                }
                if (openSquare) { return true; }
            }
        }
        return false;
    }

    private static bool IsPendingDig(IReadOnlyList<PlayerAction>? actions, TilePos at)
    {
        if (actions is null) { return false; }
        foreach (PlayerAction action in actions)
        {
            if (action is PlayerAction.TagArea { Untag: false } mark
                && at.X >= mark.From.X && at.X <= mark.To.X && at.Y >= mark.From.Y && at.Y <= mark.To.Y) { return true; }
        }
        return false;
    }

    private bool GoldPathClear(PlayerObservation observation, IReadOnlyList<TilePos> path)
    {
        PlayerId self = observation.Stamp.Player;
        return PlayerActionRoutines.IsOwnFloor(observation.Tiles[path[^1]], self)
            && path.All(at => GoldTerrainAllowed(observation, at)
                && !observation.Doors.Any(door => door.Tile == at && (door.Locked || door.Owner != self)));
    }

    private bool GoldSafe(PlayerObservation observation, TilePos at)
    {
        return (!_covered.Contains(at) || _onlyCoveredGoldLeft) && !RoadCastleClosed(at) && !DigRaidPaused(at)
            && (!PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1)
                || ClosedLayout && (HeldByOwnFighters(observation, at) || TrapCovered(observation, at)));
    }

    /// <summary>R102: an own trap stands within two tiles of <paramref name="at"/>, so the Imps may mine there with heroes
    /// passing (the owner mined Level 3's last gold once traps stood beside it).</summary>
    private static bool TrapCovered(PlayerObservation observation, TilePos at)
    {
        PlayerTileGrid grid = observation.Tiles;
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                var near = new TilePos(at.X + dx, at.Y + dy);
                if (grid.Contains(near) && (grid[near].Flags & PlayerTileFlags.OwnTrap) != 0) { return true; }
            }
        }
        return false;
    }

    /// <summary>R98: own fighters within reach of <paramref name="at"/> outnumber the enemies there, so the Imps may work
    /// beside the fight (Level 3, 2026-12-08: heroes kept walking past the last gold while five own fighters held it, and
    /// the Imps never went back; the owner mined it with heroes about).</summary>
    private bool HeldByOwnFighters(PlayerObservation observation, TilePos at)
    {
        long reach = (long)(_options.EngagedTiles + 1) * (_options.EngagedTiles + 1);
        int enemies = 0, own = 0;
        foreach (PlayerVisibleThing thing in observation.Things)
        {
            if (PlayerActionRoutines.DistanceSquared(thing.Tile, at) > reach) { continue; }
            if (PlayerActionRoutines.IsThreat(observation, thing)) { enemies++; }
            else if (thing.Kind == PlayerThingKind.Creature && thing.Owner == observation.Stamp.Player && thing.CreatureType is CreatureTypeId kind
                && !_options.IsWorker(kind) && _options.StyleOf(kind) != FightStyle.NonFighter) { own++; }
        }
        return own > enemies;
    }

    private static bool IsGold(PlayerTile tile)
    {
        return (tile.Flags & (PlayerTileFlags.GoldSeam | PlayerTileFlags.Diggable))
            == (PlayerTileFlags.GoldSeam | PlayerTileFlags.Diggable);
    }

    private bool WorkersForParallelDigging(PlayerObservation observation)
    {
        return MiningWorkers(observation).Count() >= Math.Max(3, (_strategy.MinImps + 1) / 2);
    }

}
