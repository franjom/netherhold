// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Runtime.CompilerServices;
using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>
/// Everything a system may touch during one tick.
///
/// Deliberately narrow: a system gets the static database, the mutable world,
/// the tick's input, the shared RNG and an event sink — and nothing else. No
/// clock, no file system, no ambient state. That is what makes the run
/// reproducible.
/// </summary>
public sealed class SimulationContext
{
    internal SimulationContext(GameDatabase database, WorldState world, SimRandom rng, ISimulationEventSink events)
    {
        Database = database;
        World = world;
        Rng = rng;
        Events = events;
        _requestEffect = RequestEffect;
        _requestSound = RequestSound;
        _emit = Emit;
        _breakJail = room => JailBreakRules.Release(this, "Prison", room, player: default, all: true, tellKeeper: true);
        Navigation = new Navigation.WorldSteering(database, world);
    }

    public GameDatabase Database { get; }
    public WorldState World { get; }
    public SimRandom Rng { get; }
    internal Combat.DropCombatRules DropCombat { get; } = new Combat.DropCombatRules();
    // Recomputed each recovery pass; never an input to the following turn.
    internal HashSet<CreatureState> TremorRecoveryCompletedThisTick { get; } = [];
    // State 257 has consumed this turn's handler call, including its room-drop tail.
    internal HashSet<CreatureState> DropRecoveryCompletedThisTick { get; } = [];
    // Cleared before every turn; neutrals that joined a keeper this turn took the neutral branch of the
    // dispatcher, so the keeper's needs routine and mood choosers wait for the next turn (0x00477125).
    internal HashSet<CreatureState> NeutralAdoptedThisTick { get; } = [];
    // Cleared before every turn; the creatures whose dispatch is over before the state handler: held by a Wait job,
    // idled by a category hook, taken by a mood chooser, or set out by a need whose walk ours starts itself.
    internal HashSet<CreatureState> DispatchEndedThisTick { get; } = [];
    // Cleared before every turn; the creatures a combat handler left in state 1, whose own handler
    // runs on the next turn (0x00476FC0 runs one handler a turn).
    internal HashSet<CreatureState> IdledByCombatHandlerThisTick { get; } = [];
    internal HashSet<CreatureState> IdledByLairHandlerThisTick { get; } = [];
    internal HashSet<CreatureState> IdledByEatHandlerThisTick { get; } = [];
    // Cleared before every turn; last turn's drops the creature sweep lands in their own slots.
    internal HashSet<CreatureState> LandingDueThisTick { get; } = [];

    /// <summary>The creatures a hand drop landed this tick: <see cref="Systems.PreviousPositionStep"/> keeps the
    /// previous height the landing wrote. Cleared each tick; not saved or hashed.</summary>
    internal HashSet<CreatureState> LandedThisTick { get; } = [];
    /// <summary>The creatures a developer cheat's slot <c>+0x20</c> zeroed this turn (<see cref="DeveloperCheatRules"/>).</summary>
    internal HashSet<CreatureState> HealthZeroedThisTick { get; } = [];
    internal HashSet<CreatureState> ReinforcementActionsPolledThisTick { get; } = [];
    internal HashSet<CreatureState> ClaimActionsPolledThisTick { get; } = [];
    internal HashSet<CreatureState> ClaimActionsAdvancedThisTick { get; } = [];
    internal HashSet<CreatureState> IdleActionsPolledThisTick { get; } = [];
    internal HashSet<CreatureState> IdleActionsAdvancedThisTick { get; } = [];
    internal HashSet<CreatureState> TortureCategoryUpdatedThisTick { get; } = [];
    // Cleared before every turn; the creatures whose dispatch has begun: the hold counted, the lair hooks run.
    internal HashSet<CreatureState> DispatchBegunThisTick { get; } = [];
    internal HashSet<CreatureState> CombatPitActionsPolledThisTick { get; } = [];
    internal HashSet<CreatureState> CombatPitActionsAdvancedThisTick { get; } = [];
    internal HashSet<CreatureState> PossessedMeleePolledThisTick { get; } = [];
    internal HashSet<CreatureState> PossessedMeleeAdvancedThisTick { get; } = [];
    internal HashSet<CreatureState> PossessedExcavationsPolledThisTick { get; } = [];
    internal HashSet<CreatureState> PossessedExcavationsAdvancedThisTick { get; } = [];
    internal HashSet<CreatureState> WorkerPreludeClaimedThisTick { get; } = [];

    /// <summary>The creature is in state 1 because a combat, home or eating handler set it this turn, so 1's own
    /// handler waits for the next turn. A host sweeping steps alone on a context of its own
    /// (<see cref="Systems.CreatureUpdateSystem.RunAlone"/>) never clears the set.</summary>
    internal bool IdleHandlerWaits(CreatureState creature)
    {
        return creature.Dk2StateId == CreatureStateMachine.Idle
            && (IdledByCombatHandlerThisTick.Contains(creature) || IdledByLairHandlerThisTick.Contains(creature)
                || IdledByEatHandlerThisTick.Contains(creature));
    }

    /// <summary>The state the creature being updated held when its update began
    /// (<see cref="Systems.CreatureUpdateSystem"/>), before any step of that update moved it.
    /// Never an input to the following turn.</summary>
    internal int UpdateStartStateId { get; set; } = CreatureStateMachine.NoState;

    /// <summary>The tile the creature being updated stood on when its update began: DK2 looks its tile and
    /// terrain up once (<c>0x00488965</c>, <c>0x00488989</c>) and the terrain block reads them after the move
    /// (<see cref="Systems.TerrainHealthStep"/>). Never an input to the following turn.</summary>
    internal TilePos UpdateStartTile { get; set; }

    /// <summary>The terrain of <see cref="UpdateStartTile"/> at that moment; 0 off the map.</summary>
    internal byte UpdateStartTerrainId { get; set; }

    /// <summary>The creature whose tunnel swing ended at this update's poll (<see cref="TunnelRules.PollAction"/>),
    /// so its next swing keeps the clip.</summary>
    internal CreatureState? TunnelSwingEnded;

    /// <summary>The creatures whose update has begun this tick (<see cref="Systems.CreatureUpdateSystem"/>),
    /// so a state set on one not in it is set before its own dispatch counts the Age up. Cleared
    /// before every turn; never an input to the following one.</summary>
    internal HashSet<CreatureState> CreaturesUpdatedThisTick { get; } = [];
    internal HashSet<CreatureState> DyingStatesUpdatedThisTick { get; } = [];

    /// <summary>The bodies made this tick. DK2 makes one in the creature's removal (<c>0x00487C70</c>), after the body list's
    /// updates, so its first update is the next turn's.</summary>
    internal HashSet<CreatureState> BodiesMadeThisTick { get; } = [];

    /// <summary>Bodies whose update this tick was a sink arm, which returns before the flies (<see cref="CorpseSinkRules"/>).</summary>
    internal HashSet<CreatureState> CorpseSinkTurnThisTick { get; } = [];

    /// <summary>The mesh, the router and the steering probes over <see cref="World"/>. Systems
    /// request routes through it; the movement system steps bodies against it.</summary>
    public Navigation.WorldSteering Navigation { get; }
    public ISimulationEventSink Events { get; internal set; }

    /// <summary>Where to time spans of work; see <see cref="ISimulationProfiler"/>. Behaviour-neutral.</summary>
    public ISimulationProfiler Profiler
    {
        get
        {
            return _profiler;
        }

        internal set
        {
            _profiler = value;
            Navigation.Profiler = value;
        }
    }

    private ISimulationProfiler _profiler = NullSimulationProfiler.Instance;

    /// <summary>The tick currently being executed.</summary>
    public GameTick Tick { get; internal set; }

    /// <summary>Commands issued for the tick currently being executed.</summary>
    public InputFrame Input
    {
        get
        {
            return _input;
        }

        internal set
        {
            _input = value;
            _commands.Reset(value.All);
        }
    }

    private InputFrame _input;
    private readonly CommandIndex _commands = new CommandIndex();

    /// <summary>The tick's commands of type <typeparamref name="T"/>, in input order. A system that
    /// handles one command type reads this; one whose types must keep their order among each other
    /// (the hand, keeper spells, blueprints, possession) reads <see cref="Input"/>.</summary>
    public IReadOnlyList<T> Commands<T>() where T : PlayerCommand
    {
        return _commands.Of<T>();
    }

    public void Emit(string system, string kind, string detail)
    {
        Events.Emit(new SimEvent(Tick, system, kind, detail));
    }

    /// <summary>The overload an interpolated string binds to: its text is built only for a sink that reads it.</summary>
    public void Emit(string system, string kind, [InterpolatedStringHandlerArgument("")] ref EventDetailHandler detail)
    {
        Events.Emit(new SimEvent(Tick, system, kind, detail.ToStringAndClear()));
    }

    private string Detail([InterpolatedStringHandlerArgument("")] ref EventDetailHandler detail)
    {
        return detail.ToStringAndClear();
    }

    public void RequestEffect(string system, ViewEffectRequest request)
    {
        // Nobody listening: skip the detail string and the event, as RequestSound does.
        if (request.EffectId == EffectId.None || ReferenceEquals(Events, NullEventSink.Instance))
        {
            return;
        }

        Events.Emit(new SimEvent(Tick, system, "effect_requested",
            Detail($"player={request.Owner} effect={request.EffectId} tile=({request.Tile.X},{request.Tile.Y}) height={request.Height.Raw}{(request.Amount is int amount ? $" amount={amount}" : "")}"))
        {
            EffectRequest = request,
        });
    }

    /// <summary>A world sound (<see cref="ThingSoundRules"/>): one event for a listener to play, none without one.
    /// Observation only, like an effect request.</summary>
    public void RequestSound(string system, ThingSoundRequest request)
    {
        // Nobody listening: skip the detail string and the event (the null sink is the one cheap test there is).
        if (ReferenceEquals(Events, NullEventSink.Instance))
        {
            return;
        }

        Events.Emit(new SimEvent(Tick, system, "thing_sound",
            Detail($"{request.Source.Kind.ToString().ToLowerInvariant()}={request.Source.Value} event={(ushort)request.Event}"))
        {
            ThingSound = request,
        });
    }

    /// <summary>Asks the player's view to do something (<see cref="ScriptedViewRequest"/>); observation only.</summary>
    public void RequestView(string system, ScriptedViewRequest request)
    {
        Events.Emit(new SimEvent(Tick, system, "scripted_view",
            Detail($"player={request.Player} kind={request.Kind} value={request.Value} tile=({request.Tile.X},{request.Tile.Y}) flag={request.Flag}"))
        {
            ScriptedView = request,
        });
    }

    /// <summary>The level's trigger executor, when the simulation has one: the systems fire DK2's
    /// creature and player trigger events through it at the moment they happen, as the binary
    /// does. Null in a world without triggers, and the firings are no-ops.</summary>
    internal TriggerExecutor? Triggers { get; set; }

    /// <summary>DK2's turn number for a trigger walk fired now: the executor's own
    /// <c>Run</c> takes <c>CurrentTick + 1</c>, and an event during this tick belongs to that turn.</summary>
    private int TriggerTurn
    {
        get
        {
            return unchecked((int)(Tick.Value + 1));
        }
    }

    private readonly Action<string, ViewEffectRequest> _requestEffect;
    private readonly Action<string, ThingSoundRequest> _requestSound;
    private readonly Action<string, string, string> _emit;
    private readonly Action<RoomInstance> _breakJail;

    /// <summary>The world, database, triggers and presentation requests available to a state hook.</summary>
    public StateHookContext Hooks
    {
        get
        {
            return new StateHookContext(World, Database, Triggers, _requestEffect, _requestSound)
            {
                Rng = Rng,
                EmitEvent = _emit,
                BreakJail = _breakJail,
                IdleActionsPolledThisTick = IdleActionsPolledThisTick,
            };
        }
    }

    public void FireCreatureEvent(CreatureState creature, CreatureTriggerEvent type)
    {
        Triggers?.FireCreatureEvent(creature, type, TriggerTurn);
    }

    public void FirePlayerEvent(PlayerId playerId, PlayerTriggerEvent type, byte targetType = 0, byte targetId = 0)
    {
        Triggers?.FirePlayerEvent(playerId, type, TriggerTurn, targetType, targetId);
    }
}

/// <summary>One unit of per-tick simulation work.</summary>
/// <remarks>
/// <para>Systems run in a fixed registration order, once per tick, single-threaded. Order is
/// part of the simulation's definition — two systems that touch the same state in a different
/// order produce a different game — so whoever builds the <see cref="GameSimulation"/> declares
/// it explicitly; it is never inferred, sorted or parallelised.</para>
/// <para>UNKNOWN: the order in which the original updates its own subsystems.</para>
/// </remarks>
public interface ISimulationSystem
{
    /// <summary>Stable name, used in event logs and divergence reports.</summary>
    string Name { get; }

    void Execute(SimulationContext context);
}
