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

    /// <summary>Replays the level load's inserts (<c>0x0051EC60</c>, <c>0x004EC650</c>): the tiles come row
    /// by row, and each joins the room of its north, else its west neighbour, or starts one. A tile between
    /// two rooms merges the west one in behind, whose id is free again for the next room.</summary>
    public static void Initialize(WorldState world, GameDatabase database)
    {
        world.RoomTags.Refill(null);
        world.LevelStartWorkshops.Clear();
        var roomOf = new LoadedRoom?[world.TileCount];
        var workshops = new List<LoadedRoom>();
        var rooms = new List<LoadedRoom>();
        LoadedRoom? At(int from, int tile)
        {
            return tile >= 0 && roomOf[tile] is { } room
                && world.TileAtIndex(from).TerrainId == world.TileAtIndex(tile).TerrainId
                && world.TileAtIndex(from).OwnerPlayerId == world.TileAtIndex(tile).OwnerPlayerId ? room : null;
        }

        for (int i = 0; i < world.TileCount; i++)
        {
            ref TileState tile = ref world.TileAtIndex(i);
            (tile.RoomTag, tile.SlabOrder) = (default, 0);
            if (database.RoomByTerrain(tile.TerrainId) is not { } definition)
            {
                continue;
            }

            // Only N and W have arrived during a row-major load; native precedence is N/E/S/W.
            LoadedRoom? north = At(i, i - world.Width), west = At(i, i % world.Width == 0 ? -1 : i - 1);
            LoadedRoom? joined = north ?? west;
            if (joined is null)
            {
                joined = new LoadedRoom(world.RoomTags.Take(), Next(world));
                rooms.Add(joined);
                if (WorkshopTimerRules.IsWorkshop(definition))
                {
                    workshops.Add(joined);
                }
            }

            joined.Chain.Add(i);
            roomOf[i] = joined;
            if (west is null || ReferenceEquals(west, joined))
            {
                continue;
            }

            foreach (int moved in west.Chain)
            {
                roomOf[moved] = joined;
            }

            joined.Chain.AddRange(west.Chain);
            west.Chain.Clear();
            world.RoomTags.Release(west.Tag);
        }

        foreach (LoadedRoom room in rooms)
        {
            bool rowMajor = true;
            for (int i = 1; i < room.Chain.Count; i++)
            {
                rowMajor &= room.Chain[i - 1] < room.Chain[i];
            }

            foreach (int i in room.Chain)
            {
                ref TileState tile = ref world.TileAtIndex(i);
                tile.RoomTag = room.Tag;
                tile.RoomListPosition = room.Position;
                tile.RoomBuiltOrder = room.Position.Value;
                tile.SlabOrder = rowMajor ? 0 : world.NextSlabOrder++;
            }
        }

        // Each Workshop started a room as it was loaded (0x004F4A60); one a later tile merged into
        // another was freed, its draws spent.
        foreach (LoadedRoom workshop in workshops)
        {
            world.LevelStartWorkshops.Add(workshop.Chain.Count == 0 ? -1 : workshop.Chain.Min());
        }
    }

    /// <summary>What a saved game's load does to the lists. It adds every room tile again row by row
    /// (<c>0x0044F4C0</c>) to the room it was saved in, with no merge (<c>0x004EC671</c>). That room's first tile makes
    /// it, at the head of its keeper's list (<c>0x004E3865</c>) and of the one rooms tick by (<c>0x004EC57E</c>);
    /// neither link is saved (<c>0x004E3C34</c>, <c>0x004B9250</c>). So both run from the room whose first tile comes
    /// last on the map to the one whose comes first. A creature's return room is an id in DK2 and survives.</summary>
    internal static void AsLoaded(WorldState world, GameDatabase database)
    {
        var moved = new Dictionary<RoomListPosition, RoomListPosition>();
        foreach (RoomInstance room in RoomIndex.Build(world, database).OrderBy(room => room.TileIndices.Min()))
        {
            RoomListPosition position = Next(world), saved = world.TileAtIndex(room.TileIndices[0]).RoomListPosition;
            if (saved != default)
            {
                moved[saved] = position;
            }

            foreach (int tile in room.TileIndices)
            {
                ref TileState state = ref world.TileAtIndex(tile);
                state.RoomListPosition = position;
                state.RoomBuiltOrder = position.Value;
            }
        }

        foreach (CreatureState creature in world.Creatures)
        {
            if (moved.TryGetValue(creature.ReturnRoom.Position, out RoomListPosition position))
            {
                creature.ReturnRoom = creature.ReturnRoom with { Position = position };
            }
        }
    }

    /// <summary>The restore slot <c>+0x11</c> (<c>0x004EC410</c>), which every room gets down the manager's list and only
    /// a Library fills: it kicks its readers and shelves its books again, on the furniture that was saved.</summary>
    internal static void AfterRestore(WorldState world, GameDatabase database)
    {
        foreach (RoomInstance room in RoomIndex.Build(world, database)
                     .OrderByDescending(room => world.TileAtIndex(room.TileIndices[0]).RoomBuiltOrder))
        {
            if (room.Definition.TypeId == RoomTypeId.Library)
            {
                ResearchTreeRules.Reshelve(SlabChain.ResearchHooks(world, database, context: null), room);
                SlabChain.Kick(world, room);
            }
        }
    }

    private sealed record LoadedRoom(NativeThingTag Tag, RoomListPosition Position)
    {
        /// <summary>The tiles in chain order; empty once merged into another room.</summary>
        public List<int> Chain { get; } = [];
    }
}
