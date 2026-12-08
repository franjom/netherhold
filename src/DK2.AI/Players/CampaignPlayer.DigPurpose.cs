// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private enum DigPurposeKind { RoomSite, GuardRoomSite, TakeConnector, PlanConnector, GoldFront, GoldSurvey, GoldSeam, ScoutTunnel, HighlightedWay }

    private readonly record struct DigPurpose
    {
        public DigPurpose(DigPurposeKind kind, TilePos target, RoomTypeId room = default)
        {
            Kind = kind;
            Target = target;
            Room = room;
        }

        public DigPurposeKind Kind { get; }
        public TilePos Target { get; }
        public RoomTypeId Room { get; }
        public string Name
        {
            get
            {
                return Kind switch
                {
                    DigPurposeKind.RoomSite => $"{Room} room site",
                    DigPurposeKind.GuardRoomSite => "guard room site",
                    DigPurposeKind.TakeConnector => "take connector",
                    DigPurposeKind.PlanConnector => "plan connector",
                    DigPurposeKind.GoldFront => "gold front tunnel",
                    DigPurposeKind.GoldSeam => "gold seam",
                    DigPurposeKind.GoldSurvey => "gold survey tunnel",
                    DigPurposeKind.HighlightedWay => "highlighted way",
                    _ => "no-gold scout tunnel",
                };
            }
        }
    }

    private sealed class DigProgress
    {
        public DigProgress(GameTick since)
        {
            Since = since;
        }

        public GameTick Since { get; set; }
        public int Recoveries { get; set; }
        public Dictionary<TilePos, (PlayerTile Tile, HashSet<PlayerActionId> Orders)> Tiles { get; } = [];

        public Dictionary<TilePos, PlayerTile> Route { get; } = [];

        public HashSet<TilePos> Cancelling { get; } = [];
    }

    private readonly Dictionary<PlayerAction.TagArea, (DigPurpose Purpose, IReadOnlyList<TilePos>? Route)> _digCandidates = [];
    private readonly Dictionary<DigPurpose, DigProgress> _digPurposes = [];
    private PlayerObservation? _digObservation;

    private bool MarkForPurpose(PlayerObservation observation, List<PlayerAction> actions,
        TilePos from, TilePos to, DigPurpose purpose, IReadOnlyList<TilePos>? route = null)
    {
        if (!ClosedLayout)
        {
            actions.Add(new PlayerAction.TagArea(from, to));
            return true;
        }

        if (_holdGoldProspecting && purpose.Kind == DigPurposeKind.GoldSurvey) { return false; }
        for (int y = from.Y; y <= to.Y; y++)
        {
            for (int x = from.X; x <= to.X; x++)
            {
                var at = new TilePos(x, y);
                if (StorageHoldsOre(purpose.Kind, observation.Tiles[at]) || !RoomDigAllowed(observation, at, purpose)
                    || purpose.Kind is DigPurposeKind.GoldFront or DigPurposeKind.GoldSurvey or DigPurposeKind.ScoutTunnel
                        && WouldWidenMiningTunnel(observation, at, actions)) { return false; }
            }
        }
        RememberNativeRoomOpening(observation, from, to, purpose);
        var mark = new PlayerAction.TagArea(from, to);
        actions.Add(mark);
        _digCandidates[mark] = (purpose, route);
        _thoughts.Add(new PlayerThought("dig purpose", true, $"{purpose.Name} at {purpose.Target}: mark {from} to {to}"));
        return true;
    }

    /// <summary>Marks <paramref name="tiles"/> (in route order) as few rectangles as it can: each straight run of
    /// neighbouring tiles is one tag, as the owner drags it; a run the admission refuses falls back to its single tiles.
    /// Returns the tiles marked.</summary>
    private List<TilePos> MarkRuns(PlayerObservation observation, List<PlayerAction> actions, IReadOnlyList<TilePos> tiles,
        DigPurpose purpose, IReadOnlyList<TilePos>? route, int limit)
    {
        var marked = new List<TilePos>();
        int index = 0;
        while (index < tiles.Count && marked.Count < limit && Fits(actions, 1))
        {
            int end = index;
            if (end + 1 < tiles.Count)
            {
                int dx = tiles[end + 1].X - tiles[end].X, dy = tiles[end + 1].Y - tiles[end].Y;
                if (Math.Abs(dx) + Math.Abs(dy) == 1)
                {
                    while (end + 1 < tiles.Count && end + 1 - index < limit - marked.Count
                        && tiles[end + 1].X - tiles[end].X == dx && tiles[end + 1].Y - tiles[end].Y == dy) { end++; }
                }
            }
            var from = new TilePos(Math.Min(tiles[index].X, tiles[end].X), Math.Min(tiles[index].Y, tiles[end].Y));
            var to = new TilePos(Math.Max(tiles[index].X, tiles[end].X), Math.Max(tiles[index].Y, tiles[end].Y));
            if (MarkForPurpose(observation, actions, from, to, purpose, route))
            {
                for (int i = index; i <= end; i++) { marked.Add(tiles[i]); }
            }
            else if (end > index)
            {
                for (int i = index; i <= end && Fits(actions, 1); i++)
                {
                    if (MarkForPurpose(observation, actions, tiles[i], tiles[i], purpose, route)) { marked.Add(tiles[i]); }
                }
            }
            index = end + 1;
        }
        return marked;
    }

    private bool StorageHoldsOre(DigPurposeKind kind, PlayerTile tile)
    {
        return _miningStorageFull && IsGold(tile)
            && kind is DigPurposeKind.GoldSeam or DigPurposeKind.GoldFront or DigPurposeKind.GoldSurvey or DigPurposeKind.ScoutTunnel;
    }

    // Only final actions survive the raid filter. Refused/cancelled orders are removed by their action id.
    private void RememberDigOrder(PlayerAction action, PlayerActionId id)
    {
        if (action is not PlayerAction.TagArea mark || _digObservation is not PlayerObservation observation)
        {
            return;
        }
        if (mark.Untag) { return; }
        if (!_digCandidates.TryGetValue(mark, out (DigPurpose Purpose, IReadOnlyList<TilePos>? Route) candidate))
        {
            throw new InvalidOperationException("A campaign dig mark must have a purpose.");
        }
        DigPurpose purpose = candidate.Purpose;
        if (!_digPurposes.TryGetValue(purpose, out DigProgress? pending))
        {
            pending = new DigProgress(observation.Stamp.Tick);
            _digPurposes.Add(purpose, pending);
        }
        for (int y = mark.From.Y; y <= mark.To.Y; y++)
        {
            for (int x = mark.From.X; x <= mark.To.X; x++)
            {
                var at = new TilePos(x, y);
                Remember(at);
            }
        }
        if (candidate.Route is IReadOnlyList<TilePos> route)
        {
            foreach (TilePos at in route) { pending.Route.TryAdd(at, observation.Tiles[at]); }
        }

        void Remember(TilePos at)
        {
            PlayerTile tile = observation.Tiles[at];
            if ((tile.Flags & PlayerTileFlags.Solid) == 0 && tile.Owner == observation.Stamp.Player) { return; }
            if (pending.Tiles.TryGetValue(at, out (PlayerTile Tile, HashSet<PlayerActionId> Orders) known))
            {
                known.Orders.Add(id);
            }
            else
            {
                pending.Tiles.Add(at, (tile, [id]));
            }
        }
    }

    private void LearnDigReceipt(PlayerAction action, PlayerReceipt receipt)
    {
        if (action is not PlayerAction.TagArea { Untag: false }
            || receipt.Status is not (PlayerReceiptStatus.Refused or PlayerReceiptStatus.Cancelled))
        {
            return;
        }
        foreach (DigProgress progress in _digPurposes.Values)
        {
            foreach ((TilePos at, (_, HashSet<PlayerActionId> orders)) in progress.Tiles.ToArray())
            {
                orders.Remove(receipt.Id);
                if (orders.Count == 0)
                {
                    progress.Tiles.Remove(at);
                    progress.Cancelling.Remove(at);
                }
            }
        }
    }

    private static bool HasVisibleGold(PlayerObservation observation)
    {
        PlayerTileGrid grid = observation.Tiles;
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                if (IsGold(grid[new TilePos(x, y)])) { return true; }
            }
        }
        return false;
    }

    private bool PurposeStillWanted(DigPurpose purpose, PlayerObservation observation)
    {
        if (_strategy.Dig == DigMode.Off) { return false; }
        if (purpose.Kind is DigPurposeKind.TakeConnector or DigPurposeKind.PlanConnector
            && WalkableFromOwnFloor(observation.Tiles, observation.Stamp.Player).Contains(purpose.Target))
        {
            return false;
        }
        return purpose.Kind switch
        {
            DigPurposeKind.RoomSite => _site is Site site && site.Corner == purpose.Target && site.Room == purpose.Room
                || ClosedLayout && _plannedRooms.TryGetValue(purpose.Room, out Site planned) && planned.Corner == purpose.Target
                    && planned.SuspendedAt is null && planned.Use != RoomSiteUse.TreasuryGrowth,
            DigPurposeKind.GuardRoomSite => _guardExcavation is GuardExcavation guard && guard.Site.Post == purpose.Target,
            DigPurposeKind.TakeConnector => _routedTake == purpose.Target
                || _digObservation is PlayerObservation current && TakeTarget(current, PlayerActionRoutines.Home(current)) == purpose.Target
                || HighlightedWay(observation).Contains(purpose.Target),
            DigPurposeKind.PlanConnector => _strategy.Dig == DigMode.Toward && _strategy.DigTarget == purpose.Target,
            DigPurposeKind.GoldFront => _miningFronts.Any(front => front.Seam == purpose.Target),
            DigPurposeKind.GoldSurvey => _miningSurvey?.Seam == purpose.Target,
            DigPurposeKind.HighlightedWay => HighlightedWay(observation).Contains(purpose.Target),
            DigPurposeKind.ScoutTunnel => _frontierScoutOrder?.Seam == purpose.Target
                || _watchingFrontierScout && _scout is { Tile: TilePos landing } && Chebyshev(landing, purpose.Target) == 1,
            _ => true,
        };
    }

    /// <summary>The purpose-named marks' upkeep and stall check: drops finished purposes, untags marks no longer wanted,
    /// safe or storable, and counts a recovery when a purpose's route and tiles gain nothing (a tile excavated or
    /// claimed) for the stall window; past the recovery attempts, a limitation naming the purpose.</summary>
    private PlayerDecision? Stalled(PlayerObservation observation, List<PlayerAction> actions)
    {
        foreach ((DigPurpose purpose, DigProgress progress) in _digPurposes.ToArray())
        {
            bool gained = false;
            foreach ((TilePos at, PlayerTile before) in progress.Route.ToArray())
            {
                PlayerTile now = observation.Tiles[at];
                gained |= DigStageProgress(before, now, observation.Stamp.Player);
                progress.Route[at] = now;
            }
            foreach ((TilePos at, (PlayerTile before, HashSet<PlayerActionId> orders)) in progress.Tiles.ToArray())
            {
                PlayerTile now = observation.Tiles[at];
                bool excavated = now.IsKnown && (before.Flags & PlayerTileFlags.Solid) != 0
                    && (now.Flags & PlayerTileFlags.Solid) == 0;
                bool claimed = now.IsKnown && now.Owner == observation.Stamp.Player && before.Owner != now.Owner;
                gained |= excavated || claimed;
                if (now.IsKnown && now.Owner == observation.Stamp.Player && (now.Flags & PlayerTileFlags.Solid) == 0
                    || (before.Flags & PlayerTileFlags.Tagged) != 0 && (now.Flags & PlayerTileFlags.Tagged) == 0 && !excavated
                        && !(progress.Recoveries > 0 && _abandoned.Contains(at)))
                {
                    progress.Tiles.Remove(at);
                }
                else
                {
                    progress.Tiles[at] = (now, orders);
                    if (!DigStageActionable(observation, at)) { progress.Cancelling.Add(at); }
                }
            }
            PlayerTile target = observation.Tiles[purpose.Target];
            bool oreFinished = purpose.Kind is DigPurposeKind.GoldSeam or DigPurposeKind.GoldFront && target.IsKnown
                && (target.Flags & (PlayerTileFlags.Solid | PlayerTileFlags.GoldSeam)) != (PlayerTileFlags.Solid | PlayerTileFlags.GoldSeam);
            bool tunnelFinished = purpose.Kind is DigPurposeKind.ScoutTunnel or DigPurposeKind.GoldSurvey
                && target.IsKnown && (target.Flags & PlayerTileFlags.Solid) == 0;
            if (progress.Tiles.Count == 0 || oreFinished || tunnelFinished)
            {
                _digPurposes.Remove(purpose);
                continue;
            }
            bool wanted = PurposeStillWanted(purpose, observation);
            bool heldForStorage = false;
            bool actionable = false;
            foreach (TilePos at in progress.Tiles.Keys)
            {
                if (!wanted) { progress.Cancelling.Add(at); }
                PlayerTile tile = observation.Tiles[at];
                bool hold = StorageHoldsOre(purpose.Kind, tile);
                heldForStorage |= hold;
                if (hold || progress.Cancelling.Contains(at))
                {
                    var untag = new PlayerAction.TagArea(at, at, Untag: true);
                    if ((observation.Offers.Actions & PlayerActionKinds.TagArea) != 0
                        && Fits(actions, 1) && (tile.Flags & PlayerTileFlags.Tagged) != 0
                        && (hold || !IsMiningMark(at)) && !actions.Contains(untag))
                    {
                        actions.Add(untag);
                        if (hold) { _thoughts.Add(new PlayerThought("mining", true, $"hold ore at {at} while storage is full")); }
                    }
                }
                else { actionable = true; }
            }
            foreach (TilePos at in progress.Cancelling.ToArray())
            {
                if ((observation.Tiles[at].Flags & PlayerTileFlags.Tagged) == 0)
                {
                    progress.Tiles.Remove(at);
                    progress.Cancelling.Remove(at);
                }
            }
            if (progress.Tiles.Count == 0)
            {
                _digPurposes.Remove(purpose);
                continue;
            }
            if (!actionable)
            {
                if (heldForStorage) { progress.Since = observation.Stamp.Tick; }
                continue;
            }
            if (gained)
            {
                progress.Since = observation.Stamp.Tick;
                progress.Recoveries = 0;
                _abandoned.ExceptWith(progress.Tiles.Keys);
            }
            // R94: a room tagged ahead waits its turn; its stall clock starts when it becomes the room being made.
            if (purpose.Kind == DigPurposeKind.RoomSite && !(_site is Site making && making.Corner == purpose.Target && making.Room == purpose.Room))
            {
                progress.Since = observation.Stamp.Tick;
                continue;
            }
            if (observation.Stamp.Tick.Value - progress.Since.Value < _options.StallWindowTicks)
            {
                continue;
            }
            if (progress.Recoveries >= _options.RecoveryAttempts)
            {
                return PlayerDecision.Limited($"no progress on {purpose.Name} at {purpose.Target} for {_options.StallWindowTicks} ticks "
                    + $"after {progress.Recoveries} recoveries");
            }
            progress.Recoveries++;
            progress.Since = observation.Stamp.Tick;
            foreach (TilePos at in progress.Tiles.Keys)
            {
                if (progress.Cancelling.Contains(at) || StorageHoldsOre(purpose.Kind, observation.Tiles[at])) { continue; }
                if (IsMiningMark(at)) { continue; }
                _abandoned.Add(at);
                if ((observation.Offers.Actions & PlayerActionKinds.TagArea) != 0
                        && Fits(actions, 1) && (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0)
                {
                    var untag = new PlayerAction.TagArea(at, at, Untag: true);
                    actions.Add(untag);
                }
            }
        }
        return null;
    }

    private static bool DigStageProgress(PlayerTile before, PlayerTile now, PlayerId self)
    {
        return now.IsKnown && ((before.Flags & PlayerTileFlags.Solid) != 0 && (now.Flags & PlayerTileFlags.Solid) == 0
            || now.Owner == self && before.Owner != self);
    }

    private bool DigStageActionable(PlayerObservation observation, TilePos at)
    {
        PlayerTile tile = observation.Tiles[at];
        // R89: once the army is ready the highlighted way is dug toward the heroes beside it; that is the fight it opens.
        bool safe = GoldSafe(observation, at) || HighlightedWay(observation).Contains(at);
        if (IsReservedRoomWall(at) || !safe || observation.Doors.Any(door => door.Tile == at)
            || (tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) != 0)
        {
            return false;
        }
        // Producers may legally issue adjacent fog digs; future route cells never enter Tiles.
        if (!tile.IsKnown) { return true; }
        if ((tile.Flags & PlayerTileFlags.Solid) != 0) { return (tile.Flags & PlayerTileFlags.Diggable) != 0; }
        // Natural claiming can continue where a direct hand drop failed.
        return tile.Owner.Value == PlayerIds.Neutral && tile.Room == default
            && (!_unsafeClaimSteps.TryGetValue(at, out (int Failures, GameTick Last) rejected) || rejected.Failures < 2
                || observation.Stamp.Tick.Value - rejected.Last.Value >= UnsafeClaimRetryTicks);
    }

    private int MarkPlanConnector(PlayerObservation observation, List<PlayerAction> actions, ref int remainingMarks)
    {
        if (_strategy.Dig != DigMode.Toward || _strategy.DigTarget is not TilePos goal || !observation.Tiles.Contains(goal)
            || FindTakeRoute(observation, goal, null, [], allowNativeRoomRoot: true) is not TakeRoute route)
        {
            return 0;
        }
        int marked = 0;
        HashSet<TilePos> allowed = [.. Frontier(observation, goal, preferGold: false)];
        foreach (TilePos at in route.Steps.Take(TakeRouteDigAheadTiles))
        {
            PlayerTile tile = observation.Tiles[at];
            if (!tile.IsKnown || RoadCastleClosed(at) || DigRaidPaused(at) || _covered.Contains(at) || _abandoned.Contains(at)
                || observation.Doors.Any(door => door.Tile == at) || (tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) != 0)
            {
                break;
            }
            if ((tile.Flags & PlayerTileFlags.Solid) == 0) { continue; }
            if (!allowed.Contains(at) && (tile.Flags & PlayerTileFlags.Tagged) == 0) { break; }
            if ((tile.Flags & PlayerTileFlags.Diggable) == 0 || remainingMarks <= 0 || !Fits(actions, 1)) { break; }
            if ((tile.Flags & PlayerTileFlags.Tagged) != 0 || actions.Contains(new PlayerAction.TagArea(at, at))) { continue; }
            if (!MarkForPurpose(observation, actions, at, at, new DigPurpose(DigPurposeKind.PlanConnector, goal), route.Steps)) { break; }
            remainingMarks--;
            marked++;
        }
        return marked;
    }
}
