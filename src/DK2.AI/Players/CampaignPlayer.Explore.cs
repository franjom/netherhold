// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    /// <summary>The fewest fogged tiles a region needs before the closed dungeon tunnels toward it (R104): smaller pockets are
    /// rock the Imps have not looked at, not where an objective hides.</summary>
    private const int ExploreMinFogTiles = 40;

    private GameTick? _exploreAt;
    private TilePos? _exploreGoal;
    private bool _exploreCommitted;
    private bool _exploreOnBorder;

    /// <summary>Explore goals no route reached in <see cref="ExploreGiveUpFailures"/> decisions running; never chosen again.</summary>
    private readonly HashSet<TilePos> _exploreUnroutable = [];

    /// <summary>Decisions running with no route to the explore goal before it is dropped: a route also fails for a while
    /// when a threat stands near its landing or a dig raid pauses it (Level 4 seed 1 dropped every goal on the first
    /// failure and never left home).</summary>
    private const int ExploreGiveUpFailures = 50;

    private int _exploreFailures;

    /// <summary>Where the closed dungeon tunnels once it has nothing else to go for (R104): with no room to take, no highlighted
    /// way and no attack objective, and the army ready (R90), the fogged tile nearest the middle of the largest fogged region,
    /// as the owner's Level 4 win tunnelled north into the unseen fort; once another keeper's ground is in view, the fogged tile
    /// beside it nearest own floor, the way into its fort (R31). A goal is kept until it is seen or no route reaches it, so the
    /// tunnel's marks are not dropped as the fog recedes; a first goal beside enemy ground replaces a fog-middle one. Null in the
    /// base layout, before the army is ready or with no fighter, and with no fogged region of <see cref="ExploreMinFogTiles"/>.</summary>
    private TilePos? ExploreGoal(PlayerObservation observation)
    {
        if (!ClosedLayout || _strategy.Dig == DigMode.Off || _strategy.AttackAt is not null)
        {
            return null;
        }
        if (!_exploreCommitted)
        {
            if (!ArmyReady(observation) || NonWorkers(observation) == 0) { return null; }
            _exploreCommitted = true;
            _thoughts.Add(new PlayerThought("explore", false, "no objective in view and the army is ready: tunnel toward the largest fogged region (R104)"));
        }
        if (_exploreAt == observation.Stamp.Tick)
        {
            return _exploreGoal;
        }
        _exploreAt = observation.Stamp.Tick;
        PlayerTileGrid grid = observation.Tiles;
        TilePos? border = _exploreOnBorder ? null : EnemyBorderFog(grid, observation.Stamp.Player, _exploreUnroutable);
        bool keep = _exploreGoal is TilePos held && grid.Contains(held) && !grid[held].IsKnown && !_exploreUnroutable.Contains(held)
            && (_exploreOnBorder || border is null);
        if (!keep)
        {
            border ??= EnemyBorderFog(grid, observation.Stamp.Player, _exploreUnroutable);
            _exploreGoal = border ?? LargestFogMiddle(grid, _exploreUnroutable);
            _exploreOnBorder = border is not null;
        }
        return _exploreGoal;
    }

    /// <summary>A route to the take target was found or not: the explore goal (R104) no route reaches in
    /// <see cref="ExploreGiveUpFailures"/> decisions running is dropped, and never chosen again.</summary>
    private void ExploreRouted(TilePos goal, bool routed)
    {
        if (_exploreGoal != goal)
        {
            return;
        }
        if (routed || ++_exploreFailures < ExploreGiveUpFailures)
        {
            _exploreFailures = routed ? 0 : _exploreFailures;
            return;
        }
        _exploreFailures = 0;
        _exploreUnroutable.Add(goal);
        _exploreGoal = null;
        _exploreAt = null;
        _exploreOnBorder = false;
    }

    /// <summary>The fogged tile with another keeper's known ground beside it (orthogonally) that lies fewest steps from own
    /// floor, at least two, ties to the lower row then column; null with none. Steps count across every tile, as the tunnel
    /// is dug, not walked.</summary>
    private static TilePos? EnemyBorderFog(PlayerTileGrid grid, PlayerId self, HashSet<TilePos> skip)
    {
        int[,] steps = new int[grid.Width, grid.Height];
        var queue = new Queue<TilePos>();
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var at = new TilePos(x, y);
                steps[x, y] = -1;
                if (PlayerActionRoutines.IsOwnFloor(grid[at], self))
                {
                    steps[x, y] = 0;
                    queue.Enqueue(at);
                }
            }
        }
        TilePos? best = null;
        int bestSteps = int.MaxValue;
        while (queue.Count > 0)
        {
            TilePos at = queue.Dequeue();
            int here = steps[at.X, at.Y];
            if (here > bestSteps)
            {
                break;
            }
            if (here >= 2 && !grid[at].IsKnown && !skip.Contains(at) && BesideEnemyGround(grid, at, self)
                && (here < bestSteps || best is TilePos old && (at.Y < old.Y || at.Y == old.Y && at.X < old.X)))
            {
                best = at;
                bestSteps = here;
            }
            foreach ((int dx, int dy) in RouteDirections)
            {
                var next = new TilePos(at.X + dx, at.Y + dy);
                if (grid.Contains(next) && steps[next.X, next.Y] < 0)
                {
                    steps[next.X, next.Y] = here + 1;
                    queue.Enqueue(next);
                }
            }
        }
        return best;
    }

    private static bool BesideEnemyGround(PlayerTileGrid grid, TilePos at, PlayerId self)
    {
        foreach ((int dx, int dy) in RouteDirections)
        {
            var next = new TilePos(at.X + dx, at.Y + dy);
            if (grid.Contains(next) && grid[next].IsKnown && grid[next].Owner != self
                && grid[next].Owner.Value is not (PlayerIds.Unowned or PlayerIds.Neutral))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The fogged tile nearest the mean position of the largest 4-connected fogged region, ties to the lower row then
    /// column, skipping the given tiles; null without a region of <see cref="ExploreMinFogTiles"/>.</summary>
    private static TilePos? LargestFogMiddle(PlayerTileGrid grid, HashSet<TilePos> skip)
    {
        bool[,] seen = new bool[grid.Width, grid.Height];
        var queue = new Queue<TilePos>();
        var region = new List<TilePos>();
        List<TilePos>? largest = null;
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                if (seen[x, y] || grid[new TilePos(x, y)].IsKnown)
                {
                    continue;
                }
                region.Clear();
                seen[x, y] = true;
                queue.Enqueue(new TilePos(x, y));
                while (queue.Count > 0)
                {
                    TilePos at = queue.Dequeue();
                    region.Add(at);
                    foreach ((int dx, int dy) in RouteDirections)
                    {
                        var next = new TilePos(at.X + dx, at.Y + dy);
                        if (grid.Contains(next) && !seen[next.X, next.Y] && !grid[next].IsKnown)
                        {
                            seen[next.X, next.Y] = true;
                            queue.Enqueue(next);
                        }
                    }
                }
                if (region.Count >= ExploreMinFogTiles && (largest is null || region.Count > largest.Count))
                {
                    largest = [.. region];
                }
            }
        }
        if (largest is null)
        {
            return null;
        }

        long sumX = 0, sumY = 0;
        foreach (TilePos at in largest)
        {
            sumX += at.X;
            sumY += at.Y;
        }
        var middle = new TilePos((int)(sumX / largest.Count), (int)(sumY / largest.Count));
        TilePos? best = null;
        long bestDistance = long.MaxValue;
        foreach (TilePos at in largest)
        {
            if (skip.Contains(at))
            {
                continue;
            }
            long distance = PlayerActionRoutines.DistanceSquared(at, middle);
            if (distance < bestDistance || distance == bestDistance && best is TilePos tie && (at.Y < tie.Y || at.Y == tie.Y && at.X < tie.X))
            {
                best = at;
                bestDistance = distance;
            }
        }
        return best;
    }
}
