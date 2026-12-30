// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Navigation;

namespace DK2.AI;

/// <summary>The part of a <see cref="KeeperView"/> that is the same for every keeper: tiles with their navigation bytes,
/// rooms, doors, traps and each owner's creature order, taken from the world as it stands. Read only once made, so views of
/// one turn share it (<see cref="KeeperStaging.BeginTurn"/>).</summary>
internal sealed class KeeperTurnCapture
{
    private readonly int[] _owned = new int[256];

    public KeeperTurnCapture(GameDatabase database, WorldState world)
    {
        byte[] navigation = WorldSteering.CaptureNavigationBytes(database, world);
        Tiles = new KeeperTileView[world.TileCount];
        for (int i = 0; i < Tiles.Length; i++)
        {
            TileState tile = world.TileAtIndex(i);
            Tiles[i] = new KeeperTileView(tile.TerrainId, tile.OwnerPlayerId, tile.TaggedBy, navigation[i],
                tile.TagOrder);
            _owned[tile.OwnerPlayerId]++;
        }

        Rooms = RoomIndex.Build(world, database);
        RoomViews = Rooms.Select(r => new KeeperRoomView(world, database, r)).ToList().AsReadOnly();
        var ranks = new Dictionary<int, int>();
        Players = world.PlayerIds;
        foreach (PlayerId owner in Players)
        {
            int rank = 0;
            foreach (CreatureState listed in world.OwnedCreatures(owner))
            {
                ranks[listed.Id] = rank++;
            }
        }

        OwnershipRanks = ranks;
        Traps = world.Traps.Select(t => new KeeperTrapView(t.TrapId, t.PlayerId, t.X, t.Y,
            database.Traps[t.TrapId].Threat)).ToList().AsReadOnly();
        Doors = world.Doors.Select(d => new KeeperDoorView(d.DoorId, d.PlayerId, d.X, d.Y)).ToList().AsReadOnly();
    }

    /// <summary>Not written after the constructor; an array because the planners index it for every tile they visit.</summary>
    public KeeperTileView[] Tiles { get; }

    public IReadOnlyList<PlayerId> Players { get; }
    public IReadOnlyList<RoomInstance> Rooms { get; }
    public IReadOnlyList<KeeperRoomView> RoomViews { get; }
    public IReadOnlyDictionary<int, int> OwnershipRanks { get; }
    public IReadOnlyList<KeeperTrapView> Traps { get; }
    public IReadOnlyList<KeeperDoorView> Doors { get; }

    public int OwnedTiles(PlayerId player)
    {
        return _owned[player.Value];
    }
}
