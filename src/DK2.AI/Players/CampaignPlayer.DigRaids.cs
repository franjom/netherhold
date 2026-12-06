// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int DigRaidSiteTiles = 3;
    private const int DigRaidEnemyTiles = 4;
    private const int DigRaidMemoryTicks = 400;
    private const int DigRaidCasualties = 2;
    private readonly List<(TilePos Mark, GameTick Tick)> _digRaidCasualties = [];
    private readonly HashSet<TilePos> _visibleFallenWorkers = [];
    private (int Count, TilePos? Mark, GameTick Tick)? _previousDigWorkers;
    private TilePos? _digRaidMark;
    private TilePos? _digRaidEnemy;
    private (CreatureTypeId? Type, TilePos Tile)? _trackedDigRaider;
    private GameTick? _digRaidSent;
    private int _digRaidPartyInHand;

    private void ObserveDigRaids(PlayerObservation observation)
    {
        GameTick now = observation.Stamp.Tick;
        PlayerId self = observation.Stamp.Player;
        PlayerVisibleThing[] enemies = [.. observation.Things.Where(thing => PlayerActionRoutines.IsEnemy(thing, self))];
        if (_digRaidMark is TilePos site)
        {
            PlayerVisibleThing? active = LiveDigRaider(observation, enemies, site);
            _digRaidEnemy = active?.Tile;
            if (ObserveTrackedDigRaider(enemies) && active is PlayerVisibleThing replacement)
            {
                _trackedDigRaider = (replacement.CreatureType, replacement.Tile);
            }
            else if (_trackedDigRaider is null && active is null)
            {
                _digRaidMark = null;
                _digRaidSent = null;
                _digRaidCasualties.Clear();
            }
        }

        _digRaidCasualties.RemoveAll(loss => now.Value - loss.Tick.Value > DigRaidMemoryTicks);
        HashSet<TilePos> fallen = [];
        TilePos? exposedMark = null;
        bool seenCasualty = false;
        foreach (PlayerVisibleThing worker in observation.Things)
        {
            if (worker.Kind != PlayerThingKind.Creature || worker.Owner != self
                || worker.CreatureType is not CreatureTypeId type || !_options.IsWorker(type))
            {
                continue;
            }
            if (PlayerActionRoutines.IsDown(worker))
            {
                if (fallen.Add(worker.Tile) && !_visibleFallenWorkers.Contains(worker.Tile)
                    && ExposedDigMark(observation, enemies, worker.Tile) is TilePos mark)
                {
                    RecordDigCasualty(observation, enemies, mark);
                    seenCasualty = true;
                }
            }
            else if (exposedMark is null)
            {
                exposedMark = ExposedDigMark(observation, enemies, worker.Tile);
            }
        }
        _visibleFallenWorkers.Clear();
        _visibleFallenWorkers.UnionWith(fallen);

        // An Imp can disappear between decisions. Count a short-interval drop in the visible worker roster
        // only if both views locate exposed dig work at the same mark and the earlier view showed no collapse.
        int workers = observation.Creatures.Count(creature => _options.IsWorker(creature.Type));
        if (!seenCasualty && fallen.Count == 0 && _previousDigWorkers is { Mark: TilePos previous } before
            && before.Count > workers && now.Value - before.Tick.Value <= _strategy.AdvanceTicks
            && exposedMark is TilePos current && Chebyshev(previous, current) <= DigRaidSiteTiles)
        {
            RecordDigCasualty(observation, enemies, current);
        }
        _previousDigWorkers = (workers, fallen.Count == 0 ? exposedMark : null, now);
    }

    private bool ObserveTrackedDigRaider(PlayerVisibleThing[] enemies)
    {
        if (_trackedDigRaider is not { } last)
        {
            return false;
        }
        PlayerVisibleThing? matched = null;
        int distance = 2;
        foreach (PlayerVisibleThing enemy in enemies)
        {
            int proximity = Chebyshev(enemy.Tile, last.Tile);
            if (enemy.CreatureType == last.Type && proximity < distance)
            {
                matched = enemy;
                distance = proximity;
            }
        }
        if (matched is not PlayerVisibleThing raider)
        {
            return false;
        }
        bool down = PlayerActionRoutines.IsDown(raider);
        _trackedDigRaider = down ? null : (raider.CreatureType, raider.Tile);
        return down;
    }

    private static PlayerVisibleThing? LiveDigRaider(PlayerObservation observation, PlayerVisibleThing[] enemies, TilePos mark)
    {
        PlayerVisibleThing? best = null;
        int distance = DigRaidEnemyTiles + 1;
        foreach (PlayerVisibleThing enemy in enemies)
        {
            int proximity = Chebyshev(enemy.Tile, mark);
            if (proximity < distance && PlayerActionRoutines.IsThreat(observation, enemy))
            {
                best = enemy;
                distance = proximity;
            }
        }
        return best;
    }

    private static TilePos? ExposedDigMark(PlayerObservation observation, PlayerVisibleThing[] enemies, TilePos worker)
    {
        if (!enemies.Any(enemy => Chebyshev(enemy.Tile, worker) <= DigRaidEnemyTiles
            && PlayerActionRoutines.IsThreat(observation, enemy)))
        {
            return null;
        }
        TilePos? best = null;
        int distance = DigRaidSiteTiles + 1;
        PlayerTileGrid grid = observation.Tiles;
        for (int y = worker.Y - DigRaidSiteTiles; y <= worker.Y + DigRaidSiteTiles; y++)
        {
            for (int x = worker.X - DigRaidSiteTiles; x <= worker.X + DigRaidSiteTiles; x++)
            {
                var at = new TilePos(x, y);
                int proximity = Chebyshev(worker, at);
                if (proximity < distance && grid.Contains(at)
                    && (grid[at].Flags & PlayerTileFlags.Tagged) != 0
                    && LiveDigRaider(observation, enemies, at) is not null)
                {
                    best = at;
                    distance = proximity;
                }
            }
        }
        return best;
    }

    private void RecordDigCasualty(PlayerObservation observation, PlayerVisibleThing[] enemies, TilePos mark)
    {
        if (_digRaidMark is not null)
        {
            return;
        }
        _digRaidCasualties.Add((mark, observation.Stamp.Tick));
        if (_digRaidCasualties.Count(loss => Chebyshev(loss.Mark, mark) <= DigRaidSiteTiles) >= DigRaidCasualties
            && LiveDigRaider(observation, enemies, mark) is PlayerVisibleThing raider)
        {
            _digRaidMark = mark;
            _digRaidEnemy = raider.Tile;
            _trackedDigRaider = (raider.CreatureType, raider.Tile);
        }
    }

    private bool DigRaidPaused(TilePos at)
    {
        return _digRaidMark is TilePos mark && Chebyshev(at, mark) <= DigRaidSiteTiles;
    }

    private bool PauseRaidedDig(PlayerObservation observation, List<PlayerAction> actions)
    {
        if (_digRaidMark is not TilePos site || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0)
        {
            return false;
        }
        bool ordered = actions.RemoveAll(action => action is PlayerAction.TagArea { Untag: false } tag
            && RaidIntersectsMark(site, tag)) > 0;
        if (ordered && _site is Site open && open.Since == observation.Stamp.Tick
            && RaidIntersectsMark(site, new PlayerAction.TagArea(open.Corner,
                new TilePos(open.Corner.X + open.Side - 1, open.Corner.Y + open.Side - 1))))
        {
            _site = null;
        }
        PlayerTileGrid grid = observation.Tiles;
        for (int y = site.Y - DigRaidSiteTiles; y <= site.Y + DigRaidSiteTiles; y++)
        {
            for (int x = site.X - DigRaidSiteTiles; x <= site.X + DigRaidSiteTiles; x++)
            {
                var at = new TilePos(x, y);
                if (Fits(actions, 1) && grid.Contains(at) && (grid[at].Flags & PlayerTileFlags.Tagged) != 0)
                {
                    actions.Add(new PlayerAction.TagArea(at, at, Untag: true));
                    ordered = true;
                }
            }
        }
        return ordered;
    }

    private static bool RaidIntersectsMark(TilePos site, PlayerAction.TagArea mark)
    {
        return Math.Min(mark.From.X, mark.To.X) <= site.X + DigRaidSiteTiles
            && Math.Max(mark.From.X, mark.To.X) >= site.X - DigRaidSiteTiles
            && Math.Min(mark.From.Y, mark.To.Y) <= site.Y + DigRaidSiteTiles
            && Math.Max(mark.From.Y, mark.To.Y) >= site.Y - DigRaidSiteTiles;
    }

    private bool SendDigRaidParty(PlayerObservation observation, List<PlayerAction> actions)
    {
        int count = _strategy.AssaultParty;
        GameTick now = observation.Stamp.Tick;
        if (_digRaidEnemy is not TilePos enemy || count <= 0 || !Fits(actions, count)
            || (observation.Offers.Actions & PlayerActionKinds.PickUp) == 0
            || _digRaidSent is GameTick sent && now.Value - sent.Value < AssaultRetryTicks
            || SafeDefenceLanding(observation, enemy) is not TilePos landing || Chebyshev(landing, enemy) > DigRaidEnemyTiles + 1)
        {
            return false;
        }

        PlayerVisibleThing[] fit = [.. observation.Things
            .Where(thing => thing.Kind == PlayerThingKind.Creature && thing.Owner == observation.Stamp.Player
                && thing.CreatureType is CreatureTypeId type && !_options.IsWorker(type)
                && _options.StyleOf(type) != FightStyle.NonFighter && !AtRoadPost(thing.Tile)
                && (thing.Actions & PlayerThingActions.PickUp) != 0
                && observation.Creatures.Any(creature => creature.Handle == thing.Handle && creature.FlowerKnown && creature.Petals >= 5
                    && !creature.Hungry && creature.Mood is null or PlayerCreatureMood.Happy)
                && !PlayerActionRoutines.ThreatNear(observation, thing.Tile, _options.EngagedTiles))
            .OrderByDescending(thing => thing.Level).Take(count)];
        if (fit.Length != count)
        {
            return false;
        }
        foreach (PlayerVisibleThing fighter in fit)
        {
            actions.Add(new PlayerAction.PickUp(fighter.Handle));
        }
        _digRaidSent = now;
        _digRaidPartyInHand = count;
        Note($"lift {count} fit fighters against the dig raid at {enemy}");
        return true;
    }

    private bool DropDigRaidParty(PlayerObservation observation, List<PlayerAction> actions)
    {
        if (_digRaidPartyInHand == 0)
        {
            return false;
        }
        if (observation.HandCount == 0)
        {
            _digRaidPartyInHand = 0;
            return false;
        }
        if (!Fits(actions, observation.HandCount) || (observation.Offers.Actions & PlayerActionKinds.DropAt) == 0)
        {
            return false;
        }
        TilePos? landing = _digRaidEnemy is TilePos enemy && observation.HandCount == _digRaidPartyInHand
            ? SafeDefenceLanding(observation, enemy) : null;
        bool responding = landing is TilePos front && _digRaidEnemy is TilePos foe && Chebyshev(front, foe) <= DigRaidEnemyTiles + 1;
        if (!responding)
        {
            landing = SafeDefenceLanding(observation, PlayerActionRoutines.Home(observation));
        }
        if (landing is not TilePos at)
        {
            return false;
        }
        for (int i = 0; i < observation.HandCount; i++)
        {
            actions.Add(new PlayerAction.DropAt(at));
        }
        _digRaidPartyInHand = 0;
        _lastDrop = (at, observation.HandCount);
        _lastDropTick = observation.Stamp.Tick;
        Note(responding ? $"drop the dig raid party at {at}" : $"return the dig raid party to safe ground at {at}");
        return true;
    }
}
