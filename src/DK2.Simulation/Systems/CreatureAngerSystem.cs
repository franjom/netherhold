// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;

namespace DK2.Simulation.Systems;

/// <summary>The anger ladder's charge each turn, the leaver's states and a rebel's defection.</summary>
/// <remarks>CONFIRMED: three owner answers give the shape from three separate causes
/// (Q9 pay, Q105 lairs, the bed-loss answer), and Q106 gave the unit by stopwatch,
/// 32767; the arithmetic is <see cref="CreatureAngerRules"/>'s. What an angry
/// creature does comes from its own record, not from a rule here (ADR-0061, Q122): the
/// chooser is <see cref="CreatureJobSystem.TryChooseByMood"/>.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-anger.md")]
public sealed class CreatureAngerSystem : ICreatureUpdateStep
{
    private const string SystemName = "CreatureAnger";

    private readonly IPathfinder _pathfinder;
    private readonly CreatureNeedsSystem _charge;
    private readonly List<TilePos> _route = [];

    public CreatureAngerSystem() : this(new GridPathfinder()) { }

    public CreatureAngerSystem(IPathfinder pathfinder)
    {
        _pathfinder = pathfinder ?? throw new ArgumentNullException(nameof(pathfinder));
        _charge = new CreatureNeedsSystem(anger: this);
    }

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, _charge, this);
    }

    /// <summary>The leaver's states 194 to 196, and a rebel's 271.</summary>
    public void Update(SimulationContext context, CreatureState state)
    {
        if (state.Dk2StateId == RebellionRules.WaitingState)
        {
            WaitToDefect(context, state);
            context.DispatchEndedThisTick.Add(state);
            return;
        }

        LeavingRules.Turn(context, state, SystemName);
    }

    /// <summary>The need anger <c>0x00478D00</c>, ahead of the needs routine (<c>0x0047713A</c>).</summary>
    internal void ChargeNeeds(SimulationContext context, CreatureState state, CreatureDef creature)
    {
        if (!CreatureAngerRules.CanBeAngered(creature))
        {
            return;
        }

        CreatureMood before = state.Mood;
        CreatureAngerRules.ApplyNeeds(context.World, creature, state,
            CreatureAngerRules.PerTurn(context.World, context.Database, creature, state));
        CreatureAngerRules.ReportMood(context, SystemName, creature, state, before);
    }

    /// <summary>Angry job 16. The Portal first, and turning Good only when there is no
    /// way out: <c>0x00475170</c> (rebellion.md §2).</summary>
    /// <remarks>Its three guards refuse silently, and the original returns success either
    /// way it goes — so the chooser never falls through past a rebellion, and a creature
    /// that gets as far as state 271 has spent its selection. What it does <i>not</i>
    /// reproduce: <c>RebelLeader</c>, which nothing reads.
    /// <c>RebelActive</c> is set past the guards, as DK2 marks the creature before it looks
    /// for the exit; the door contact reads it.</remarks>
    private bool Rebel(
        SimulationContext context, CreatureDef creature, CreatureState state)
    {
        if (!RebellionRules.CanRebel(state))
        {
            return false;
        }

        // Ours, not DK2's: a creature already on the side it would defect to has
        // nowhere to go, and running the countdown again would overwrite the keeper it
        // rebelled against with itself. DK2 has no such guard - it also has no angry
        // hero creatures to need one.
        if (state.OwnerPlayerId == RebellionRules.DefectsTo)
        {
            return false;
        }

        state.RebelActive = true;

        // The same walk job 10 takes, into the same state: DK2 routes a rebel to the
        // Portal with state 194 "leaving Dungeon", which is what Leave sets. The probe
        // comes first and matters: job 10 sets that state blind, where job 16 only goes
        // if it can get there, so a rebel with no way out is never marked as leaving.
        if (CanReachAnExit(context, creature, state))
        {
            LeavingRules.Start(context, state, SystemName);
            return true;
        }

        // Refused, it starts neither the action nor the deadline, and the job is still taken (0x00475260).
        if (!CreatureStateMachine.TrySetState(context.Hooks, state, RebellionRules.WaitingState, context.Tick.Value))
        {
            return true;
        }

        IdleActionRules.TryBegin(context, state, IdleActionId.First);   // action 43, one play (0x0047526E)
        state.RebelDeadlineTick = context.Tick.Value + RebellionRules.DefectDelayTicks;

        context.Emit(SystemName, "creature_rebelling",
            $"creature={state.Id} type={creature.Name} " +
            $"player={state.OwnerPlayerId} at=({state.Tile.X},{state.Tile.Y}) " +
            $"anger={state.Anger.Max} defects_in={RebellionRules.DefectDelayTicks}");
        return true;
    }

    internal bool TryStartMoodJob(
        SimulationContext context, CreatureDef definition, CreatureState creature, JobType job)
    {
        if (job == JobType.Sulk)
        {
            return SulkRules.Arm(context, SystemName, creature);
        }
        if (job == JobType.Rebel)
        {
            return Rebel(context, definition, creature);
        }
        if (job != JobType.Leave)
        {
            return false;
        }
        // Job 10 accepts before states 194–196 try to find an exit; the dispatcher
        // stamps the accepted job on that success, whatever the later walk refuses
        // (0x00478871, 0x0047899D).
        creature.CurrentJob = JobType.Leave;
        LeavingRules.Start(context, creature, SystemName);
        return true;
    }

    /// <summary>Is there a Portal of this creature's own keeper it can walk to?
    /// <c>0x004C61C0(3, position, ...)</c> searches the creature's own player's rooms, so
    /// an enemy portal is never a candidate.</summary>
    private bool CanReachAnExit(
        SimulationContext context, CreatureDef creature, CreatureState state)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;

        if (PortalRules.IsExitTile(world, database, state.Tile, state.OwnerPlayerId))
        {
            return true;
        }

        var grid = new WorldPathGrid(database, world, creature);
        return _pathfinder.TryFindNearest(
            grid,
            state.Tile,
            at => PortalRules.IsExitTile(world, database, at, state.OwnerPlayerId),
            _route)
            && _route.Count > 0;
    }

    /// <summary>State 271's handler <c>0x004750B0</c>: it waits while its action runs or the turn is not past the
    /// deadline. Then the creature changes owner to the hero side, is given <see cref="JobType.KillPlayer"/> naming
    /// the keeper it left, and stops leaving (rebellion.md §3).</summary>
    /// <remarks>The job is remembered and not performed: job 19 has no handler here (Q1772), so the defector
    /// then fights as any hero creature does.</remarks>
    private static void WaitToDefect(SimulationContext context, CreatureState state)
    {
        if (CreatureCurrentAction.IsRunning(state, context.Tick) || context.Tick.Value <= state.RebelDeadlineTick)
        {
            return;
        }

        // DK2 reads the hero id from a global that always names a player. A world
        // built without the hero side has nobody to defect to, so the creature
        // stays where it is - angry, and free to roll again.
        if (!context.World.HasPlayer(RebellionRules.DefectsTo))
        {
            context.Emit(SystemName, "creature_defect_blocked",
                $"creature={state.Id} player={state.OwnerPlayerId} " +
                $"reason=no_player_{RebellionRules.DefectsTo}");
            CreatureStateMachine.TrySetState(context.Hooks, state, CreatureStateMachine.Idle, context.Tick.Value);
            return;
        }

        byte was = state.OwnerPlayerId;
        context.World.ChangeCreatureOwner(context.Database, state, RebellionRules.DefectsTo);
        state.RebelAgainstPlayerId = was;
        CreatureStateMachine.TrySetState(context.Hooks, state, CreatureStateMachine.Idle, context.Tick.Value);
        state.CurrentJob = JobType.KillPlayer;
        state.RebelActive = true;   // written again; 271's category 7 has no hook that clears it (0x0047510F)
        Combat.CombatRules.RefreshAttackable(state);   // 0x0047511B
        state.LeavingDungeon = false;   // 0x0047513A

        CreatureDef creature = context.Database.CreatureById(state.CreatureTypeId);
        context.Emit(SystemName, "creature_defected",
            $"creature={state.Id} type={creature.Name} " +
            $"player={was}->{state.OwnerPlayerId} " +
            $"at=({state.Tile.X},{state.Tile.Y}) job=KillPlayer target={was}");
        context.World.Messages.Post(context.World, was, PlayerMessageKind.CreatureRebelled, state.Id, 0);   // 0x00475156
    }
}
