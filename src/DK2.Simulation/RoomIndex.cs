// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Finds the <see cref="RoomInstance"/>s on a map.</summary>
/// <remarks>
/// <para>Two entry points that agree by construction, sharing one flood fill; the choice is about
/// cost. <see cref="RoomAt"/> answers for a single tile and walks only that room;
/// <see cref="Build"/> sweeps the whole map once and is what a caller looping over every tile
/// should use.</para>
/// <para>The whole-map sweep is kept per world and revalidated against every tile's terrain,
/// owner and room id and the database instance, never invalidated (ADR-0466). Its list and rooms are shared
/// until the map changes, so neither may be mutated. <see cref="RoomAt"/> answers from the same
/// sweep through a per-tile map (ADR-0696: a fill per call was the simulation's largest
/// allocation). The predicate sweep is uncached.</para>
/// </remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/rooms-and-gold.md")]
public static class RoomIndex
{
    /// <summary>Orthogonal only — two tiles joined at a corner are two rooms.</summary>
    private static readonly int[] NeighbourDx = [0, -1, 1, 0];
    private static readonly int[] NeighbourDy = [-1, 0, 0, 1];

    /// <summary>The eight directions of <c>0x006BC370</c>, which the room tile's kind mask walks.</summary>
    private static readonly (int Dx, int Dy)[] EightNeighbours = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];
    private static readonly TilePos[] CentreSpiralSteps = [new TilePos(1, 0), new TilePos(0, 1), new TilePos(-1, 0), new TilePos(0, -1)];

    [ThreadStatic] private static bool[]? s_visited;
    [ThreadStatic] private static RoomDef?[]? s_wanted;

    /// <summary>A visited array of at least <paramref name="count"/> tiles, all clear. One per
    /// thread: a sweep hands it to each fill, and a standalone fill takes it whole, so no caller
    /// may hold one across another call on the same thread, which none does.</summary>
    private static bool[] ClearedVisited(int count)
    {
        bool[]? visited = s_visited;
        if (visited is null || visited.Length < count)
        {
            s_visited = visited = new bool[count];
        }
        else
        {
            Array.Clear(visited, 0, count);
        }

        return visited;
    }

    /// <summary>
    /// The room the tile at <paramref name="tileIndex"/> belongs to, or null if
    /// the tile is not room terrain. The instance is the cached sweep's, shared with
    /// <see cref="Build(WorldState, GameDatabase)"/> until the map changes.
    /// </summary>
    public static RoomInstance? RoomAt(WorldState world, GameDatabase database, int tileIndex)
    {
        if (tileIndex < 0 || tileIndex >= world.TileCount)
        {
            return null;
        }

        ref TileState tile = ref world.TileAtIndex(tileIndex);
        if (database.RoomByTerrain(tile.TerrainId) is null)
        {
            return null;
        }

        Build(world, database);
        return world.RoomSweepCache.RoomOf(tileIndex);
    }

    /// <summary>
    /// Every room on the map, in ascending order of their lowest tile index.
    ///
    /// One sweep, each tile visited once. Use this rather than
    /// <see cref="RoomAt"/> in a loop.
    /// </summary>
    public static IReadOnlyList<RoomInstance> Build(WorldState world, GameDatabase database)
    {
        Cache cache = world.RoomSweepCache;
        if (cache.Matches(world, database))
        {
            return cache.Rooms!;
        }

        // Counted before the sweep reads a tile, so a write made while it runs makes the next call look again.
        long writes = TileState.KeyWriteCount;
        List<RoomInstance> rooms = Sweep(world, database);
        cache.Remember(world, database, rooms, writes);
        return rooms;
    }

    /// <summary>The sweep <see cref="Build(WorldState, GameDatabase)"/> caches.</summary>
    private static List<RoomInstance> Sweep(WorldState world, GameDatabase database)
    {
        var rooms = new List<RoomInstance>();
        bool[] visited = ClearedVisited(world.TileCount);

        for (int i = 0; i < world.TileCount; i++)
        {
            if (visited[i])
            {
                continue;
            }

            ref TileState tile = ref world.TileAtIndex(i);
            RoomDef? definition = database.RoomByTerrain(tile.TerrainId);
            if (definition is null)
            {
                visited[i] = true;
                continue;
            }

            rooms.Add(Fill(world, definition, tile.TerrainId, tile.OwnerPlayerId, tile.RoomTag, i, visited));
        }

        return rooms;
    }

    /// <summary>
    /// The rooms <see cref="Build(WorldState, GameDatabase)"/> returns whose definition passes
    /// <paramref name="include"/>, in the same order, without filling the others: rooms are
    /// disjoint, so a room left unfilled changes no other room's tiles. For a caller that needs one
    /// kind of room, such as the navigation cache's DoubleQuad floors, it is the cost of those
    /// rooms rather than of the map.
    /// </summary>
    public static List<RoomInstance> Build(WorldState world, GameDatabase database, Predicate<RoomDef> include)
    {
        if (include is null)
        {
            throw new ArgumentNullException(nameof(include));
        }

        var rooms = new List<RoomInstance>();

        // Which terrain ids hold a wanted room, asked once per id rather than once per tile.
        RoomDef?[] wanted = s_wanted ??= new RoomDef?[256];
        Array.Clear(wanted, 0, wanted.Length);
        bool any = false;
        for (int terrain = 0; terrain < wanted.Length; terrain++)
        {
            RoomDef? definition = database.RoomByTerrain((byte)terrain);
            if (definition is null || !include(definition))
            {
                continue;
            }

            wanted[terrain] = definition;
            any = true;
        }
        if (!any)
        {
            return rooms;
        }

        bool[] visited = ClearedVisited(world.TileCount);
        for (int i = 0; i < world.TileCount; i++)
        {
            if (visited[i])
            {
                continue;
            }

            ref TileState tile = ref world.TileAtIndex(i);
            RoomDef? definition = wanted[tile.TerrainId];
            if (definition is null)
            {
                continue;
            }

            rooms.Add(Fill(world, definition, tile.TerrainId, tile.OwnerPlayerId, tile.RoomTag, i, visited));
        }

        return rooms;
    }

    /// <summary>A world's last whole-map sweep and the terrain, owner and room id of every tile it read.
    /// Derived state, never saved or hashed.</summary>
    internal sealed class Cache
    {
        private GameDatabase? _database;
        private uint[] _tiles = [];
        private RoomInstance?[] _byTile = [];
        private int _count = -1;
        private long _keyWrites;

        public IReadOnlyList<RoomInstance>? Rooms { get; private set; }

        /// <summary>The sweep's room holding the tile, or null for one outside every room.</summary>
        public RoomInstance? RoomOf(int tileIndex)
        {
            return _byTile[tileIndex];
        }

        /// <summary>Whether <see cref="Rooms"/> is what a sweep of the world would give now: the
        /// same database, and each tile's terrain, owner and room id as the sweep saw them. No such
        /// write anywhere since the last look (<see cref="TileState.KeyWriteCount"/>) settles it without
        /// reading the tiles; otherwise every tile is compared, and a match is remembered as the new look.</summary>
        public bool Matches(WorldState world, GameDatabase database)
        {
            if (Rooms is null || !ReferenceEquals(_database, database) || _count != world.TileCount)
            {
                return false;
            }

            long writes = TileState.KeyWriteCount;
            if (writes == _keyWrites)
            {
                return true;
            }

            uint[] seen = _tiles;
            for (int i = 0; i < seen.Length; i++)
            {
                ref TileState tile = ref world.TileAtIndex(i);
                if (seen[i] != Key(tile))
                {
                    return false;
                }
            }
            _keyWrites = writes;
            return true;
        }

        public void Remember(WorldState world, GameDatabase database, List<RoomInstance> rooms, long keyWrites)
        {
            int count = world.TileCount;
            if (_tiles.Length != count)
            {
                _tiles = new uint[count];
                _byTile = new RoomInstance?[count];
            }
            else
            {
                Array.Clear(_byTile, 0, count);
            }

            for (int i = 0; i < count; i++)
            {
                _tiles[i] = Key(world.TileAtIndex(i));
            }

            foreach (RoomInstance room in rooms)
            {
                foreach (int index in room.Tiles)
                {
                    _byTile[index] = room;
                }
            }

            _database = database;
            _count = count;
            _keyWrites = keyWrites;
            Rooms = rooms;
        }

        private static uint Key(in TileState tile)
        {
            return ((uint)tile.RoomTag.Value << 16) | ((uint)tile.TerrainId << 8) | tile.OwnerPlayerId;
        }
    }

    /// <summary>
    /// Flood-fills one room from <paramref name="startIndex"/>, orthogonally,
    /// across tiles of the same terrain with the same owner and room id.
    ///
    /// <para>Terrain <i>and</i> owner: two keepers' treasuries meeting along a
    /// line are two treasuries, which matters the moment a rule asks how big
    /// "this" room is. The id (<see cref="TileState.RoomTag"/>) parts two touching rooms of one
    /// keeper that DK2 has not merged. A shared <paramref name="visited"/> array makes the
    /// whole-map sweep linear; passing null gives a standalone fill.</para>
    /// </summary>
    private static RoomInstance Fill(
        WorldState world,
        RoomDef definition,
        byte terrainId,
        PlayerId ownerPlayerId,
        NativeThingTag tag,
        int startIndex,
        bool[]? visited)
    {
        bool[] localVisited = visited ?? ClearedVisited(world.TileCount);
        var tiles = new List<int>();
        var frontier = new List<int> { startIndex };
        localVisited[startIndex] = true;

        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;

        for (int head = 0; head < frontier.Count; head++)
        {
            int current = frontier[head];
            tiles.Add(current);

            int cx = current % world.Width;
            int cy = current / world.Width;
            if (cx < minX)
            {
                minX = cx;
            }

            if (cx > maxX)
            {
                maxX = cx;
            }

            if (cy < minY)
            {
                minY = cy;
            }

            if (cy > maxY)
            {
                maxY = cy;
            }

            for (int i = 0; i < NeighbourDx.Length; i++)
            {
                int nx = cx + NeighbourDx[i];
                int ny = cy + NeighbourDy[i];
                if (!world.Contains(nx, ny))
                {
                    continue;
                }

                int n = (ny * world.Width) + nx;
                if (localVisited[n])
                {
                    continue;
                }

                ref TileState neighbour = ref world.TileAtIndex(n);
                if (neighbour.TerrainId != terrainId)
                {
                    continue;
                }

                if (neighbour.OwnerPlayerId != ownerPlayerId || neighbour.RoomTag != tag)
                {
                    continue;
                }

                localVisited[n] = true;
                frontier.Add(n);
            }
        }

        // Ascending tile order, so that anything iterating a room — or picking
        // one tile of several — is reproducible. The fill order is not.
        tiles.Sort();

        int[] indices = [.. tiles];
        var geometry = new RoomGeometry(new TilePos(minX, minY), new TilePos(maxX, maxY),
            FindOrdinaryCentre(world, indices));
        var room = new RoomInstance(definition, ownerPlayerId, tag, indices, geometry);
        int[] interior = WhollySurrounded(world, indices);
        room.InteriorTileIndices = interior;
        room.InteriorRimTileCount = interior.Length - SurroundedWithin(world, interior).Length;
        return room;
    }

    // 004E4759..004E4954: centroid when owned, otherwise the first owned spiral tile.
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-position-parity.md")]
    private static TilePos FindOrdinaryCentre(WorldState world, int[] indices)
    {
        int sumX = 0, sumY = 0;
        foreach (int index in indices)
        {
            sumX += index % world.Width;
            sumY += index / world.Width;
        }
        var point = new TilePos(sumX / indices.Length, sumY / indices.Length);
        bool Belongs(TilePos at)
        {
            return world.Contains(at.X, at.Y)
            && Array.BinarySearch(indices, at.Y * world.Width + at.X) >= 0;
        }

        if (Belongs(point))
        {
            return point;
        }

        int direction = 0;
        for (int length = 1; ; length++)
        {
            for (int leg = 0; leg < 2; leg++)
        {
            TilePos step = CentreSpiralSteps[direction];
            for (int i = 0; i < length; i++)
            {
                point += step;
                if (Belongs(point))
                    {
                        return point;
                    }
                }
            direction = (direction + 1) & 3;
        }
        }
    }

    /// <summary>The room's interior: the tiles whose byte <c>+0xC</c> is 0xFF, the kind mask the room tile
    /// writers (<c>0x004EFCE0</c>, <c>0x004EFF00</c>, <c>0x004EFDE0</c> under <c>Room_TileCode</c>
    /// <c>0x004EDC10</c>) build from all eight neighbours: each on the map with this tile's terrain id and
    /// owner. So an L-shaped room's inner corner is rim, and a tile of another room of the same type and
    /// owner counts. Read by <c>Room_IsFloorSlot</c> (<c>0x00454125</c>).</summary>
    private static int[] WhollySurrounded(WorldState world, int[] members)
    {
        var interior = new List<int>(members.Length);
        foreach (int index in members)
        {
            if (KindMaskIsFull(world, index))
            {
                interior.Add(index);
            }
        }

        return [.. interior];
    }

    /// <summary>Whether the room tile writers would give this tile byte <c>+0xC</c> = 0xFF: every one of its
    /// eight neighbours on the map, with its terrain id and owner (<c>0x004EFF48</c>-<c>0x004EFFBA</c>).</summary>
    internal static bool KindMaskIsFull(WorldState world, int index)
    {
        ref TileState tile = ref world.TileAtIndex(index);
        int cx = index % world.Width, cy = index / world.Width;
        foreach ((int dx, int dy) in EightNeighbours)
        {
            if (!world.Contains(cx + dx, cy + dy))
            {
                return false;
            }

            ref TileState neighbour = ref world.Tile(cx + dx, cy + dy);
            if (neighbour.TerrainId != tile.TerrainId || neighbour.OwnerPlayerId != tile.OwnerPlayerId)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The members whose four orthogonal neighbours are all members too. Applied to the
    /// interior it gives the interior's own core, and what is left is the ring a graveyard
    /// puts its graves on (Q60).
    /// <para><paramref name="members"/> is ascending, so membership is a binary search.</para>
    /// </summary>
    private static int[] SurroundedWithin(WorldState world, int[] members)
    {
        var interior = new List<int>(members.Length);

        foreach (int index in members)
        {
            int cx = index % world.Width;
            int cy = index / world.Width;
            bool surrounded = true;

            for (int i = 0; i < NeighbourDx.Length; i++)
            {
                int nx = cx + NeighbourDx[i];
                int ny = cy + NeighbourDy[i];

                if (world.Contains(nx, ny) && Array.BinarySearch(members, (ny * world.Width) + nx) >= 0)
                {
                    continue;
                }

                surrounded = false;
                break;
            }

            if (surrounded)
            {
                interior.Add(index);
            }
        }

        // The input is already ascending, so this is too.
        return [.. interior];
    }
}
