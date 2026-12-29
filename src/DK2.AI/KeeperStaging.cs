// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;
using DK2.Simulation.Navigation;

namespace DK2.AI;

/// <summary>Shares one whole-built routing mesh across keepers' staging probes, restoring
/// the build's locate cache before each view. Unchanged routing bytes reuse the mesh across
/// ticks (ADR-0577). Views must be constructed serially; this is not thread-safe.</summary>
public sealed class KeeperStaging
{
    private WorldSteering? _steering;
    private WorldState? _world;
    private GameDatabase? _database;
    private bool _inTurn;
    private KeeperTurnCapture? _capture;
    private WorldState? _captureWorld;
    private GameDatabase? _captureDatabase;
    private NavMesh? _built;
    private byte[] _builtBytes = [];
    private int _builtWidth = -1;

    /// <summary>Whole meshes really built, for the staging routes and the keepers' own route questions together.</summary>
    public int MeshBuilds { get; private set; }

    public int Builds
    {
        get
        {
            return _steering?.Rebuilds ?? 0;
        }
    }

    /// <summary>Until <see cref="EndTurn"/> the caller changes nothing in the world, so the views made meanwhile share what
    /// is the same for all of them. Outside such a pair every view captures for itself.</summary>
    public void BeginTurn()
    {
        _inTurn = true;
        _capture = null;
    }

    public void EndTurn()
    {
        _inTurn = false;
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

    /// <summary>The whole build of a grid's bytes. While they are those of the last one built, a questioner gets that mesh with
    /// a locate cache of its own as the build left it, which answers as another build would (ADR-0577).</summary>
    public NavMesh MeshFor(INavByteGrid grid)
    {
        if (_built is null || !Matches(grid))
        {
            Capture(grid);
            _built = NavMesh.Build(grid);
            MeshBuilds++;
        }

        return _built.ForQueries();
    }

    private bool Matches(INavByteGrid grid)
    {
        if (grid.Width != _builtWidth || grid.Width * grid.Height != _builtBytes.Length)
        {
            return false;
        }

        for (int i = 0; i < _builtBytes.Length; i++)
        {
            if (_builtBytes[i] != grid.NavByte(i % _builtWidth, i / _builtWidth))
            {
                return false;
            }
        }

        return true;
    }

    private void Capture(INavByteGrid grid)
    {
        _builtWidth = grid.Width;
        _builtBytes = new byte[grid.Width * grid.Height];
        for (int i = 0; i < _builtBytes.Length; i++)
        {
            _builtBytes[i] = grid.NavByte(i % _builtWidth, i / _builtWidth);
        }
    }

    internal WorldSteering SteeringFor(GameDatabase database, WorldState world)
    {
        if (_steering is null || !ReferenceEquals(world, _world) || !ReferenceEquals(database, _database))
        {
            _steering = new WorldSteering(database, world, wholeBuilds: true, MeshFor);
            _world = world;
            _database = database;
        }
        _steering.Refresh();
        _steering.RestoreBuiltLocate();
        return _steering;
    }
}
