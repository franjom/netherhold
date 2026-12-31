// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Runtime.InteropServices;
using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Steering;

namespace DK2.Simulation.Navigation;

/// <summary>The world as DK2's router and steering behaviours see it: one navigation byte per
/// tile (solid, water, lava or floor; a portal's centre is a hole, and a Heart's platform is floor),
/// the mesh built from those bytes, and the four probes
/// the behaviours call (docs/research/steering-behaviours.md §1). One instance serves one world for
/// its whole life. The mesh is edited in place as tiles change (ADR-0461), so it, the bytes it was
/// last brought to and the platforms are simulation state: saved, restored and hashed.</summary>
/// <remarks>Not built: first-person-only obstacle classes;
/// the remembered entity of <c>Separation</c>'s second term. Each is recorded
/// on the method that would supply it.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/steering-behaviours.md")]
public sealed class WorldSteering : ISteeringWorld, INavByteGrid
{
    private readonly GameDatabase _database;
    private readonly WorldState _world;
    private byte[] _bytes = [];
    private byte[] _scratch = [];
    private byte[] _routingBytes = [];
    private byte[] _routingScratch = [];
    private readonly PlatformRoutingGrid _routingGrid;
    private NavMesh? _mesh;
    private MeshRouter? _router;
    private StructureBlocks? _structures;
    private IReadOnlyList<int> _platformCentres = [];
    private uint[] _tileKeys = [];
    private long _tileKeyWrites;
    private readonly List<DoorKey> _doorSnapshot = [];
    private readonly List<long> _cryptSnapshot = [];
    private readonly List<long> _cryptScratch = [];
    private ulong _ruinedSnapshot;
    private int _navStampSnapshot;
    private readonly List<NavPoint> _waypoints = [];
    private readonly List<ObjectObstacle> _objectObstacles = [];
    private readonly HashSet<int> _physicalPillarTiles = [];
    private readonly HashSet<int> _physicalHeartPillarTiles = [];
    private readonly Dictionary<int, (long Tick, bool Standing, byte Mask)> _heartPillarMasks = [];
    private readonly HashSet<int> _physicalStorePileTiles = [];

    private readonly record struct ObjectObstacle(int TileIndex, long Order, Fixed16Vector Position, int Size, bool Solid);

    public WorldSteering(GameDatabase database, WorldState world)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _routingGrid = new PlatformRoutingGrid(this);
    }

    public int Width
    {
        get
        {
            return _world.Width;
        }
    }

    public int Height
    {
        get
        {
            return _world.Height;
        }
    }

    /// <summary>Refreshes that built or edited the mesh: the first build, and each refresh after
    /// which a navigation byte differed.</summary>
    public int Rebuilds { get; private set; }

    /// <summary>Times <see cref="Refresh"/>, the mesh build and each route query. Set with the
    /// context's (<see cref="SimulationContext.Profiler"/>); observation only.</summary>
    public ISimulationProfiler Profiler { get; set; } = NullSimulationProfiler.Instance;

    /// <summary>Builds the mesh once, then edits it in place around each routing byte that changed
    /// since the last refresh, as the original does at each write (<c>0x004CE770</c>'s partial
    /// path, navigation-partial-rebuild.md, Q591, ADR-0461). The original edits at the moment a
    /// byte is written; ours edits every byte changed since the last refresh, in tile order, so a
    /// refresh that finds several changes may edit them in another order than the writes came.
    /// The mesh is therefore state: a save carries it (<see cref="Write"/>) and the state hash
    /// folds it in (<see cref="HashInto"/>).</summary>
    public void Refresh()
    {
        using ProfileScope _ = Profiler.Scope(SimulationMarkers.NavRefresh);
        // Everything below is a function of the tiles, the doors, the stamped bytes
        // (WorldState.NavStamps), which hearts are ruined, where the crypts stand (a Graveyard's
        // floor slots) and the database. While those are what the last refresh saw, its result stands, and the comparison is one pass over the tile array,
        // where the refresh is several with a branch per tile (ADR-0454). The snapshot is taken
        // once the refresh has succeeded, so one that throws before the bytes are swapped is
        // retried; an edit that throws leaves the mesh as the throw left it (ADR-0461).
        if (_mesh != null && Unchanged())
        {
            return;
        }

        if (!RoutingBytesChanged())
        {
            Snapshot();
            return;
        }
        using ProfileScope build = Profiler.Scope(SimulationMarkers.NavBuild);
        if (_mesh is null)
        {
            _mesh = NavMesh.Build(_routingGrid);
            _router = new MeshRouter(_mesh);
        }
        else
        {
            int count = _routingBytes.Length;
            for (int i = 0; i < count; i++)
            {
                if (_routingBytes[i] == _routingScratch[i])
                {
                    continue;
                }

                int x = i % Width, y = i / Width;
                _mesh.Retriangulate(_routingGrid, x, y, x + 1, y + 1);
            }
        }
        Rebuilds++;
        Snapshot();
    }

    /// <summary>The router over the mesh as it stands, which it may move the locate cache of; null before the first build.</summary>
    public MeshRouter? Router
    {
        get
        {
            return _router;
        }
    }

    /// <summary>The mesh's locate cache; empty before the first build.</summary>
    public int[] CaptureLocateCache()
    {
        return _mesh?.CaptureLocateCache() ?? [];
    }

    /// <summary>A steering that stands exactly where this one does, in arrays of its own, so refreshing it makes the edits this
    /// one's next refresh would make and questions asked of it leave this one alone. <paramref name="spare"/> is written over
    /// when it is a copy for the same world.</summary>
    public WorldSteering CopyInto(WorldSteering? spare)
    {
        WorldSteering copy = spare is not null && ReferenceEquals(spare._world, _world) && ReferenceEquals(spare._database, _database)
            ? spare : new WorldSteering(_database, _world);
        copy._bytes = CopyOver(_bytes, copy._bytes);
        copy._routingBytes = CopyOver(_routingBytes, copy._routingBytes);
        copy._tileKeys = CopyOver(_tileKeys, copy._tileKeys);
        copy._tileKeyWrites = _tileKeyWrites;
        copy._structures = _structures;
        copy._platformCentres = _platformCentres;
        copy._doorSnapshot.Clear();
        copy._doorSnapshot.AddRange(_doorSnapshot);
        copy._cryptSnapshot.Clear();
        copy._cryptSnapshot.AddRange(_cryptSnapshot);
        copy._ruinedSnapshot = _ruinedSnapshot;
        copy._navStampSnapshot = _navStampSnapshot;
        if (_mesh is null)
        {
            copy._mesh = null;
            copy._router = null;
            return copy;
        }

        copy._mesh ??= new NavMesh();
        copy._mesh.CopyFrom(_mesh);
        copy._router ??= new MeshRouter(copy._mesh);
        return copy;
    }

    private static T[] CopyOver<T>(T[] from, T[] to)
    {
        if (to.Length != from.Length)
        {
            to = new T[from.Length];
        }

        Array.Copy(from, to, from.Length);
        return to;
    }

    /// <summary>Brings the mesh to the tiles, as <see cref="CopyInto"/>'s copy was, and takes the locate cache the questions
    /// asked of that copy left. False, with the cache as it was, when a slot is no live triangle.</summary>
    public bool TakeLocateCache(IReadOnlyList<int> moved)
    {
        Refresh();
        return _mesh!.TryTakeLocateCache(moved);
    }

    /// <summary>Recomputes the navigation bytes. False when a mesh stands and
    /// the bytes have not changed; otherwise the new routing bytes are
    /// in <see cref="_routingBytes"/> and the ones the mesh was last brought to in
    /// <see cref="_routingScratch"/>.</summary>
    private bool RoutingBytesChanged()
    {
        int count = _world.Width * _world.Height;
        if (_scratch.Length != count)
        {
            _scratch = new byte[count];
        }

        var structures = StructureBlocks.For(_world, _database);
        _structures = structures;
        _platformCentres = structures.HeartCentres;
        FillNavigationBytes(_database, _world, structures, _scratch);

        if (_mesh != null && _scratch.AsSpan().SequenceEqual(_bytes))
        {
            return false;
        }

        (_bytes, _scratch) = (_scratch, _bytes);
        if (_scratch.Length != count)
        {
            _scratch = new byte[count];
        }

        if (_routingScratch.Length != count)
        {
            _routingScratch = new byte[count];
        }

        Array.Copy(_bytes, _routingScratch, count);
        (_routingBytes, _routingScratch) = (_routingScratch, _routingBytes);
        if (_routingScratch.Length != count)
        {
            _routingScratch = new byte[count];
        }

        return true;
    }

    /// <summary>The mesh, the bytes it was last brought to and the live-Heart platforms those bytes
    /// masked, for a save; nothing when no route has been asked for yet, since the mesh is then
    /// built from the tiles at the first ask.</summary>
    public void Write(BinaryWriter w)
    {
        if (w is null)
        {
            throw new ArgumentNullException(nameof(w));
        }

        w.Write(_mesh is not null);
        if (_mesh is null)
        {
            return;
        }

        w.Write(_bytes.Length);
        w.Write(_bytes);
        w.Write(_routingBytes.Length);
        w.Write(_routingBytes);
        w.Write(_platformCentres.Count);
        foreach (int centre in _platformCentres)
        {
            w.Write(centre);
        }

        _mesh.Write(w);
    }

    /// <summary>Restores what <see cref="Write"/> saved. No tile snapshot is taken, so the next
    /// <see cref="Refresh"/> compares the tiles afresh and edits the mesh for every byte that
    /// differs from the saved ones, as the run that was saved would have at its next refresh; the
    /// saved platforms keep that comparison the saved run's. The structure blocks the probes read
    /// are derived from the loaded tiles.</summary>
    public void Read(BinaryReader r)
    {
        if (r is null)
        {
            throw new ArgumentNullException(nameof(r));
        }

        if (!r.ReadBoolean())
        {
            return;
        }

        int count = _world.Width * _world.Height;
        int length = SaveReader.Count(r, "navigation bytes", 1, count);
        if (length != count)
        {
            throw new InvalidDataException($"a navigation save of {length} bytes for a map of {count} tiles");
        }

        _bytes = SaveReader.Bytes(r, count, "navigation tiles");
        length = SaveReader.Count(r, "routing bytes", 1, count);
        if (length != count)
        {
            throw new InvalidDataException($"a routing save of {length} bytes for a map of {count} tiles");
        }

        _routingBytes = SaveReader.Bytes(r, count, "navigation tiles");
        int centres = SaveReader.Count(r, "heart platforms", 4, count);
        int[] platforms = new int[centres];
        for (int i = 0; i < centres; i++)
        {
            platforms[i] = r.ReadInt32();
        }

        _platformCentres = platforms;
        _mesh = NavMesh.Read(r);
        _router = new MeshRouter(_mesh);
        _structures = StructureBlocks.For(_world, _database);
        _tileKeys = [];
    }

    /// <summary>Folds the mesh into the state hash; nothing while no mesh stands.</summary>
    public void HashInto(ref Hash64 hash)
    {
        hash.Add(_mesh is not null);
        _mesh?.HashInto(ref hash);
    }

    /// <summary>What of a door the navigation bytes read.</summary>
    private readonly record struct DoorKey(int X, int Y, byte DoorId, byte PlayerId, byte LockMode, bool UnderConstruction, bool ReadsAsFloor);

    private static DoorKey KeyOf(DoorState door)
    {
        return new DoorKey(door.X, door.Y, door.DoorId, door.PlayerId, door.LockMode, door.UnderConstruction, door.ReadsAsFloor);
    }

    private bool Unchanged()
    {
        if (!SameTileKeys())
        {
            return false;
        }

        IReadOnlyList<DoorState> doors = _world.Doors;
        if (doors.Count != _doorSnapshot.Count)
        {
            return false;
        }

        for (int i = 0; i < doors.Count; i++)
        {
            if (KeyOf(doors[i]) != _doorSnapshot[i])
            {
                return false;
            }
        }

        if (RuinedHearts() != _ruinedSnapshot)
        {
            return false;
        }

        if (_world.NavStamps.Count != _navStampSnapshot)
        {
            return false;
        }

        Crypts(_cryptScratch);
        if (_cryptScratch.Count != _cryptSnapshot.Count)
        {
            return false;
        }

        for (int i = 0; i < _cryptScratch.Count; i++)
        {
            if (_cryptScratch[i] != _cryptSnapshot[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>What of a tile the navigation bytes read, one word: its terrain, its owner, whether
    /// its room is ruined and whether it hides a Secret Door. Every other field of the tile (health,
    /// gold, tags, fog, room timers) leaves the bytes, the structure mask and the room floors alone,
    /// so a change in those cannot change the mesh. <see cref="FillNavigationBytes"/> reads the
    /// terrain and, on a door's tile, the Secret Door bit; <see cref="StructureBlocks.For"/> and
    /// <see cref="RoomIndex"/> read terrain, owner and the ruin bit (ADR-0454, ADR-0466).</summary>
    private static uint TileKeyOf(in TileState tile)
    {
        return tile.TerrainId | ((uint)tile.OwnerPlayerId << 8) | (tile.RoomRuined ? 1u << 16 : 0u) | (tile.SecretDoor ? 1u << 17 : 0u);
    }

    /// <summary>Whether every tile's <see cref="TileKeyOf"/> is what the last refresh saw. Those four fields
    /// count their changes (<see cref="TileState.KeyWriteCount"/>), so none counted since the last look is the
    /// answer without reading the tiles.</summary>
    private bool SameTileKeys()
    {
        ReadOnlySpan<TileState> tiles = _world.Tiles;
        ReadOnlySpan<uint> keys = _tileKeys;
        if (tiles.Length != keys.Length)
        {
            return false;
        }

        long writes = TileState.KeyWriteCount;
        if (writes == _tileKeyWrites)
        {
            return true;
        }

        for (int i = 0; i < keys.Length; i++)
        {
            if (TileKeyOf(in tiles[i]) != keys[i])
            {
                return false;
            }
        }

        _tileKeyWrites = writes;
        return true;
    }

    private void StoreTileKeys()
    {
        // Counted before the tiles are read, so a change made meanwhile makes the next look read them again.
        long writes = TileState.KeyWriteCount;
        ReadOnlySpan<TileState> tiles = _world.Tiles;
        if (_tileKeys.Length != tiles.Length)
        {
            _tileKeys = new uint[tiles.Length];
        }

        for (int i = 0; i < tiles.Length; i++)
        {
            _tileKeys[i] = TileKeyOf(in tiles[i]);
        }

        _tileKeyWrites = writes;
    }

    /// <summary>The crypts on the map, as a Graveyard's floor slots read them
    /// (<see cref="AutoFurnitureRules.FloorSlotSet"/>): tile and whether held, in object order.</summary>
    private void Crypts(List<long> into)
    {
        into.Clear();
        // Index loop over the list itself: a refresh asks nine times a tick, and a foreach over the
        // interface boxes its enumerator where the runtime does not elide it.
        List<ObjectState> objects = _world.RawObjects;
        for (int i = 0; i < objects.Count; i++)
        {
            ObjectState thing = objects[i];
            if (thing.ObjectTypeId == AutoFurnitureRules.CryptObjectId)
            {
                into.Add(((long)thing.TileIndex << 1) | (thing.InHand ? 1L : 0L));
            }
        }
    }

    /// <summary>One bit per player slot whose heart is ruined; the structure mask drops such a heart.</summary>
    private ulong RuinedHearts()
    {
        ulong mask = 0;
        for (int i = 0; i < _world.PlayerCount && i < 64; i++)
        {
            if (_world.PlayerAtIndex(i).HeartRuined)
            {
                mask |= 1UL << i;
            }
        }

        return mask;
    }

    private void Snapshot()
    {
        StoreTileKeys();
        _doorSnapshot.Clear();
        IReadOnlyList<DoorState> doors = _world.Doors;
        for (int i = 0; i < doors.Count; i++)
        {
            _doorSnapshot.Add(KeyOf(doors[i]));
        }

        _ruinedSnapshot = RuinedHearts();
        _navStampSnapshot = _world.NavStamps.Count;
        Crypts(_cryptSnapshot);
    }

    /// <summary>The routing bytes the steering currently holds, read through the steering so that
    /// the arrays may be swapped under it.</summary>
    private sealed class PlatformRoutingGrid : INavByteGrid
    {
        private readonly WorldSteering _owner;

        public PlatformRoutingGrid(WorldSteering owner)
        {
            _owner = owner;
        }

        public int Width
        {
            get
            {
                return _owner.Width;
            }
        }

        public int Height
        {
            get
            {
                return _owner.Height;
            }
        }

        public byte NavByte(int x, int y)
        {
            return x < 0 || y < 0 || x >= _owner.Width || y >= _owner.Height
            ? NavBytes.Solid : _owner._routingBytes[(y * _owner.Width) + x];
        }
    }

    /// <summary>Copies the navigation cache without constructing a routing mesh.</summary>
    public static byte[] CaptureNavigationBytes(GameDatabase database, WorldState world)
    {
        byte[] bytes = new byte[world.TileCount];
        FillNavigationBytes(database, world, StructureBlocks.For(world, database), bytes);
        return bytes;
    }

    private static void FillNavigationBytes(GameDatabase database, WorldState world,
        StructureBlocks structures, byte[] bytes)
    {
        // ByteOf per terrain id, read once rather than looked up per tile; an id with no
        // definition still goes to TerrainById, which throws as it always did.
        Span<bool> known = stackalloc bool[256];
        Span<bool> solid = stackalloc bool[256];
        Span<byte> open = stackalloc byte[256];
        foreach (KeyValuePair<byte, TerrainDef> entry in database.Terrain)
        {
            known[entry.Key] = true;
            solid[entry.Key] = entry.Value.IsSolid;
            open[entry.Key] = ByteOf(entry.Value, portalCentre: false);
        }
        Span<bool> doubleQuad = stackalloc bool[256];
        foreach (RoomDef room in database.Rooms.Values)
        {
            if (IsDoubleQuad(room))
            {
                doubleQuad[room.TerrainId] = true;
            }
        }

        bool anyDoubleQuad = false;
        for (int index = 0; index < world.TileCount; index++)
        {
            byte terrain = world.TileAtIndex(index).TerrainId;
            if (!known[terrain])
            {
                database.TerrainById(terrain);
            }

            bytes[index] = solid[terrain] ? NavBytes.Solid : open[terrain];
            anyDoubleQuad |= doubleQuad[terrain];
        }

        // A portal's centre is its hole unless its terrain is solid (ByteOf's order).
        foreach (int centre in structures.PortalCentres)
        {
            if (!solid[world.TileAtIndex(centre).TerrainId])
            {
                bytes[centre] = NavBytes.PortalHole;
            }
        }

        // Only DoubleQuad rooms mark their floor slots, so only they are filled, and only when the
        // map holds one.
        if (anyDoubleQuad)
        {
            foreach (RoomInstance room in RoomIndex.Build(world, database, IsDoubleQuad))
            {
                foreach (int tile in AutoFurnitureRules.FloorSlotSet(world, room))
                {
                    bytes[tile] = NavBytes.PortalHole;
                }
            }
        }

        // A removed door's 0 over water or lava (Q600) and the Heart builder's 3 (Q601) stand until
        // the terrain changes. Index loop: the list is an interface, and a foreach would box.
        IReadOnlyList<NavStamp> stamps = world.NavStamps;
        for (int i = 0; i < stamps.Count; i++)
        {
            if (world.TileAtIndex(stamps[i].Tile).TerrainId == stamps[i].TerrainId)
            {
                bytes[stamps[i].Tile] = stamps[i].Byte;
            }
        }

        // A closed, completed door overwrites its tile (`0x004A66F0`); an open one leaves floor,
        // until an enemy sees an open Secret Door (DoorState.SeenWhileOpen).
        // A barricade (definition flag bit 6) carries the lock bit whatever its lock mode.
        IReadOnlyList<DoorState> doorList = world.Doors;
        for (int d = 0; d < doorList.Count; d++)
        {
            DoorState door = doorList[d];
            if (door.UnderConstruction || door.ReadsAsFloor || !world.Contains(door.X, door.Y))
            {
                continue;
            }

            bool barricade = database.Doors.TryGetValue(door.DoorId, out DoorDef? def) && ((def.Flags & DoorFlags.Barricade) == DoorFlags.Barricade);
            bytes[(door.Y * world.Width) + door.X] =
                NavBytes.Door(door.PlayerId, door.LockMode != 0 || barricade, world.Tile(door.X, door.Y).SecretDoor);
        }
    }

    private static readonly Predicate<RoomDef> IsDoubleQuad = room => room.Construction == TileConstruction.DoubleQuad;

    /// <summary>The navigation byte the original's cache holds (structure-blocks.md §5.4): solid,
    /// water, lava or floor from the terrain, and 4 on a portal's centre. A heart's platform is
    /// floor in the native cache but for the builder's 3 on its centre (<see cref="WorldState.NavStamps"/>,
    /// Q601). Routing reads these same bytes.</summary>
    public static byte ByteOf(TerrainDef terrain, bool portalCentre)
    {
        if (terrain.IsSolid)
        {
            return NavBytes.Solid;
        }

        if (portalCentre)
        {
            return NavBytes.PortalHole;
        }

        if (terrain.IsWater)
        {
            return NavBytes.Water;
        }

        if (terrain.IsLava)
        {
            return NavBytes.Lava;
        }

        return NavBytes.Floor;
    }

    /// <summary>The radius of a live Heart's keep-out disk in 16.16 units: half the width of the
    /// <c>Dungeon Heart Obstacle</c> (100), 1.5 tiles, the disk DK2 only repels from (ADR-0830).
    /// Zero when the database has no object 100.</summary>
    private int KeepOutRadius
    {
        get
        {
            return _database.Objects.TryGetValue(DungeonHeartObstacleObjectId, out ObjectDef? obstacle)
                ? (obstacle.Width.Raw >> 1) << 4 : 0;
        }
    }

    /// <summary>Whether a point, in 1/4096 tile units, lies inside a live Heart's keep-out disk
    /// (ADR-0830): where nothing walks, lands or is put down. Reads the structures of the last
    /// <see cref="Refresh"/>.</summary>
    public bool InsideHeartKeepOut(int x, int y)
    {
        if (_structures is null || _structures.HeartCentres.Count == 0)
        {
            return false;
        }

        long radius = KeepOutRadius >> 4;
        foreach (int index in _structures.HeartCentres)
        {
            long dx = x - CreatureState.CentreOf(index % _world.Width);
            long dy = y - CreatureState.CentreOf(index / _world.Width);
            if (dx * dx + dy * dy < radius * radius)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads which Hearts stand, for a caller that queries obstacles and never routes: no
    /// navigation bytes and no mesh, which <see cref="Refresh"/> would build.</summary>
    public void RefreshStructures()
    {
        _structures = StructureBlocks.For(_world, _database);
    }

    public bool CanMove(Fixed16Vector from, Fixed16Vector to)
    {
        long radius = KeepOutRadius;
        if (_structures is null || radius == 0)
        {
            return true;
        }

        to = new Fixed16Vector((to.X >> 4) << 4, (to.Y >> 4) << 4);
        IReadOnlyList<int> centres = _structures.HeartCentres;
        for (int i = 0; i < centres.Count; i++)
        {
            if (Enters(HeartCentre(centres[i]), radius, from, to))
            {
                return false;
            }
        }
        return true;
    }

    public Fixed16Vector SlideAlongKeepOut(Fixed16Vector from, Fixed16Vector to)
    {
        long radius = KeepOutRadius;
        if (_structures is null || radius == 0)
        {
            return to;
        }

        foreach (int index in _structures.HeartCentres)
        {
            Fixed16Vector centre = HeartCentre(index);
            Fixed16Vector offset = from - centre;
            if ((long)offset.X * offset.X + (long)offset.Y * offset.Y < radius * radius || !Enters(centre, radius, from, to))
            {
                continue;
            }

            // The step's length along the tangent, on the side the step leans to; the result is put
            // back on the rim, since Normalise is approximate and the tangent only nearly so.
            Fixed16Vector normal = Fixed16.Normalise(offset);
            var tangent = new Fixed16Vector(-normal.Y, normal.X);
            Fixed16Vector step = to - from;
            if (Fixed16.Mul(step.X, tangent.X) + Fixed16.Mul(step.Y, tangent.Y) < 0)
            {
                tangent = -tangent;
            }

            // 32: the entity position, the body shifted down four, truncates by up to 16.
            return OntoRim(centre, from + tangent.Scale(step.Length()), radius + 32);
        }

        return to;
    }

    /// <summary>A point inside <paramref name="radius"/> moved straight out onto it; one already
    /// outside unchanged. Exact integer arithmetic.</summary>
    private static Fixed16Vector OntoRim(Fixed16Vector centre, Fixed16Vector point, long radius)
    {
        long dx = (long)point.X - centre.X, dy = (long)point.Y - centre.Y;
        long squared = dx * dx + dy * dy;
        if (squared >= radius * radius || squared == 0)
        {
            return point;
        }

        // The integer square root, by Newton's method from above.
        long length = squared, next = (squared + 1) / 2;
        while (next < length)
        {
            length = next;
            next = (length + (squared / length)) / 2;
        }

        // Rounded away from the centre, so the result is never inside.
        long x = dx >= 0 ? ((dx * radius) + length - 1) / length : -(((-dx * radius) + length - 1) / length);
        long y = dy >= 0 ? ((dy * radius) + length - 1) / length : -(((-dy * radius) + length - 1) / length);
        return new Fixed16Vector((int)(centre.X + x), (int)(centre.Y + y));
    }

    private Fixed16Vector HeartCentre(int index)
    {
        return new Fixed16Vector(CreatureState.CentreOf(index % _world.Width) << 4, CreatureState.CentreOf(index / _world.Width) << 4);
    }

    /// <summary>Whether the step enters the disk: deeper into it for a body already inside (which
    /// may leave), or through it for one outside.</summary>
    private static bool Enters(Fixed16Vector centre, long radius, Fixed16Vector from, Fixed16Vector to)
    {
        long dx = (long)from.X - centre.X, dy = (long)from.Y - centre.Y;
        long sx = (long)to.X - from.X, sy = (long)to.Y - from.Y;
        long dot = dx * sx + dy * sy;
        if (dx * dx + dy * dy < radius * radius)
        {
            return dot < 0;
        }

        long lengthSquared = sx * sx + sy * sy;
        if (lengthSquared == 0 || dot >= 0)
        {
            return false;
        }

        if (-dot >= lengthSquared)
        {
            return (dx + sx) * (dx + sx) + (dy + sy) * (dy + sy) < radius * radius;
        }

        long fraction = (-dot << 16) / lengthSquared;
        long closestX = dx + ((sx * fraction) >> 16), closestY = dy + ((sy * fraction) >> 16);
        return closestX * closestX + closestY * closestY < (radius + 1) * (radius + 1);
    }

    public Fixed16Vector ConstrainTarget(Fixed16Vector from, Fixed16Vector target)
    {
        int radius = KeepOutRadius;
        if (radius == 0)
        {
            return target;
        }

        (int x, int y) = target.Tile();
        if (!_world.Contains(new TilePos(x, y)) ||
            _database.RoomByTerrain(_world.Tile(x, y).TerrainId)?.TypeId != RoomTypeId.DungeonHeart)
        {
            return target;
        }

        RoomInstance? room = RoomIndex.RoomAt(_world, _database, y * _world.Width + x);
        if (room is null || room.Width < 3 || room.Height < 3 ||
            RoomRules.IsRuined(_world, room))
        {
            return target;
        }

        var centre = new Fixed16Vector(CreatureState.CentreOf((room.MinX + room.MaxX) / 2) << 4,
            CreatureState.CentreOf((room.MinY + room.MaxY) / 2) << 4);
        long dx = (long)target.X - centre.X, dy = (long)target.Y - centre.Y;
        if (dx * dx + dy * dy >= (long)radius * radius)
        {
            return target;
        }

        // The rim point nearest the target, so an attacker stands by the pillar it aims at. A target on
        // the centre, or one whose rim point leaves the room (a Heart under 5x5), takes the approach side.
        Fixed16Vector rim = RimPoint(centre, target, radius);
        (int rx, int ry) = rim.Tile();
        if (rim != centre && room.Contains(ry * _world.Width + rx))
        {
            return rim;
        }

        rim = RimPoint(centre, from, radius);
        return rim != centre ? rim : centre + new Fixed16Vector(radius + (Fixed16.One >> 3), 0);
    }

    /// <summary>The point an eighth of a tile outside the disk toward <paramref name="toward"/>; the
    /// centre itself when the two coincide.</summary>
    private static Fixed16Vector RimPoint(Fixed16Vector centre, Fixed16Vector toward, int radius)
    {
        Fixed16Vector direction = Fixed16.Normalise(toward - centre);
        return direction == Fixed16Vector.Zero ? centre : centre + direction.Scale(radius + (Fixed16.One >> 3));
    }

    public byte NavByte(int x, int y)
    {
        if (x < 0 || y < 0 || x >= _world.Width || y >= _world.Height || _bytes.Length == 0)
        {
            return NavBytes.Solid;
        }

        return _bytes[(y * _world.Width) + x];
    }

    /// <summary>The cost function's six globals for one mover (navigation-mesh-and-search.md §4):
    /// the owner, the two definition flags that unlock water and lava, and the three door bits of
    /// the state's option word (<see cref="MoveOptions"/>: 7 respect doors, 1 pass own locked
    /// doors, 2 enter a portal's hole).</summary>
    public static MoverProfile ProfileOf(CreatureDef definition, PlayerId owner, MoveOptions options)
    {
        return new MoverProfile(((definition.Flags & CreatureFlags.CanWalkOnWater) == CreatureFlags.CanWalkOnWater), ((definition.Flags & CreatureFlags.CanWalkOnLava) == CreatureFlags.CanWalkOnLava),
            owner.Value,
            RespectDoors: ((int)options & 0x80) != 0,
            PassOwnLockedDoors: ((int)options & 0x02) != 0,
            EntersPortalHole: ((int)options & 0x04) != 0);
    }

    /// <summary>The body's position from the creature's, as the original does before every mover
    /// update (<c>0x004D59A0</c>): the entity's 1/4096 units shifted up four.</summary>
    public static void SyncBody(CreatureState creature)
    {
        creature.Body.Pos = new Fixed16Vector(creature.PosX << 4, creature.PosY << 4);
    }

    /// <summary>What <c>Creature_RequestRoute</c> (<c>0x004D0F60</c>) does before every route
    /// load, found or not: the body takes the entity position and a zero velocity
    /// (<c>0x004D59A0</c>). Only <c>Follow_Path</c>'s own window refills skip it.</summary>
    private static void ResetBodyForRequest(CreatureState creature)
    {
        SyncBody(creature);
        creature.Body.Vel = Fixed16Vector.Zero;
    }

    /// <summary>The state machine's route request (<c>0x004D0F60</c> → <c>0x004D59E0</c>): aim the
    /// body at the centre of <paramref name="to"/> with the <see cref="MoveOptions"/> word the
    /// original's state pushes, and load the first window. A creature already on that tile gets
    /// a finished route and is treated as arrived. False when the mesh has no route. The word's
    /// door bits reach the cost function through <see cref="ProfileOf"/>; most requests in a
    /// running game are the imp pass, which passes none of them (Q357).</summary>
    public bool TryRoute(CreatureState creature, TilePos to, MoveOptions options)
    {
        return TryRouteTo(creature, CreatureState.CentreOf(to.X), CreatureState.CentreOf(to.Y), options);
    }

    /// <summary>The same request aimed at a position rather than a tile centre — what the fight
    /// state does with its target's own position (<c>0x00471D10</c>). A creature already on the
    /// position's tile gets a finished route.</summary>
    public bool TryRouteTo(CreatureState creature, int x, int y, MoveOptions options)
    {
        ResetBodyForRequest(creature);
        creature.RouteOptions = options;
        byte flags = options.PathFlags();
        var target = new Fixed16Vector(x << 4, y << 4);
        if (creature.Tile == new TilePos(x / Fp32.One, y / Fp32.One))
        {
            RouteWindow.Load(creature.Body, [], target, flags);
            return true;
        }

        CreatureDef definition = _database.CreatureById(creature.CreatureTypeId);
        return RouteWindow.Request(creature.Body, this, ProfileOf(definition, creature.OwnerPlayerId, options), target, flags);
    }

    /// <summary>A worker's walk to its stance point inside the tile it works from (the dig and
    /// reinforce handlers route to <c>0x00698A80</c> and <c>0x00698AE0</c>'s points): as
    /// <see cref="TryRouteTo"/>, except that a creature already on that tile steps to the point
    /// rather than getting a finished route (ADR-0289). The fight approach asks the same way: DK2's
    /// route within one triangle is the one point (<c>0x004CF490</c>, ADR-0388).</summary>
    public bool TryRouteToStance(CreatureState creature, long x, long y, MoveOptions options)
    {
        if (creature is null)
        {
            throw new ArgumentNullException(nameof(creature));
        }

        if (creature.Tile != new TilePos((int)(x / Fp32.One), (int)(y / Fp32.One)))
        {
            return TryRouteTo(creature, (int)x, (int)y, options);
        }

        ResetBodyForRequest(creature);
        creature.RouteOptions = options;
        Fixed16Vector target = ConstrainTarget(creature.Body.Pos, new Fixed16Vector((int)x << 4, (int)y << 4));
        // The one-triangle route's point comes back through the query's 16.8 (0x004D5138-0x004D5147,
        // 0x004D530F-0x004D531C), so it sits on the 1/256-tile grid; the target stays exact (ADR-0719).
        var point = new Fixed16Vector((target.X >> 8) << 8, (target.Y >> 8) << 8);
        RouteWindow.Load(creature.Body, [point], target, options.PathFlags());
        return true;
    }

    public bool Route(Fixed16Vector from, Fixed16Vector to, MoverProfile mover, List<Fixed16Vector> points)
    {
        return Route(from, to, mover, points, refresh: true);
    }

    /// <summary>The route query with the rebuild check left to the caller: a scan that asks many
    /// times in one tick refreshes once and passes false.</summary>
    public bool Route(Fixed16Vector from, Fixed16Vector to, MoverProfile mover, List<Fixed16Vector> points, bool refresh)
    {
        return Route(from, to, mover, points, refresh, RoutePointKind.GateMidpoints);
    }

    /// <summary>The route with the caller's point kind; combat queries measure funnel corners. A
    /// point the router refuses is refused even where ADR-0439 would move it to a keep-out disk's rim.</summary>
    public bool Route(Fixed16Vector from, Fixed16Vector to, MoverProfile mover, List<Fixed16Vector> points, bool refresh,
        RoutePointKind pointKind)
    {
        if (refresh || _router is null)
        {
            Refresh();
        }

        using ProfileScope _ = Profiler.Scope(SimulationMarkers.NavRoute);
        Fixed16Vector constrained = ConstrainTarget(from, to);
        // DK2 decides on the point asked for: a live Heart's centre carries the builder's lava byte
        // (Q601), so a walker that cannot cross lava gets no route there and a hero tunnels instead
        // (Level 5, turn 1817). ADR-0439's edge point is only where a route that exists ends.
        if (constrained != to && !_router!.TryRoute(new NavPoint(from.X >> 8, from.Y >> 8),
                new NavPoint(to.X >> 8, to.Y >> 8), mover, _waypoints, pointKind))
        {
            return false;
        }

        to = constrained;
        if (!_router!.TryRoute(new NavPoint(from.X >> 8, from.Y >> 8), new NavPoint(to.X >> 8, to.Y >> 8), mover, _waypoints, pointKind))
        {
            return false;
        }

        foreach (NavPoint p in _waypoints)
        {
            points.Add(new Fixed16Vector(p.X << 8, p.Y << 8));
        }

        return true;
    }

    /// <summary>The <c>Dungeon Heart Obstacle</c> (100, width 3.0, solid) on a heart's centre tile
    /// is skipped by DK2's tile walk and forwarded once from the room's centre with flag bits 0
    /// and 1 (structure-blocks.md §5.3); the tile's other objects are walked like any. Torture
    /// devices also contribute their shipped position, Obstacle flag and width/2. Ordinary
    /// queries retain the binary's flag toggle and tile-head order (structure-blocks.md §5).</summary>
    public void CollectObstacles(Fixed16Vector centre, int range, List<SteeringObstacle> into)
    {
        int half = Math.Min((range / 2) >> 4, Fp32.One);
        int x0 = Math.Max(0, ((centre.X >> 4) - half) >> 12);
        int y0 = Math.Max(0, ((centre.Y >> 4) - half) >> 12);
        int x1 = Math.Min(_world.Width - 1, ((centre.X >> 4) + half) >> 12);
        int y1 = Math.Min(_world.Height - 1, ((centre.Y >> 4) + half) >> 12);
        _objectObstacles.Clear();
        _physicalPillarTiles.Clear();
        _physicalHeartPillarTiles.Clear();
        _physicalStorePileTiles.Clear();
        foreach (ObjectState device in _world.Objects)
        {
            if (!device.TileLink.IsLinked || device.ObjectTypeId == DungeonHeartObstacleObjectId)
            {
                continue;
            }

            int tx = device.TileLink.TileIndex % _world.Width, ty = device.TileLink.TileIndex / _world.Width;
            if (tx < x0 || tx > x1 || ty < y0 || ty > y1)
            {
                continue;
            }

            ObjectDef? definition = _database.ObjectById(device.ObjectTypeId);
            if (definition is null)
            {
                continue;
            }

            if (!device.InHand && device.CarriedByCreatureId < 0 && (definition.Flags & ObjectFlags.Pillar) != 0)
            {
                _physicalPillarTiles.Add(device.TileLink.TileIndex);
            }

            if (!device.InHand && device.CarriedByCreatureId < 0 && device.ObjectTypeId == HeartPillarRules.ArchPillarObjectId)
            {
                _physicalHeartPillarTiles.Add(device.TileLink.TileIndex);
            }

            if (!device.InHand && device.CarriedByCreatureId < 0
                && device.ObjectTypeId == FloorGold.TreasuryPileObjectId)
            {
                _physicalStorePileTiles.Add(device.TileLink.TileIndex);
            }

            if ((definition.Flags & ObjectFlags.Obstacle) == 0)
            {
                continue;
            }

            int size = (definition.Width.Raw >> 1) << 4;
            if (size <= 0)
            {
                continue;
            }

            int x = CreatureState.CentreOf(device.TileIndex % _world.Width);
            int y = CreatureState.CentreOf(device.TileIndex / _world.Width);
            if (device.PosX != 0 || device.PosY != 0)
            {
                (x, y) = (device.PosX, device.PosY);
            }

            if (device.AutoPlaced && RoomIndex.RoomAt(_world, _database, device.TileIndex) is { } room)
            {
                (x, y) = AutoFurnitureRules.FurniturePosition(_world, _database, room, device);
            }

            _objectObstacles.Add(new ObjectObstacle(device.TileLink.TileIndex, device.TileLink.Order,
                new Fixed16Vector(x << 4, y << 4), size, (definition.Flags & ObjectFlags.SolidObstacle) != 0));
        }
        AddVirtualStorePiles(new TilePos(x0, y0), new TilePos(x1, y1));
        AddVirtualHatcheryPillars(new TilePos(x0, y0), new TilePos(x1, y1));
        AddVirtualHeartPillars(new TilePos(x0, y0), new TilePos(x1, y1));
        AddVirtualHeartCentreObjects(new TilePos(x0, y0), new TilePos(x1, y1));
        _objectObstacles.Sort((left, right) => left.TileIndex != right.TileIndex
            ? left.TileIndex.CompareTo(right.TileIndex)
            : right.Order.CompareTo(left.Order));

        bool solid = false;
        foreach (ObjectObstacle obstacle in _objectObstacles)
        {
            // 0x004D1439 ORs bit 0; 0x004D14A1 XORs it, retaining the previous callback's flags.
            solid = obstacle.Solid || !solid;
            into.Add(new SteeringObstacle(obstacle.Position, obstacle.Size, solid, false));
        }
        if (_structures is null)
        {
            return;
        }

        foreach (int index in _structures.HeartCentres)
        {
            AddHeartObstacle(index, centre, range, into);
        }

        // A Heart that fell has a new object 100 and nothing else (0x004DAC54-0x004DACBE).
        foreach (int index in _structures.RuinedHeartCentres)
        {
            if (StructureBlocks.FellInPlay(_world, _world.TileAtIndex(index).OwnerPlayerId))
            {
                AddHeartObstacle(index, centre, range, into);
            }
        }
    }

    private void AddHeartObstacle(int index, Fixed16Vector centre, int range, List<SteeringObstacle> into)
    {
        if (!_database.Objects.TryGetValue(DungeonHeartObstacleObjectId, out ObjectDef? def))
        {
            return;
        }

        var pos = new Fixed16Vector(
            CreatureState.CentreOf(index % _world.Width) << 4, CreatureState.CentreOf(index / _world.Width) << 4);
        int size = (def.Width.Raw << 4) >> 1;
        if ((pos - centre).Octile() <= range + size)
        {
            into.Add(new SteeringObstacle(pos, size, (def.Flags & ObjectFlags.SolidObstacle) == ObjectFlags.SolidObstacle, true));
        }
    }

    /// <summary>The Heart's centre tile holds, head first, Arches (86), three Big Steps (88) and
    /// the Heart (13) before object 100 (<c>0x004DB700</c>; Level 5 capture, turn 1400). All are
    /// <c>Obstacle</c> and not solid, so each flips the retained bit in the tile walk
    /// (<c>0x004D14A1</c>); only 100 is left to the tail (structure-blocks.md §5.3).</summary>
    private void AddVirtualHeartCentreObjects(TilePos minimum, TilePos maximum)
    {
        if (_structures is null)
        {
            return;
        }

        foreach (int index in _structures.HeartCentres)
        {
            int x = index % _world.Width, y = index / _world.Width;
            if (x < minimum.X || x > maximum.X || y < minimum.Y || y > maximum.Y)
            {
                continue;
            }

            var position = new Fixed16Vector(CreatureState.CentreOf(x) << 4, CreatureState.CentreOf(y) << 4);
            for (int i = 0; i < HeartCentreChain.Length; i++)
            {
                if (_database.ObjectById(HeartCentreChain[i]) is not { } definition
                    || (definition.Flags & ObjectFlags.Obstacle) == 0)
                {
                    continue;
                }

                int size = (definition.Width.Raw >> 1) << 4;
                if (size <= 0)
                {
                    continue;
                }
                // Oldest things on the tile, in the builder's order: the head (86) is the newest.
                _objectObstacles.Add(new ObjectObstacle(index, long.MinValue + HeartCentreChain.Length - i, position, size,
                    (definition.Flags & ObjectFlags.SolidObstacle) != 0));
            }
        }
    }

    /// <summary>Store piles live in tile gold rather than ObjectState; include them in the callback stream.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/store-gold-steering.md")]
    private void AddVirtualStorePiles(TilePos minimum, TilePos maximum)
    {
        ObjectDef? definition = _database.ObjectById(FloorGold.TreasuryPileObjectId);
        if (definition is null || (definition.Flags & ObjectFlags.Obstacle) == 0)
        {
            return;
        }

        int size = (definition.Width.Raw >> 1) << 4;
        if (size <= 0)
        {
            return;
        }

        for (int y = minimum.Y; y <= maximum.Y; y++)
        {
            for (int x = minimum.X; x <= maximum.X; x++)
        {
            int index = y * _world.Width + x;
            ref TileState tile = ref _world.TileAtIndex(index);
            if (tile.GoldHeld <= 0 || _physicalStorePileTiles.Contains(index))
                {
                    continue;
                }

                var position = new Fixed16Vector(CreatureState.CentreOf(x) << 4, CreatureState.CentreOf(y) << 4);
            _objectObstacles.Add(new ObjectObstacle(index, tile.StoreGoldLinkOrder, position, size,
                (definition.Flags & ObjectFlags.SolidObstacle) != 0));
        }
        }
    }

    [Dk2Behavior(Confidence.Hypothesis, "docs/research/hatchery-pillar-steering.md")]
    private void AddVirtualHatcheryPillars(TilePos minimum, TilePos maximum)
    {
        ObjectDef? definition = _database.ObjectById(HatcheryRules.PillarObjectId);
        if (definition is null || (definition.Flags & ObjectFlags.Obstacle) == 0)
        {
            return;
        }

        int size = (definition.Width.Raw >> 1) << 4;
        if (size <= 0)
        {
            return;
        }

        for (int y = minimum.Y; y <= maximum.Y; y++)
        {
            for (int x = minimum.X; x <= maximum.X; x++)
        {
            int tileIndex = y * _world.Width + x;
            if (_physicalPillarTiles.Contains(tileIndex)
                || RoomIndex.RoomAt(_world, _database, tileIndex) is not { } room
                || room.Definition.TypeId != RoomTypeId.Hatchery)
                {
                    continue;
                }

                foreach (int corner in AutoFurnitureRules.RoomPillarCorners(_world, room, new TilePos(x, y)))
            {
                (int dx, int dy) = corner switch
                {
                    0 => (0x3FF, -0x400), 1 => (0x3FF, 0x3FF),
                    2 => (-0x400, 0x3FF), _ => (-0x400, -0x400),
                };
                var position = new Fixed16Vector((CreatureState.CentreOf(x) + dx) << 4,
                    (CreatureState.CentreOf(y) + dy) << 4);
                // Treat virtual furniture as oldest; exact mixed rebuild history is not retained.
                _objectObstacles.Add(new ObjectObstacle(tileIndex, long.MinValue, position, size,
                    (definition.Flags & ObjectFlags.SolidObstacle) != 0));
            }
        }
        }
    }

    /// <summary>A live Heart's three Arch Pillars (object 94) are things on their tiles in DK2 and
    /// reach the obstacle callback like any other (<c>0x004D12B0</c>); ours keeps them as positions
    /// only. Level 5: an Imp passing the third pillar at 0.21 tile is shoved straight off it.</summary>
    private void AddVirtualHeartPillars(TilePos minimum, TilePos maximum)
    {
        ObjectDef? definition = _database.ObjectById(HeartPillarRules.ArchPillarObjectId);
        if (definition is null || (definition.Flags & ObjectFlags.Obstacle) == 0)
        {
            return;
        }

        int size = (definition.Width.Raw >> 1) << 4;
        if (size <= 0)
        {
            return;
        }

        for (int y = minimum.Y; y <= maximum.Y; y++)
        {
            for (int x = minimum.X; x <= maximum.X; x++)
        {
            int tileIndex = y * _world.Width + x;
            ref TileState tile = ref _world.TileAtIndex(tileIndex);
            if (_physicalHeartPillarTiles.Contains(tileIndex)
                || _database.RoomByTerrain(tile.TerrainId)?.TypeId != RoomTypeId.DungeonHeart)
                {
                    continue;
                }

                long tick = _world.CurrentTick.Value;
            bool standing = false;
            for (int i = 0; i < _world.PlayerCount; i++)
            {
                ref PlayerState player = ref _world.PlayerAtIndex(i);
                if (player.PlayerId == tile.OwnerPlayerId)
                    {
                        standing = !player.HeartRuined && player.HeartHealth > 0;
                    }
                }
            // The chain walk is kept for the turn; the Heart's standing is looked at every time.
            if (!_heartPillarMasks.TryGetValue(tileIndex, out (long Tick, bool Standing, byte Mask) known)
                || known.Tick != tick || known.Standing != standing)
            {
                byte mask = 0;
                for (int ordinal = 0; ordinal < 3; ordinal++)
                {
                    var id = HeartPillarId.For(_world, HeartPillarRules.At(new TilePos(x, y), (HeartPillar)ordinal));
                    if (HeartPillarRules.TryResolve(_world, _database, tile.OwnerPlayerId, id, out _))
                        {
                            mask |= (byte)(1 << ordinal);
                        }
                    }
                _heartPillarMasks[tileIndex] = known = (tick, standing, mask);
            }
            for (int ordinal = 0; ordinal < 3; ordinal++)
            {
                if ((known.Mask & (1 << ordinal)) == 0)
                    {
                        continue;
                    }

                    HeartPillarTarget pillar = HeartPillarRules.At(new TilePos(x, y), (HeartPillar)ordinal);
                // Treat the builder's pillars as oldest; exact mixed rebuild history is not retained.
                _objectObstacles.Add(new ObjectObstacle(tileIndex, long.MinValue,
                    new Fixed16Vector(pillar.X.Raw << 4, pillar.Y.Raw << 4), size,
                    (definition.Flags & ObjectFlags.SolidObstacle) != 0));
            }
        }
        }
    }

    /// <summary>OBJECTS record 100, the invisible object a heart keeps creatures off with.</summary>
    public const byte DungeonHeartObstacleObjectId = 100;

    /// <summary>OBJECTS records 13 (<c>Dungeon Heart</c>), 86 (<c>Arches</c>) and 88 (<c>Big Steps</c>), also on the centre.</summary>
    public const byte DungeonHeartObjectId = 13, ArchesObjectId = 86, BigStepsObjectId = 88;

    private static readonly byte[] HeartCentreChain =
        [ArchesObjectId, BigStepsObjectId, BigStepsObjectId, BigStepsObjectId, DungeonHeartObjectId];

    /// <summary>The crowd probe <c>0x004D15E0</c>: tiles from the floor of the square's low edge to
    /// the ceiling of its high edge, both inclusive, and every creature linked to one of them adds
    /// its radius word, the asking creature included.</summary>
    public int CrowdWeight(Fixed16Vector point, int span)
    {
        int half = span / 2;
        int x0 = (point.X - half) >> 16, x1 = (((point.X + half) >> 4) + 0xFFF) >> 12;
        int y0 = (point.Y - half) >> 16, y1 = (((point.Y + half) >> 4) + 0xFFF) >> 12;
        int sum = 0;
        foreach (CreatureState c in _world.Creatures)
        {
            if (!InTileChain(c, out int tx, out int ty))
            {
                continue;
            }

            if (tx >= x0 && tx <= x1 && ty >= y0 && ty <= y1)
            {
                sum += (short)c.Body.Radius;
            }
        }

        return sum;
    }

    public void CollectNeighbours(Fixed16Vector centre, int range, List<SteeringNeighbour> into)
    {
        int half = range / 2;
        int x0 = Math.Max(0, (centre.X - half) >> 16);
        int y0 = Math.Max(0, (centre.Y - half) >> 16);
        int x1 = Math.Min(Width - 1, (((centre.X + half) >> 4) + 0xFFF) >> 12);
        int y1 = (((centre.Y + half) >> 4) + 0xFFF) >> 12;
        // The native upper-Y clamp uses width, even on a non-square map.
        if (y1 >= Height)
        {
            y1 = Width - 1;
        }

        foreach (CreatureState c in _world.Creatures)
        {
            if (!InTileChain(c, out int tx, out int ty) || tx < x0 || tx > x1 || ty < y0 || ty > y1)
            {
                continue;
            }

            into.Add(new SteeringNeighbour(c.Body, _database.CreatureById(c.CreatureTypeId).SizeClass));
        }
    }

    /// <summary>The tile whose thing chain holds a creature, as the probe <c>0x004D15E0</c> and the neighbour
    /// query <c>0x004D1170</c> walk it (cell word 0, next via <c>+0xC</c>, class 0 only): none while it is in
    /// the hand (the pick-up's <c>0x004B4F60</c> unlinks it) or once it is a corpse (DK2's body is a
    /// class-6 thing, <c>0x004B0F20</c>; ADR-0781). Rescue dragging retains the creature link.</summary>
    private bool InTileChain(CreatureState c, out int tx, out int ty)
    {
        tx = ty = 0;
        if (!c.TileLink.IsLinked || CreatureDeathRules.IsCorpse(c))
        {
            return false;
        }

        int index = c.TileLink.TileIndex;
        ty = index / Width;
        tx = index - (ty * Width);
        return true;
    }

    /// <summary>The remembered entity is not supplied to <c>Separation</c> yet
    /// (navigation-and-steering.md §3.2), so its second term never applies.</summary>
    public SteeringBody? RelatedBody(SteeringMover mover, out int reachTiles)
    {
        reachTiles = 0;
        return null;
    }
}
