// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int RoadGuardTiles = 3;
    private const int RoadTrapLimit = 6;
    private const int RoadRoomSide = 4;
    private const int RoadRoomRetryTicks = 60;
    private const int RoadRoomFundingTicks = AttackCooldownTicks;
    private bool _roadReady, _roadOpened, _recallingCastleFighters;
    private const int CastleApproachTiles = 4;
    private const int PortalRecruitTiles = 4;
    private readonly HashSet<TilePos> _roadGuardGround = [];
    private TilePos? _roadGuardDrop;
    private const int RoadGuardRetryTicks = 96;
    private GameTick? _lastRoadRoom, _roadOwnedSince, _roadGuardSent;

    private TilePos? RoadPost
    {
        get
        {
            return _followUpAttack && _strategy.RoadHoldParty > 0 && _strategy.TakeAt.Count > 0 ? _strategy.TakeAt[^1] : null;
        }
    }

    private TilePos? ClosedRoadCastle
    {
        get
        {
            if (_roadReady || _strategy.RoadHoldParty <= 0 || _strategy.TakeAt.Count == 0)
            {
                return null;
            }
            return _followUpAttack ? _strategy.AttackAt : _strategy.AttackThen.Count > 0 ? _strategy.AttackThen[0] : null;
        }
    }

    private bool RoadCastleClosed(TilePos tile)
    {
        // Keep a moat or a door on the castle side intact while deploying the road guard.
        return ClosedRoadCastle is TilePos castle
            && Chebyshev(tile, castle) <= AttackFieldTiles
            && PlayerActionRoutines.DistanceSquared(tile, castle) <= PlayerActionRoutines.DistanceSquared(tile, _strategy.TakeAt[^1]);
    }

    private bool RecallCastleFighters(PlayerObservation observation, TilePos home, List<PlayerAction> actions)
    {
        if (_recallingCastleFighters && observation.HandCount > 0)
        {
            if ((observation.Offers.Actions & PlayerActionKinds.DropAt) == 0
                || PlayerActionRoutines.NearestOwnFloor(observation, home, _noDrop) is not TilePos safe)
            {
                return false;
            }
            int released = 0;
            while (released < observation.HandCount && Fits(actions, 1))
            {
                actions.Add(new PlayerAction.DropAt(safe));
                released++;
            }
            _lastDrop = (safe, observation.HandCount);
            Note($"return {released} fighters from the closed castle approach");
            return true;
        }
        _recallingCastleFighters = false;
        if (observation.HandCount != 0 || CastleTargetInFlight(observation) || ClosedRoadCastle is not TilePos castle
            || (observation.Offers.Actions & PlayerActionKinds.PickUp) == 0)
        {
            return false;
        }
        foreach (PlayerVisibleThing fighter in observation.Things
            .Where(thing => thing.Kind == PlayerThingKind.Creature && thing.Owner == observation.Stamp.Player
                && thing.CreatureType is CreatureTypeId type && !_options.IsWorker(type)
                && _options.StyleOf(type) != FightStyle.NonFighter && (thing.Actions & PlayerThingActions.PickUp) != 0
                && Chebyshev(thing.Tile, castle) <= CastleApproachTiles && RoadCastleClosed(thing.Tile))
            .OrderBy(thing => PlayerActionRoutines.DistanceSquared(thing.Tile, castle)))
        {
            if (!Fits(actions, 1))
            {
                break;
            }
            actions.Add(new PlayerAction.PickUp(fighter.Handle));
            _recallingCastleFighters = true;
        }
        if (_recallingCastleFighters)
        {
            Note($"recall fighters approaching {castle} before the road is held");
        }
        return _recallingCastleFighters;
    }

    private bool ClearCastleMarks(PlayerObservation observation, List<PlayerAction> actions)
    {
        if (ClosedRoadCastle is not TilePos castle || (observation.Offers.Actions & PlayerActionKinds.TagArea) == 0)
        {
            return false;
        }
        int removed = 0;
        for (int y = castle.Y - AttackFieldTiles; y <= castle.Y + AttackFieldTiles && Fits(actions, 1); y++)
        {
            for (int x = castle.X - AttackFieldTiles; x <= castle.X + AttackFieldTiles && Fits(actions, 1); x++)
            {
                var at = new TilePos(x, y);
                if (observation.Tiles.Contains(at) && (observation.Tiles[at].Flags & PlayerTileFlags.Tagged) != 0
                    && RoadCastleClosed(at) && !actions.Contains(new PlayerAction.TagArea(at, at, Untag: true)))
                {
                    actions.Add(new PlayerAction.TagArea(at, at, Untag: true));
                    removed++;
                }
            }
        }
        if (removed > 0)
        {
            Note($"clear {removed} castle marks while posting the road guard");
        }
        return removed > 0;
    }

    private bool AtRoadPost(TilePos tile)
    {
        return _roadGuardGround.Contains(tile);
    }

    private bool OnRoadPatrol(PlayerObservation observation, TilePos tile)
    {
        return AtRoadPost(tile) || _roadGuardGround.Any(at => observation.Tiles[at].Room == RoomTypeId.GuardRoom
            && Chebyshev(at, tile) == 1);
    }

    private bool RoadFighter(PlayerCreatureSummary creature)
    {
        return !creature.InHand && creature.FlowerKnown && creature.Petals >= 5
            && !_options.IsWorker(creature.Type) && _options.StyleOf(creature.Type) != FightStyle.NonFighter;
    }

    private bool RoadPostOwned(PlayerObservation observation, TilePos post)
    {
        return observation.Tiles.Contains(post) && PlayerActionRoutines.IsOwnFloor(observation.Tiles[post], observation.Stamp.Player);
    }

    private void CheckRoadHold(PlayerObservation observation)
    {
        if (RoadPost is not TilePos post)
        {
            _roadGuardGround.Clear();
            _roadEnemyLevel = 0;
            return;
        }
        bool ownsPost = RoadPostOwned(observation, post);
        _roadOwnedSince = ownsPost ? _roadOwnedSince ?? observation.Stamp.Tick : null;
        if (_attackDropping && _lastDrop is { Hand: int before } && observation.HandCount < before)
        {
            _roadOpened = true;
        }
        _roadGuardGround.Clear();
        bool staffedRoom = ownsPost && observation.Tiles[post].Room == RoomTypeId.GuardRoom;
        for (int y = post.Y - RoadGuardTiles; y <= post.Y + RoadGuardTiles; y++)
        {
            for (int x = post.X - RoadGuardTiles; x <= post.X + RoadGuardTiles; x++)
            {
                var at = new TilePos(x, y);
                if (RoadPostOwned(observation, at) && (staffedRoom ? observation.Tiles[at].Room == RoomTypeId.GuardRoom : Chebyshev(at, post) <= 1))
                {
                    _roadGuardGround.Add(at);
                }
            }
        }
        foreach (PlayerVisibleThing thing in observation.Things)
        {
            if (thing.Level > 0 && thing.CreatureType == _strategy.FollowUpPursuit && PlayerActionRoutines.IsThreat(observation, thing))
            {
                _roadEnemyLevel = thing.Level;
            }
        }

        bool heldLast = _roadReady;
        _roadReady = RoadHoldReadyForLanding(observation);
        if (_roadReady && !heldLast)
        {
            _thoughts.Add(new PlayerThought("hold", true, $"road held at {post}: strength {RoadStrength(observation)} / {RequiredRoadStrength}, {BuiltRoadTraps(observation)} built traps"));
        }
    }

    private const int ChaseParty = 3;
    private const int RoadTrapStrength = 6;
    private int _roadEnemyLevel;

    private int RequiredRoadStrength
    {
        get { return Math.Max(_strategy.RoadHoldParty * 9, _roadEnemyLevel * 8); }
    }

    private int RoadStrength(PlayerObservation observation)
    {
        return observation.Creatures.Where(c => RoadFighter(c) && c.Tile is TilePos tile && AtRoadPost(tile))
            .Sum(RoadFighterStrength) + BuiltRoadTraps(observation) * RoadTrapStrength;
    }

    private static int RoadFighterStrength(PlayerCreatureSummary creature)
    {
        // Each visible health band above the last quarter adds one unit per level.
        return creature.Level * Math.Clamp(creature.Petals - 3, 0, 4);
    }

    private bool RoadHoldReadyForLanding(PlayerObservation observation)
    {
        return RoadPost is not TilePos post || RoadPostOwned(observation, post)
            && !WaitingForRoadRoom(observation, post)
            && observation.Creatures.Any(c => RoadFighter(c) && c.Tile is TilePos tile && AtRoadPost(tile))
            && RoadStrength(observation) >= RequiredRoadStrength;
    }

    private int BuiltRoadTraps(PlayerObservation observation)
    {
        return RoadTrapTiles().Count(at => observation.OwnBuiltTraps.Any(trap => trap.Tile == at));
    }

    private bool CastleTargetInFlight(PlayerObservation observation)
    {
        return (_attackLaunched || _roadOpened) && RoadPost is TilePos post && _strategy.AttackAt is TilePos castle
            && observation.Things.Any(thing => thing.CreatureType == _strategy.FollowUpPursuit
                && PlayerActionRoutines.IsThreat(observation, thing)
                && PlayerActionRoutines.DistanceSquared(thing.Tile, post) < PlayerActionRoutines.DistanceSquared(thing.Tile, castle));
    }

    private void ReserveRoadChasers(PlayerObservation observation, List<PlayerVisibleThing> wave)
    {
        HashSet<PlayerThingHandle> chasers = [.. observation.Creatures
            .Where(c => RoadFighter(c) && wave.Any(fighter => fighter.Handle == c.Handle))
            .OrderByDescending(RoadFighterStrength).Take(ChaseParty).Select(c => c.Handle!.Value)];
        wave.RemoveAll(fighter => chasers.Contains(fighter.Handle));
    }

    private bool? PostRoadGuard(PlayerObservation observation, List<PlayerAction> actions, bool dangerAtHome)
    {
        if (observation.HandCount > 0 && _roadGuardDrop is TilePos drop)
        {
            _roadGuardDrop = null;
            if (!_failedDrops.Contains(drop) && RoadPostOwned(observation, drop)
                && (observation.Offers.Actions & PlayerActionKinds.DropAt) != 0)
            {
                int posted = 0;
                while (posted < observation.HandCount && Fits(actions, 1))
                {
                    actions.Add(new PlayerAction.DropAt(drop));
                    posted++;
                }
                if (posted < observation.HandCount)
                {
                    _roadGuardDrop = drop;
                }
                _lastDrop = (drop, observation.HandCount);
                _roadGuardSent = observation.Stamp.Tick;
                Note(posted == 1 ? $"post a fighter at {drop} to hold the road" : $"post {posted} fighters together at {drop} to hold the road");
                return true;
            }
        }
        if (FinishGuardBaseStage(observation, actions, dangerAtHome) is bool staged)
        {
            return staged;
        }
        if (_guardBaseStage is not null || observation.HandCount != 0 || dangerAtHome || _roadReady
            || CastleTargetInFlight(observation) || RoadPost is not TilePos post
            || !RoadPostOwned(observation, post) || WaitingForRoadRoom(observation, post)
            || PlayerActionRoutines.ThreatNear(observation, post, 2)
            || (observation.Offers.Actions & PlayerActionKinds.PickUp) == 0)
        {
            return null;
        }
        _roadGuardDrop = null;
        // An empty post still needs a guard when its traps already meet the strength threshold.
        int missing = Math.Max(1, RequiredRoadStrength - RoadStrength(observation));
        if (_strategy.RoadHoldParty > 1 && _roadGuardSent is GameTick sent
            && observation.Stamp.Tick.Value - sent.Value < RoadGuardRetryTicks)
        {
            return null;
        }
        // The recruit is fresh and still near the owned Portal. Handles change with each observation.
        int index = _strategy.RouteTake - 1;
        TilePos? portal = index >= 0 && index < _strategy.TakeAt.Count
            && observation.Tiles.Contains(_strategy.TakeAt[index])
            && observation.Tiles[_strategy.TakeAt[index]].Room == RoomTypeId.Portal
            && observation.Tiles[_strategy.TakeAt[index]].Owner == observation.Stamp.Player ? _strategy.TakeAt[index] : null;
        bool Recruit(PlayerVisibleThing thing)
        {
            return thing.Level == 1 && portal is TilePos source && Chebyshev(thing.Tile, source) <= PortalRecruitTiles;
        }

        List<PlayerVisibleThing> guards = [.. observation.Things
            .Where(thing => thing.Kind == PlayerThingKind.Creature && thing.Owner == observation.Stamp.Player && !AtRoadPost(thing.Tile)
                && thing.CreatureType.HasValue && (thing.Actions & PlayerThingActions.PickUp) != 0
                && observation.Creatures.Any(c => c.Handle == thing.Handle && RoadFighter(c) && RoadFighterStrength(c) > 0 && !c.Hungry && c.Mood is null or PlayerCreatureMood.Happy)
                && !PlayerActionRoutines.ThreatNear(observation, thing.Tile, _options.EngagedTiles))
            .OrderByDescending(Fearless)
            .ThenByDescending(thing => RoadFighterStrength(observation.Creatures.First(c => c.Handle == thing.Handle)))
            .ThenByDescending(Recruit)];
        int lifted = 0;
        bool? remote = null;
        GuardBaseAction? baseAction = null;
        foreach (PlayerVisibleThing guard in guards)
        {
            if (missing <= 0 || !Fits(actions, 1))
            {
                break;
            }
            if (guard.CreatureType is CreatureTypeId type && _options.HungryTypes.Contains(type)
                && _options.LairBeds.TryGetValue(type, out ObjectTypeId bed) && (remote ??= NeedsGuardBase(observation, post))
                && !GuardHasLocalBedUnderfoot(observation, guard.Tile, bed))
            {
                baseAction ??= PrepareGuardBase(observation, actions, post, guard, type, bed, canAct: lifted == 0);
                if (baseAction == GuardBaseAction.Acted)
                {
                    return true;
                }
                if (baseAction == GuardBaseAction.Waiting)
                {
                    if (lifted != 0)
                    {
                        break;
                    }
                    continue;
                }
                NoteMore($"post {_options.NameOf(type)} provisionally: no legal room pair near {post}");
            }
            lifted++;
            missing -= RoadFighterStrength(observation.Creatures.First(c => c.Handle == guard.Handle));
            actions.Add(new PlayerAction.PickUp(guard.Handle));
            NoteMore($"lift a level {guard.Level} {_options.NameOf(guard.CreatureType)}{(Recruit(guard) ? " from the Portal" : "")} for the road at {post}");
        }
        if (lifted == 0)
        {
            return null;
        }
        _roadGuardDrop = post;
        return true;
    }

    private long RoadGoldReserve(PlayerObservation observation)
    {
        return _strategy.GoldBudget == 1 ? GoldNeed(observation) : 0;
    }

    private long RoadTrapReserve(PlayerObservation observation)
    {
        return Math.Max(_strategy.UseRoomMinGold, RoadGoldReserve(observation));
    }

    private static bool RoadRoomAvailable(PlayerObservation observation, TilePos post)
    {
        return observation.Tiles[post].Room == default && (observation.Tiles[post].Flags & PlayerTileFlags.OwnTrap) == 0
            && Price(observation, RoomTypeId.GuardRoom).HasValue;
    }

    private bool WaitingForRoadRoom(PlayerObservation observation, TilePos post)
    {
        return RoadRoomAvailable(observation, post) && (Price(observation, RoomTypeId.GuardRoom) is long price
            && observation.Gold.Value - price >= RoadGoldReserve(observation)
            || _roadOwnedSince is GameTick since && observation.Stamp.Tick.Value - since.Value < RoadRoomFundingTicks);
    }

    private bool BuildRoadRoom(PlayerObservation observation, List<PlayerAction> actions)
    {
        if (_roadReady || ClosedLayout && _pendingRooms.ContainsKey(RoomTypeId.GuardRoom) || RoadPost is not TilePos post || !RoadPostOwned(observation, post) || !RoadRoomAvailable(observation, post)
            || !Fits(actions, 1) || (observation.Offers.Actions & PlayerActionKinds.BuildRoom) == 0
            || _lastRoadRoom is GameTick last && observation.Stamp.Tick.Value - last.Value < RoadRoomRetryTicks)
        {
            return false;
        }
        if (ClosedLayout && _site is Site pending && pending.Room == RoomTypeId.GuardRoom)
        {
            return BuildWalledRoom(observation, post, RoomTypeId.GuardRoom, grow: false, actions, RoadGoldReserve(observation));
        }
        if (ClosedLayout && _site is not null) { return false; }
        long price = Price(observation, RoomTypeId.GuardRoom)!.Value;
        for (int side = RoadRoomSide; side >= 1; side--)
        {
            if (observation.Gold.Value - price * side * side < RoadGoldReserve(observation)) { continue; }
            for (int y = post.Y; y > post.Y - side; y--)
            {
                for (int x = post.X; x > post.X - side; x--)
                {
                    var from = new TilePos(x, y);
                    if (!ClosedLayout)
                    {
                        var to = new TilePos(x + side - 1, y + side - 1);
                        if (!observation.Tiles.Contains(from) || !observation.Tiles.Contains(to)
                            || !PlayerActionRoutines.SquareFree(observation, from, side))
                        {
                            continue;
                        }
                        actions.Add(new PlayerAction.BuildRoom(RoomTypeId.GuardRoom, from, to));
                        _lastRoadRoom = observation.Stamp.Tick;
                        Note($"build a {side}x{side} Guard Room for the road at {post}");
                        return true;
                    }

                    if (!TryCreateWalledSite(observation, RoomTypeId.GuardRoom, from, side, side, null, out Site site)) { continue; }
                    if ((_strategy.Dig == DigMode.Off || _strategy.Sites == RoomSites.None) && NeedsRoomExcavation(observation, site)) { continue; }
                    site = site with { Use = RoomSiteUse.Road };
                    _site = site;
                    ReserveRoom(site);
                    bool acted = BuildWalledRoom(observation, post, RoomTypeId.GuardRoom, grow: false, actions, RoadGoldReserve(observation));
                    if (actions.Any(action => action is PlayerAction.BuildRoom { Room: RoomTypeId.GuardRoom }))
                    {
                        _lastRoadRoom = observation.Stamp.Tick;
                    }
                    return acted;
                }
            }
        }
        return false;
    }

    private IEnumerable<TilePos> RoadTrapTiles()
    {
        if (RoadPost is not TilePos post || _strategy.AttackAt is not TilePos castle)
        {
            yield break;
        }
        int dx = castle.X - post.X, dy = castle.Y - post.Y;
        int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
        for (int step = Math.Min(4, distance - 1); step > 0; step--)
        {
            int x = post.X + Math.Sign(dx) * ((Math.Abs(dx) * step + distance - 1) / distance);
            int y = post.Y + Math.Sign(dy) * ((Math.Abs(dy) * step + distance - 1) / distance);
            var at = new TilePos(x, y);
            yield return at;
            bool horizontal = Math.Abs(dx) >= Math.Abs(dy);
            yield return new TilePos(at.X + (horizontal ? 0 : 1), at.Y + (horizontal ? 1 : 0));
            yield return new TilePos(at.X - (horizontal ? 0 : 1), at.Y - (horizontal ? 1 : 0));
        }
    }

    private int RoadTraps(PlayerObservation observation)
    {
        return RoadTrapTiles().Count(at => observation.Tiles.Contains(at)
            && observation.Tiles[at].Owner == observation.Stamp.Player && (observation.Tiles[at].Flags & PlayerTileFlags.OwnTrap) != 0);
    }

    private PlayerAction.PlaceTrap? RoadTrap(PlayerObservation observation, long keep)
    {
        if (_strategy.MaxTraps <= 0 || RoadPost is not TilePos post || !RoadPostOwned(observation, post)
            || (observation.Offers.Actions & PlayerActionKinds.PlaceTrap) == 0
            || PlayerTrapRoutines.OwnTraps(observation.Tiles) >= _strategy.MaxTraps || RoadTraps(observation) >= RoadTrapLimit)
        {
            return null;
        }
        foreach (TilePos site in RoadTrapTiles())
        {
            if (!observation.Tiles.Contains(site) || RoomConstructionReserved(observation, site) || RoadCastleClosed(site) || _refusedTrapTiles.Contains(site)
                || !PlayerActionRoutines.IsOwnFloor(observation.Tiles[site], observation.Stamp.Player)
                || observation.Tiles[site].Room != default || (observation.Tiles[site].Flags & PlayerTileFlags.OwnTrap) != 0
                || PlayerActionRoutines.ThreatNear(observation, site, 1))
            {
                continue;
            }
            if (PlayerTrapRoutines.Choose(observation, site, keep) is PlayerWorkshopOffer trap)
            {
                return new PlayerAction.PlaceTrap(trap.Id, site);
            }
        }
        return null;
    }
}
