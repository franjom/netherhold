// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private readonly List<Site> _roomReservations = [];
    private GameTick? _lastRoomBuild;
    private readonly HashSet<(RoomTypeId Room, TilePos Corner, int Width, int Height)> _squaresTagged = [];
    private readonly HashSet<(RoomTypeId Room, TilePos At)> _purchasedRoomTiles = [];
    private readonly Dictionary<RoomTypeId, Site> _plannedRooms = [];
    private readonly Dictionary<TilePos, GameTick> _roomRevealSent = [];
    private readonly Dictionary<(RoomTypeId Room, TilePos Corner, TilePos At), DigPurpose> _nativeRoomOpenings = [];
    private const int TreasuryIncomeSampleTicks = 40;
    private const int TreasuryGrowthLeadTicks = 320;

    private static int[,] RoomTileSums(PlayerObservation observation, Func<TilePos, bool> includes)
    {
        int[,] sums = new int[observation.Tiles.Width + 1, observation.Tiles.Height + 1];
        for (int y = 0; y < observation.Tiles.Height; y++)
        {
            for (int x = 0; x < observation.Tiles.Width; x++)
            {
                sums[x + 1, y + 1] = sums[x, y + 1] + sums[x + 1, y] - sums[x, y] + (includes(new TilePos(x, y)) ? 1 : 0);
            }
        }
        return sums;
    }

    private static int RoomTileCount(int[,] sums, TilePos corner, int width, int height)
    {
        return sums[corner.X + width, corner.Y + height] - sums[corner.X, corner.Y + height]
            - sums[corner.X + width, corner.Y] + sums[corner.X, corner.Y];
    }

    private bool InvalidRoomRingTile(PlayerObservation observation, TilePos at)
    {
        PlayerTile tile = observation.Tiles[at];
        return !tile.IsKnown || (tile.Flags & PlayerTileFlags.GoldSeam) != 0
            || (tile.Flags & PlayerTileFlags.Solid) != 0 && (tile.Flags & PlayerTileFlags.Tagged) != 0 && !CommittedRingWork(at)
            || (tile.Flags & PlayerTileFlags.Solid) == 0 && (!PlayerActionRoutines.IsOwnFloor(tile, observation.Stamp.Player) || tile.Room != default);
    }

    private bool CommittedRingWork(TilePos at)
    {
        return _miningFronts.Any(front => front.Path.Contains(at))
            || _miningSurvey is GoldApproach survey && survey.Path.Contains(at)
            || _digCandidates.Keys.Any(mark => at.X >= mark.From.X && at.X <= mark.To.X && at.Y >= mark.From.Y && at.Y <= mark.To.Y);
    }

    private void ObserveRoomReservations(PlayerObservation observation)
    {
        _purchasedRoomTiles.RemoveWhere(purchased => observation.Tiles[purchased.At] is { IsKnown: true } tile
            && (tile.Owner != observation.Stamp.Player || tile.Room != purchased.Room));
        foreach ((RoomTypeId room, Site site) in _plannedRooms.ToArray())
        {
            if (!RoomIntentWanted(observation, site) || Owns(observation, room) && !site.Growth && site.SuspendedAt is null && site.Use != RoomSiteUse.TreasuryGrowth
                || Price(observation, room) is null || !RoomPlanValid(observation, site, ignoreSafety: true))
            {
                _plannedRooms.Remove(room);
                _roomReservations.RemoveAll(reservation => reservation.Room == room && reservation.Corner == site.Corner);
            }
        }
        _roomReservations.RemoveAll(site => !ReservationInFlight(observation, site)
            && !RectangleCovers(observation, site.Corner, site.Width, site.Height, site.Room));
        var kinds = new HashSet<RoomTypeId>();
        for (int y = 0; y < observation.Tiles.Height; y++)
        {
            for (int x = 0; x < observation.Tiles.Width; x++)
            {
                PlayerTile tile = observation.Tiles[new TilePos(x, y)];
                if (tile.IsKnown && tile.Owner == observation.Stamp.Player && tile.Room != default) { kinds.Add(tile.Room); }
            }
        }
        foreach (RoomTypeId room in kinds.OrderBy(value => value))
        {
            if (room is RoomTypeId.WoodenBridge or RoomTypeId.StoneBridge) { continue; }
            foreach (Site observed in ObservedRoomRectangles(observation, room))
            {
                int reserved = _roomReservations.FindIndex(site => site.Room == room && RoomInterior(observed).Any(at => InsideRoom(at, site)));
                if (reserved >= 0)
                {
                    Site held = _roomReservations[reserved];
                    if (held.ObservedExisting)
                    {
                        _roomReservations[reserved] = held with { ExistingOpenings = [.. held.ExistingOpenings.Concat(RoomRing(held).Where(at => observation.Tiles.Contains(at)
                            && observation.Tiles[at].IsKnown && (observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0)).Distinct()] };
                    }
                    continue;
                }
                TilePos[] openings = [.. RoomRing(observed).Where(at => observation.Tiles.Contains(at) && observation.Tiles[at].IsKnown
                    && (observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0)];
                bool purchased = RoomInterior(observed).Any(at => _purchasedRoomTiles.Contains((room, at)));
                _roomReservations.Add(observed with { ObservedExisting = !purchased, Entrance = openings.FirstOrDefault(), ExistingOpenings = openings });
            }
        }
    }

    private void RememberPurchasedRoom(RoomTypeId room, PendingRoom pending, GameTick tick)
    {
        var purchased = new Site(room, pending.Corner, pending.Width, tick) { Height = pending.Height };
        foreach (TilePos at in RoomInterior(purchased)) { _purchasedRoomTiles.Add((room, at)); }
    }

    private bool RoomIntentWanted(PlayerObservation observation, Site site)
    {
        return site.Use switch
        {
            RoomSiteUse.Required => _strategy.Rooms.Contains(site.Room),
            RoomSiteUse.Extra => _strategy.ExtraRooms.Contains(site.Room),
            RoomSiteUse.TreasuryGrowth => _strategy.Rooms.Contains(RoomTypeId.Treasury) && Owns(observation, RoomTypeId.Treasury)
                && (site.WorkStarted || observation.Stamp.Tick.Value - site.Since.Value <= TreasuryGrowthLeadTicks || TreasuryGrowthNeeded(observation)),
            RoomSiteUse.Road => RoadPost is TilePos post && InsideRoom(post, site),
            RoomSiteUse.Recruiting => _strategy.RecruitGold > 0 && _options.Knowledge.Room(site.Room) is { CapsCreatures: true }
                && (site.WorkStarted || Summary(observation, RoomTypeId.Portal) is PlayerRoomSummary portal
                    && (portal.Capacity <= 0 || NonWorkers(observation) - (_placedNonWorkers ?? 0) < portal.Capacity)
                    && observation.Stamp.Tick.Value - _lastArrival.Value >= RecruitWaitTicks
                    && RecruitingBudgetReady(observation, _strategy.GoldBudget == 1 ? GoldNeed(observation) : 0)),
            _ => false,
        };
    }

    private bool ReservationInFlight(PlayerObservation observation, Site site)
    {
        return _site is Site active && active.Room == site.Room && active.Corner == site.Corner
            || _plannedRooms.TryGetValue(site.Room, out Site planned) && planned.Corner == site.Corner
            || _pendingRooms.TryGetValue(site.Room, out PendingRoom pending) && pending.Corner == site.Corner
            || _repairs.TryGetValue(site.Room, out Repair repair) && repair.Corner == site.Corner
            || _guardExcavation is GuardExcavation guard && (guard.Site.Hatchery == site.Corner || guard.Site.Lair == site.Corner)
            || _guardRoomOrdered is { Room: var room, From: var corner, Tick: var tick }
                && room == site.Room && corner == site.Corner && observation.Stamp.Tick.Value - tick.Value < GuardRoomBuildTicks;
    }

    private void PlanRemainingRequiredRooms(PlayerObservation observation, TilePos home, RoomTypeId active)
    {
        if (active != RoomTypeId.Treasury) { PlanTreasuryGrowth(observation, home); }
        foreach (RoomTypeId room in _strategy.Rooms)
        {
            if (room == active || Owns(observation, room) || _plannedRooms.ContainsKey(room) || Price(observation, room) is null) { continue; }
            if (ChooseRoomSite(observation, home, room, grow: false) is not Site site) { continue; }
            _plannedRooms.Add(room, site);
            ReserveRoom(site);
            NoteMore($"reserve future {room} {site.Width}x{site.Height} at {site.Corner}, entrance {site.Entrance}");
        }
    }

    private void PlanTreasuryGrowth(PlayerObservation observation, TilePos home)
    {
        const RoomTypeId room = RoomTypeId.Treasury;
        if (_plannedRooms.ContainsKey(room) || !_strategy.Rooms.Contains(room) || !Owns(observation, room) || Short(observation)
            || _options.Knowledge.Room(room) is not { Rectangles.Count: > 0 } || Price(observation, room) is not long price
            || !TreasuryGrowthNeeded(observation)) { return; }
        Site? selected = ChooseRoomSite(observation, home, room, grow: true) ?? ChooseRoomSite(observation, home, room, grow: false);
        long keep = _strategy.GoldBudget == 1 ? GoldNeed(observation) : 0;
        if (selected is not Site site || price * RoomInterior(site).Count(at => observation.Tiles[at].Room != room) > observation.Gold.Value - keep) { return; }
        site = site with { Use = RoomSiteUse.TreasuryGrowth };
        _plannedRooms.Add(room, site);
        ReserveRoom(site);
        NoteMore($"reserve future Treasury {site.Width}x{site.Height} at {site.Corner}, entrance {site.Entrance}");
    }

    private bool TreasuryGrowthNeeded(PlayerObservation observation)
    {
        (long capacity, long projected) = TreasuryGrowthEstimate(observation);
        return TreasuryGrowthNeeded(capacity, projected);
    }

    private bool TreasuryGrowthNeeded(long capacity, long projected)
    {
        return capacity > 0 && projected * 100 >= capacity * _strategy.TreasuryFullPercent;
    }

    private (long Capacity, long ProjectedGold) TreasuryGrowthEstimate(PlayerObservation observation)
    {
        PlayerRoomSummary? treasury = Summary(observation, RoomTypeId.Treasury);
        long storage = TreasuryStorageCapacity(observation, treasury);
        long gold = observation.Gold.Value;
        if (storage == 0) { return (0, gold); }
        long heart = Owns(observation, RoomTypeId.DungeonHeart) ? _options.HeartGold ?? 0 : 0;
        long capacity = storage + heart;
        if (treasury is { Capacity: > 0 } full && full.Used >= full.Capacity) { return (capacity, Math.Max(gold, capacity)); }
        if (!_miningCash.TryPeek(out (long Tick, int Gold, int TreasuryUsed, int TreasuryCapacity) before)) { return (capacity, gold); }
        long elapsed = observation.Stamp.Tick.Value - before.Tick;
        if (elapsed is < TreasuryIncomeSampleTicks or > MiningCashWindowTicks) { return (capacity, gold); }
        // Treasury deposits can stay positive while spending reduces the combined balance.
        long incoming = Math.Max(0, gold - before.Gold) * TreasuryGrowthLeadTicks / elapsed;
        long projected = Math.Min(capacity, gold + incoming);
        if (treasury is { Capacity: > 0 } filled && filled.Capacity == before.TreasuryCapacity && filled.Used > before.TreasuryUsed)
        {
            long deposits = (long)(filled.Used - before.TreasuryUsed) * TreasuryGrowthLeadTicks / elapsed;
            projected = Math.Max(projected, heart + Math.Min(storage, filled.Used + deposits));
        }
        return (capacity, Math.Max(gold, projected));
    }

    private long TreasuryStorageCapacity(PlayerObservation observation, PlayerRoomSummary? treasury)
    {
        return treasury is { Capacity: > 0 } known ? known.Capacity
            : (long)OwnedTiles(observation, RoomTypeId.Treasury) * (_options.GoldPerTreasuryTile ?? 0);
    }

    private Site? ReservedRoom(RoomTypeId room, TilePos corner)
    {
        foreach (Site site in _roomReservations)
        {
            if (site.Room == room && site.Corner == corner) { return site; }
        }
        return null;
    }

    private static bool RectangleCovers(PlayerObservation observation, TilePos corner, int width, int height, RoomTypeId room)
    {
        return MissingRectangleTiles(observation, corner, width, height, room) == 0;
    }

    private static int MissingRectangleTiles(PlayerObservation observation, TilePos corner, int width, int height, RoomTypeId room)
    {
        int missing = 0;
        var rectangle = new Site(room, corner, width, observation.Stamp.Tick) { Width = width, Height = height };
        foreach (TilePos at in RoomInterior(rectangle))
        {
            if (!observation.Tiles.Contains(at)) { return -1; }
            PlayerTile tile = observation.Tiles[at];
            if (!PlayerActionRoutines.IsOwnFloor(tile, observation.Stamp.Player) || tile.Room != default && tile.Room != room) { return -1; }
            if (tile.Room != room) { missing++; }
        }
        return missing;
    }

    private static TilePos SiteEnd(Site site)
    {
        return new TilePos(site.Corner.X + site.Width - 1, site.Corner.Y + site.Height - 1);
    }

    private static bool InsideRoom(TilePos at, Site site)
    {
        return at.X >= site.Corner.X && at.X < site.Corner.X + site.Width
            && at.Y >= site.Corner.Y && at.Y < site.Corner.Y + site.Height;
    }

    private static bool OccludedRoomCorner(PlayerObservation observation, Site site, TilePos at)
    {
        bool outsideX = at.X == site.Corner.X - 1 || at.X == site.Corner.X + site.Width;
        bool outsideY = at.Y == site.Corner.Y - 1 || at.Y == site.Corner.Y + site.Height;
        if (!outsideX || !outsideY || !observation.Tiles.Contains(at) || observation.Tiles[at].IsKnown) { return false; }
        var horizontalWall = new TilePos(at.X < site.Corner.X ? at.X + 1 : at.X - 1, at.Y);
        var verticalWall = new TilePos(at.X, at.Y < site.Corner.Y ? at.Y + 1 : at.Y - 1);
        return KeptWall(horizontalWall) && KeptWall(verticalWall);

        bool KeptWall(TilePos wall)
        {
            PlayerTile tile = observation.Tiles[wall];
            return tile.IsKnown && (tile.Flags & (PlayerTileFlags.Solid | PlayerTileFlags.GoldSeam)) == PlayerTileFlags.Solid;
        }
    }

    private bool RoomOpening(TilePos at, Site site)
    {
        return at == site.Entrance || site.ExistingOpenings.Contains(at)
            || _nativeRoomOpenings.TryGetValue((site.Room, site.Corner, at), out DigPurpose purpose)
                && (_digPurposes.TryGetValue(purpose, out DigProgress? progress) && progress.Tiles.ContainsKey(at) && !progress.Cancelling.Contains(at)
                    || _digCandidates.Any(candidate => candidate.Value.Purpose == purpose && at.X >= candidate.Key.From.X && at.X <= candidate.Key.To.X
                        && at.Y >= candidate.Key.From.Y && at.Y <= candidate.Key.To.Y))
            || AdditionalRoomOpening(at, site) && _roomReservations.Any(neighbor => (neighbor.Room != site.Room || neighbor.Corner != site.Corner)
                && neighbor.Entrance == at && neighbor.Connector.Contains(at));
    }

    private static bool AdditionalRoomOpening(TilePos at, Site site)
    {
        bool horizontal = at.Y == site.Corner.Y - 1 || at.Y == site.Corner.Y + site.Height;
        bool vertical = at.X == site.Corner.X - 1 || at.X == site.Corner.X + site.Width;
        return OnRoomRing(at, site) && horizontal != vertical
            && Chebyshev(at, site.Entrance) > 1
            && !site.ExistingOpenings.Any(opening => Chebyshev(at, opening) <= 1);
    }

    private static bool OnRoomRing(TilePos at, Site site)
    {
        return at.X >= site.Corner.X - 1 && at.X <= site.Corner.X + site.Width
            && at.Y >= site.Corner.Y - 1 && at.Y <= site.Corner.Y + site.Height
            && !InsideRoom(at, site);
    }

    private static IEnumerable<TilePos> RoomInterior(Site site)
    {
        for (int y = site.Corner.Y; y < site.Corner.Y + site.Height; y++)
        {
            for (int x = site.Corner.X; x < site.Corner.X + site.Width; x++) { yield return new TilePos(x, y); }
        }
    }

    private static IEnumerable<TilePos> RoomRing(Site site)
    {
        for (int y = site.Corner.Y - 1; y <= site.Corner.Y + site.Height; y++)
        {
            for (int x = site.Corner.X - 1; x <= site.Corner.X + site.Width; x++)
            {
                var at = new TilePos(x, y);
                if (!InsideRoom(at, site)) { yield return at; }
            }
        }
    }

    private bool RoomConstructionReserved(PlayerObservation observation, TilePos at)
    {
        if (!ClosedLayout) { return false; }
        return _roomReservations.Any(site => ReservationInFlight(observation, site)
            && (InsideRoom(at, site) || site.Connector.Contains(at) || at == site.Entrance));
    }

    private bool RoomDigAllowed(PlayerObservation observation, TilePos at, DigPurpose purpose)
    {
        foreach (Site reservation in _roomReservations)
        {
            bool matching = purpose.Kind == DigPurposeKind.RoomSite && purpose.Room == reservation.Room && purpose.Target == reservation.Corner;
            bool guard = purpose.Kind == DigPurposeKind.GuardRoomSite && _guardBase is GuardBase plan
                && purpose.Target == plan.Post && (reservation.Corner == plan.Hatchery || reservation.Corner == plan.Lair);
            bool inside = InsideRoom(at, reservation);
            // R87: a room square over a vein digs (mines) its gold with the rest of the square.
            if (OnRoomRing(at, reservation) && !RoomOpening(at, reservation) && !NativeRoomSideAllowed(observation, at, reservation, purpose, selected: true)) { return RefuseReservedDig(purpose, at, reservation, "wall"); }
            if ((inside || reservation.Connector.Contains(at) || at == reservation.Entrance)
                && !matching && !guard && (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0) { return RefuseReservedDig(purpose, at, reservation, "work area"); }
        }
        return true;
    }

    private bool NativeRoomSideAllowed(PlayerObservation observation, TilePos at, Site site, DigPurpose purpose, bool selected)
    {
        if (purpose.Kind is DigPurposeKind.GoldSeam or DigPurposeKind.GoldFront or DigPurposeKind.GoldSurvey or DigPurposeKind.ScoutTunnel)
        {
            return NativeRoomMiningAllowed(observation, at, site, purpose.Kind is DigPurposeKind.GoldSeam or DigPurposeKind.GoldFront);
        }
        if (site.Room is not (RoomTypeId.DungeonHeart or RoomTypeId.Portal) || !AdditionalRoomOpening(at, site)
            || !RoomConnectionAllowed(observation, at)) { return false; }
        if (purpose.Kind is DigPurposeKind.PlanConnector or DigPurposeKind.TakeConnector) { return true; }
        return purpose.Kind == DigPurposeKind.RoomSite && (!selected || _roomReservations.Any(plan => plan.Room == purpose.Room
            && plan.Corner == purpose.Target && plan.Connector.Contains(at) && !InsideRoom(at, plan)));
    }

    private bool NativeRoomMiningAllowed(PlayerObservation observation, TilePos at, Site site, bool knownVein)
    {
        // Existing ore at a native boundary is a mining target. Earth still needs a narrow side gateway. In the closed layout
        // a built room's side wall may take the same one-tile gap toward a vein it shuts off (R83's one-tile gap; the
        // Level 2 vein at (13..15,28..29) lay behind the Library's wall until the Dwarves opened the cave).
        bool built = knownVein && Built(observation, site);
        // A built room's own wall is never mined for the gold in it: the gap is plain rock leading to a known vein beyond;
        // a gold survey or scout tunnel never opens it (Level 2, 2026-12-08: surveys opened the Lair's ring on both sides).
        // Gold on the ring of an existing native room (Heart, Portal) stays a mining target, as in the base layout.
        return (site.ObservedExisting || built) && OnRoomRing(at, site) && RoomConnectionAllowed(observation, at)
            && (site.ObservedExisting && IsGold(observation.Tiles[at]) || AdditionalRoomOpening(at, site) && !(built && IsGold(observation.Tiles[at])));
    }

    /// <summary>Closed layout: <paramref name="site"/> is an own room standing at its corner.</summary>
    private bool Built(PlayerObservation observation, Site site)
    {
        return ClosedLayout && observation.Tiles.Contains(site.Corner) && observation.Tiles[site.Corner].Room == site.Room
            && observation.Tiles[site.Corner].Owner == observation.Stamp.Player;
    }

    /// <summary>Closed layout: <paramref name="at"/> is solid ring of a room the player built (<see cref="Built"/>); a
    /// native room the level placed keeps its mining gateway.</summary>
    private bool BuiltRoomWall(PlayerObservation observation, TilePos at)
    {
        return (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0
            && _roomReservations.Any(site => !site.ObservedExisting && OnRoomRing(at, site) && Built(observation, site));
    }

    private void RememberNativeRoomOpening(PlayerObservation observation, TilePos from, TilePos to, DigPurpose purpose)
    {
        foreach (Site site in _roomReservations)
        {
            for (int y = from.Y; y <= to.Y; y++)
            {
                for (int x = from.X; x <= to.X; x++)
                {
                    var at = new TilePos(x, y);
                    if (NativeRoomSideAllowed(observation, at, site, purpose, selected: true)) { _nativeRoomOpenings[(site.Room, site.Corner, at)] = purpose; }
                }
            }
        }
    }

    private bool RefuseReservedDig(DigPurpose purpose, TilePos at, Site reservation, string part)
    {
        // A site whose own way in is another room's wall can never be reached: give it up at once rather than wait out
        // the stall window (Level 3, 2026-12-08: a Hatchery behind the Portal's wall waited 2,400 ticks while the
        // creatures left hungry).
        if (ClosedLayout && purpose.Kind == DigPurposeKind.RoomSite && _site is Site making && making.Corner == purpose.Target
            && making.Room == purpose.Room && (reservation.Room != making.Room || reservation.Corner != making.Corner))
        {
            _blockedSite = (making.Room, making.Corner);
        }
        _thoughts.Add(new PlayerThought("room site", false,
            $"{purpose.Name} at {at} blocked by {reservation.Room} {reservation.Width}x{reservation.Height} at {reservation.Corner}: reserved {part}"));
        return false;
    }

    private bool RoomPathAllowed(PlayerObservation observation, TilePos at, TilePos? extending = null, DigPurpose? connection = null, bool miningAccess = false)
    {
        if ((observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0) { return true; }
        return !_roomReservations.Any(site => site.Corner != extending
            && (InsideRoom(at, site) || OnRoomRing(at, site) && !RoomOpening(at, site)
                && !(miningAccess && NativeRoomMiningAllowed(observation, at, site, knownVein: true))
                && !(connection is DigPurpose purpose && NativeRoomSideAllowed(observation, at, site, purpose, selected: false))));
    }

    private bool IsReservedRoomWall(TilePos at)
    {
        return _roomReservations.Any(site => OnRoomRing(at, site) && !RoomOpening(at, site));
    }

    private void ReserveRoom(Site site)
    {
        _roomReservations.RemoveAll(previous => previous.Room == site.Room
            && (previous.Corner == site.Corner || site.ExtendedFrom == previous.Corner));
        _roomReservations.Add(site);
    }

    private bool RoomTerrainAllowed(PlayerObservation observation, TilePos at, RoomTypeId room, bool existing, bool allowOwnUnlockedDoor = false, bool ignoreSafety = false)
    {
        if (!observation.Tiles.Contains(at) || !ignoreSafety && (RoadCastleClosed(at) || DigRaidPaused(at) || _covered.Contains(at)
                || PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1))
            || observation.Doors.Any(door => door.Tile == at && (!allowOwnUnlockedDoor || door.Owner != observation.Stamp.Player || door.Locked))) { return false; }
        PlayerTile tile = observation.Tiles[at];
        if (!tile.IsKnown || (tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava | PlayerTileFlags.OwnTrap)) != 0
            || tile.Owner.Value is not (PlayerIds.Unowned or PlayerIds.Neutral) && tile.Owner != observation.Stamp.Player) { return false; }
        if (existing && tile.Owner == observation.Stamp.Player && tile.Room == room) { return true; }
        return tile.Room == default && ((tile.Flags & PlayerTileFlags.Solid) == 0
            || (tile.Flags & PlayerTileFlags.Diggable) != 0 && !_abandoned.Contains(at));
    }

    private bool RoomInteriorAllowed(PlayerObservation observation, TilePos at, RoomTypeId room, bool existing)
    {
        // R87: in the closed layout a room square supersedes the mining tunnel through it; digging the room mines the vein.
        return RoomInteriorTerrainAllowed(observation, at, room, existing)
            && (ClosedLayout || !_miningFronts.Any(front => front.Path.Contains(at))
                && !(_miningSurvey is GoldApproach survey && survey.Path.Contains(at)));
    }

    private bool RoomInteriorTerrainAllowed(PlayerObservation observation, TilePos at, RoomTypeId room, bool existing, bool ignoreSafety = false)
    {
        return RoomTerrainAllowed(observation, at, room, existing, ignoreSafety: ignoreSafety)
            && (ClosedLayout || (observation.Tiles[at].Flags & PlayerTileFlags.GoldSeam) == 0);
    }

    private bool RoomReservationConflict(PlayerObservation observation, Site candidate, Site? original = null)
    {
        foreach (TilePos at in RoomInterior(candidate))
        {
            foreach (Site other in _roomReservations)
            {
                if (other.Room == candidate.Room && other.Corner == candidate.Corner
                    || original is Site previous && other.Room == previous.Room && other.Corner == previous.Corner) { continue; }
                if (InsideRoom(at, other) || OnRoomRing(at, other)
                    || other.Connector.Contains(at) && !PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player)) { return true; }
            }
        }
        return false;
    }

    private bool RoomConnectionAllowed(PlayerObservation observation, TilePos at, bool ignoreSafety = false)
    {
        PlayerTile tile = observation.Tiles[at];
        bool ownFloor = PlayerActionRoutines.IsOwnFloor(tile, observation.Stamp.Player);
        return RoomTerrainAllowed(observation, at, ownFloor ? tile.Room : default, existing: ownFloor, allowOwnUnlockedDoor: true, ignoreSafety: ignoreSafety);
    }

    private bool TryCreateWalledSite(PlayerObservation observation, RoomTypeId room, TilePos corner, int width, int height,
        Site? original, out Site site)
    {
        site = new Site(room, corner, width, observation.Stamp.Tick)
        {
            Width = width, Height = height, ExtendedFrom = original?.Corner, Growth = original is not null,
        };
        Site candidate = site;
        if (RoomReservationConflict(observation, candidate, original)
            || RoomInterior(candidate).Any(at => !RoomInteriorAllowed(observation, at, room, original is not null))) { return false; }
        var gaps = new HashSet<TilePos>();
        foreach (TilePos at in RoomRing(candidate))
        {
            if (!observation.Tiles.Contains(at)) { return false; }
            PlayerTile tile = observation.Tiles[at];
            if (!tile.IsKnown && OccludedRoomCorner(observation, candidate, at)) { continue; }
            if (!tile.IsKnown || (tile.Flags & PlayerTileFlags.GoldSeam) != 0) { return false; }
            if ((tile.Flags & PlayerTileFlags.Solid) != 0)
            {
                if ((tile.Flags & PlayerTileFlags.Tagged) != 0 && !CommittedRingWork(at)
                    && !(_site is Site active && active.Corner == corner && active.Entrance == at)) { return false; }
                if (CommittedRingWork(at)) { gaps.Add(at); }
                continue;
            }
            bool side = at.X >= corner.X && at.X < corner.X + width || at.Y >= corner.Y && at.Y < corner.Y + height;
            if (!side || !PlayerActionRoutines.IsOwnFloor(tile, observation.Stamp.Player)) { return false; }
            gaps.Add(at);
        }
        if (gaps.Count > 1) { return false; }
        List<TilePos>? best = null;
        TilePos entrance = default;
        foreach (TilePos gap in gaps.Count == 1 ? gaps : RoomRing(candidate))
        {
            bool horizontal = gap.Y == corner.Y - 1 || gap.Y == corner.Y + height;
            bool vertical = gap.X == corner.X - 1 || gap.X == corner.X + width;
            if (horizontal == vertical || !RoomConnectionAllowed(observation, gap)) { continue; }
            TilePos outward = horizontal ? new TilePos(0, gap.Y < corner.Y ? -1 : 1) : new TilePos(gap.X < corner.X ? -1 : 1, 0);
            var start = new TilePos(gap.X + outward.X, gap.Y + outward.Y);
            List<TilePos>? connector = FindRoomConnection(observation, candidate, start, original?.Corner);
            if (connector is null) { continue; }
            connector.Add(gap);
            if (best is null || connector.Count < best.Count)
            {
                best = connector;
                entrance = gap;
            }
        }
        if (best is null)
        {
            if (_site is Site active && active.Corner == corner && active.Room == room)
            {
                _thoughts.Add(new PlayerThought("room site", false, $"no final connector for {room} at {corner}, gaps [{string.Join(' ', gaps)}], entrance {active.Entrance}, connector [{string.Join(' ', active.Connector)}]"));
            }
            return false;
        }
        site = candidate with { Entrance = entrance, Connector = best };
        return true;
    }

    private List<TilePos>? FindRoomConnection(PlayerObservation observation, Site site, TilePos start, TilePos? extending, bool reveal = false)
    {
        PlayerTileGrid grid = observation.Tiles;
        if (!grid.Contains(start)) { return null; }
        var search = new PriorityQueue<TilePos, (int Cost, int Order)>();
        var costs = new Dictionary<TilePos, int> { [start] = 0 };
        var previous = new Dictionary<TilePos, TilePos>();
        search.Enqueue(start, (0, start.Y * grid.Width + start.X));
        while (search.TryDequeue(out TilePos at, out (int Cost, int Order) priority))
        {
            if (costs[at] != priority.Cost || !reveal && InsideRoom(at, site) || OnRoomRing(at, site) && (!reveal || !RoomOpening(at, site))
                || (grid[at].IsKnown || !reveal) && !RoomConnectionAllowed(observation, at)
                || !RoomPathAllowed(observation, at, extending, new DigPurpose(DigPurposeKind.RoomSite, site.Corner, site.Room))) { continue; }
            if (PlayerActionRoutines.IsOwnFloor(grid[at], observation.Stamp.Player))
            {
                var path = new List<TilePos> { at };
                while (previous.TryGetValue(at, out at)) { path.Add(at); }
                return path;
            }
            foreach ((int dx, int dy) in RouteDirections)
            {
                var next = new TilePos(at.X + dx, at.Y + dy);
                int cost = priority.Cost + (grid[at].IsKnown ? TakeTerrainTravelCost(grid[at], observation.Stamp.Player) : 8);
                if (!grid.Contains(next) || costs.TryGetValue(next, out int before) && before <= cost) { continue; }
                costs[next] = cost;
                previous[next] = at;
                search.Enqueue(next, (cost, next.Y * grid.Width + next.X));
            }
        }
        return null;
    }

    private bool TryCreateProspectiveSite(PlayerObservation observation, Site candidate, Site? original, out Site site)
    {
        site = candidate;
        if (RoomReservationConflict(observation, candidate, original)
            || RoomInterior(candidate).Any(at => observation.Tiles[at].IsKnown && !RoomInteriorAllowed(observation, at, candidate.Room, original is not null))) { return false; }
        TilePos[] ring = [.. RoomRing(candidate)];
        if (ring.Any(at => !observation.Tiles.Contains(at) || observation.Tiles[at].IsKnown && InvalidRoomRingTile(observation, at))) { return false; }
        TilePos[] required = [.. ring.Where(at => observation.Tiles[at].IsKnown && (observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0 || CommittedRingWork(at))];
        if (required.Length > 1) { return false; }
        List<TilePos>? best = null;
        TilePos aperture = default;
        foreach (TilePos entrance in required.Length == 1 ? required : ring)
        {
            bool horizontal = entrance.Y == candidate.Corner.Y - 1 || entrance.Y == candidate.Corner.Y + candidate.Height;
            bool vertical = entrance.X == candidate.Corner.X - 1 || entrance.X == candidate.Corner.X + candidate.Width;
            if (horizontal == vertical || !observation.Tiles[entrance].IsKnown
                || !RoomConnectionAllowed(observation, entrance)) { continue; }
            TilePos outside = horizontal ? new TilePos(entrance.X, entrance.Y + (entrance.Y < candidate.Corner.Y ? -1 : 1))
                : new TilePos(entrance.X + (entrance.X < candidate.Corner.X ? -1 : 1), entrance.Y);
            List<TilePos>? connection = FindRoomConnection(observation, candidate, outside, original?.Corner);
            if (connection is null) { continue; }
            connection.Add(entrance);
            if (best is null || connection.Count < best.Count) { best = connection; aperture = entrance; }
        }
        if (best is null) { return false; }
        site = candidate with { Entrance = aperture, Connector = best, Revealing = true };
        return true;
    }

    private IEnumerable<Site> ObservedRoomRectangles(PlayerObservation observation, RoomTypeId room)
    {
        PlayerTileGrid grid = observation.Tiles;
        var seen = new HashSet<TilePos>();
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var start = new TilePos(x, y);
                if (!OwnRoom(start) || !seen.Add(start)) { continue; }
                var queue = new Queue<TilePos>();
                var tiles = new List<TilePos>();
                queue.Enqueue(start);
                while (queue.TryDequeue(out TilePos at))
                {
                    tiles.Add(at);
                    foreach ((int dx, int dy) in RouteDirections)
                    {
                        var next = new TilePos(at.X + dx, at.Y + dy);
                        if (grid.Contains(next) && OwnRoom(next) && seen.Add(next)) { queue.Enqueue(next); }
                    }
                }
                int minX = tiles.Min(at => at.X), minY = tiles.Min(at => at.Y);
                int width = tiles.Max(at => at.X) - minX + 1, height = tiles.Max(at => at.Y) - minY + 1;
                if (tiles.Count == width * height)
                {
                    yield return new Site(room, new TilePos(minX, minY), width, observation.Stamp.Tick) { Width = width, Height = height };
                }
            }
        }
        bool OwnRoom(TilePos at)
        {
            return grid[at].IsKnown && grid[at].Owner == observation.Stamp.Player && grid[at].Room == room;
        }
    }

    private bool ShapeMeetsDemand(PlayerObservation observation, RoomTypeId room, int width, int height, bool grow, Site? original = null)
    {
        if (width < _strategy.RoomSide || height < _strategy.RoomSide) { return false; }
        int current = OwnedTiles(observation, room);
        bool additional = !grow && current > 0;
        int originalTiles = original is Site previous ? previous.Width * previous.Height : current;
        int otherTiles = grow ? Math.Max(0, current - originalTiles) : additional ? current : 0;
        int target = Math.Max(_strategy.RoomSide * _strategy.RoomSide, _strategy.TileTargets.GetValueOrDefault(room));
        if (room == RoomTypeId.Lair)
        {
            target = Math.Max(target, NonWorkers(observation) * _strategy.LairTilesPerCreature);
            if (_strategy.FreeBeds > 0) { target = Math.Max(target, NonWorkers(observation) + _strategy.FreeBeds); }
            target = Math.Max(target, ExpectedPopulation(observation));
        }
        if (room == RoomTypeId.Hatchery)
        {
            target = Math.Max(target, (NonWorkers(observation) + _strategy.CreaturesPerHatcheryTile - 1) / _strategy.CreaturesPerHatcheryTile);
        }
        target = Math.Max(_strategy.RoomSide * _strategy.RoomSide, target - otherTiles);
        if (grow) { target = Math.Max(target, originalTiles + 1); }
        if (width * height < target) { return false; }
        RoomFacts? facts = _options.Knowledge.Room(room);
        int otherBeds = additional ? Summary(observation, room)?.Capacity ?? 0 : 0;
        int otherAttraction = 0, otherSlots = 0;
        long otherGold = additional && room == RoomTypeId.Treasury
            ? Summary(observation, room) is { Capacity: > 0 } banking ? banking.Capacity : (long)current * (_options.GoldPerTreasuryTile ?? 0)
            : 0;
        if (grow || additional)
        {
            foreach (Site existing in _roomReservations)
            {
                if (existing.Room != room || original is Site from && existing.Corner == from.Corner
                    || !RectangleCovers(observation, existing.Corner, existing.Width, existing.Height, room)) { continue; }
                RoomRectangleFacts? rectangle = facts?.Rectangles.FirstOrDefault(value => value.Width == existing.Width && value.Height == existing.Height);
                if (rectangle is RoomRectangleFacts known && known.Width > 0)
                {
                    if (!additional) { otherBeds += Math.Max(0, known.Capacity); otherGold += known.Gold; }
                    otherAttraction += known.Attraction; otherSlots += known.FloorSlots;
                }
                else if (existing.Width == existing.Height && facts?.Sizes.FirstOrDefault(value => value.Side == existing.Width) is RoomSizeFacts square)
                {
                    otherAttraction += square.Attraction; otherSlots += square.FloorSlots;
                    if (!additional) { otherGold += square.Gold; }
                }
            }
        }
        int attraction = Math.Max(0, _strategy.AttractionTargets.GetValueOrDefault(room) - otherAttraction);
        int slots = Math.Max(0, _strategy.SlotTargets.GetValueOrDefault(room) - otherSlots);
        RoomRectangleFacts? measured = facts?.Rectangles.FirstOrDefault(value => value.Width == width && value.Height == height);
        if (measured is RoomRectangleFacts candidate && candidate.Width > 0)
        {
            if (room == RoomTypeId.Lair && candidate.Capacity + otherBeds < Math.Max(NonWorkers(observation) + _strategy.FreeBeds, ExpectedPopulation(observation))) { return false; }
            if (room == RoomTypeId.TrainingRoom && ClosedLayout)
            {
                int otherPlaces = additional ? TrainingPlaces(observation)
                    : grow && original is Site replaced ? Math.Max(0, TrainingPlaces(observation) - TrainingShapePlaces(replaced.Width, replaced.Height)) : 0;
                // The first room: places for every trainee there is and two spare (owner, 2026-12-08: "bot has 6
                // goblins and it still builds a 3x3 training room... makes no sense"). A growth: places for the
                // creatures seen waiting at once, not one each, as they take turns (owner, 2026-12-08).
                (int inRoom, int waiting) = TrainingCrowd(observation);
                int needed = Math.Max(FirstTrainingPlaces(observation),
                    grow || additional ? Math.Max(inRoom + waiting, grow && _trainingGrowth is (_, int need) ? need : 0) : 0);
                if (candidate.Capacity + otherPlaces < needed) { return false; }
            }
            if (candidate.Attraction < attraction || candidate.FloorSlots < slots || facts!.CapsCreatures && candidate.Attraction == 0) { return false; }
            if (room == RoomTypeId.Treasury && (grow || additional) && _strategy.TreasuryFullPercent > 0)
            {
                long heart = Owns(observation, RoomTypeId.DungeonHeart) ? _options.HeartGold ?? 0 : 0;
                if ((candidate.Gold + otherGold + heart) * _strategy.TreasuryFullPercent <= TreasuryGrowthEstimate(observation).ProjectedGold * 100) { return false; }
            }
            return true;
        }
        if (facts is null) { return true; }
        if (width != height || width < (facts.SmallestUsefulSide ?? 0)) { return false; }
        RoomSizeFacts legacy = facts.Sizes.FirstOrDefault(value => value.Side == width);
        return legacy.Side > 0 && legacy.Attraction >= attraction && legacy.FloorSlots >= slots;
    }

    /// <summary>R91: the creatures the own Training Room rectangles train at once, from the room facts for each shape.</summary>
    private int TrainingPlaces(PlayerObservation observation)
    {
        return ObservedRoomRectangles(observation, RoomTypeId.TrainingRoom).Sum(site => TrainingShapePlaces(site.Width, site.Height));
    }

    /// <summary>The creatures a <paramref name="width"/> by <paramref name="height"/> Training Room trains at once: its
    /// measured rectangle's capacity (walled ring; an entrance gap may cost a place or two), else 0.</summary>
    private int TrainingShapePlaces(int width, int height)
    {
        return _options.Knowledge.Room(RoomTypeId.TrainingRoom)?.Rectangles
            .FirstOrDefault(value => value.Width == width && value.Height == height) is RoomRectangleFacts measured && measured.Width > 0
            ? measured.Capacity : 0;
    }

    /// <summary>R91: how long the Training Room must be seen full with awake trainees waiting before it grows (30 game
    /// seconds): creatures take turns, so a moment's crowd is no reason to spend gold.</summary>
    private const int TrainingFullTicks = 120;

    private GameTick? _trainingFullSince;

    /// <summary>R91: a growth decided once the room was seen full long enough: the places it had then and the places
    /// wanted then. It holds until the room has more places, so a crowd that thins while the site is dug does not drop
    /// the growth.</summary>
    private (int Places, int Need)? _trainingGrowth;

    /// <summary>R91: who wants a Training Room place now, as a player sees it: <c>inRoom</c>, the own non-workers standing
    /// in an own Training Room, and <c>waiting</c>, the trainees idle outside: standing on own floor that is no room
    /// (not asleep in the Lair, eating, or at work in another room), fed, calm, its flower showing a level below the one it
    /// trains to (<see cref="TrainTo"/>), and not kept for research (<see cref="Researching"/>). One in the hand is not
    /// counted.</summary>
    private (int InRoom, int Waiting) TrainingCrowd(PlayerObservation observation)
    {
        int ready = ReadyLevel(observation) is int level and > 0 ? level : _options.TrainingMaxLevel;
        int inRoom = 0, waiting = 0;
        foreach (PlayerCreatureSummary creature in observation.Creatures)
        {
            if (_options.IsWorker(creature.Type) || creature.InHand || creature.Tile is not TilePos tile || !observation.Tiles.Contains(tile)) { continue; }
            PlayerTile at = observation.Tiles[tile];
            if (at.Owner != observation.Stamp.Player) { continue; }
            if (at.Room == RoomTypeId.TrainingRoom) { inRoom++; continue; }
            if (at.Room != default || !creature.FlowerKnown || creature.Hungry
                || creature.Mood is PlayerCreatureMood.Unhappy or PlayerCreatureMood.Angry || Researching(observation, creature)
                || creature.Level >= Math.Min(TrainTo(creature.Type, ready), _options.TrainingMaxLevel)) { continue; }
            waiting++;
        }
        return (inRoom, waiting);
    }

    /// <summary>R91: the places the Training Room keeps, as the Lair keeps beds: the own trainees (non-workers below the level they
    /// train to, <see cref="TrainTo"/>, not kept for research; a hidden flower counts) and <see cref="PlayerStrategy.FreeBeds"/>
    /// spare, the spare stopping at the creatures the dungeon can have (<see cref="ExpectedPopulation"/>), as the Lair's
    /// beds do (R93).</summary>
    private int FirstTrainingPlaces(PlayerObservation observation)
    {
        int ready = ReadyLevel(observation) is int level and > 0 ? level : _options.TrainingMaxLevel;
        int trainees = observation.Creatures.Count(creature => !_options.IsWorker(creature.Type) && !Researching(observation, creature)
            && !(creature.FlowerKnown && creature.Level >= Math.Min(TrainTo(creature.Type, ready), _options.TrainingMaxLevel)));
        int expected = ExpectedPopulation(observation) - Researchers(observation);
        return expected > 0 ? Math.Max(trainees, Math.Min(trainees + _strategy.FreeBeds, expected)) : trainees + _strategy.FreeBeds;
    }

    /// <summary>Own non-workers kept in the Library while research is left (<see cref="Researching"/>).</summary>
    private int Researchers(PlayerObservation observation)
    {
        return observation.Creatures.Count(creature => !_options.IsWorker(creature.Type) && Researching(observation, creature));
    }

    /// <summary>R91: notes since when the own Training Room has been full, every place taken, with a trainee waiting
    /// outside (any look that is not clears it), and decides the growth once that has lasted
    /// <see cref="TrainingFullTicks"/>.</summary>
    private void WatchTrainingCrowd(PlayerObservation observation)
    {
        if (!ClosedLayout || !Owns(observation, RoomTypeId.TrainingRoom))
        {
            _trainingFullSince = null;
            _trainingGrowth = null;
            return;
        }
        int places = TrainingPlaces(observation);
        if (_trainingGrowth is (int before, _) && places > before) { _trainingGrowth = null; }
        (int inRoom, int waiting) = TrainingCrowd(observation);
        _trainingFullSince = places > 0 && inRoom >= places && waiting > 0 ? _trainingFullSince ?? observation.Stamp.Tick : null;
        if (_trainingGrowth is null && _trainingFullSince is GameTick since && observation.Stamp.Tick.Value - since.Value >= TrainingFullTicks)
        {
            _trainingGrowth = (places, inRoom + waiting);
        }
    }

    /// <summary>The beds the Lair should have: the non-workers and <see cref="PlayerStrategy.FreeBeds"/> spare. In the
    /// closed layout the spare stops at <see cref="ExpectedPopulation"/>, the creatures the level placed and its Portals
    /// can bring (owner, 2026-12-08: one Portal and no placed creatures need one Lair); more creatures than that still get
    /// a bed each.</summary>
    private int LairBedsWanted(PlayerObservation observation)
    {
        int nonWorkers = NonWorkers(observation), wanted = nonWorkers + _strategy.FreeBeds;
        return ClosedLayout && ExpectedPopulation(observation) is int expected and > 0 ? Math.Max(nonWorkers, Math.Min(wanted, expected)) : wanted;
    }

    private int ExpectedPopulation(PlayerObservation observation)
    {
        return (int)Math.Min(int.MaxValue, (long)Math.Max(0, ExpectedRecruits(observation)) + (_placedNonWorkers ?? NonWorkers(observation)));
    }

    private int ExpectedRecruits(PlayerObservation observation)
    {
        if (Summary(observation, RoomTypeId.Portal) is PlayerRoomSummary portal) { return portal.Capacity; }
        return _strategy.TakeRooms.Contains(RoomTypeId.Portal) ? _options.Knowledge.FirstPortalCapacity : 0;
    }

    private Site? ChooseRoomSite(PlayerObservation observation, TilePos home, RoomTypeId room, bool grow)
    {
        bool excavate = _strategy.Dig != DigMode.Off && _strategy.Sites != RoomSites.None
            && (observation.Offers.Actions & PlayerActionKinds.TagArea) != 0;
        Site? best = null;
        (int Priority, long Distance, int Area, int Dig, int Y, int X) score = (int.MaxValue, 0, 0, 0, 0, 0);
        Site[] existing = grow ? [.. ObservedRoomRectangles(observation, room)] : [];
        foreach (PlayerGuidanceRectangle hint in observation.GuidanceRectangles)
        {
            int width = hint.Max.X - hint.Min.X + 1, height = hint.Max.Y - hint.Min.Y + 1;
            if (grow || _failedSites.Contains(hint.Min) || Tried(room).Contains(hint.Min) || !ShapeMeetsDemand(observation, room, width, height, grow)) { continue; }
            var hinted = new Site(room, hint.Min, width, observation.Stamp.Tick) { Width = width, Height = height };
            TilePos[] footprint = [.. RoomInterior(hinted).Concat(RoomRing(hinted))];
            if (footprint.Any(at => !observation.Tiles.Contains(at))) { continue; }
            if (footprint.Any(at => !observation.Tiles[at].IsKnown && !OccludedRoomCorner(observation, hinted, at)))
            {
                if (!excavate) { continue; }
                if (RoomReservationConflict(observation, hinted)
                    || RoomInterior(hinted).Any(at => observation.Tiles[at].IsKnown && !RoomInteriorAllowed(observation, at, room, existing: false))
                    || RoomRing(hinted).Any(at => observation.Tiles[at].IsKnown && InvalidRoomRingTile(observation, at))) { continue; }
                TilePos[] requiredEntrances = [.. RoomRing(hinted).Where(at => observation.Tiles[at].IsKnown
                    && (observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0 || CommittedRingWork(at))];
                if (requiredEntrances.Length > 1) { continue; }
                TilePos entrance = requiredEntrances.Length == 1 ? requiredEntrances[0] : RoomRing(hinted).Where(at => (at.X >= hinted.Corner.X && at.X < hinted.Corner.X + width)
                    != (at.Y >= hinted.Corner.Y && at.Y < hinted.Corner.Y + height))
                    .OrderBy(at => PlayerActionRoutines.DistanceSquared(at, home)).ThenBy(at => at.Y).ThenBy(at => at.X).First();
                if ((entrance.X < hint.Min.X || entrance.X > hint.Max.X) && (entrance.Y < hint.Min.Y || entrance.Y > hint.Max.Y)) { continue; }
                return hinted with { Entrance = entrance, Revealing = true };
            }
            if (TryCreateWalledSite(observation, room, hint.Min, width, height, null, out Site complete)
                && (excavate || !NeedsRoomExcavation(observation, complete))) { Consider(complete, 0); }
        }
        if (best is not null) { return best; }
        List<TilePos> wayOut = WayOutCorridor(observation, home, out TilePos wayOutGoal);
        int wayOutRefused = 0;
        int maximum = _options.Knowledge.Room(room) is RoomFacts facts
            ? Math.Max(facts.Sizes.Count > 0 ? facts.Sizes.Max(size => size.Side) : 0, facts.Rectangles.Count > 0 ? facts.Rectangles.Max(size => Math.Max(size.Width, size.Height)) : 0)
            : Math.Max((int)Math.Ceiling(Math.Sqrt(Math.Max(_strategy.TileTargets.GetValueOrDefault(room), Math.Max(OwnedTiles(observation, room) + (grow ? 1 : 0), NonWorkers(observation) * Math.Max(_strategy.LairTilesPerCreature, 1) + _strategy.FreeBeds)))),
                existing.Length > 0 ? existing.Max(site => Math.Max(site.Width, site.Height)) + 1 : _strategy.RoomSide);
        var choices = new List<(Site Site, int Priority, int Area, long Distance)>();
        int[,] blocked = RoomTileSums(observation, at => !RoomInteriorAllowed(observation, at, room, grow));
        int[,] ownFloor = RoomTileSums(observation, at => PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player));
        int[,] ringBlocked = RoomTileSums(observation, at => InvalidRoomRingTile(observation, at));
        int[,] openFloor = RoomTileSums(observation, at => (observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0);
        int[,] gold = RoomTileSums(observation, at => ClosedLayout && IsGold(observation.Tiles[at]));
        for (int height = _strategy.RoomSide; height <= maximum; height++)
        {
            for (int width = _strategy.RoomSide; width <= maximum; width++)
            {
                if (!grow && !ShapeMeetsDemand(observation, room, width, height, grow)) { continue; }
                for (int y = 1; y + height < observation.Tiles.Height; y++)
                {
                    for (int x = 1; x + width < observation.Tiles.Width; x++)
                    {
                        var corner = new TilePos(x, y);
                        if (_failedSites.Contains(corner) || Tried(room).Contains(corner)
                            || RoomTileCount(blocked, corner, width, height) != 0) { continue; }
                        var outer = new TilePos(x - 1, y - 1);
                        if (RoomTileCount(ringBlocked, outer, width + 2, height + 2) != RoomTileCount(ringBlocked, corner, width, height)
                            || RoomTileCount(openFloor, outer, width + 2, height + 2) - RoomTileCount(openFloor, corner, width, height) > 1) { continue; }
                        Site? original = null;
                        foreach (Site previous in existing)
                        {
                            if (x <= previous.Corner.X && y <= previous.Corner.Y
                                && x + width >= previous.Corner.X + previous.Width && y + height >= previous.Corner.Y + previous.Height)
                            {
                                original = previous;
                                break;
                            }
                        }
                        if (grow && (original is null || !ShapeMeetsDemand(observation, room, width, height, grow, original))) { continue; }
                        var candidate = new Site(room, corner, width, observation.Stamp.Tick)
                        {
                            Width = width, Height = height, ExtendedFrom = original?.Corner, Growth = grow,
                        };
                        int floorTiles = RoomTileCount(ownFloor, corner, width, height);
                        int priority = floorTiles == width * height ? 1 : floorTiles > 0 || RoomTileCount(gold, corner, width, height) > 0 ? 2 : 3;
                        long distance = RoomDistance(candidate);
                        choices.Add((candidate, priority, width * height, distance));
                    }
                }
            }
        }
        choices.Sort((left, right) => (left.Priority, left.Distance, left.Area, left.Site.Corner.Y, left.Site.Corner.X)
            .CompareTo((right.Priority, right.Distance, right.Area, right.Site.Corner.Y, right.Site.Corner.X)));
        foreach ((Site candidate, int priority, int area, long distance) in choices)
        {
            if (best is not null && (priority, distance, area).CompareTo((score.Priority, score.Distance, score.Area)) > 0) { break; }
            Site? original = candidate.ExtendedFrom is TilePos from ? existing.First(value => value.Corner == from) : null;
            if (wayOut.Count > 0 && ClosesWayOut(wayOut, candidate, original)) { wayOutRefused++; continue; }
            if (TryCreateWalledSite(observation, room, candidate.Corner, candidate.Width, candidate.Height, original, out Site connected)
                && (excavate || !NeedsRoomExcavation(observation, connected)))
            {
                Consider(connected, priority);
            }
        }
        if (best is null && excavate)
        {
            int[,] knownBlocked = RoomTileSums(observation, at => observation.Tiles[at].IsKnown && !RoomInteriorAllowed(observation, at, room, grow));
            int[,] knownRingBlocked = RoomTileSums(observation, at => observation.Tiles[at].IsKnown && InvalidRoomRingTile(observation, at));
            int[,] known = RoomTileSums(observation, at => observation.Tiles[at].IsKnown);
            var prospective = new List<(Site Site, int Priority, int Area, long Distance)>();
            for (int height = _strategy.RoomSide; height <= maximum; height++)
            {
                for (int width = _strategy.RoomSide; width <= maximum; width++)
                {
                    if (!grow && !ShapeMeetsDemand(observation, room, width, height, grow)) { continue; }
                    for (int y = 1; y + height < observation.Tiles.Height; y++)
                    {
                        for (int x = 1; x + width < observation.Tiles.Width; x++)
                        {
                            var corner = new TilePos(x, y);
                            if (_failedSites.Contains(corner) || Tried(room).Contains(corner) || RoomTileCount(knownBlocked, corner, width, height) != 0) { continue; }
                            var outer = new TilePos(x - 1, y - 1);
                            int unknown = (width + 2) * (height + 2) - RoomTileCount(known, outer, width + 2, height + 2);
                            if (unknown == 0 || unknown == (width + 2) * (height + 2)
                                || RoomTileCount(knownRingBlocked, outer, width + 2, height + 2) != RoomTileCount(knownRingBlocked, corner, width, height)
                                || RoomTileCount(ownFloor, outer, width + 2, height + 2) - RoomTileCount(ownFloor, corner, width, height) > 1) { continue; }
                            Site? original = null;
                            foreach (Site previous in existing)
                            {
                                if (x <= previous.Corner.X && y <= previous.Corner.Y
                                    && x + width >= previous.Corner.X + previous.Width && y + height >= previous.Corner.Y + previous.Height)
                                {
                                    original = previous;
                                    break;
                                }
                            }
                            if (grow && (original is null || !ShapeMeetsDemand(observation, room, width, height, grow, original))) { continue; }
                            var candidate = new Site(room, corner, width, observation.Stamp.Tick)
                            {
                                Width = width, Height = height, ExtendedFrom = original?.Corner, Growth = grow,
                            };
                            int floorTiles = RoomTileCount(ownFloor, corner, width, height);
                            prospective.Add((candidate, floorTiles == width * height ? 1 : floorTiles > 0 || RoomTileCount(gold, corner, width, height) > 0 ? 2 : 3, width * height,
                                RoomDistance(candidate)));
                        }
                    }
                }
            }
            prospective.Sort((left, right) => (left.Priority, left.Distance, left.Area, left.Site.Corner.Y, left.Site.Corner.X)
                .CompareTo((right.Priority, right.Distance, right.Area, right.Site.Corner.Y, right.Site.Corner.X)));
            (int Priority, long Distance, int Area, int Work, int Y, int X)? prospectiveScore = null;
            foreach ((Site candidate, int priority, int area, long distance) in prospective)
            {
                if (prospectiveScore is { } before && (priority, distance, area).CompareTo((before.Priority, before.Distance, before.Area)) > 0) { break; }
                Site? original = candidate.ExtendedFrom is TilePos from ? existing.First(value => value.Corner == from) : null;
                if (wayOut.Count > 0 && ClosesWayOut(wayOut, candidate, original)) { wayOutRefused++; continue; }
                if (!TryCreateProspectiveSite(observation, candidate, original, out Site planned)) { continue; }
                int work = RoomInterior(planned).Count(at => !observation.Tiles[at].IsKnown || (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0)
                    + planned.Connector.Count(at => (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0);
                (int Priority, long Distance, int Area, int Work, int Y, int X) rank = (priority, distance, area, work, candidate.Corner.Y, candidate.Corner.X);
                if (prospectiveScore is null || rank.CompareTo(prospectiveScore.Value) < 0) { prospectiveScore = rank; best = planned; }
            }
        }
        if (wayOutRefused > 0 && _wayOutTold.GetValueOrDefault(room) != (wayOutRefused, wayOutGoal))
        {
            _wayOutTold[room] = (wayOutRefused, wayOutGoal);
            _thoughts.Add(new PlayerThought("room site", false,
                $"{room}: {wayOutRefused} site(s) refused, they would close the way out toward {wayOutGoal} ({wayOut[0]} to {wayOut[^1]})"));
        }
        return best;

        long RoomDistance(Site candidate)
        {
            Site origin = candidate.ExtendedFrom is TilePos from ? existing.First(value => value.Corner == from) : candidate;
            return PlayerActionRoutines.DistanceSquared(new TilePos(origin.Corner.X + origin.Width / 2, origin.Corner.Y + origin.Height / 2), home);
        }

        void Consider(Site candidate, int priority)
        {
            int dig = RoomInterior(candidate).Concat(candidate.Connector).Count(at => (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0);
            (int Priority, long Distance, int Area, int Dig, int Y, int X) rank = (priority, RoomDistance(candidate), candidate.Width * candidate.Height, dig, candidate.Corner.Y, candidate.Corner.X);
            if (rank.CompareTo(score) < 0) { score = rank; best = candidate; }
        }
    }

    private bool BuildWalledRoom(PlayerObservation observation, TilePos home, RoomTypeId room, bool grow, List<PlayerAction> actions, long keep)
    {
        if (_site is Site other && other.Room != room) { return false; }
        if (_site is null)
        {
            if (Price(observation, room) is null) { return false; }
            if (!grow && observation.Stamp.Tick.Value - (_lastRoomBuild?.Value ?? 0) < _strategy.RoomHintWaitTicks
                && !observation.GuidanceRectangles.Any(hint => hint.Max.X - hint.Min.X + 1 >= _strategy.RoomSide && hint.Max.Y - hint.Min.Y + 1 >= _strategy.RoomSide)
                && !observation.Rooms.Any(summary => summary.Type == room))
            {
                NoteMore($"wait for the game to highlight a {room} spot");
                return false;
            }
            if (_plannedRooms.TryGetValue(room, out Site waiting) && !RoomPlanValid(observation, waiting)) { return false; }
            Site? selected;
            bool resuming = false;
            if (_plannedRooms.Remove(room, out Site queued))
            {
                if (queued.SuspendedAt is GameTick suspended)
                {
                    resuming = true;
                    long pausedTicks = observation.Stamp.Tick.Value - suspended.Value;
                    selected = queued with { SuspendedAt = null, ProgressAt = new GameTick(queued.ProgressAt.Value + pausedTicks) };
                }
                else { selected = queued with { Since = observation.Stamp.Tick, ProgressAt = observation.Stamp.Tick, RemainingWork = int.MaxValue }; }
            }
            else { selected = ChooseRoomSite(observation, home, room, grow); }
            if (selected is null && grow && (room == RoomTypeId.Treasury || _strategy.SecondRooms == 1))
            {
                selected = ChooseRoomSite(observation, home, room, grow: false);
            }
            if (selected is not Site site) { NoteMore($"no fitting walled rectangle for {room}"); return false; }
            if (site.Use != RoomSiteUse.TreasuryGrowth)
            {
                site = site with { Use = _strategy.Rooms.Contains(room) ? RoomSiteUse.Required : _strategy.ExtraRooms.Contains(room) ? RoomSiteUse.Extra : RoomSiteUse.Recruiting };
            }
            _site = site;
            ReserveRoom(site);
            NoteMore($"{(resuming ? "resume" : "reserve")} {room} {site.Width}x{site.Height} at {site.Corner}, entrance {site.Entrance}{(site.Revealing ? ", reveal first" : "")}");
        }
        Site plan = _site.Value;
        if (_strategy.RoomHintWaitTicks == 0) { PlanRemainingRequiredRooms(observation, home, room); }
        if (plan.Revealing)
        {
            if (RoomInterior(plan).Concat(RoomRing(plan)).All(at => observation.Tiles[at].IsKnown || OccludedRoomCorner(observation, plan, at)))
            {
                Site? original = null;
                if (plan.ExtendedFrom is TilePos from)
                {
                    foreach (Site observed in ObservedRoomRectangles(observation, room))
                    {
                        if (observed.Corner == from) { original = observed; break; }
                    }
                }
                if (!TryCreateWalledSite(observation, room, plan.Corner, plan.Width, plan.Height, original, out Site revealed))
                {
                    _thoughts.Add(new PlayerThought("room site", false, $"reject revealed {room} at {plan.Corner}: {DescribeRoomPlan(observation, plan)}"));
                    _roomReservations.RemoveAll(site => site.Room == room && site.Corner == plan.Corner);
                    _site = null;
                    return false;
                }
                plan = revealed with { WorkStarted = plan.WorkStarted, Use = plan.Use };
                _site = plan;
                ReserveRoom(plan);
            }
            else
            {
                if (_strategy.Dig == DigMode.Off || _strategy.Sites == RoomSites.None
                    || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0) { return false; }
                return RevealRoomSite(observation, plan, actions);
            }
        }
        TilePos[] work = [.. plan.Connector.Concat(RoomInterior(plan)).Distinct()];
        bool ready = plan.Connector.All(at => PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player))
            && RoomInterior(plan).All(at => PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player)
                && (observation.Tiles[at].Room == default || observation.Tiles[at].Room == room));
        if (ready)
        {
            int missing = RoomInterior(plan).Count(at => observation.Tiles[at].Room != room);
            if (Price(observation, room) is not long price) { return false; }
            if (price * missing > observation.Gold.Value - keep)
            {
                NoteMore($"{room} {plan.Width}x{plan.Height} would leave less than {keep} gold");
                return false;
            }
            if ((observation.Offers.Actions & PlayerActionKinds.BuildRoom) == 0 || !Fits(actions, 2)) { return false; }
            if (PlayerActionRoutines.SelectRoom(observation, room) is PlayerAction press) { actions.Add(press); }
            actions.Add(new PlayerAction.BuildRoom(room, plan.Corner, SiteEnd(plan)));
            _lastRoomBuild = observation.Stamp.Tick;
            _pendingRooms[room] = new PendingRoom(plan.Corner, plan.Width, observation.Stamp.Tick, OwnedTiles(observation, room))
                { Width = plan.Width, Height = plan.Height, Use = plan.Use };
            _site = null;
            NoteMore($"{(grow ? "grow" : "build")} {room} {plan.Width}x{plan.Height} at {plan.Corner}");
            return true;
        }
        if (_strategy.Dig == DigMode.Off || _strategy.Sites == RoomSites.None
            || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0) { return false; }
        var purpose = new DigPurpose(DigPurposeKind.RoomSite, plan.Corner, room);
        int before = actions.Count;
        if (Fits(actions, 1) && RoomInterior(plan).Any(at => (observation.Tiles[at].Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Tagged)) == PlayerTileFlags.Solid))
        {
            MarkForPurpose(observation, actions, plan.Corner, SiteEnd(plan), purpose, work);
        }
        foreach (TilePos at in plan.Connector)
        {
            if (!Fits(actions, 1)) { break; }
            if ((observation.Tiles[at].Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Tagged)) == PlayerTileFlags.Solid)
            {
                MarkForPurpose(observation, actions, at, at, purpose, plan.Connector);
            }
        }
        return actions.Count > before;
    }

    /// <summary>R94 (owner, 2026-12-08: "it can tag the planned tiles so imps dig while it waits for tiles to be claimed"):
    /// in the closed layout, once the room being made is dug out (its tiles wait to be claimed) or waits to be laid, the
    /// next planned room of the strategy (a site already reserved, not suspended, still valid and offered; one room ahead
    /// only) is tagged as well: first the way in from own floor, then the whole square, as the owner drags it. It runs
    /// after the room being made has had its turn, and each room is still bought in turn once its tiles are claimed. The
    /// room being made counts only when it is a listed room built new, not a growth or a road post.</summary>
    private bool PreDigPlannedRooms(PlayerObservation observation, List<PlayerAction> actions)
    {
        if (!ClosedLayout || _strategy.Dig == DigMode.Off || _strategy.Sites == RoomSites.None
            || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0 || !Fits(actions, 3)) { return false; }
        // Only once the room being made is dug out and waits for its tiles to be claimed: the Imps finish it first.
        // With no room under way (a site just rejected, the next not chosen yet) nothing is tagged ahead either.
        bool dugOut = _site is Site current && current.Use is RoomSiteUse.Required or RoomSiteUse.Extra && !current.Growth && !current.Revealing
            && current.Connector.Concat(RoomInterior(current))
            .All(at => observation.Tiles[at].IsKnown && (observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0);
        if (!dugOut && _pendingRooms.Count == 0) { return false; }
        foreach (RoomTypeId room in _strategy.Rooms)
        {
            if (!_plannedRooms.TryGetValue(room, out Site plan) || plan.SuspendedAt is not null || plan.Use == RoomSiteUse.TreasuryGrowth
                || _site is Site active && active.Room == room || Owns(observation, room) || Price(observation, room) is null
                || !RoomPlanValid(observation, plan)) { continue; }
            if (plan.Connector.Count == 0)
            {
                bool vertical = plan.Entrance.Y < plan.Corner.Y || plan.Entrance.Y >= plan.Corner.Y + plan.Height;
                TilePos inward = vertical ? new TilePos(0, plan.Entrance.Y < plan.Corner.Y ? 1 : -1)
                    : new TilePos(plan.Entrance.X < plan.Corner.X ? 1 : -1, 0);
                var exterior = new TilePos(plan.Entrance.X - inward.X, plan.Entrance.Y - inward.Y);
                if (FindRoomConnection(observation, plan, exterior, plan.ExtendedFrom) is not List<TilePos> connection) { continue; }
                connection.Add(plan.Entrance);
                plan = plan with { Connector = connection };
                _plannedRooms[room] = plan;
                ReserveRoom(plan);
            }
            var purpose = new DigPurpose(DigPurposeKind.RoomSite, plan.Corner, room);
            TilePos[] way = [.. plan.Connector.Where(at => observation.Tiles[at].IsKnown
                && (observation.Tiles[at].Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Tagged)) == PlayerTileFlags.Solid)];
            if (way.Length > 0)
            {
                return MarkRuns(observation, actions, way, purpose, plan.Connector, way.Length).Count > 0;
            }
            TilePos[] work = [.. plan.Connector.Concat(RoomInterior(plan)).Distinct()];
            bool dragged = _squaresTagged.Contains((room, plan.Corner, plan.Width, plan.Height)) && _digPurposes.ContainsKey(purpose);
            if (!dragged && RoomInterior(plan).Any(at => (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) == 0
                    && (!observation.Tiles[at].IsKnown || (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0))
                && !actions.Contains(new PlayerAction.TagArea(plan.Corner, SiteEnd(plan)))
                && MarkForPurpose(observation, actions, plan.Corner, SiteEnd(plan), purpose, work))
            {
                _squaresTagged.Add((room, plan.Corner, plan.Width, plan.Height));
                NoteMore($"tag the planned {room} {plan.Width}x{plan.Height} at {plan.Corner} while another room is dug (R94)");
                return true;
            }
            // One room ahead: the rooms after it wait, so the Imps are not spread thin.
            return false;
        }
        return false;
    }

    private bool RevealRoomSite(PlayerObservation observation, Site plan, List<PlayerAction> actions)
    {
        bool vertical = plan.Entrance.Y < plan.Corner.Y || plan.Entrance.Y >= plan.Corner.Y + plan.Height;
        TilePos inward = vertical ? new TilePos(0, plan.Entrance.Y < plan.Corner.Y ? 1 : -1)
            : new TilePos(plan.Entrance.X < plan.Corner.X ? 1 : -1, 0);
        if (plan.Connector.Count == 0)
        {
            var exterior = new TilePos(plan.Entrance.X - inward.X, plan.Entrance.Y - inward.Y);
            List<TilePos>? connection = FindRoomConnection(observation, plan, exterior, plan.ExtendedFrom);
            if (connection is null) { return false; }
            connection.Add(plan.Entrance);
            plan = plan with { Connector = connection };
            _site = plan;
            ReserveRoom(plan);
        }
        var spine = new List<TilePos> { plan.Entrance };
        for (int step = 1; step <= (vertical ? plan.Height : plan.Width); step++)
        {
            spine.Add(new TilePos(plan.Entrance.X + inward.X * step, plan.Entrance.Y + inward.Y * step));
        }
        List<TilePos> route = [.. plan.Connector, .. spine];
        if (spine.All(at => PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player)))
        {
            TilePos[] unknownSides = [.. RoomRing(plan).Where(at => !observation.Tiles[at].IsKnown
                && (at.X >= plan.Corner.X && at.X < plan.Corner.X + plan.Width
                    || at.Y >= plan.Corner.Y && at.Y < plan.Corner.Y + plan.Height))];
            TilePos[] targets = [.. unknownSides.Select(at => new TilePos(Math.Clamp(at.X, plan.Corner.X, SiteEnd(plan).X),
                Math.Clamp(at.Y, plan.Corner.Y, SiteEnd(plan).Y))).Concat(RoomInterior(plan).Where(at => !observation.Tiles[at].IsKnown)).Distinct()];
            List<TilePos>? shortest = null;
            foreach (TilePos target in targets.OrderBy(at => at.Y).ThenBy(at => at.X))
            {
                foreach (TilePos from in RoomInterior(plan).Where(at => PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player)))
                {
                    var path = new List<TilePos> { from };
                    TilePos at = from;
                    while (at.Y != target.Y) { at = new TilePos(at.X, at.Y + Math.Sign(target.Y - at.Y)); path.Add(at); }
                    while (at.X != target.X) { at = new TilePos(at.X + Math.Sign(target.X - at.X), at.Y); path.Add(at); }
                    if (path.Any(cell => observation.Tiles[cell].IsKnown && !RoomInteriorAllowed(observation, cell, plan.Room, plan.Growth))) { continue; }
                    if (shortest is null || path.Count < shortest.Count) { shortest = path; }
                }
            }
            if (shortest is not null) { route.AddRange(shortest); }
        }
        // The owner drags the whole square at once, unseen tiles included (2026-12-08); the site is still checked as its
        // tiles come into view, and a rejected plan cancels the marks. Fogged tiles never show their tag, so the square is
        // dragged once, and again only after its dig was cancelled.
        var square = new DigPurpose(DigPurposeKind.RoomSite, plan.Corner, plan.Room);
        bool dragged = _squaresTagged.Contains((plan.Room, plan.Corner, plan.Width, plan.Height))
            && (_digPurposes.ContainsKey(square) || _digCandidates.Values.Any(candidate => candidate.Purpose == square));
        if (!dragged && Fits(actions, 1) && RoomInterior(plan).Any(at => (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) == 0
                && (!observation.Tiles[at].IsKnown || (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0))
            && !actions.Contains(new PlayerAction.TagArea(plan.Corner, SiteEnd(plan)))
            && MarkForPurpose(observation, actions, plan.Corner, SiteEnd(plan), square, route))
        {
            _squaresTagged.Add((plan.Room, plan.Corner, plan.Width, plan.Height));
            return true;
        }
        // The way in and the spine are straight lines: tag each as one rectangle, as the owner drags it.
        TilePos[] toDig = [.. route.Distinct().Where(at => observation.Tiles[at].IsKnown
            && (observation.Tiles[at].Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Tagged)) == PlayerTileFlags.Solid)];
        if (MarkRuns(observation, actions, toDig, new DigPurpose(DigPurposeKind.RoomSite, plan.Corner, plan.Room), route, toDig.Length).Count > 0)
        {
            return true;
        }
        return RevealKeptRoomRing(observation, plan, actions);
    }

    private bool RevealKeptRoomRing(PlayerObservation observation, Site site, List<PlayerAction> actions)
    {
        if (observation.HandCount > 0 || actions.Any(action => action is PlayerAction.PickUp or PlayerAction.DropAt)
            || !Fits(actions, 1) || (observation.Offers.Actions & PlayerActionKinds.PickUp) == 0) { return false; }
        TilePos[] unknown = [.. RoomRing(site).Concat(RoomInterior(site)).Where(at => !observation.Tiles[at].IsKnown && !OccludedRoomCorner(observation, site, at))];
        TilePos? landing = RoomInterior(site).Where(at => PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player)
                && !_noDrop.Contains(at) && RoomConnectionAllowed(observation, at)
                && (!_roomRevealSent.TryGetValue(at, out GameTick sent) || observation.Stamp.Tick.Value - sent.Value >= ReachRetryTicks))
            .Select(at => (At: at, Unseen: unknown.Count(ring => Chebyshev(ring, at) <= 1)))
            .Where(item => item.Unseen > 0).OrderByDescending(item => item.Unseen).ThenBy(item => item.At.Y).ThenBy(item => item.At.X)
            .Select(item => (TilePos?)item.At).FirstOrDefault();
        if (landing is not TilePos target) { return false; }
        PlayerVisibleThing? worker = observation.Things.Where(thing => IsOwnScoutWorker(observation, thing)
                && (thing.Actions & PlayerThingActions.PickUp) != 0 && Chebyshev(thing.Tile, target) > 1
                && !DownOn(observation, thing.Tile) && CanSpareMiningWorker(observation, thing.Tile))
            .OrderBy(thing => PlayerActionRoutines.DistanceSquared(thing.Tile, target)).Select(thing => (PlayerVisibleThing?)thing).FirstOrDefault();
        if (worker is not PlayerVisibleThing chosen) { return false; }
        TilePos[] admitted = _digPurposes.TryGetValue(new DigPurpose(DigPurposeKind.RoomSite, site.Corner, site.Room), out DigProgress? progress)
            ? [.. progress.Tiles.Keys.Where(at => observation.Tiles[at].IsKnown && ((observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0
                || (observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0 && !PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player)))] : [];
        TilePos? deliveryLanding = RoomInterior(site).Concat(site.Connector).Append(site.Entrance).Distinct()
            .Where(at => PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player)
                && !_noDrop.Contains(at) && !_refusedPit.Contains(at) && RoomConnectionAllowed(observation, at)
                && (admitted.Length > 0 ? admitted.Any(work => PlayerActionRoutines.DistanceSquared(at, work) == 1)
                    : InsideRoom(at, site) && unknown.Any(unseen => PlayerActionRoutines.DistanceSquared(at, unseen) == 1)))
            .OrderBy(at => PlayerActionRoutines.DistanceSquared(at, target)).ThenBy(at => at.Y).ThenBy(at => at.X)
            .Select(at => (TilePos?)at).FirstOrDefault();
        if (deliveryLanding is not TilePos delivery || _roomRevealSent.TryGetValue(delivery, out GameTick previous)
            && observation.Stamp.Tick.Value - previous.Value < ReachRetryTicks) { return false; }
        actions.Add(new PlayerAction.PickUp(chosen.Handle));
        _carryTo = delivery;
        _carryWorker = true;
        _carryForPit = true;
        _roomRevealSent[target] = observation.Stamp.Tick;
        _roomRevealSent[delivery] = observation.Stamp.Tick;
        NoteMore($"lift an Imp to {delivery} to inspect the kept {site.Room} wall ring; inspection target {target}, unseen [{string.Join(' ', unknown)}]");
        return true;
    }

    private static bool NeedsRoomExcavation(PlayerObservation observation, Site site)
    {
        return site.Connector.Concat(RoomInterior(site)).Any(at => !observation.Tiles[at].IsKnown || (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0)
            || RoomRing(site).Any(at => !observation.Tiles[at].IsKnown && !OccludedRoomCorner(observation, site, at));
    }

    private (RoomTypeId Room, TilePos Corner)? _blockedSite;

    private void AgeWalledSite(PlayerObservation observation)
    {
        if (_site is not Site site) { return; }
        // A mark left by another site (the plan moved on) is stale.
        if (_blockedSite is (RoomTypeId staleRoom, TilePos staleCorner) && (staleRoom != site.Room || staleCorner != site.Corner))
        {
            _blockedSite = null;
        }
        if (_blockedSite is not null)
        {
            _blockedSite = null;
            _thoughts.Add(new PlayerThought("room site", false, $"abandon {site.Room} {site.Width}x{site.Height} at {site.Corner}: its way in is another room's wall"));
            _failedSites.Add(site.Corner);
            _roomReservations.RemoveAll(reservation => reservation.Corner == site.Corner && reservation.Room == site.Room);
            _site = null;
            return;
        }
        if (!site.WorkStarted && _digPurposes.TryGetValue(new DigPurpose(DigPurposeKind.RoomSite, site.Corner, site.Room), out DigProgress? progress)
            && progress.Tiles.Count > 0)
        {
            site = site with { WorkStarted = true };
            _site = site;
        }
        if (!RoomIntentWanted(observation, site) || site.Use != RoomSiteUse.Recruiting && site.Growth && !site.WorkStarted && !Outgrown(observation, site.Room))
        {
            _roomReservations.RemoveAll(reservation => reservation.Room == site.Room && reservation.Corner == site.Corner);
            _site = null;
            return;
        }
        int remaining = site.Connector.Concat(RoomInterior(site)).Distinct().Sum(at =>
            !observation.Tiles[at].IsKnown ? 3 : (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0 ? 2 : observation.Tiles[at].Owner != observation.Stamp.Player ? 1 : 0);
        if (remaining < site.RemainingWork) { site = site with { RemainingWork = remaining, ProgressAt = observation.Stamp.Tick }; _site = site; }
        bool offered = Price(observation, site.Room) is not null;
        bool valid = offered && RoomPlanValid(observation, site);
        if (valid && observation.Stamp.Tick.Value - site.ProgressAt.Value < SiteTicks) { return; }
        if (!valid && offered && RoomPlanValid(observation, site, ignoreSafety: true))
        {
            _plannedRooms[site.Room] = site with { SuspendedAt = observation.Stamp.Tick };
            _site = null;
            _thoughts.Add(new PlayerThought("room site", false, $"suspend {site.Room} {site.Width}x{site.Height} at {site.Corner}: {DescribeRoomPlan(observation, site)}"));
            return;
        }
        _thoughts.Add(new PlayerThought("room site", false,
            $"abandon {site.Room} {site.Width}x{site.Height} at {site.Corner}: {(valid ? "stalled" : "invalid")}; {DescribeRoomPlan(observation, site)}"));
        if (valid) { _failedSites.Add(site.Corner); }
        _roomReservations.RemoveAll(reservation => reservation.Corner == site.Corner && reservation.Room == site.Room);
        _site = null;
    }

    private bool RoomPlanValid(PlayerObservation observation, Site site, bool ignoreSafety = false)
    {
        bool valid = RoomInterior(site).All(at => site.Revealing && !observation.Tiles[at].IsKnown || RoomInteriorTerrainAllowed(observation, at, site.Room, existing: true, ignoreSafety: ignoreSafety))
            && site.Connector.All(at => site.Revealing && !observation.Tiles[at].IsKnown || RoomConnectionAllowed(observation, at, ignoreSafety))
            && RoomRing(site).All(at => RoomOpening(at, site) || OccludedRoomCorner(observation, site, at) || observation.Tiles.Contains(at)
                && (site.Revealing && !observation.Tiles[at].IsKnown || (observation.Tiles[at].Flags & PlayerTileFlags.Solid) != 0
                && (observation.Tiles[at].Flags & PlayerTileFlags.GoldSeam) == 0));
        valid &= (_strategy.Dig != DigMode.Off && _strategy.Sites != RoomSites.None) || !NeedsRoomExcavation(observation, site);
        return valid;
    }

    private string DescribeRoomPlan(PlayerObservation observation, Site site)
    {
        string blocked = string.Join(' ', RoomInterior(site).Where(at => observation.Tiles[at].IsKnown
            && !RoomInteriorTerrainAllowed(observation, at, site.Room, existing: true)).Select(at =>
                $"{at}:{observation.Tiles[at].Flags}/{observation.Tiles[at].Owner.Value}/{observation.Tiles[at].Room}, abandoned={_abandoned.Contains(at)}, covered={_covered.Contains(at)}, castle={RoadCastleClosed(at)}, raid={DigRaidPaused(at)}, threat={PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1)}, door={observation.Doors.Any(door => door.Tile == at)}"));
        string connector = string.Join(' ', site.Connector.Where(at => observation.Tiles[at].IsKnown && !RoomConnectionAllowed(observation, at)).Select(at =>
            $"{at}:{observation.Tiles[at].Flags}/{observation.Tiles[at].Owner.Value}/{observation.Tiles[at].Room}, covered={_covered.Contains(at)}, threat={PlayerActionRoutines.ThreatNear(observation, at, _options.EngagedTiles + 1)}, raid={DigRaidPaused(at)}, castle={RoadCastleClosed(at)}, door={observation.Doors.Any(door => door.Tile == at)}"));
        string ringBlocked = string.Join(' ', RoomRing(site).Where(at => !RoomOpening(at, site) && !OccludedRoomCorner(observation, site, at)
            && (!site.Revealing || observation.Tiles[at].IsKnown) && (observation.Tiles[at].Flags & (PlayerTileFlags.Solid | PlayerTileFlags.GoldSeam)) != PlayerTileFlags.Solid)
            .Select(at => $"{at}:{observation.Tiles[at].Flags}/{observation.Tiles[at].Room}"));
        string gaps = string.Join(' ', RoomRing(site).Where(at => observation.Tiles[at].IsKnown
            && (observation.Tiles[at].Flags & PlayerTileFlags.Solid) == 0));
        return $"known interior {RoomInterior(site).Count(at => observation.Tiles[at].IsKnown)}/{site.Width * site.Height}, "
            + $"owned {RoomInterior(site).Count(at => PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player))}, "
            + $"tagged {RoomInterior(site).Count(at => (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0)}, "
            + $"interior blockers [{blocked}], connector blockers [{connector}], ring blockers [{ringBlocked}], ring openings [{gaps}], reservation conflict={RoomReservationConflict(observation, site)}, committed ring=[{string.Join(' ', RoomRing(site).Where(CommittedRingWork))}], mining interior=[{string.Join(' ', RoomInterior(site).Where(at => _miningFronts.Any(front => front.Path.Contains(at)) || _miningSurvey is GoldApproach survey && survey.Path.Contains(at)))}]";
    }
}
