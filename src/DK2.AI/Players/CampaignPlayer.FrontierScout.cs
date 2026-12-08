// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int FrontierScoutDwellTicks = 32;
    private readonly record struct FrontierScout(TilePos Landing, TilePos? Seam = null, bool GoldSurvey = false);
    private FrontierScout? _frontierScoutOrder;
    private GameTick? _frontierScoutSentAt;
    private bool _returningFrontierScout;
    private bool _watchingFrontierScout;
    private GameTick? _lastFrontierCheck, _lastGoldSurveyCheck;

    private bool DropFrontierScout(PlayerObservation observation, TilePos home, List<PlayerAction> actions)
    {
        if (_frontierScoutOrder is null && !_returningFrontierScout)
        {
            return false;
        }
        if (observation.HandCount == 0)
        {
            if (_frontierScoutSentAt is GameTick tick && _frontierScoutOrder is FrontierScout sent)
            {
                _scout = (sent.Landing, tick);
                _scouted.Add(sent.Landing);
                _watchingFrontierScout = true;
            }
            _frontierScoutOrder = null;
            _frontierScoutSentAt = null;
            _returningFrontierScout = false;
            return false;
        }
        if (_returningFrontierScout)
        {
            _scout = null;
            _watchingFrontierScout = false;
        }
        if ((observation.Offers.Actions & PlayerActionKinds.DropAt) == 0)
        {
            Note("holding the scout until a drop is offered");
            return true;
        }

        _frontierScoutSentAt = null;
        if (_frontierScoutOrder is FrontierScout order && !(order.GoldSurvey && _holdGoldProspecting)
            && SafeScoutLanding(observation, order.Landing)
            && !PlayerActionRoutines.ThreatNear(observation, home, _strategy.EnemyNearTiles) && !ScoutTrapNear(observation, home))
        {
            _frontierScoutSentAt = observation.Stamp.Tick;
            _thoughts.Add(new PlayerThought("scout", true, ScoutOrderNote(order)));
            DropAt(order.Landing);
            Note($"drop the scout at {order.Landing}");
            return true;
        }

        // A cancelled or unsafe scout trip keeps its return order until safe ground is available.
        _frontierScoutOrder = null;
        _returningFrontierScout = true;
        if (SafeScoutReturn(observation, home) is TilePos safe)
        {
            DropAt(safe);
            Note($"return the scout to safe ground at {safe}");
        }
        else
        {
            Note("holding the scout until there is a safe owned landing");
        }
        return true;

        void DropAt(TilePos at)
        {
            actions.Add(new PlayerAction.DropAt(at));
            _lastDrop = (at, observation.HandCount);
            _lastDropTick = observation.Stamp.Tick;
        }
    }

    private TilePos? SafeScoutReturn(PlayerObservation observation, TilePos home)
    {
        PlayerTileGrid grid = observation.Tiles;
        TilePos? best = null;
        long nearest = long.MaxValue;
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var at = new TilePos(x, y);
                long distance = PlayerActionRoutines.DistanceSquared(at, home);
                if (distance < nearest && grid[at].Owner == observation.Stamp.Player && SafeScoutLanding(observation, at, returning: true))
                {
                    best = at;
                    nearest = distance;
                }
            }
        }
        return best;
    }

    private bool IsOwnScoutWorker(PlayerObservation observation, PlayerVisibleThing thing)
    {
        return thing.Kind == PlayerThingKind.Creature && thing.Owner == observation.Stamp.Player
            && thing.CreatureType is CreatureTypeId worker && _options.IsWorker(worker);
    }

    private FrontierScout? FindFrontierScout(PlayerObservation observation, TilePos home)
    {
        PlayerTileGrid grid = observation.Tiles;
        TilePos? goal = _routedTake;
        if (goal is null && _strategy.RouteTake == 0 && _strategy.TakeAt.Count > 0
            && TakeTarget(observation, home) is TilePos named && _strategy.TakeAt.Contains(named))
        {
            goal = named;
        }

        TilePos? corridorStart = _routedTake is not null ? _takeRouteFrom : null;
        bool canDig = (!ClosedLayout || !HasVisibleGold(observation)) && _strategy.ReadMapHints && _strategy.Dig != DigMode.Off
            && !Short(observation) && (observation.Offers.Actions & PlayerActionKinds.TagArea) != 0
            && Outstanding(observation) - SiteMarks(observation) < _strategy.MaxOutstandingTags;

        FrontierScout? hint = null, frontier = null;
        long hintDistance = long.MaxValue, frontierDistance = long.MaxValue;
        int frontierExposure = 0;
        for (int y = 1; y < grid.Height - 1; y++)
        {
            for (int x = 1; x < grid.Width - 1; x++)
            {
                var at = new TilePos(x, y);
                if (_scouted.Contains(at) || !ScoutFloor(observation, at)
                    || goal is TilePos aim && !InTakeCorridor(at, aim, corridorStart))
                {
                    continue;
                }

                long distance = PlayerActionRoutines.DistanceSquared(at, goal ?? home);
                if (canDig && distance < hintDistance && ScoutSeam(observation, at) is TilePos seam && SafeScoutLanding(observation, at))
                {
                    hint = new FrontierScout(at, seam);
                    hintDistance = distance;
                }
                if (!_strategy.FrontierScouting || goal is not TilePos toward || distance > frontierDistance)
                {
                    continue;
                }

                (int exposure, TilePos? next, _) = TakeExposure(grid, at, toward);
                if (next is not TilePos open || RouteDistance(open, toward) >= RouteDistance(at, toward)
                    || distance == frontierDistance && exposure <= frontierExposure || !SafeScoutLanding(observation, at))
                {
                    continue;
                }
                frontier = new FrontierScout(at);
                frontierDistance = distance;
                frontierExposure = exposure;
            }
        }
        return hint ?? frontier;
    }

    private FrontierScout? FindGoldSurvey(PlayerObservation observation, TilePos home, TilePos? goal, TilePos? corridorStart)
    {
        if (!_strategy.PlanGoldRoutes || !_strategy.FrontierScouting || _strategy.Dig != DigMode.GoldFirst
            || _miningFronts.Count > 1 || _miningFronts.Count > 0 && _miningSurvey is null)
        {
            return null;
        }
        if (_miningSurvey is GoldApproach survey && MiningLanding(observation, survey) is TilePos ownLanding
            && SafeScoutLanding(observation, ownLanding))
        {
            return new FrontierScout(ownLanding, survey.Dig, GoldSurvey: true);
        }

        PlayerTileGrid grid = observation.Tiles;
        TilePos? best = null;
        long nearest = long.MaxValue;
        for (int y = 1; y < grid.Height - 1; y++)
        {
            for (int x = 1; x < grid.Width - 1; x++)
            {
                var at = new TilePos(x, y);
                long distance = PlayerActionRoutines.DistanceSquared(at, home);
                if (distance >= nearest || _scouted.Contains(at)
                    || PlayerActionRoutines.IsOwnFloor(grid[at], observation.Stamp.Player) || !SafeScoutLanding(observation, at))
                {
                    continue;
                }

                if (RouteDirections.Any(d => !grid[new TilePos(x + d.X, y + d.Y)].IsKnown))
                {
                    best = at;
                    nearest = distance;
                }
            }
        }

        return best is TilePos landing ? new FrontierScout(landing, GoldSurvey: true) : null;
    }

    private TilePos? ScoutSeam(PlayerObservation observation, TilePos landing)
    {
        PlayerTileGrid grid = observation.Tiles;
        const PlayerTileFlags earth = PlayerTileFlags.Known | PlayerTileFlags.Solid | PlayerTileFlags.Diggable;
        foreach ((int dx, int dy) in RouteDirections)
        {
            var seam = new TilePos(landing.X + dx, landing.Y + dy);
            var beyond = new TilePos(seam.X + dx, seam.Y + dy);
            var left = new TilePos(seam.X + dy, seam.Y - dx);
            var right = new TilePos(seam.X - dy, seam.Y + dx);
            if (!grid.Contains(beyond) || !grid.Contains(left) || !grid.Contains(right)
                || (grid[seam].Flags & (earth | PlayerTileFlags.GoldSeam)) != earth
                || grid[seam].Owner.Value is not (PlayerIds.Unowned or PlayerIds.Neutral) || grid[seam].Room != default
                || !ScoutRock(grid[left]) || !ScoutRock(grid[right])
                || _abandoned.Contains(seam) || _covered.Contains(seam) || RoadCastleClosed(seam))
            {
                continue;
            }

            PlayerTile otherSide = grid[beyond];
            if ((!otherSide.IsKnown || otherSide.Owner.Value is PlayerIds.Unowned or PlayerIds.Neutral && otherSide.Room == default
                    && !ScoutRock(otherSide) && (otherSide.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) == 0)
                && !observation.Doors.Any(door => door.Tile == seam))
            {
                return seam;
            }
        }
        return null;
    }

    private static bool ScoutRock(PlayerTile tile)
    {
        const PlayerTileFlags rock = PlayerTileFlags.Known | PlayerTileFlags.Solid;
        return (tile.Flags & (rock | PlayerTileFlags.Diggable)) == rock && tile.Owner.Value == PlayerIds.Unowned && tile.Room == default;
    }

    private static bool ScoutFloor(PlayerObservation observation, TilePos at)
    {
        PlayerTile tile = observation.Tiles[at];
        const PlayerTileFlags bad = PlayerTileFlags.Solid | PlayerTileFlags.Water | PlayerTileFlags.Lava;
        // A dry non-ownable Dirt Path has no displayed owner. The hand validates the attempted landing.
        return tile.IsKnown && (tile.Flags & bad) == 0 && tile.Room == default
            && (tile.Owner == observation.Stamp.Player || tile.Owner.Value is PlayerIds.Unowned or PlayerIds.Neutral);
    }

    private bool SafeScoutLanding(PlayerObservation observation, TilePos at, bool returning = false)
    {
        bool nearEnemy = returning ? PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1)
            : EnemyWithin(observation, at, ScoutDangerTiles);
        return ScoutFloor(observation, at) && !_noDrop.Contains(at) && !_refusedPit.Contains(at) && !_covered.Contains(at)
            && !RoadCastleClosed(at) && !nearEnemy && !ScoutTrapNear(observation, at)
            && !observation.Doors.Any(door => door.Tile == at);
    }

    private static bool ScoutTrapNear(PlayerObservation observation, TilePos at)
    {
        return observation.EnemyTraps.Any(trap => Chebyshev(trap.Tile, at) <= Math.Max(ScoutDangerTiles, trap.ReachTiles));
    }

    private static string ScoutOrderNote(FrontierScout order)
    {
        return $"Imp to {order.Landing}" + (order.Seam is TilePos seam ? $", hint: one-tile seam at {seam}" : " to scout the frontier");
    }
}
