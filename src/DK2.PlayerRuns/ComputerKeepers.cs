// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.PlayerRuns;

/// <summary>
/// The computer keepers of a running game, shared by the harness and the played game so that both give the same commands.
/// DK2 runs each one inside its player's turn, on every turn and in every mode, while the player's computer flag is
/// set and its own status is neither conquered nor lost (<c>0x004B9FA9</c>-<c>0x004B9FCF</c>). A campaign level's flag comes
/// from its PLAYERS record (<c>0x0051F110</c>). The game's result does not stop them. Ours decide after a turn, and their commands ride the
/// next one's input. Not thread-safe: the host's tick loop calls it serially.
/// </summary>
public sealed class ComputerKeepers
{
    private readonly KeeperAI[] _keepers;
    private List<PlayerCommand> _next = [];

    public ComputerKeepers(IEnumerable<KeeperAI> keepers)
    {
        _keepers = [.. keepers ?? throw new ArgumentNullException(nameof(keepers))];
    }

    /// <summary>The players the computer plays, in the order they decide.</summary>
    public IEnumerable<PlayerId> Players
    {
        get
        {
            return _keepers.Select(k => k.PlayerId);
        }
    }

    /// <summary>The views' shared staging; a host's other controllers may use it too.</summary>
    internal KeeperStaging Staging { get; } = new KeeperStaging();

    /// <summary>The keepers a level's PLAYERS records give to the computer, on the records' own tuning, but for
    /// <paramref name="viewer"/>, whom the person plays. They start with no memory: a loaded game does not know what they
    /// were doing (Q1913).</summary>
    public static ComputerKeepers ForLevel(IReadOnlyList<PlayerDef> players, WorldState world, PlayerId viewer, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(world);
        return new ComputerKeepers(players
            .Where(p => p.IsComputerKeeper && p.PlayerId != viewer.Value && world.HasPlayer(p.PlayerId))
            .Select(p => Create(p.PlayerId, p.Ai, players, seed)));
    }

    /// <summary>One keeper on its own random stream, taken from the game's seed and its id.</summary>
    public static KeeperAI Create(byte player, KeeperAIParameters parameters, IEnumerable<PlayerDef> players, ulong seed)
    {
        return new KeeperAI(player, parameters, new SimRandom(seed ^ player),
            playerActivationOrder: players.Select(p => new PlayerId(p.PlayerId)));
    }

    /// <summary>What every keeper asks for after a turn, for the next one's input.</summary>
    public List<PlayerCommand> Think(GameDatabase database, WorldState world)
    {
        var commands = new List<PlayerCommand>();
        Staging.BeginTurn();
        try
        {
            foreach (KeeperAI keeper in _keepers)
            {
                commands.AddRange(keeper.Think(database, world, Staging));
            }
        }
        finally { Staging.EndTurn(); }

        return commands;
    }

    /// <summary>After a turn has run: the keepers decide what goes in with the next.</summary>
    public void Completed(GameSimulation simulation)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        if (_next.Count > 0)
        {
            throw new InvalidOperationException("a turn ran without the computer keepers' commands");
        }

        _next = Think(simulation.Database, simulation.World);
    }

    /// <summary>The next turn's input with what the keepers decided: after the person's commands, or before
    /// <paramref name="controlled"/> ones, as the harness orders them.</summary>
    public InputFrame TakeInput(InputFrame input, bool controlled = false)
    {
        if (_next.Count == 0)
        {
            return input;
        }

        List<PlayerCommand> keepers = _next;
        _next = [];
        return controlled ? new InputFrame([.. keepers, .. input.All]) : new InputFrame([.. input.All, .. keepers]);
    }
}
