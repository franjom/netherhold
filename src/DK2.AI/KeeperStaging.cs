// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;
using DK2.Simulation.Navigation;

namespace DK2.AI;

/// <summary>What the computer keepers of one turn share: the capture their views read, and one copy of the game's navigation
/// mesh, which they ask in the order they think, as DK2's keepers ask its one mesh (Q1994). Not thread-safe.</summary>
public sealed class KeeperStaging
{
    private WorldSteering? _live;
    private WorldSteering? _copy;
    private int[]? _start;
    private bool _inTurn;
    private KeeperTurnCapture? _capture;
    private WorldState? _captureWorld;
    private GameDatabase? _captureDatabase;

    /// <summary>Until <see cref="EndTurn"/> the caller changes nothing in the world, so the views made meanwhile share what
    /// is the same for all of them. Outside such a pair every view captures for itself. Without <paramref name="live"/>, the
    /// game's own steering, each view asks a mesh of its own.</summary>
    public void BeginTurn(WorldSteering? live = null)
    {
        _inTurn = true;
        _live = live;
        _start = null;
        _capture = null;
    }

    public void EndTurn()
    {
        _inTurn = false;
        _live = null;
        _start = null;
        _capture = null;
    }

    internal KeeperTurnCapture CaptureOf(GameDatabase database, WorldState world)
    {
        if (!_inTurn)
        {
            return new KeeperTurnCapture(database, world);
        }

        if (_capture is null || !ReferenceEquals(world, _captureWorld) || !ReferenceEquals(database, _captureDatabase))
        {
            _capture = new KeeperTurnCapture(database, world);
            _captureWorld = world;
            _captureDatabase = database;
        }

        return _capture;
    }

    /// <summary>The router of the turn's copy of the game's mesh, brought to the tiles as the game's own will be at its next
    /// refresh; made at the turn's first question. Null outside a turn begun with the game's steering.</summary>
    internal MeshRouter? Router
    {
        get
        {
            if (_live is null)
            {
                return null;
            }

            if (_start is null)
            {
                _copy = _live.CopyInto(_copy);
                _copy.Refresh();
                _start = _copy.CaptureLocateCache();
            }

            return _copy!.Router;
        }
    }

    /// <summary>The locate cache the turn's questions left, for <see cref="WorldSteering.TakeLocateCache"/>; null when none moved it.</summary>
    public int[]? MovedLocateCache()
    {
        if (_start is null)
        {
            return null;
        }

        int[] now = _copy!.CaptureLocateCache();
        return now.AsSpan().SequenceEqual(_start) ? null : now;
    }
}
