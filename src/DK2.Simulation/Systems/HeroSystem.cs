// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>A hero's turn outside a fight (hero-party-walk.md, ADR-0216): the hero branch of state 1,
/// state 90's standing job and the states its arms enter, one original turn at a time. Heroes are
/// not given jobs by <see cref="CreatureJobSystem"/>; DK2's state 1 never reaches the choosers for
/// them. A hero worker is a hero too: state 1 tests the hero owner before the worker flag
/// (<c>0x004773D0</c>). A walk's arrival hands over to the state it resumes, which runs from the
/// next turn, as DK2's dispatcher runs one handler a turn. State 1 first asks
/// <see cref="Combat.FightReturnRules"/> (ADR-0225). StealGold's states are <see cref="StealGoldRules"/>
/// (ADR-0219), tunnelling's <see cref="TunnelRules"/> (ADR-0222).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hero-party-walk.md")]
public sealed class HeroSystem : ICreatureUpdateStep
{
    private const string SystemName = "Hero";

    private bool _onOriginalTick;

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void BeginTurn(SimulationContext context)
    {
        _onOriginalTick = SimulationTiming.OnOriginalTick(context.Tick.Value);
    }

    /// <summary>The hero's state handler in its update. Newest first, so followers choose before an
    /// older leader reroutes.</summary>
    public void Update(SimulationContext context, CreatureState creature)
    {
        if (!_onOriginalTick)
        {
            return;
        }

        if (creature.Possessed)
        {
            return;
        }

        if (Combat.ThreatFleeRules.IsFleeing(creature))
        {
            return;   // the combat states' (ADR-0678)
        }

        if (context.TremorRecoveryCompletedThisTick.Contains(creature))
        {
            return;
        }

        if (!HeroJobRules.IsHero(creature))
        {
            return;
        }

        if (CreatureEligibility.IsExcluded(creature,
            CreatureGuards.Held | CreatureGuards.Imprisoned | CreatureGuards.Down | CreatureGuards.Preoccupied))
        {
            return;
        }

        Turn(context, creature);
    }

    private static void Turn(SimulationContext context, CreatureState creature)
    {
        // The creature update's room arm runs before any state handler, whatever the state.
        if (RoomAttackRules.TryBegin(context, SystemName, creature))
        {
            return;
        }

        if (creature.Dk2StateId == DropLandingRules.HeartDropState)
        {
            return;   // the stun recovery step's (Q759)
        }

        if (context.DispatchEndedThisTick.Contains(creature))
        {
            return;   // a Wait job's hold (0x0047700E)
        }

        if (StateShadow.IsTravelling(creature))
        {
            if (!IsHeroResume(creature.UtilityNewState))
            {
                return;
            }
            // State 6 resumes on whole progress (0x00470C80); a stop's own self-point has it at once.
            if (Steering.FollowPathRules.Progress(creature.Body) != Steering.Fixed16.One)
            {
                return;
            }

            creature.StopMoving();
            StateShadow.Arrive(context, SystemName, creature);
            return;
        }

        // A combat handler set 1 this turn: 1's handler is next turn's (0x00476FC0).
        if (context.IdleHandlerWaits(creature))
        {
            return;
        }

        if (creature.Dk2StateId == CreatureStateMachine.Idle)
        {
            creature.Fleeing = false;
        }

        bool stays = creature.Dk2StateId switch
        {
            CreatureStateMachine.Idle => Combat.FightReturnRules.TryReturn(context, creature)
                || StateShadow.TryMove(context, SystemName, creature, HeroJobRules.StandingJobState),
            // A worker with no task goes 10, 12, 87 and a walk back to 1 (imp-idle-and-wandering.md
            // §5), where a hero's goes to 90. Ours: the wander is not built, so 10 idles at once.
            ImpStates.TaskSelection => false,
            ImpStates.Wandering => ImpTaskSystem.Wander(context, creature, context.Database.CreatureById(creature.CreatureTypeId)),
            HeroJobRules.StandingJobState => StandingJob(context, creature),
            SulkRules.SulkingState => SulkRules.Turn(context, creature),
            HeroJobRules.WaitFailedState => WaitFailed(context, creature),
            HeroJobRules.WaitingState => HeroJobRules.Wait(context, creature),
            HeroJobRules.ToThePointState => HeroJobRules.ToThePoint(context, creature),
            HeroJobRules.AtThePointState => HeroJobRules.AtThePoint(context, SystemName, creature),
            HeroJobRules.RoamingState => HeroJobRules.Roam(context, SystemName, creature),
            HeroJobRules.HuntingState => HeroJobRules.Hunt(context, creature),
            HeroJobRules.AtTheHeartState => false,
            RoomAttackRules.SelectingRoomState => RoomAttackRules.SelectRoom(context, SystemName, creature),
            RoomAttackRules.ArrivingAtRoomState => RoomAttackRules.Arrive(context, SystemName, creature),
            RoomAttackRules.AttackingRoomState => RoomAttackRules.AttackRoom(context, SystemName, creature),
            WallAttackRules.SelectingWallState => WallAttackRules.SelectWall(context, SystemName, creature),
            WallAttackRules.RetargetingState => WallAttackRules.Retarget(context, SystemName, creature),
            WallAttackRules.ArrivingAtWallState => WallAttackRules.Arrive(context, SystemName, creature),
            WallAttackRules.AttackingWallState => WallAttackRules.AttackWall(context, SystemName, creature),
            HeroJobRules.FollowingState => HeroJobRules.Follow(context, creature),
            HeroJobRules.NoPointState => true,
            StealGoldRules.ToTheTreasuryState => StealGoldRules.ToTheTreasury(context, SystemName, creature),
            StealGoldRules.InTheTreasuryState => StealGoldRules.InTheTreasury(context, SystemName, creature),
            StealGoldRules.AtTheGoldState => StealGoldRules.AtTheGold(context, SystemName, creature),
            StealGoldRules.EscapingState => Escape(context, creature),
            StealGoldRules.RunTheJobState => HeroJobRules.Dispatch(context, SystemName, creature),
            TunnelRules.TunnellingState => TunnelRules.Tunnel(context, SystemName, creature),
            TunnelRules.WanderState => TunnelRules.Wander(context, creature),
            TunnelRules.AdvancingState => TunnelRules.Advance(context, creature),
            TunnelRules.HandBackState => TunnelRules.HandBack(context, SystemName, creature),
            RoomAttackRules.DestroyingRoomsState => RoomAttackRules.DestroyRoomTile(context, creature),
            RecuperateRules.RecuperatingState => RecuperateRules.Turn(context, creature),
            _ => true,
        };
        if (!stays)
        {
            StateShadow.ToIdle(context, SystemName, creature);
        }
    }

    /// <summary>State 90 (<c>0x00477850</c>): a follower goes to 222; anyone else runs its standing
    /// job, and on failure enters state 4 with a twelve-turn idle-action/wander deadline.</summary>
    private static bool StandingJob(SimulationContext context, CreatureState creature)
    {
        if (HeroJobRules.IsFollower(creature))
        {
            StateShadow.TryMove(context, SystemName, creature, HeroJobRules.FollowingState);
            return true;
        }
        if (HeroJobRules.Dispatch(context, SystemName, creature))
        {
            context.Emit(SystemName, "hero_job",
                $"creature={creature.Id} job={creature.GoodJob} player={creature.GoodJobPlayerId} " +
                $"value={creature.GoodJobActionPointId} state={creature.Dk2StateId}");
            return true;
        }
        creature.StateDeadlineTick = context.Tick.Value + HeroJobRules.RetryTurns;
        return CreatureStateMachine.TrySetState(context.Hooks, creature, HeroJobRules.WaitFailedState);
    }

    private static bool WaitFailed(SimulationContext context, CreatureState creature)
    {
        CreatureJobSystem.DoingNothing(context, creature);
        return true;
    }

    private static bool Escape(SimulationContext context, CreatureState creature)
    {
        StealGoldRules.Escaped(context, SystemName, creature);
        return true;
    }

    /// <summary>A walk this system started, and so one it finishes: the other systems' walks resume
    /// their own states.</summary>
    private static bool IsHeroResume(int state)
    {
        return state is SulkRules.SulkingState or CreatureStateMachine.Idle or HeroJobRules.WaitingState
        or HeroJobRules.AtThePointState or HeroJobRules.RoamingState or HeroJobRules.HuntingState
        or HeroJobRules.AtTheHeartState or HeroJobRules.FollowingState
        or StealGoldRules.InTheTreasuryState or StealGoldRules.AtTheGoldState or StealGoldRules.EscapingState
        or TunnelRules.TunnellingState or TunnelRules.AdvancingState or TunnelRules.HandBackState
        or RoomAttackRules.DestroyingRoomsState or RoomAttackRules.ArrivingAtRoomState or WallAttackRules.ArrivingAtWallState
        or RecuperateRules.RecuperatingState;
    }
}
