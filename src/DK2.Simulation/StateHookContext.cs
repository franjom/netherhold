// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>What a category hook may touch when <see cref="CreatureStateMachine"/> runs it:
/// the world (rooms, the map cell under the creature, the players' gold), the database, and
/// the level's trigger executor, shared RNG and presentation requests. Passed by <c>in</c>, so a state
/// change allocates nothing (ADR-0308).</summary>
/// <remarks>A system has one in <see cref="SimulationContext.Hooks"/>. Code that holds only a
/// world and a database builds one from them, with no trigger executor or RNG. Detached hooks
/// check shelves without drawing; execution uses the simulation context (ADR-0704).</remarks>
public readonly struct StateHookContext
{
    public StateHookContext(WorldState world, GameDatabase database)
        : this(world, database, null)
    {
    }

    internal StateHookContext(WorldState world, GameDatabase database, TriggerExecutor? triggers,
        Action<string, ViewEffectRequest>? requestEffect = null, Action<string, ThingSoundRequest>? requestSound = null)
    {
        World = world ?? throw new ArgumentNullException(nameof(world));
        Database = database ?? throw new ArgumentNullException(nameof(database));
        Triggers = triggers;
        _requestEffect = requestEffect;
        _requestSound = requestSound;
    }

    public WorldState World { get; }
    public GameDatabase Database { get; }

    // Execution hooks share the simulation stream; detached setup hooks have none.
    internal SimRandom? Rng { get; init; }
    /// <summary>Execution hooks mark actions begun during a compressed state entry as already polled this turn.</summary>
    internal HashSet<CreatureState>? IdleActionsPolledThisTick { get; init; }

    /// <summary>Null in a world without triggers, as <see cref="SimulationContext"/>'s is.</summary>
    internal TriggerExecutor? Triggers { get; }
    private readonly Action<string, ViewEffectRequest>? _requestEffect;

    public void RequestEffect(string system, ViewEffectRequest request)
    {
        _requestEffect?.Invoke(system, request);
    }

    private readonly Action<string, ThingSoundRequest>? _requestSound;

    /// <summary>The simulation's event sink (system, kind, detail); null for detached hooks, which emit nothing.</summary>
    internal Action<string, string, string>? EmitEvent { get; init; }

    /// <summary>Lets everyone out of an overfull Prison, from inside its claim (<c>0x004E5CBB</c>).</summary>
    internal Action<RoomInstance>? BreakJail { get; init; }

    internal void Emit(string system, string kind, string detail)
    {
        EmitEvent?.Invoke(system, kind, detail);
    }

    /// <summary>A world sound a hook asks for; nothing without a simulation context behind it, as with effects.</summary>
    public void RequestSound(string system, ThingSoundRequest request)
    {
        _requestSound?.Invoke(system, request);
    }

    /// <summary>A creature trigger event, on the turn <see cref="SimulationContext.FireCreatureEvent"/>
    /// would give it: the world's tick is the context's while a tick runs.</summary>
    public void FireCreatureEvent(CreatureState creature, CreatureTriggerEvent type)
    {
        Triggers?.FireCreatureEvent(creature, type, unchecked((int)(World.CurrentTick.Value + 1)));
    }
}
