// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;

namespace DK2.AI;

/// <summary>
/// A captured observation for one keeper and one tick. It retains no mutable
/// world or creature references; advancing the simulation cannot change it.
/// </summary>
public sealed class KeeperView : INavByteGrid
{
    private readonly KeeperTileView[] _tiles;
    private readonly KeeperStaging? _staging;
    private readonly Dictionary<PlayerId, KeeperCreatureView[]> _ownedInOrder = [];
    private readonly AvailabilityState[] _availability;

    public KeeperView(GameDatabase database, WorldState world, PlayerId playerId,
        IEnumerable<PlayerId>? playerActivationOrder = null, KeeperStaging? staging = null)
    {
        Database = database;
        PlayerId = playerId;
        Tick = world.CurrentTick;
        Status = world.Player(playerId).Status;
        AlliedWith = world.Player(playerId).AlliedWith;
        _staging = staging;
        KeeperTurnCapture shared = staging?.CaptureOf(database, world) ?? new KeeperTurnCapture(database, world);
        // Original activation prepends to the active list. Hosts supply PLAYERS record order;
        // without it, use this simulation world's ascending creation order.
        PlayerOrder = Array.AsReadOnly((playerActivationOrder ?? shared.Players)
            .Where(id => id != PlayerIds.Unowned).Reverse().ToArray());
        Width = world.Width;
        Height = world.Height;
        Gold = GoldStore.Total(world, playerId);
        Mana = world.Player(playerId).Mana;
        ImpCount = ImpSupplyRules.ImpCount(world, playerId);
        Messages = Array.AsReadOnly(world.Messages.Entries.Where(m => m.PlayerId == playerId).ToArray());
        _tiles = shared.Tiles;
        _availability = [.. world.Player(playerId).Availabilities];
        foreach (byte id in shared.Players)
        {
            if (id < _statuses.Length)
            {
                _statuses[id] = world.Player(id).Status;
                _heartRuined[id] = world.Player(id).HeartRuined;
            }
        }

        OwnedTiles = shared.OwnedTiles(playerId);

        IReadOnlyList<RoomInstance> rooms = shared.Rooms;
        AllRooms = shared.RoomViews;
        OwnRooms = AllRooms.Where(r => r.OwnerPlayerId == playerId).ToList().AsReadOnly();
        // DK2's DungeonHeartPosition (player+0xB43) is the heart thing's tile, the room's middle
        // (0x004C5F60's two writers); a keeper whose heart room is gone keeps no position here.
        int heartIndex = ImpSupplyRules.HeartTileOf(world, database, playerId);
        Heart = HeartOf(playerId) ?? (heartIndex < 0 ? null : FromIndex(heartIndex));
        KeeperSpellDef? callToArms = database.KeeperSpellById(CallToArmsRules.SpellId);
        // The Sight step reads its refusals only when the spell is at availability 3 in this capture.
        KeeperSpellDef? sight = Availability(AvailabilityKind.Spell, KeeperSpellRules.SightOfEvil) == 3
            ? database.KeeperSpellById(KeeperSpellRules.SightOfEvil)
            : null;
        foreach (RoomInstance room in rooms)
        {
            if (room.OwnerPlayerId != playerId)
            {
                continue;
            }

            foreach (int index in room.TileIndices)
            {
                if (callToArms is not null && !KeeperSpellRules.PlaceAllowedInRoom(world, database, this, playerId, callToArms, FromIndex(index), room))
                {
                    _callRefusedTiles.Add(index);
                }

                if (sight is not null && !KeeperSpellRules.PlaceAllowedInRoom(world, database, this, playerId, sight, FromIndex(index), room))
                {
                    _sightRefusedTiles.Add(index);
                }
            }
        }
        // Each owner's acquisition-ordered list, the order DK2's keeper walks (ADR-0273).
        IReadOnlyDictionary<int, int> ranks = shared.OwnershipRanks;
        List<HandItem> hand = world.Player(playerId).Hand;
        HandItems = hand.ToArray();
        KeeperSpellDef? thunderbolt = database.KeeperSpellById(KeeperSpellRules.Thunderbolt);
        KeeperSpellDef? heal = database.KeeperSpellById(KeeperSpellRules.Heal);
        KeeperSpellDef? chicken = database.KeeperSpellById(KeeperSpellRules.Chicken);
        KeeperSpellDef? inferno = database.KeeperSpellById(KeeperSpellRules.Inferno);
        var creatures = new List<KeeperCreatureView>(world.Creatures.Count);
        foreach (CreatureState c in world.Creatures)
        {
            // A corpse record holds no state (-1) and no table row; it is never a candidate.
            bool hasState = CreatureStateMachine.HasState(c);
            // A creature falling from the hand is in DK2's state 76, which the steps leave alone.
            int state = c.LandingPending ? DropLandingRules.LandingState : c.Dk2StateId;
            int resolved = c.LandingPending ? state : hasState ? NeedRules.ResolvedStateId(c) : c.Dk2StateId;
            // The battle step's fighter: an own creature in the combat category through a walk.
            // DK2's held creature sits in state 76 or 78, outside that category; ours holds idle.
            bool fighter = hasState && c.OwnerPlayerId == playerId && !c.InHand
                && CreatureStateTable.Get(resolved).Category == CreatureStateCategory.Combat;
            creatures.Add(new KeeperCreatureView(
                c.Id, c.CreatureTypeId, c.OwnerPlayerId, c.Activity, c.Health, c.Level,
                c.LastSlapTick, HandRules.CanSlap(database, c, playerId),
                c.PosX, c.PosY, c.InHand, c.CarriedByCreatureId, c.RescuePriorityMask,
                HandRules.HasPickupPermission(world, database, c, playerId),
                HandRules.CanPickUp(world, database, c, playerId),
                state, resolved,
                hasState && DK2.Simulation.Combat.CombatRules.MayLookForAFight(world, database, c, false),
                CreatureLevelRules.MaxHealth(database, database.CreatureById(c.CreatureTypeId), c.Level),
                HandRules.LastDroppedCounter(c, world.CurrentTick.Value), hand.Contains(HandItem.Of(c)),
                ranks.TryGetValue(c.Id, out int rankOf) ? rankOf : -1,
                CallToArmsRules.IsUnderCallToArms(world, c),
                FightTargetOwner(world, c),
                fighter && callToArms is not null && KeeperSpellRules.PlaceAllowed(world, database, this, playerId, callToArms, c.Tile),
                c.OwnerPlayerId != playerId && c.Activity != CreatureActivity.Dead && thunderbolt is not null
                    && KeeperSpellRules.CreatureTargetAllowed(world, database, this, playerId, thunderbolt, c),
                c.CombatPitFighter, RoomMembershipRules.IsAttached(c),
                c.OwnerPlayerId == playerId && c.Activity != CreatureActivity.Dead && heal is not null
                    && KeeperSpellRules.CreatureTargetAllowed(world, database, this, playerId, heal, c),
                c.OwnerPlayerId != playerId && c.Activity != CreatureActivity.Dead && chicken is not null
                    && KeeperSpellRules.CreatureTargetAllowed(world, database, this, playerId, chicken, c),
                c.OwnerPlayerId != playerId && c.Activity != CreatureActivity.Dead && inferno is not null
                    && KeeperSpellRules.PlaceAllowed(world, database, this, playerId, inferno, c.Tile),
                c.ExperiencePoints, c.DroppedToDoJob, c.Anger,
                hasState ? CreatureActivityRules.Code(database.CreatureById(c.CreatureTypeId), c) : 0,
                c.SpeedEffectTicks > 0,
                c.HeldPlace.TileIndex, c.HeldPlaceSerial,
                hasState && DK2.Simulation.Combat.CombatRules.OnTortureDevice(c), c.CameThroughPortal));
        }
        Creatures = creatures.AsReadOnly();
        CallToArms = world.Player(playerId).CallToArms;
        Traps = shared.Traps;
        Doors = shared.Doors;
        var specials = new List<KeeperSpecialView>();
        foreach (ObjectState o in world.Objects)
        {
            if (o.OwnerPlayerId != playerId.Value || database.ObjectById(o.ObjectTypeId)?.IsSpecial != true)
            {
                continue;
            }

            TilePos at = FromIndex(o.TileIndex);
            specials.Add(new KeeperSpecialView(o.Id, o.ObjectTypeId, at.X, at.Y, o.CarriedByCreatureId >= 0));
        }
        specials.Sort(static (a, b) => a.ObjectId.CompareTo(b.ObjectId));
        Specials = specials.AsReadOnly();
    }

    /// <summary>The engagement target's owner as the battle step reads it: the creature's owner
    /// while it lives, the heart's, door's or trap's owner for a thing, 0 with no target.</summary>
    private static byte FightTargetOwner(WorldState world, CreatureState creature)
    {
        if (!CreatureStateMachine.HasState(creature))
        {
            return 0;
        }

        switch (creature.FightTargetKind)
        {
            case DK2.Simulation.Combat.FightTargetKind.Creature:
                CreatureState? target = world.CreatureById(creature.FightTargetId);
                return target is null || target.Activity == CreatureActivity.Dead ? (byte)0 : target.OwnerPlayerId;
            case DK2.Simulation.Combat.FightTargetKind.Heart:
            case DK2.Simulation.Combat.FightTargetKind.Door:
            case DK2.Simulation.Combat.FightTargetKind.Trap:
                return creature.FightTargetPlayerId;
            default:
                return 0;
        }
    }

    /// <summary>Two tiles east of the heart tile, at its centre: where the battle step's route test
    /// starts (<c>0x00503060</c>, heart x + 2).</summary>
    public static Fixed16Vector StagingPoint(TilePos heart)
    {
        return new Fixed16Vector(CreatureState.CentreOf(heart.X + 2) << 4, CreatureState.CentreOf(heart.Y) << 4);
    }

    /// <summary>The route test's mover (<c>0x004D1700</c> with options 1, 0, 0, 0): the player's
    /// own locked doors pass, no lava; its water flag is a stale global, taken as off.</summary>
    public static MoverProfile StagingWalker(PlayerId playerId)
    {
        return new MoverProfile(false, false, playerId.Value, RespectDoors: false, PassOwnLockedDoors: true, EntersPortalHole: false);
    }

    internal KeeperView(GameDatabase database, PlayerId playerId, GameTick tick, byte status, byte alliedWith, PlayerId[] playerIds,
        int width, int height, int gold, int impCount, TilePos? heart,
        KeeperTileView[] tiles, AvailabilityState[] availability,
        KeeperCreatureView[] creatures, KeeperTrapView[] traps, KeeperRoomView[] rooms, PlayerMessage[] messages,
        CallToArmsState callToArms = default, int mana = 0, byte[]? statuses = null, IEnumerable<int>? callRefusedTiles = null,
        bool[]? heartRuined = null, IEnumerable<int>? sightRefusedTiles = null, HandItem[]? hand = null,
        KeeperDoorView[]? doors = null, KeeperSpecialView[]? specials = null)
    {
        HandItems = hand ?? [];
        if (sightRefusedTiles is not null)
        {
            _sightRefusedTiles.UnionWith(sightRefusedTiles);
        }

        CallToArms = callToArms;
        Database = database;
        PlayerId = playerId;
        Tick = tick;
        Status = status;
        AlliedWith = alliedWith;
        if (statuses is not null)
        {
            Array.Copy(statuses, _statuses, Math.Min(statuses.Length, _statuses.Length));
        }

        if (heartRuined is not null)
        {
            Array.Copy(heartRuined, _heartRuined, Math.Min(heartRuined.Length, _heartRuined.Length));
        }

        if (callRefusedTiles is not null)
        {
            _callRefusedTiles.UnionWith(callRefusedTiles);
        }

        PlayerOrder = Array.AsReadOnly(playerIds);
        Width = width;
        Height = height;
        Gold = gold;
        Mana = mana;
        ImpCount = impCount;
        Heart = heart;
        _tiles = tiles;
        _availability = availability;
        Creatures = Array.AsReadOnly(creatures);
        Traps = Array.AsReadOnly(traps);
        Doors = Array.AsReadOnly(doors ?? []);
        Specials = Array.AsReadOnly(specials ?? []);
        Messages = Array.AsReadOnly(messages);
        AllRooms = Array.AsReadOnly(rooms);
        OwnRooms = rooms.Where(r => r.OwnerPlayerId == playerId).ToList().AsReadOnly();
        OwnedTiles = tiles.Count(t => t.OwnerPlayerId == playerId);
    }

    internal IReadOnlyList<AvailabilityState> AvailabilityEntries
    {
        get
        {
            return _availability;
        }
    }

    internal IReadOnlyList<byte> StatusEntries
    {
        get
        {
            return _statuses;
        }
    }

    internal IReadOnlyList<bool> HeartRuinedEntries
    {
        get
        {
            return _heartRuined;
        }
    }

    /// <summary>Whether a player's own heart is gone (<see cref="PlayerState.HeartRuined"/>). The random
    /// room draw reads the room's ruin instead (<see cref="KeeperRoomView.Ruined"/>, ADR-0662).</summary>
    public bool HeartRuined(PlayerId playerId)
    {
        return playerId.Value < _heartRuined.Length && _heartRuined[playerId.Value];
    }

    internal IEnumerable<int> CallRefusedTiles
    {
        get
        {
            return _callRefusedTiles.OrderBy(i => i);
        }
    }

    internal IEnumerable<int> SightRefusedTiles
    {
        get
        {
            return _sightRefusedTiles.OrderBy(i => i);
        }
    }

    /// <summary>Every player's status (<c>player+0x19A</c>) by id, 0 for an id the world lacks.</summary>
    public byte StatusOf(PlayerId playerId)
    {
        return playerId.Value < _statuses.Length ? _statuses[playerId.Value] : (byte)0;
    }

    /// <summary>A player's <c>DungeonHeartPosition</c>: the middle of its Dungeon Heart room, or null
    /// when it has none; the attack planner reads a missing one as tile (0, 0), as DK2's zeroed
    /// field would be.</summary>
    public TilePos? HeartOf(PlayerId playerId)
    {
        foreach (KeeperRoomView room in AllRooms)
        {
            if (room.OwnerPlayerId == playerId && room.Definition.RoomId == (byte)RoomTypeId.DungeonHeart)
            {
                return Centre(room);
            }
        }

        return null;
    }

    /// <summary>A room's first slab (<c>+0x2D</c>), the head of its chain: the tile it was founded on,
    /// kept as others join.</summary>
    public TilePos FirstSlabOf(KeeperRoomView room)
    {
        return room.ChainOrder.Count == 0 ? Centre(room) : FromIndex(room.ChainOrder[0]);
    }

    /// <summary>A room's <c>CentrePos</c> (<c>+0x27</c>) as <c>0x004E4590</c> writes it: the first slab
    /// plus one for a Portal, plus three for the Heart, the first slab itself for ids 18 to 24, and
    /// otherwise the slabs' integer centroid, or, when the centroid is not the room's, the first
    /// room tile on the square spiral out from it: east, south, west, north, every second side one
    /// longer (<c>0x004E4759..0x004E4954</c>, as <c>RoomIndex.FindOrdinaryCentre</c>).</summary>
    public TilePos PositionOf(KeeperRoomView room)
    {
        TilePos first = FirstSlabOf(room);
        switch (room.Definition.RoomId)
        {
            case (byte)RoomTypeId.Portal or (byte)RoomTypeId.HeroPortal: return new TilePos(first.X + 1, first.Y + 1);
            case (byte)RoomTypeId.DungeonHeart: return new TilePos(first.X + 3, first.Y + 3);
            case >= (byte)RoomTypeId.HeroGateFinal and <= (byte)RoomTypeId.MercenaryGate: return first;
        }
        if (room.TileIndices.Count == 0)
        {
            return first;
        }

        int sumX = 0, sumY = 0;
        foreach (int index in room.TileIndices) { sumX += index % Width; sumY += index / Width; }
        var centroid = new TilePos(sumX / room.TileIndices.Count, sumY / room.TileIndices.Count);
        if (room.TileIndices.Contains(IndexOf(centroid)))
        {
            return centroid;
        }

        return FirstRoomTileSpirallingOutFrom(centroid, room);
    }

    /// <summary>Walks the square spiral round a point (sides of 1, 1, 2, 2, 3, 3, ... tiles) and
    /// returns the first tile of the room it steps on. The room has a tile and the spiral covers the
    /// plane, so the walk ends.</summary>
    private TilePos FirstRoomTileSpirallingOutFrom(TilePos centre, KeeperRoomView room)
    {
        TilePos point = centre;
        for (int side = 0; ; side++)
        {
            TilePos step = SpiralSteps[side % SpiralSteps.Length];
            int sideLength = (side / 2) + 1;
            for (int walked = 0; walked < sideLength; walked++)
            {
                point += step;
                if (InBounds(point) && room.TileIndices.Contains(IndexOf(point)))
                {
                    return point;
                }
            }
        }
    }

    /// <summary>East, south, west, north.</summary>
    private static readonly TilePos[] SpiralSteps = [new TilePos(1, 0), new TilePos(0, 1), new TilePos(-1, 0), new TilePos(0, -1)];

    /// <summary>The place validators of a Call to Arms cast at a tile (<c>0x004BB8A0</c>): location
    /// 4's navigation solid bit, and target 4's exclusions on the keeper's own room tiles, captured
    /// with the observation.</summary>
    public bool CallToArmsPlaceAllowed(TilePos at)
    {
        return InBounds(at) && !NavBytes.IsSolid(Tile(at).NavigationByte) && !_callRefusedTiles.Contains(IndexOf(at));
    }

    /// <summary>The place validators of a Sight of Evil cast at a tile (<c>0x004BB8A0</c>): location 5
    /// admits anything, so only target 4's exclusions on the keeper's own room tiles refuse; captured
    /// only while spell 1 is at availability 3, the one case the Sight step asks.</summary>
    public bool SightPlaceAllowed(TilePos at)
    {
        return InBounds(at) && !_sightRefusedTiles.Contains(IndexOf(at));
    }

    /// <summary>A tile whose owner <c>0x004BF390</c> calls an enemy: not this keeper and not allied,
    /// unowned land included, since DK2 holds it for the neutral player.</summary>
    public bool IsEnemyLand(TilePos at)
    {
        return InBounds(at) && !AreAllied(Tile(at).OwnerPlayerId);
    }

    /// <summary><c>0x004FDB90</c>: enemy land on any of the nine tiles around and under a tile.</summary>
    public bool EnemyLandAround(TilePos at)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (IsEnemyLand(new TilePos(at.X + dx, at.Y + dy)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The route query a creature's reachability test asks (<c>0x004D0E60</c> →
    /// <c>0x004D0E10</c>) over the captured navigation bytes: whether a mover routes between two
    /// positions in 4096ths, and the waypoints when a list is given. Deterministic from the
    /// capture. Within a turn of the computer keepers it asks their copy of the game's mesh, where
    /// each question moves the locate cache the next one starts from (<see cref="KeeperStaging.Router"/>); any other view builds a
    /// mesh of its own. DK2 answers the last question asked again from memory, without look-ups (Q1997); ours looks up.</summary>
    /// <param name="locateAgain">The mode <c>0x2000</c> question (<see cref="MeshRouter.TryRoute(NavPoint, NavPoint, MoverProfile, List{NavPoint}, RoutePointKind, bool)"/>).</param>
    public bool CanRoute(int fromX, int fromY, int toX, int toY, MoverProfile mover, List<Fixed16Vector>? points = null, bool locateAgain = false)
    {
        MeshRouter router = _staging?.Router ?? (_router ??= new MeshRouter(NavMesh.Build(this)));
        _waypoints.Clear();
        if (!router.TryRoute(new NavPoint(fromX >> 4, fromY >> 4), new NavPoint(toX >> 4, toY >> 4), mover, _waypoints,
            RoutePointKind.GateMidpoints, locateAgain))
        {
            return false;
        }

        if (points is not null)
        {
            foreach (NavPoint p in _waypoints)
            {
                points.Add(new Fixed16Vector(p.X << 8, p.Y << 8));
            }
        }

        return true;
    }

    /// <summary>The battle step's route question (<c>0x005031FC</c>): whether <see cref="StagingWalker"/> routes from
    /// <see cref="StagingPoint"/> to the fighter; false without a Heart.</summary>
    public bool HeartRoutesTo(KeeperCreatureView fighter)
    {
        if (Heart is not TilePos heart)
        {
            return false;
        }

        Fixed16Vector start = StagingPoint(heart);
        return CanRoute(start.X >> 4, start.Y >> 4, fighter.PosX, fighter.PosY, StagingWalker(PlayerId));
    }

    private readonly byte[] _statuses = new byte[8];
    private readonly bool[] _heartRuined = new bool[8];
    private readonly HashSet<int> _callRefusedTiles = new HashSet<int>();
    // Built on first use from AllRooms, so a view rebuilt from a snapshot answers the same, and a
    // tick with no reinforcement spiral allocates nothing.
    private HashSet<int>? _floorSlotTiles;
    private readonly HashSet<int> _sightRefusedTiles = new HashSet<int>();
    private MeshRouter? _router;
    private readonly List<NavPoint> _waypoints = new List<NavPoint>();

    public GameDatabase Database { get; }
    public PlayerId PlayerId { get; }
    public GameTick Tick { get; }
    public byte Status { get; }
    public byte AlliedWith { get; }
    public IReadOnlyList<PlayerId> PlayerOrder { get; }

    public bool AreAllied(PlayerId otherId)
    {
        return otherId == PlayerId
        || (otherId.Value < 8 && (AlliedWith & (1 << otherId.Value)) != 0);
    }

    public IReadOnlyList<KeeperCreatureView> Creatures { get; }
    /// <summary>An owner's creature list in DK2's order, held ones included; a corpse is a different thing there.</summary>
    internal IEnumerable<KeeperCreatureView> OwnedCreaturesInOrder(PlayerId player)
    {
        if (!_ownedInOrder.TryGetValue(player, out KeeperCreatureView[]? owned))
        {
            owned = [.. Creatures.Where(c => c.OwnerPlayerId == player && c.OwnershipRank >= 0 && c.Activity != CreatureActivity.Dead)
                .OrderBy(c => c.OwnershipRank)];
            _ownedInOrder[player] = owned;
        }

        return owned;
    }
    internal bool IsWorker(KeeperCreatureView creature)
    {
        return ((Database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker);
    }
    public IReadOnlyList<KeeperTrapView> Traps { get; }
    public IReadOnlyList<KeeperDoorView> Doors { get; }
    /// <summary>The keeper's own <c>TypeSpecial</c> objects, by ascending object id.</summary>
    public IReadOnlyList<KeeperSpecialView> Specials { get; }
    public IReadOnlyList<PlayerMessage> Messages { get; }

    /// <summary>This keeper's Call to Arms: on, its flag's tile and the turn its upkeep starts.</summary>
    public CallToArmsState CallToArms { get; }

    public IReadOnlyList<KeeperRoomView> AllRooms { get; }
    public IReadOnlyList<KeeperRoomView> OwnRooms { get; }

    /// <summary>The keeper's <c>DungeonHeartPosition</c>, the middle of its Dungeon Heart room, or
    /// null when it has none left.</summary>
    public TilePos? Heart { get; }

    public int OwnedTiles { get; }

    public int Gold { get; }

    /// <summary>The keeper's mana pool (<c>player+0x82</c>), which the battle step's cast tests.</summary>
    public int Mana { get; }
    public int ImpCount { get; }

    /// <summary>Things in this keeper's hand, against <see cref="HandRules.Capacity"/>.</summary>
    public int HandCount
    {
        get
        {
            return HandItems.Count;
        }
    }

    /// <summary>The hand's list in pick-up order (<c>player+0xB2</c>); a drop takes the last.</summary>
    public IReadOnlyList<HandItem> HandItems { get; }

    /// <summary>The navigation byte captured for a tile (<see cref="INavByteGrid"/>).</summary>
    public byte NavByte(int x, int y)
    {
        return _tiles[(y * Width) + x].NavigationByte;
    }

    /// <summary>The availability row for a kind and type, or null when the player has none.</summary>
    public AvailabilityState? AvailabilityRow(AvailabilityKind kind, int typeId)
    {
        foreach (AvailabilityState entry in _availability)
        {
            if (entry.Kind == kind && entry.TypeId == typeId)
            {
                return entry;
            }
        }

        return null;
    }

    public int Width { get; }
    public int Height { get; }
    public int TileCount
    {
        get
        {
            return _tiles.Length;
        }
    }

    public bool InBounds(TilePos p)
    {
        return p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;
    }

    public int IndexOf(TilePos p)
    {
        return (p.Y * Width) + p.X;
    }

    public TilePos FromIndex(int index)
    {
        return new TilePos(index % Width, index / Width);
    }

    public KeeperTileView Tile(TilePos p)
    {
        if (!InBounds(p))
        {
            throw new ArgumentOutOfRangeException(nameof(p));
        }

        return _tiles[IndexOf(p)];
    }

    public int Availability(AvailabilityKind kind, int typeId)
    {
        foreach (AvailabilityState entry in _availability)
        {
            if (entry.Kind == kind && entry.TypeId == typeId)
            {
                return entry.Value;
            }
        }

        return 1;
    }

    public bool IsUpgraded(AvailabilityKind kind, int typeId)
    {
        foreach (AvailabilityState entry in _availability)
        {
            if (entry.Kind == kind && entry.TypeId == typeId)
            {
                return entry.Upgraded;
            }
        }

        return false;
    }

    public TerrainDef Terrain(TilePos p)
    {
        return Database.TerrainById(Tile(p).TerrainId);
    }

    /// <summary>The simulation's placement verdict, predicted over the captured tiles.</summary>
    public RoomPlacement CanBuild(TilePos p, RoomDef room)
    {
        if (!InBounds(p))
        {
            return RoomPlacement.OffMap;
        }

        TerrainDef terrain = Terrain(p);
        bool touches = (terrain.IsWater || terrain.IsLava) && TouchesOwnFloor(p);
        RoomPlacement verdict = RoomRules.CanBuild(Database, Tile(p).ToTileState(), room, PlayerId, touches);
        return verdict == RoomPlacement.Allowed && IsObstructed(p) ? RoomPlacement.Obstructed : verdict;
    }

    /// <summary><see cref="RoomRules.IsObstructed"/> over the captured things (<c>0x0044F800</c>).</summary>
    private bool IsObstructed(TilePos p)
    {
        foreach (KeeperTrapView trap in Traps)
        {
            if (trap.X == p.X && trap.Y == p.Y)
            {
                return true;
            }
        }

        foreach (KeeperDoorView door in Doors)
        {
            if (door.X == p.X && door.Y == p.Y)
            {
                return true;
            }
        }

        foreach (KeeperCreatureView c in Creatures)
        {
            if (c.PosX >> 12 == p.X && c.PosY >> 12 == p.Y && c.OwnerPlayerId != PlayerId
                && !c.InHand && c.Health > 0 && c.Activity is not (CreatureActivity.Dying or CreatureActivity.Dead)
                && c.CreatureTypeId != DK2.Simulation.Combat.CombatRules.ImpCreatureTypeId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><see cref="OwnFloorRules"/> over the captured tiles (<c>0x00453B30</c>).</summary>
    public bool TouchesOwnFloor(TilePos p)
    {
        ReadOnlySpan<int> dx = OwnFloorRules.NeighbourDx, dy = OwnFloorRules.NeighbourDy;
        for (int i = 0; i < dx.Length; i++)
        {
            var n = new TilePos(p.X + dx[i], p.Y + dy[i]);
            if (!InBounds(n))
            {
                continue;
            }

            KeeperTileView t = Tile(n);
            if (OwnFloorRules.IsOwnFloor(Database.TerrainById(t.TerrainId), t.OwnerPlayerId, PlayerId))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Solid and not impenetrable: rock an imp can dig (the original's tile predicate, §5.2).</summary>
    public bool IsDiggable(TilePos p)
    {
        if (!InBounds(p))
        {
            return false;
        }

        TerrainDef t = Terrain(p);
        return t.IsSolid && !t.IsImpenetrable;
    }

    /// <summary>Solid, or off the map.</summary>
    public bool IsSolid(TilePos p)
    {
        return !InBounds(p) || Terrain(p).IsSolid;
    }

    public bool IsWater(TilePos p)
    {
        return InBounds(p) && Terrain(p).IsWater;
    }

    public bool IsLava(TilePos p)
    {
        return InBounds(p) && Terrain(p).IsLava;
    }

    /// <summary>Open ground a creature walks on: not solid, not water, not lava.</summary>
    public bool IsPassable(TilePos p)
    {
        if (!InBounds(p))
        {
            return false;
        }

        TerrainDef t = Terrain(p);
        return !t.IsSolid && !t.IsWater && !t.IsLava;
    }

    public bool IsMine(TilePos p)
    {
        return InBounds(p) && Tile(p).OwnerPlayerId == PlayerId;
    }

    /// <summary>Threat-reader candidate gate: ownership and navigation bit 3 (0x00509200).</summary>
    public bool IsThreatDropCandidate(TilePos p)
    {
        return IsMine(p) && !NavBytes.IsSolid(Tile(p).NavigationByte);
    }

    /// <summary><c>0x00454110</c>: a room tile the floor-slot test accepts, any owner's room.</summary>
    public bool IsFloorSlot(TilePos p)
    {
        if (!InBounds(p))
        {
            return false;
        }

        if (_floorSlotTiles is null)
        {
            _floorSlotTiles = new HashSet<int>();
            foreach (KeeperRoomView room in AllRooms)
            {
                if (!AutoFurnitureRules.RefusesEveryFloorSlot(room.Definition))
                {
                    _floorSlotTiles.UnionWith(room.FloorSlots);
                }
            }
        }
        return _floorSlotTiles.Contains(IndexOf(p));
    }

    /// <summary>The response spiral's gate in <c>0x004FE0B0</c>: the threat reader's gate plus the
    /// floor-slot refusal (<c>0x004FE662</c>, <c>0x004FE701</c>, <c>0x004FE799</c>), which the position
    /// reader does not apply.</summary>
    public bool IsResponseDropCandidate(TilePos p)
    {
        return IsThreatDropCandidate(p) && !IsFloorSlot(p);
    }

    /// <summary>World slot <c>+0x208</c> (<c>0x00509200</c>): the route map's solid bit; off the map
    /// is solid.</summary>
    public bool IsNavSolid(TilePos p)
    {
        return !InBounds(p) || NavBytes.IsSolid(Tile(p).NavigationByte);
    }

    /// <summary><see cref="BlueprintPlacementRules.CanTrap"/> (<c>0x00450EB0</c>) over the captured
    /// tiles, things and the <paramref name="pending"/> ones this tick has placed.</summary>
    public bool CanPlaceTrap(TilePos p, IReadOnlyCollection<TilePos>? pending = null)
    {
        if (!InBounds(p) || Tile(p).OwnerPlayerId != PlayerId)
        {
            return false;
        }

        TerrainDef terrain = Terrain(p);
        if (terrain.IsSolid || Database.RoomByTerrain(terrain.TerrainId) is not null)
        {
            return false;
        }

        if (pending is not null && pending.Contains(p))
        {
            return false;
        }

        foreach (KeeperDoorView d in Doors)
        {
            if (d.X == p.X && d.Y == p.Y)
            {
                return false;
            }
        }

        foreach (KeeperTrapView t in Traps)
        {
            if (t.X == p.X && t.Y == p.Y)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary><see cref="BlueprintPlacementRules.CanDoor"/> (<c>0x00450DB0</c>): the trap's tests
    /// and, unless a Barricade, solid tiles on both sides north and south or east and west.</summary>
    public bool CanPlaceDoor(TilePos p, DoorDef door, IReadOnlyCollection<TilePos>? pending = null)
    {
        if (!CanPlaceTrap(p, pending))
        {
            return false;
        }

        if (((door.Flags & DoorFlags.Barricade) == DoorFlags.Barricade))
        {
            return true;
        }

        return (IsSolid(new TilePos(p.X, p.Y - 1)) && IsSolid(new TilePos(p.X, p.Y + 1)))
            || (IsSolid(new TilePos(p.X + 1, p.Y)) && IsSolid(new TilePos(p.X - 1, p.Y)));
    }

    public bool HasRoom(TilePos p)
    {
        return InBounds(p) && Terrain(p).IsRoom;
    }

    public bool IsTaggedByMe(TilePos p)
    {
        return InBounds(p) && Tile(p).IsTaggedBy(PlayerId);
    }

    public bool IsTaggedByAnyone(TilePos p)
    {
        return InBounds(p) && Tile(p).IsTaggedByAnyone;
    }

    /// <summary>Solid rock that yields gold when dug.</summary>
    public bool IsGoldRock(TilePos p)
    {
        if (!InBounds(p))
        {
            return false;
        }

        TerrainDef t = Terrain(p);
        return t.IsSolid && t.GoldValue > 0;
    }

    /// <summary>A room instance may be dug into or built on when it is nobody's or the neutral side's.</summary>
    public static bool IsNeutral(KeeperRoomView room)
    {
        return room.OwnerPlayerId == PlayerIds.Unowned || room.OwnerPlayerId == PlayerIds.Neutral;
    }

    public static TilePos Centre(KeeperRoomView room)
    {
        return new TilePos((room.MinX + room.MaxX) / 2, (room.MinY + room.MaxY) / 2);
    }

    public static int DistanceSquared(TilePos a, TilePos b)
    {
        int dx = a.X - b.X, dy = a.Y - b.Y;
        return (dx * dx) + (dy * dy);
    }

    public KeeperRoomView? OwnRoomOfType(byte roomId)
    {
        foreach (KeeperRoomView r in OwnRooms)
        {
            if (r.Definition.RoomId == roomId)
            {
                return r;
            }
        }

        return null;
    }

    /// <summary>A player's rooms newest first, the order DK2's room list (<c>player+0x36</c>) walks.</summary>
    public IEnumerable<KeeperRoomView> RoomsOf(PlayerId player)
    {
        for (int i = AllRooms.Count - 1; i >= 0; i--)
        {
            if (AllRooms[i].OwnerPlayerId == player)
            {
                yield return AllRooms[i];
            }
        }
    }

    /// <summary><c>0x004C6460</c>: a room drawn uniformly among the player's rooms of one type whose
    /// ruin bit (<c>+0x9A</c> bit 0) is clear, drawing only when there is one (ADR-0662). Drawn from the
    /// keeper's own stream (ADR-0244).</summary>
    public KeeperRoomView? RandomRoomOfType(PlayerId player, RoomTypeId type, SimRandom rng)
    {
        var rooms = RoomsOf(player).Where(r => r.Definition.RoomId == (byte)type && !r.Ruined).ToList();
        return rooms.Count == 0 ? null : rooms[rng.NextInt(rooms.Count)];
    }

    /// <summary><c>0x004C63D0</c>: an index drawn over the player's whole room list; a bridge at that
    /// index yields nothing, since the walk past it never stops.</summary>
    public KeeperRoomView? RandomNonBridgeRoom(PlayerId player, SimRandom rng)
    {
        var rooms = RoomsOf(player).ToList();
        if (rooms.Count == 0)
        {
            return null;
        }

        KeeperRoomView drawn = rooms[rng.NextInt(rooms.Count)];
        return BridgeRules.IsBridge(drawn.Definition) ? null : drawn;
    }

    /// <summary>The own room whose stored position (<see cref="PositionOf"/>, <c>+0x27</c>) is nearest
    /// <paramref name="to"/>, bridges included: the room planner's walk of the room list from its
    /// head in <c>0x004FC690</c>, newest first, strictly nearer, so a tie keeps the newer room.</summary>
    public KeeperRoomView? NearestOwnRoomByPosition(TilePos to)
    {
        KeeperRoomView? best = null;
        int bestDist = int.MaxValue;
        foreach (KeeperRoomView r in RoomsOf(PlayerId))
        {
            int d = DistanceSquared(PositionOf(r), to);
            if (d < bestDist) { bestDist = d; best = r; }
        }
        return best;
    }

    public KeeperRoomView? NearestOwnRoom(TilePos to, bool avoidBridges = false)
    {
        KeeperRoomView? best = null;
        int bestDist = int.MaxValue;
        foreach (KeeperRoomView r in OwnRooms)
        {
            if (avoidBridges && BridgeRules.IsBridge(r.Definition))
            {
                continue;
            }

            int d = DistanceSquared(Centre(r), to);
            if (d < bestDist)
            {
                bestDist = d;
                best = r;
            }
        }
        return best;
    }
}
