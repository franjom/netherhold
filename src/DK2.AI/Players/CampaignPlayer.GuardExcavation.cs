// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    // R82, this player's tuning: keep a handover close, limit the extra work, and yield to the castle wave.
    private const int GuardEarthWalk = 8;
    private const int GuardEarthCostLimit = 40;
    private const int GuardExcavationTicks = 400;
    private const int GuardEarthMarksLimit = 3;

    private readonly record struct GuardExcavation(GuardBase Site, GameTick Started);
    private GuardExcavation? _guardExcavation;
    private TilePos? _guardExcavationAbandonedAt;
    private readonly HashSet<TilePos> _guardExcavationMarks = [];

    private void PlanGuardExcavation(PlayerObservation observation, TilePos post)
    {
        if (_guardExcavation is not null || _guardExcavationAbandonedAt == post)
        {
            return;
        }
        if (GuardExcavationMustYield(observation) || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0)
        {
            NoteMore($"guard base at {post}: excavation is unavailable or the castle push takes priority");
            return;
        }
        if (Price(observation, RoomTypeId.Hatchery) is not long foodPrice || Price(observation, RoomTypeId.Lair) is not long bedPrice
            || observation.Gold.Value - (foodPrice + bedPrice) * GuardBaseSide * GuardBaseSide < GoldNeed(observation))
        {
            NoteMore($"guard base at {post}: both room offers and their cost above payday are needed before excavation");
            return;
        }
        var walks = new Dictionary<TilePos, int>();
        foreach ((TilePos anchor, int walk) in GuardExcavationWalk(observation, post, GuardEarthWalk))
        {
            for (int dy = -GuardBaseSide; dy <= 1; dy++)
            {
                for (int dx = -GuardBaseSide; dx <= 1; dx++)
                {
                    var corner = new TilePos(anchor.X + dx, anchor.Y + dy);
                    int approach = SquareApproach(anchor, corner);
                    if (approach > 1 || walk + approach > GuardEarthWalk)
                    {
                        continue;
                    }
                    walks[corner] = Math.Min(walks.GetValueOrDefault(corner, int.MaxValue), walk + approach);
                }
            }
        }

        var costs = new Dictionary<TilePos, (int Hatchery, int Lair)>();
        foreach ((TilePos corner, int walk) in walks)
        {
            int earth = GuardSquareEarthCost(observation, corner);
            int score = earth == int.MaxValue ? earth : earth + walk;
            costs.Add(corner, (GuardSquareBuilt(observation, corner, RoomTypeId.Hatchery) ? walk : score,
                GuardSquareBuilt(observation, corner, RoomTypeId.Lair) ? walk : score));
        }

        int best = int.MaxValue;
        GuardBase? site = null;
        foreach ((TilePos hatchery, (int food, int _)) in costs)
        {
            if (food >= best)
            {
                continue;
            }
            foreach ((TilePos lair, (int _, int bed)) in costs)
            {
                int separation = ClosedLayout ? GuardBaseSide + 1 : GuardBaseSide;
                if (bed >= best - food || Math.Abs(hatchery.X - lair.X) < separation && Math.Abs(hatchery.Y - lair.Y) < separation
                    || ClosedLayout && (!TryGuardPartnerSite(observation, RoomTypeId.Hatchery, hatchery, out Site foodSite)
                    || !TryGuardPartnerSite(observation, RoomTypeId.Lair, lair, out Site bedSite)
                    || foodSite.Connector.Any(at => (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0
                        && (InsideRoom(at, bedSite) || OnRoomRing(at, bedSite) && at != bedSite.Entrance))
                    || bedSite.Connector.Any(at => (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0
                        && (InsideRoom(at, foodSite) || OnRoomRing(at, foodSite) && at != foodSite.Entrance))))
                {
                    continue;
                }
                best = food + bed;
                site = new GuardBase(post, hatchery, lair);
            }
        }
        if (site is not GuardBase plan || best > GuardEarthCostLimit)
        {
            string why = site is null ? "no safe reachable pair of room sites"
                : $"the best digging and walk cost {best} exceeds {GuardEarthCostLimit}";
            NoteMore($"guard base at {post}: {why}");
            return;
        }
        _guardBase = plan;
        if (ClosedLayout && !GuardSquareBuilt(observation, plan.Hatchery, RoomTypeId.Hatchery) && TryCreateWalledSite(observation, RoomTypeId.Hatchery, plan.Hatchery, GuardBaseSide, GuardBaseSide, ReservedRoom(RoomTypeId.Hatchery, plan.Hatchery), out Site foodRoom)) { ReserveRoom(foodRoom); }
        if (ClosedLayout && !GuardSquareBuilt(observation, plan.Lair, RoomTypeId.Lair) && TryCreateWalledSite(observation, RoomTypeId.Lair, plan.Lair, GuardBaseSide, GuardBaseSide, ReservedRoom(RoomTypeId.Lair, plan.Lair), out Site bedRoom)) { ReserveRoom(bedRoom); }
        _guardExcavation = new GuardExcavation(plan, observation.Stamp.Tick);
        _guardRoomOrdered = null;
        NoteMore($"excavate a guard base at {post}: Hatchery {plan.Hatchery}, Lair {plan.Lair}, digging and walk cost {best}");
    }

    private bool TryGuardPartnerSite(PlayerObservation observation, RoomTypeId room, TilePos corner, out Site site)
    {
        if (GuardSquareBuilt(observation, corner, room))
        {
            site = new Site(room, corner, GuardBaseSide, observation.Stamp.Tick);
            return true;
        }
        return TryCreateWalledSite(observation, room, corner, GuardBaseSide, GuardBaseSide, ReservedRoom(room, corner), out site);
    }

    private static int SquareApproach(TilePos anchor, TilePos corner)
    {
        TilePos end = GuardSquareEnd(corner);
        return Math.Abs(anchor.X - Math.Clamp(anchor.X, corner.X, end.X))
            + Math.Abs(anchor.Y - Math.Clamp(anchor.Y, corner.Y, end.Y));
    }

    private int GuardSquareEarthCost(PlayerObservation observation, TilePos corner)
    {
        IEnumerable<TilePos> tiles = GuardSquare(corner);
        if (ClosedLayout)
        {
            if (!TryCreateWalledSite(observation, RoomTypeId.Hatchery, corner, GuardBaseSide, GuardBaseSide, null, out Site site)) { return int.MaxValue; }
            tiles = tiles.Concat(site.Connector).Distinct();
        }
        int cost = 0;
        foreach (TilePos at in tiles)
        {
            if (!GuardEarthSiteTile(observation, at))
            {
                return int.MaxValue;
            }
            PlayerTile tile = observation.Tiles[at];
            if (!PlayerActionRoutines.IsOwnFloor(tile, observation.Stamp.Player))
            {
                cost += TakeTerrainTravelCost(tile, observation.Stamp.Player);
            }
        }
        return cost;
    }

    private bool GuardEarthSiteTile(PlayerObservation observation, TilePos at)
    {
        if (!observation.Tiles.Contains(at) || AtRoadPost(at) || RoadCastleClosed(at) || _covered.Contains(at) || DigRaidPaused(at))
        {
            return false;
        }
        PlayerTile tile = observation.Tiles[at];
        return tile.IsKnown && tile.Room == default && !PlayerTrapRoutines.IsEnemyGround(tile, observation.Stamp.Player)
            && (tile.Flags & (PlayerTileFlags.GoldSeam | PlayerTileFlags.Water | PlayerTileFlags.Lava | PlayerTileFlags.OwnTrap)) == 0
            && ((tile.Flags & PlayerTileFlags.Solid) == 0
                || (tile.Flags & PlayerTileFlags.Diggable) != 0 && tile.Owner != observation.Stamp.Player)
            && !PlayerActionRoutines.ThreatNear(observation, at, DefenceLandingClearanceTiles);
    }

    private bool WorkGuardExcavation(PlayerObservation observation, List<PlayerAction> actions)
    {
        _guardExcavationMarks.RemoveWhere(at => (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) == 0);
        if (_guardExcavation is not GuardExcavation work)
        {
            if (_guardExcavationMarks.Count == 0 || !Fits(actions, 1)
                || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0)
            {
                return false;
            }
            TilePos mark = _guardExcavationMarks.OrderBy(t => t.Y).ThenBy(t => t.X).First();
            actions.Add(new PlayerAction.TagArea(mark, mark, Untag: true));
            Note($"clear abandoned guard base excavation at {mark}");
            return true;
        }

        GuardBase plan = work.Site;
        bool hatchery = GuardSquareBuilt(observation, plan.Hatchery, RoomTypeId.Hatchery);
        bool lair = GuardSquareBuilt(observation, plan.Lair, RoomTypeId.Lair);
        if (hatchery && lair)
        {
            _guardExcavation = null;
            Note($"guard base ready at {plan.Post}: Hatchery {plan.Hatchery}, Lair {plan.Lair}");
            return false;
        }
        if (RoadPost != plan.Post || !RoadPostOwned(observation, plan.Post) || GuardExcavationMustYield(observation)
            || observation.Stamp.Tick.Value - work.Started.Value >= GuardExcavationTicks)
        {
            _guardExcavation = null;
            _guardBase = null;
            _guardExcavationAbandonedAt = plan.Post;
            Note($"abandon guard base excavation at {plan.Post}: castle push or work window ended");
            return false;
        }

        if (_guardRoomOrdered is { Room: var pending, Tick: var ordered }
            && observation.Stamp.Tick.Value - ordered.Value < GuardRoomBuildTicks
            && (pending == RoomTypeId.Hatchery ? !hatchery : !lair))
        {
            return false;
        }
        if ((hatchery || CanUseGuardSquare(observation, plan.Hatchery, RoomTypeId.Hatchery))
            && (lair || CanUseGuardSquare(observation, plan.Lair, RoomTypeId.Lair)))
        {
            return BuyGuardBaseRoom(observation, actions, plan, hatchery, lair);
        }

        if (_guardExcavationMarks.Count >= GuardEarthMarksLimit || !Fits(actions, 1)
            || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0)
        {
            return false;
        }
        HashSet<TilePos> reached = [.. GuardExcavationWalk(observation, plan.Post, GuardEarthWalk + GuardBaseSide * 2)
            .Select(step => step.Tile)];
        IEnumerable<TilePos> tiles = GuardSquare(plan.Hatchery).Concat(GuardSquare(plan.Lair));
        if (ClosedLayout)
        {
            IEnumerable<TilePos> connectors = _roomReservations.Where(site => site.Corner == plan.Hatchery || site.Corner == plan.Lair)
                .SelectMany(site => site.Connector);
            tiles = connectors.Concat(tiles).Distinct();
        }
        foreach (TilePos at in tiles)
        {
            if (!GuardEarthSiteTile(observation, at)
                || (observation.Tiles[at].Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Tagged)) != PlayerTileFlags.Solid
                || actions.Contains(new PlayerAction.TagArea(at, at)) || !HasGuardEarthFace(reached, at))
            {
                continue;
            }
            if (!MarkForPurpose(observation, actions, at, at, new DigPurpose(DigPurposeKind.GuardRoomSite, plan.Post))) { continue; }
            _guardExcavationMarks.Add(at);
            Note($"guard base excavation: mark earth at {at} for {plan.Post}");
            return true;
        }
        return false;
    }

    private bool GuardExcavationMustYield(PlayerObservation observation)
    {
        return _strategy.Dig == DigMode.Off || ClosedLayout && _strategy.Sites == RoomSites.None || _attackApproach || _attackGathering || _roadOpened || CastleTargetInFlight(observation);
    }

    private IEnumerable<(TilePos Tile, int Distance)> GuardExcavationWalk(PlayerObservation observation, TilePos post, int steps)
    {
        return GuardPaths(observation, post, steps, ownOnly: true,
            safe: at => IsSafeDefenceLanding(observation, at, allowsRoom: true));
    }

    private static bool HasGuardEarthFace(HashSet<TilePos> reached, TilePos at)
    {
        return reached.Contains(new TilePos(at.X - 1, at.Y)) || reached.Contains(new TilePos(at.X + 1, at.Y))
            || reached.Contains(new TilePos(at.X, at.Y - 1)) || reached.Contains(new TilePos(at.X, at.Y + 1));
    }

    private int GuardSiteMarks(PlayerObservation observation)
    {
        return _guardExcavationMarks.Count(at => (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0
            && !(_site is Site ordinary && at.X >= ordinary.Corner.X && at.X < ordinary.Corner.X + ordinary.Width
                && at.Y >= ordinary.Corner.Y && at.Y < ordinary.Corner.Y + ordinary.Height));
    }
}
