// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>A room's insertion into its owner's list; zero is an untracked fixture tile.</summary>
public readonly record struct RoomListPosition(long Value);

/// <summary>Persistent newest-first player room order, independent of the derived map sweep.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-list.md")]
public static class RoomLists
{
    internal static RoomListPosition Next(WorldState world)
    {
        return new RoomListPosition(world.NextRoomListPosition++);
    }

    internal static void Set(WorldState world, IEnumerable<int> tiles, RoomListPosition position)
    {
        foreach (int tile in tiles)
        {
            world.TileAtIndex(tile).RoomListPosition = position;
        }
    }

    /// <summary>Whether one room of a keeper comes before another in its list, newest first.</summary>
    internal static bool Precedes(WorldState world, RoomInstance a, RoomInstance b)
    {
        long first = world.TileAtIndex(a.TileIndices[0]).RoomListPosition.Value;
        long second = world.TileAtIndex(b.TileIndices[0]).RoomListPosition.Value;
        return first != second ? first > second : a.TileIndices[0] > b.TileIndices[0];
    }

    public static IReadOnlyList<RoomInstance> Of(WorldState world, GameDatabase database, PlayerId owner)
    {
        var rooms = new List<RoomInstance>();
        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (room.OwnerPlayerId == owner)
            {
                rooms.Add(room);
            }
        }

        // Newest first; the first tile is unique per room, so the order is total and Sort's
        // instability cannot show.
        rooms.Sort((a, b) =>
        {
            int byPosition = world.TileAtIndex(b.TileIndices[0]).RoomListPosition.Value
                .CompareTo(world.TileAtIndex(a.TileIndices[0]).RoomListPosition.Value);
            return byPosition != 0 ? byPosition : b.TileIndices[0].CompareTo(a.TileIndices[0]);
        });
        return rooms;
    }

    /// <summary><c>0x004C63D0</c>: with no rooms, null and no draw; otherwise one random(count) over
    /// the whole list, bridges included, and null when the drawn entry is a bridge — the walk's
    /// counter goes negative there and runs off the list's end.</summary>
    public static RoomInstance? RandomNonBridgeRoom(IReadOnlyList<RoomInstance> rooms, SimRandom rng)
    {
        if (rooms.Count == 0)
        {
            return null;
        }

        RoomInstance drawn = rooms[rng.NextInt(rooms.Count)];
        return BridgeRules.IsBridge(drawn.Definition) ? null : drawn;
    }

    internal static void Initialize(WorldState world, GameDatabase database)
    {
        int[] parent = [.. Enumerable.Repeat(-1, world.TileCount)];
        var positions = new RoomListPosition[world.TileCount];
        var workshopRoots = new List<int>();
        int Root(int tile)
        {
            while (parent[tile] != tile)
            {
                parent[tile] = parent[parent[tile]];
                tile = parent[tile];
            }
            return tile;
        }
        bool Same(int a, int b)
        {
            return b >= 0 && parent[b] >= 0
            && world.TileAtIndex(a).TerrainId == world.TileAtIndex(b).TerrainId
            && world.TileAtIndex(a).OwnerPlayerId == world.TileAtIndex(b).OwnerPlayerId;
        }

        for (int i = 0; i < world.TileCount; i++)
        {
            if (database.RoomByTerrain(world.TileAtIndex(i).TerrainId) is null)
            {
                continue;
            }

            int north = i - world.Width, west = i % world.Width == 0 ? -1 : i - 1;
            // Only N and W have arrived during a row-major load; native precedence is N/E/S/W.
            int joined = Same(i, north) ? Root(north) : Same(i, west) ? Root(west) : -1;
            if (joined < 0)
            {
                parent[i] = i;
                positions[i] = Next(world);
                if (WorkshopTimerRules.IsWorkshop(database.RoomByTerrain(world.TileAtIndex(i).TerrainId)))
                {
                    workshopRoots.Add(i);
                }
            }
            else
            {
                parent[i] = joined;
                if (Same(i, west))
                {
                    parent[Root(west)] = joined;
                }
            }
        }
        var lowest = new Dictionary<int, int>();
        for (int i = 0; i < parent.Length; i++)
        {
            if (parent[i] < 0)
            {
                continue;
            }

            int root = Root(i);
            world.TileAtIndex(i).RoomListPosition = positions[root];
            lowest.TryAdd(root, i);
        }

        // Each Workshop started a room as it was loaded (0x004F4A60); one a later tile merged into
        // another was freed, its draws spent.
        world.LevelStartWorkshops.Clear();
        foreach (int root in workshopRoots)
        {
            world.LevelStartWorkshops.Add(Root(root) == root ? lowest[root] : -1);
        }
    }
}
