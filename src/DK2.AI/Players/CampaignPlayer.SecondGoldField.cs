// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int MiningProgressWindowTicks = 192;
    private const int MiningCashWindowTicks = 160;
    private const int MiningSupplyGapTicks = 24;
    private const int MiningWorkerRadius = 1;
    private readonly HashSet<TilePos> _miningMarks = [];
    private readonly List<GoldApproach> _miningFronts = [];
    private readonly Dictionary<TilePos, MiningProgress> _miningProgress = [];
    private readonly Queue<(long Tick, int Gold, int TreasuryUsed, int TreasuryCapacity)> _miningCash = [];
    private PlayerStamp? _miningPreparedStamp;
    private GameTick? _lastMiningSupply;
    private int _miningPressure, _miningMarkAllowance;
    private bool _miningCashRising, _miningWorkerAvailable;
    private bool _miningStorageFull;
    private bool _holdGoldProspecting;

    private sealed class MiningProgress
    {
        public MiningProgress(GameTick tick, (PlayerTileFlags Flags, PlayerId Owner)[] terrain)
        {
            LastProgressTick = tick;
            Terrain = terrain;
        }

        public GameTick LastProgressTick { get; set; }
        public GameTick? LastStorageHold { get; set; }
        public GameTick? DemotedUntilTick { get; set; }
        public GameTick? LastSupplyTick { get; set; }
        public GoldApproach? DeliveredFront { get; set; }
        public HashSet<TilePos> DeliveredGoldField { get; } = [];
        public (PlayerTileFlags Flags, PlayerId Owner)[] Terrain { get; set; }
    }

    private bool IsMiningMark(TilePos tile)
    {
        return _miningMarks.Contains(tile);
    }

    private IEnumerable<PlayerCreatureSummary> MiningWorkers(PlayerObservation observation)
    {
        HashSet<PlayerThingHandle> corpses = [.. observation.Things.Where(thing => thing.IsCorpse).Select(thing => thing.Handle)];
        return observation.Creatures.Where(worker => _options.IsWorker(worker.Type)
            && (worker.Handle is not PlayerThingHandle handle || !corpses.Contains(handle)));
    }

    private int KnownMiningWorkerCount(PlayerObservation observation)
    {
        int summaries = MiningWorkers(observation).Count();
        return summaries > 0 ? summaries
            : observation.Things.Count(thing => !thing.IsCorpse && IsOwnScoutWorker(observation, thing));
    }

    private bool CanCreateMiningWorker(PlayerObservation observation)
    {
        if (_strategy.CreateImps <= 0 || (observation.Offers.Actions & PlayerActionKinds.CreateImpAt) == 0
            || observation.Offers.CreateImpCost is not ManaAmount price
            || (long)observation.Mana.Value - price.Value < _strategy.ManaReserve)
        {
            return false;
        }
        long netMana = (long)observation.ManaIncome.Value - observation.ManaUpkeep.Value;
        return netMana > 0 && price.Value <= netMana * _strategy.ImpPriceSeconds
            && !observation.Offers.Spells.Any(spell => spell.Spell == CreateImpSpell && (!spell.Affordable || !spell.Ready));
    }

    private void PrepareMining(PlayerObservation observation, TilePos home)
    {
        if (_miningPreparedStamp == observation.Stamp)
        {
            return;
        }
        GameTick? previousLook = _miningPreparedStamp?.Tick;
        _miningPreparedStamp = observation.Stamp;
        _miningWorkerAvailable = MiningWorkers(observation).Any()
            || observation.Things.Any(thing => !thing.IsCorpse && IsOwnScoutWorker(observation, thing))
            || CanCreateMiningWorker(observation);
        long now = observation.Stamp.Tick.Value;
        PlayerRoomSummary? treasury = ClosedLayout ? Summary(observation, RoomTypeId.Treasury) : null;
        _miningCash.Enqueue((now, observation.Gold.Value, treasury?.Used ?? 0, treasury?.Capacity ?? 0));
        bool wasFull = _miningStorageFull;
        _miningStorageFull = false;
        if (ClosedLayout)
        {
            long storage = TreasuryStorageCapacity(observation, treasury);
            int? heart = Owns(observation, RoomTypeId.DungeonHeart) ? _options.HeartGold : 0;
            long capacity = storage + (heart ?? 0);
            // A full store stays full until a tenth of it is spent: a store at its brim otherwise flips every payday and
            // wage, and each flip untags and retags the gold marks one tile at a time (owner, 2026-12-08).
            long threshold = wasFull ? capacity - capacity / 10 : capacity;
            _miningStorageFull = (storage > 0 || treasury is null) && heart.HasValue && capacity > 0 && observation.Gold.Value >= threshold;
        }
        while (_miningCash.Count > 1 && now - _miningCash.Peek().Tick > MiningCashWindowTicks)
        {
            _miningCash.Dequeue();
        }
        // Treasury changes are a cash-flow proxy: spending can conceal deposits, and this is not mined income.
        _miningCashRising = _miningCash.Zip(_miningCash.Skip(1), (left, right) => right.Gold > left.Gold).Any(rise => rise);
        long reserve = Math.Max(2000L, Math.Max(GoldNeed(observation), observation.WageBill.Value) * 3);
        _miningPressure = observation.Gold.Value < reserve ? 2 : _miningCashRising ? 0 : 1;
        // A full store cannot meet a higher reserve. Prospecting at the ordinary pressure can still open terrain.
        _holdGoldProspecting = _miningStorageFull && observation.Gold.Value < reserve;
        _miningMarkAllowance = 4 + 2 * _miningPressure;
        GoldApproach? previousSurvey = _miningSurvey;
        RefreshGoldRoutes(observation);
        foreach (MiningProgress delivered in _miningProgress.Values.Where(progress => progress.DeliveredGoldField.Count > 0))
        {
            ObserveDeliveredGoldField(observation.Tiles, delivered.DeliveredGoldField);
        }

        foreach (GoldApproach front in _miningFronts)
        {
            (PlayerTileFlags Flags, PlayerId Owner)[] terrain = MiningTerrain(observation, front);
            if (!_miningProgress.TryGetValue(front.Seam, out MiningProgress? progress))
            {
                progress = new MiningProgress(observation.Stamp.Tick, terrain);
                _miningProgress[front.Seam] = progress;
                if (!ClosedLayout) { continue; }
            }
            bool held = false;
            if (ClosedLayout)
            {
                held = StorageBlocksMiningFront(observation, front);
                if (progress.LastStorageHold is GameTick heldAt && previousLook == heldAt)
                {
                    progress.LastProgressTick = new GameTick(progress.LastProgressTick.Value + (now - heldAt.Value));
                }
                progress.LastStorageHold = held ? observation.Stamp.Tick : null;
            }
            if (!progress.Terrain.SequenceEqual(terrain) || _miningCashRising)
            {
                progress.Terrain = terrain;
                progress.LastProgressTick = observation.Stamp.Tick;
            }
            else if (!held && now - progress.LastProgressTick.Value >= MiningProgressWindowTicks
                && _rankedGold.Any(candidate => !SameMiningField(observation, candidate, front)))
            {
                progress.DemotedUntilTick = new GameTick(now + MiningProgressWindowTicks);
                progress.LastProgressTick = observation.Stamp.Tick;
            }
        }

        int workers = KnownMiningWorkerCount(observation);
        GoldApproach[] demoted = [.. _rankedGold.Where(front => _miningProgress.TryGetValue(front.Seam, out MiningProgress? progress)
            && progress.DemotedUntilTick is GameTick demotedUntil && demotedUntil.Value > now)];
        int committedFronts = _miningFronts.Count(front => IsGold(observation.Tiles[front.Seam])
            && GoldPathClear(observation, front.Path) && !demoted.Any(stalled => SameMiningField(observation, front, stalled)));
        int frontsWanted = Math.Max(committedFronts, _miningPressure > 0 ? Math.Clamp(workers, 1, 2) : 1);
        GoldApproach[] ranked = [.. _rankedGold.Where(front => IsGold(observation.Tiles[front.Seam])
                && GoldPathClear(observation, front.Path) && !InPlannedRoom(front.Seam))
            .OrderBy(front => demoted.Any(stalled => SameMiningField(observation, front, stalled)) ? 1 : 0)
            .ThenBy(front => front.Cost)
            .ThenBy(front => _miningFronts.Any(active => active.Seam == front.Seam) ? 0 : 1)];
        _miningFronts.Clear();
        foreach (GoldApproach front in ranked)
        {
            if (_miningFronts.All(active => !SameMiningField(observation, active, front)))
            {
                _miningFronts.Add(front);
                if (_miningFronts.Count >= frontsWanted) { break; }
            }
        }
        if (_holdGoldProspecting)
        {
            _miningSurvey = previousSurvey is GoldApproach issued && SurveyEarthInProgress(observation, issued) ? issued : null;
            return;
        }

        // R88: in the closed layout, look for new gold only while no gold is in view (a room square's vein included).
        bool knownVein = ClosedLayout && HasVisibleGold(observation);
        _miningSurvey = !knownVein && _miningFronts.Count == 0 || !ClosedLayout && _miningFronts.Count == 1 && workers > _miningFronts.Count && _miningPressure > 0
            ? _rankedSurveys.FirstOrDefault(survey => GoldPathClear(observation, survey.Path)
                && _miningFronts.All(front => survey.Dig != front.Dig && !survey.Path.Contains(front.Seam))) : null;
    }

    /// <summary>R87: a seam inside a reserved or active closed-layout room square is mined by digging the room.</summary>
    private bool InPlannedRoom(TilePos seam)
    {
        return ClosedLayout && (_site is Site active && InsideRoom(seam, active) || _roomReservations.Any(site => InsideRoom(seam, site)));
    }

    private bool SurveyEarthInProgress(PlayerObservation observation, GoldApproach survey)
    {
        return _strategy.PlanGoldRoutes && _strategy.Dig == DigMode.GoldFirst
            && GoldPathClear(observation, survey.Path)
            && _digPurposes.TryGetValue(new DigPurpose(DigPurposeKind.GoldSurvey, survey.Seam), out DigProgress? progress)
            && progress.Tiles.Keys.Any(at => !IsGold(observation.Tiles[at]) && (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0);
    }

    private bool StorageBlocksMiningFront(PlayerObservation observation, GoldApproach front)
    {
        if (!_miningStorageFull || !GoldPathClear(observation, front.Path)) { return false; }
        for (int step = front.Path.Count - 1; step >= 0; step--)
        {
            PlayerTile tile = observation.Tiles[front.Path[step]];
            if ((tile.Flags & PlayerTileFlags.Solid) != 0) { return IsGold(tile); }
        }
        return false;
    }

    private static (PlayerTileFlags Flags, PlayerId Owner)[] MiningTerrain(PlayerObservation observation, GoldApproach front)
    {
        return [.. front.Path.Select(at => (observation.Tiles[at].Flags & ~PlayerTileFlags.Tagged, observation.Tiles[at].Owner))];
    }

    private bool SameMiningField(PlayerObservation observation, GoldApproach left, GoldApproach right)
    {
        if (left.Dig == right.Dig || left.Path.Contains(right.Seam) || right.Path.Contains(left.Seam)) { return true; }
        var visited = new HashSet<TilePos> { left.Seam };
        var pending = new Queue<TilePos>();
        pending.Enqueue(left.Seam);
        while (pending.TryDequeue(out TilePos at))
        {
            if (at == right.Seam) { return true; }
            foreach ((int dx, int dy) in RouteDirections)
            {
                var next = new TilePos(at.X + dx, at.Y + dy);
                if (observation.Tiles.Contains(next) && IsGold(observation.Tiles[next]) && visited.Add(next))
                {
                    pending.Enqueue(next);
                }
            }
        }
        return false;
    }

    private IEnumerable<GoldApproach> MiningOrders()
    {
        return _miningSurvey is GoldApproach survey ? _miningFronts.Append(survey) : _miningFronts;
    }

    private bool MaintainMining(PlayerObservation observation, TilePos home, List<PlayerAction> actions)
    {
        PrepareMining(observation, home);
        if (!_miningWorkerAvailable || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0)
        {
            if (!_miningWorkerAvailable && _miningFronts.Count > 0) { Note("no Imp free to mine the front"); }
            return false;
        }
        GoldApproach[] orders = [.. MiningOrders()];
        int cleared = 0, marked = 0;
        foreach (TilePos mark in _miningMarks.ToList())
        {
            PlayerTile tile = observation.Tiles[mark];
            if ((tile.Flags & PlayerTileFlags.Tagged) == 0)
            {
                _miningMarks.Remove(mark);
                continue;
            }
            bool inVein = ClosedLayout && IsGold(tile) && GoldSafe(observation, mark)
                && orders.Any(front => VisibleVein(observation, front.Seam).Contains(mark));
            if (!inVein && (!orders.Any(front => front.Path.Contains(mark)) || !GoldTerrainAllowed(observation, mark)))
            {
                var untag = new PlayerAction.TagArea(mark, mark, Untag: true);
                if (cleared < 1 && Fits(actions, 1) && (!ClosedLayout || !actions.Contains(untag)))
                {
                    actions.Add(untag);
                    _miningMarks.Remove(mark);
                    cleared++;
                }
            }
        }
        foreach (GoldApproach front in orders)
        {
            foreach (TilePos mark in front.Path.Where(at => (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0))
            {
                _miningMarks.Add(mark);
            }
        }

        if (ClosedLayout)
        {
            // R87/R88: the owner tags the whole way to a vein and the vein in view at once, not a tile per decision.
            foreach (GoldApproach front in orders)
            {
                if (!Fits(actions, 1)) { break; }
                var wanted = new List<TilePos>();
                for (int step = front.Path.Count - 1; step >= 0; step--) { wanted.Add(front.Path[step]); }
                // Row by row, so each row of the vein is one drag.
                wanted.AddRange(VisibleVein(observation, front.Seam).Where(at => !wanted.Contains(at)).OrderBy(at => at.Y).ThenBy(at => at.X));
                TilePos[] open = [.. wanted.Where(at => (observation.Tiles[at].Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Diggable | PlayerTileFlags.Tagged))
                        == (PlayerTileFlags.Solid | PlayerTileFlags.Diggable)
                    && (GoldTerrainAllowed(observation, at) || IsGold(observation.Tiles[at]) && GoldSafe(observation, at))
                    && !actions.Contains(new PlayerAction.TagArea(at, at)))];
                List<TilePos> done = MarkRuns(observation, actions, open,
                    new DigPurpose(front == _miningSurvey ? DigPurposeKind.GoldSurvey : DigPurposeKind.GoldFront, front.Seam), front.Path,
                    open.Length);
                _miningMarks.UnionWith(done);
                marked += done.Count;
            }
            return cleared + marked > 0;
        }

        // Reserve actual target slabs before the narrow approach so intent survives ordinary excavation quotas.
        foreach (TilePos mark in orders.Select(front => front.Seam)
            .Concat(MiningApproachMarks(orders)))
        {
            if (marked >= 1 || !Fits(actions, 1) || _miningMarks.Count >= _miningMarkAllowance) { break; }
            PlayerTile tile = observation.Tiles[mark];
            if ((tile.Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Diggable | PlayerTileFlags.Tagged))
                    != (PlayerTileFlags.Solid | PlayerTileFlags.Diggable)
                || !GoldTerrainAllowed(observation, mark) || actions.Contains(new PlayerAction.TagArea(mark, mark)))
            {
                continue;
            }
            if (ClosedLayout)
            {
                GoldApproach chosen = orders.First(front => front.Path.Contains(mark));
                if (!MarkForPurpose(observation, actions, mark, mark,
                    new DigPurpose(chosen == _miningSurvey ? DigPurposeKind.GoldSurvey : DigPurposeKind.GoldFront, chosen.Seam), chosen.Path)) { continue; }
            }
            else
            {
                actions.Add(new PlayerAction.TagArea(mark, mark));
            }
            _miningMarks.Add(mark);
            marked++;
        }
        return cleared + marked > 0;
    }

    /// <summary>The known gold joined to <paramref name="seam"/> (at most 25 slabs): the vein a human sees and tags.</summary>
    private static List<TilePos> VisibleVein(PlayerObservation observation, TilePos seam)
    {
        var vein = new List<TilePos>();
        var pending = new Queue<TilePos>();
        var seen = new HashSet<TilePos> { seam };
        pending.Enqueue(seam);
        while (pending.TryDequeue(out TilePos at) && vein.Count < 25)
        {
            if (!observation.Tiles.Contains(at) || !IsGold(observation.Tiles[at])) { continue; }
            vein.Add(at);
            foreach ((int dx, int dy) in RouteDirections)
            {
                var next = new TilePos(at.X + dx, at.Y + dy);
                if (seen.Add(next)) { pending.Enqueue(next); }
            }
        }
        return vein;
    }

    private int MiningMarks(PlayerObservation observation)
    {
        return _miningMarks.Count(at => (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0);
    }

    private static IEnumerable<TilePos> MiningApproachMarks(IReadOnlyList<GoldApproach> orders)
    {
        int longest = orders.Count > 0 ? orders.Max(front => front.Path.Count) : 0;
        for (int step = 2; step <= longest; step++)
        {
            foreach (GoldApproach front in orders)
            {
                if (step <= front.Path.Count) { yield return front.Path[^step]; }
            }
        }
    }

    private TilePos? MiningLanding(PlayerObservation observation, GoldApproach front)
    {
        foreach (TilePos at in front.Path)
        {
            if (PlayerActionRoutines.IsOwnFloor(observation.Tiles[at], observation.Stamp.Player)
                && GoldSafe(observation, at) && !_noDrop.Contains(at) && !_refusedWork.Contains(at)
                && !_refusedImpTiles.Contains(at)
                && !observation.Doors.Any(door => door.Tile == at && (door.Locked || door.Owner != observation.Stamp.Player)))
            {
                return at;
            }
        }
        return null;
    }

    private int WorkersNearMining(PlayerObservation observation, TilePos landing)
    {
        return MiningWorkers(observation).Count(worker => !worker.InHand && worker.Tile is TilePos at
            && Chebyshev(at, landing) <= MiningWorkerRadius);
    }

    private int DesiredMiningWorkers(GoldApproach front)
    {
        return _miningPressure == 2 ? (front == _miningFronts.FirstOrDefault() ? 4 : 2) : 2;
    }

    private TilePos? MiningBirth(PlayerObservation observation)
    {
        return MiningStaffingLanding(observation, allowSurvey: true);
    }

    private TilePos? MiningStaffingLanding(PlayerObservation observation, bool allowSurvey)
    {
        return MiningStaffingFront(observation, allowSurvey) is GoldApproach front ? MiningLanding(observation, front) : null;
    }

    private GoldApproach? MiningStaffingFront(PlayerObservation observation, bool allowSurvey, bool forDelivery = false)
    {
        IEnumerable<GoldApproach> orders = allowSurvey && !_holdGoldProspecting ? MiningOrders() : _miningFronts;
        // A supplied Imp may be carrying gold home. Let a delivery work for a local progress window
        // before treating a worker walking away from its landing as a fresh staffing deficit.
        return orders.Select(front => (Front: front, Landing: MiningLanding(observation, front)))
            .Where(item => item.Landing is TilePos at && WorkersNearMining(observation, at) < DesiredMiningWorkers(item.Front))
            .Where(item => !forDelivery || MiningDeliveryDue(observation, item.Front, item.Landing!.Value))
            .OrderByDescending(item => DesiredMiningWorkers(item.Front) - WorkersNearMining(observation, item.Landing!.Value))
            .ThenBy(item => item.Front.Cost)
            .Select(item => item.Front).FirstOrDefault();
    }

    private bool MiningDeliveryDue(PlayerObservation observation, GoldApproach front, TilePos landing)
    {
        GameTick? lastSupply = _miningProgress.Values
            .Where(progress => progress.DeliveredFront is GoldApproach delivered
                && (progress.DeliveredGoldField.Count > 0 ? progress.DeliveredGoldField.Contains(front.Seam) : delivered.Seam == front.Seam))
            .Select(progress => progress.LastSupplyTick).Max();
        if (lastSupply is not GameTick supplied)
        {
            return WorkersNearMining(observation, landing) == 0 || _miningPressure == 2 && !_miningCashRising;
        }
        return _miningPressure == 2 && !_miningCashRising
            && observation.Stamp.Tick.Value - supplied.Value >= MiningProgressWindowTicks;
    }

    private int MiningWorkerTarget(PlayerObservation observation, int ordinaryTarget)
    {
        IEnumerable<GoldApproach> orders = _holdGoldProspecting ? _miningFronts : MiningOrders();
        int deficit = orders.Sum(front => MiningLanding(observation, front) is TilePos at
            ? Math.Max(0, DesiredMiningWorkers(front) - WorkersNearMining(observation, at)) : 0);
        int wanted = orders.Sum(DesiredMiningWorkers) + 2;
        return deficit > 0 ? Math.Max(ordinaryTarget, Math.Min(ordinaryTarget + 6, wanted)) : ordinaryTarget;
    }

    private bool CanSpareMiningWorker(PlayerObservation observation, TilePos workerTile)
    {
        int workers = Math.Max(1, KnownMiningWorkerCount(observation));
        int fronts = Math.Max(1, _miningFronts.Count);
        int fairShare = (workers + fronts - 1) / fronts;
        foreach (GoldApproach front in _miningFronts)
        {
            if (MiningLanding(observation, front) is TilePos at && Chebyshev(workerTile, at) <= MiningWorkerRadius
                && WorkersNearMining(observation, at) <= Math.Min(DesiredMiningWorkers(front), fairShare))
            {
                return false;
            }
        }
        return true;
    }

    private bool SupplyMiningWorker(PlayerObservation observation, TilePos home, List<PlayerAction> actions, bool allowSurvey = false)
    {
        if (observation.HandCount > 0 || !Fits(actions, 1)
            || (observation.Offers.Actions & PlayerActionKinds.PickUp) == 0
            || _lastMiningSupply is GameTick supplied && observation.Stamp.Tick.Value - supplied.Value < MiningSupplyGapTicks
            || MiningStaffingFront(observation, allowSurvey, forDelivery: true) is not GoldApproach front
            || MiningLanding(observation, front) is not TilePos landing
            || PlayerActionRoutines.ThreatNear(observation, home, _strategy.EnemyNearTiles)
            || PlayerActionRoutines.ThreatNear(observation, landing, _strategy.EnemyNearTiles))
        {
            return false;
        }
        PlayerVisibleThing? chosen = observation.Things.Where(thing => !thing.IsCorpse && IsOwnScoutWorker(observation, thing)
                && (thing.Actions & PlayerThingActions.PickUp) != 0 && GoldSafe(observation, thing.Tile)
                && !AtRoadPost(thing.Tile) && !DownOn(observation, thing.Tile) && Chebyshev(thing.Tile, landing) > MiningWorkerRadius
                && CanSpareMiningWorker(observation, thing.Tile))
            .OrderBy(thing => PlayerActionRoutines.DistanceSquared(thing.Tile, landing))
            .Select(thing => (PlayerVisibleThing?)thing).FirstOrDefault();
        if (chosen is not PlayerVisibleThing worker) { return false; }
        actions.Add(new PlayerAction.PickUp(worker.Handle));
        _carryTo = landing;
        _carryWorker = true;
        _carryForPit = false;
        _carryScout = false;
        _carryMiningSurvey = ClosedLayout && front == _miningSurvey;
        RememberMiningDelivery(observation, front);
        return true;
    }

    private void RememberMiningDelivery(PlayerObservation observation, GoldApproach front)
    {
        _lastMiningSupply = observation.Stamp.Tick;
        if (!_miningProgress.TryGetValue(front.Seam, out MiningProgress? progress))
        {
            progress = new MiningProgress(observation.Stamp.Tick, MiningTerrain(observation, front));
            _miningProgress[front.Seam] = progress;
        }
        progress.LastSupplyTick = observation.Stamp.Tick;
        progress.DeliveredFront = front;
        if (observation.Tiles[front.Seam].IsKnown && IsGold(observation.Tiles[front.Seam]))
        {
            progress.DeliveredGoldField.Add(front.Seam);
            ObserveDeliveredGoldField(observation.Tiles, progress.DeliveredGoldField);
        }
    }

    private static void ObserveDeliveredGoldField(PlayerTileGrid grid, HashSet<TilePos> field)
    {
        var pending = new Queue<TilePos>(field);
        while (pending.TryDequeue(out TilePos at))
        {
            foreach ((int dx, int dy) in RouteDirections)
            {
                var next = new TilePos(at.X + dx, at.Y + dy);
                if (grid.Contains(next) && grid[next].IsKnown && IsGold(grid[next]) && field.Add(next))
                {
                    pending.Enqueue(next);
                }
            }
        }
    }
}
