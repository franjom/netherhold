// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.PlayerRuns;

/// <summary>
/// A campaign player playing in a rendered game while somebody watches: the host's tick loop asks
/// <see cref="TakeInput"/> for the input of each tick it is about to run and reports <see cref="Completed"/> after it.
/// The pacing is the harness's (<c>ScenarioRunner</c>): the run opens on the level's first tick, and after input tick t
/// completes the <see cref="PlayerRunCoordinator"/> decides, if a decision is due, and its commands become tick t+1's
/// whole input. The decision is made inside <see cref="Completed"/>, so no tick runs before the decision for it is in,
/// whatever the frame rate or game speed. At <see cref="PlayerRunOptions.MaxTicks"/> the run ends as the harness's does;
/// the host may keep ticking, with empty input. Not thread-safe: the host's tick loop calls it serially.
/// </summary>
public sealed class WatchedPlayerRun
{
    private readonly PlayerRunCoordinator _coordinator;
    private readonly List<ulong>? _hashes;
    private IReadOnlyList<PlayerCommand> _next = [];
    private IReadOnlyList<PlayerCommand> _last = [];
    private long _expectedTick = -1;
    private bool _finished;

    /// <param name="database">The level's database, the one the simulation runs on.</param>
    /// <param name="options">The run, as <see cref="CampaignPlayerSetup.PlayerRunFor"/> builds it.</param>
    /// <param name="recordHashes">Keep the state hash after every tick (<see cref="Hashes"/>), the harness's
    /// <c>hashes.tsv</c>; it costs a hash a tick.</param>
    public WatchedPlayerRun(GameDatabase database, PlayerRunOptions options, bool recordHashes)
    {
        _coordinator = new PlayerRunCoordinator(database, options);
        _hashes = recordHashes ? [] : null;
    }

    public PlayerRunCoordinator Coordinator
    {
        get
        {
            return _coordinator;
        }
    }

    /// <summary>Whether the controller still plays: false once the coordinator stopped or the tick budget ran out.</summary>
    public bool Playing
    {
        get
        {
            return !_finished && !_coordinator.Stopped;
        }
    }

    /// <summary>Why the run no longer plays, or null while it does.</summary>
    public string? Ended
    {
        get
        {
            if (Playing)
            {
                return null;
            }

            return _coordinator.Stop == PlayerRunStop.None && _finished ? $"tick limit of {_coordinator.Options.MaxTicks} reached"
                : _coordinator.Limitation is string why ? $"{_coordinator.Stop}: {why}" : _coordinator.Stop.ToString();
        }
    }

    /// <summary>The state hash at each completed tick count from the opening (index 0, the level start), when recorded.</summary>
    public IReadOnlyList<ulong> Hashes
    {
        get
        {
            return _hashes ?? (IReadOnlyList<ulong>)[];
        }
    }

    /// <summary>The commands the last <see cref="TakeInput"/> handed out (empty when it handed none).</summary>
    public IReadOnlyList<PlayerCommand> LastInput
    {
        get
        {
            return _last;
        }
    }

    /// <summary>Opens the run on a simulation at the level start, before its first tick.</summary>
    public void Open(GameSimulation simulation)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        if (_expectedTick >= 0)
        {
            throw new InvalidOperationException("The watched run is already open.");
        }

        if (simulation.World.CurrentTick.Value != 0)
        {
            throw new InvalidOperationException(
                $"A watched run starts at the level start, not at tick {simulation.World.CurrentTick.Value}.");
        }

        _expectedTick = 0;
        _hashes?.Add(simulation.StateHash());
    }

    /// <summary>The whole input of the tick about to run: the commands decided after the last one, or none.</summary>
    public InputFrame TakeInput()
    {
        if (_expectedTick < 0)
        {
            throw new InvalidOperationException("Open the watched run first.");
        }

        _last = _next;
        _next = [];
        return _last.Count == 0 ? InputFrame.Empty : new InputFrame(_last);
    }

    /// <summary>After the tick <see cref="TakeInput"/> fed has run: records its hash and, while the controller plays, lets
    /// it decide the next tick's input. The last tick of the budget only records the result, as the harness's does.</summary>
    public void Completed(GameSimulation simulation)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        WorldState world = simulation.World;
        if (world.CurrentTick.Value != _expectedTick + 1)
        {
            throw new InvalidOperationException(
                $"The watched run expected tick {_expectedTick + 1} to complete, the world is at {world.CurrentTick.Value}.");
        }

        _expectedTick++;
        _hashes?.Add(simulation.StateHash());
        if (!Playing)
        {
            return;
        }

        var completed = new GameTick(_expectedTick - 1);
        bool last = _expectedTick >= _coordinator.Options.MaxTicks;
        IReadOnlyList<PlayerCommand> next = _coordinator.AfterTick(world, completed, anotherTick: !last);
        if (last)
        {
            Finish();
            return;
        }
        // A stopped run's last decision has no frame to ride in the harness either.
        _next = _coordinator.Stopped ? [] : next;
    }

    /// <summary>Ends the run (the tick budget, or the host leaving the level): anything queued is withdrawn.</summary>
    public void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        _next = [];
        _coordinator.Finish();
    }
}
