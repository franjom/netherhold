// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>Holds terrain-opening effects until the tick's navigation update has completed.</summary>
public sealed class TerrainEffectQueue : ISimulationEventSink
{
    private readonly WorldState _world;
    private readonly GameDatabase _database;
    private readonly INavByteGrid _navigation;
    private readonly ISimulationEventSink _downstream;
    private readonly Queue<SimEvent> _pending = new Queue<SimEvent>();

    public TerrainEffectQueue(WorldState world, GameDatabase database, INavByteGrid navigation,
        ISimulationEventSink downstream)
    {
        _world = world;
        _database = database;
        _navigation = navigation;
        _downstream = downstream;
    }

    public bool ReadsDetail
    {
        get
        {
            return _downstream.ReadsDetail;
        }
    }

    public void Emit(in SimEvent simEvent)
    {
        if (simEvent.System == "TileWork" && simEvent.EffectRequest is { } request
            && request.Placement.Kind == EffectPlacementKind.None
            && _world.Contains(request.Tile)
            && !_database.TerrainById(_world.Tile(request.Tile).TerrainId).IsSolid
            && NavBytes.IsSolid(_navigation.NavByte(request.Tile.X, request.Tile.Y)))
        {
            _pending.Enqueue(simEvent);
            return;
        }
        _downstream.Emit(simEvent);
    }

    public void Replay()
    {
        while (_pending.Count != 0)
        {
            SimEvent pending = _pending.Dequeue();
            _downstream.Emit(pending);
        }
    }
}
