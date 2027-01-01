// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;

namespace DK2.Simulation.Systems;

/// <summary>The timed-effects update (docs/research/creature-status-effects.md §1, <c>0x0048E160</c>),
/// once a tick for every creature and skipped whole for an <c>IsHorny</c> definition: each status
/// word steps down while nonzero; the speed
/// effect puts the walk back, poison bleeds its amount a tick while the creature is not frozen, and a
/// spent chicken timer sends the creature to idle whatever it is doing. The
/// stun is a state with its own clock (§2, state 255) and counts here too.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-status-effects.md")]
public sealed class CreatureStatusSystem : ICreatureUpdateStep
{
    private const string SystemName = "status";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    /// <summary>The handlers of 218, 250, 255, 256 and 257. They are state handlers, so in the creature's update
    /// they follow its fight scan (<c>0x00488930</c>): the turn 255 ends has no scan, and a scan that
    /// engages a creature in 257 comes before its get-up step.</summary>
    public ICreatureUpdateStep Recovery { get; } = new RecoveryStep();

    /// <summary>Alone, the timed effects and then the stun's handlers for each creature.</summary>
    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this, Recovery);
    }

    private sealed class RecoveryStep : ICreatureUpdateStep
    {
        public string Name
        {
            get
            {
                return "stun states";
            }
        }

        public void Execute(SimulationContext context)
        {
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            if (CreatureDeathRules.IsCorpse(creature))
            {
                return;
            }

            WorldState world = context.World;
            GameDatabase database = context.Database;
            CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
            if (creature.Dk2StateId is CreatureDeathRules.FallingState or CreatureDeathRules.DyingState)
            {
                DyingStateRules.Update(context, creature);
                return;
            }
            // 218 (0x00481950): state 1 once the count is spent, and returns 0, so idle's own handler is the next turn's.
            if (creature.Activity == CreatureActivity.Frozen)
            {
                if (creature.FrozenTicks == 0)
                {
                    Combat.CombatStates.Idle(context.Hooks, creature);
                    context.DispatchEndedThisTick.Add(creature);
                    context.Emit(SystemName, "thawed", $"creature={creature.Id}");
                }

                return;
            }
            // 71, which 257's tail sets: its handler is a later turn's (0x00459180).
            if (creature.Dk2StateId == DropLandingRules.HeartDropState)
            {
                if (context.Tick.Value > creature.StateEnteredTick)
                {
                    DropLandingRules.RunHeartDrop(context, SystemName, creature, definition);
                }

                return;
            }
            // 250, for an Imp as for any other (0x00481CF0 has no worker test).
            if (creature.Dk2StateId == DropLandingRules.StandingState)
            {
                if (context.Tick.Value > creature.StateEnteredTick && !DropLandingRules.Stands(context, creature))
                {
                    StateShadow.ToIdle(context, SystemName, creature);
                }

                context.DispatchEndedThisTick.Add(creature);
                return;
            }
            // 209 has its own turn (StunStarterStep); no stun is counting yet.
            if (creature.Dk2StateId == Combat.StatusEffectRules.StunStarterState)
            {
                return;
            }
            if (creature.Activity == CreatureActivity.Stunned && !TremorRules.IsRecovering(creature))
            {
                if (creature.Dk2StateId == Combat.CombatStates.GettingUp)
                {
                    // 257 holds any running action, then tries combat before the room-drop fallback.
                    if (!CreatureCurrentAction.IsRunning(creature, context.Tick))
                    {
                        context.DropRecoveryCompletedThisTick.Add(creature);
                        context.Emit(SystemName, "recovered", $"creature={creature.Id}");
                        DropLandingRules.StepAfterGettingUp(context, creature, definition);
                        if (!context.DropCombat.TryAcquire(context, creature, definition))
                        {
                            // 257's room-drop tail has no worker exclusion (0x00481351): a stunned keeper's
                            // Imp off any room stands guard in 250 like any creature (Q759, the owner's capture).
                            DropLandingRules.AfterGettingUp(context, SystemName, creature, definition);
                        }
                        if (world.CreatureById(creature.Id) is null)
                        {
                            return;
                        }
                    }
                }
                else if (creature.Dk2StateId is Combat.CombatStates.Stunned or 256
                         && context.Tick.Value == creature.StateEnteredTick)
                {
                    // 255's handler (0x004810E0; 256 jumps to it) first runs the turn after SetState,
                    // with Age 1; the stun set this turn has not started counting.
                }
                else
                {
                    if (creature.StunTicks > 0)
                    {
                        creature.StunTicks--;
                    }

                    if (creature.StunTicks == 0)
                    {
                        // The stun's end: action 53 (getting up) and SetState(257). 255's end arm then clears
                        // PrisonOwner (+0x3CB := 0 at 0x004811E5): a freed prisoner was its jailer's to lift
                        // while it lay stunned, and is no longer once up (owner, 2026-11-01).
                        bool from255 = creature.Dk2StateId is Combat.CombatStates.Stunned or 256;
                        GetUpActionRules.Begin(context, creature);
                        bool entered = CreatureStateMachine.TrySetState(context.Hooks, creature,
                            Combat.CombatStates.GettingUp, context.Tick.Value);
                        if (entered)
                        {
                            if (from255)
                            {
                                creature.PrisonOwnerPlayerId = PrisonRules.NoPrison;
                            }

                            context.Emit(SystemName, "getting_up", $"creature={creature.Id}");
                        }
                    }
                    else if (creature.Dk2StateId is Combat.CombatStates.Stunned or 256
                        && context.Tick.Value - creature.StateEnteredTick == 1)
                    {
                        Combat.StatusEffectRules.RequestDazedEffect(context, creature);
                    }
                }
            }
        }
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        // Native corpses are class6, outside Creature_Update and its timed effects.
        if (CreatureDeathRules.IsCorpse(creature))
        {
            return;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;

        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        ReaperRules.AdvanceTimer(context, creature, definition);
        // 0x00488A73: after the Reaper's timer, before the hypnosis quota and the Horny ambience (0x00488EB5).
        CreatureHealthSystem.RegenerateOnOwnLand(context, definition, creature);
        LairRules.CheckBed(context, definition, creature); // 0x00488E51
        FinaleRules.HornyAmbience(context, SystemName, creature, definition);

        // 67, 77 and 120, the slap's reaction (0x0046F1F0, ADR-0401), for every creature.
        if (creature.Activity == CreatureActivity.Slapped)
        {
            SlapRules.React(context, SystemName, creature, definition);
        }

        PossessionAbilityRules.BeginPrayer(context, creature);
        if (((definition.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny))
        {
            return;
        }

        // A slap's bonus counts here (0x0048E236), before anything reads it this turn: 100 set, 99 turns worked (Q1809).
        if (creature.WorkFasterTicks > 0)
        {
            creature.WorkFasterTicks--;
        }

        if (creature.ArmourTicks > 0)
        {
            creature.ArmourTicks--;
        }

        if (creature.InvulnerableTicks > 0)
        {
            creature.InvulnerableTicks--;
        }

        if (creature.InvisibleTicks > 0)
        {
            creature.InvisibleTicks--;
        }

        if (creature.TurncoatTicks > 0)
        {
            creature.TurncoatTicks--;
        }

        // The arm is picked on the freeze count before it steps down, so the thaw's turn has no poison
        // (0x0048E296, 0x0048E332). State 218's own handler thaws it, later in this update.
        bool frozen = StatusEffectRules.IsFrozen(creature);
        if (frozen && --creature.FrozenTicks == 0)
        {
            creature.NotifyPossessionColour(PossessionColourEvent.Thawed);
        }

        if (creature.SpeedEffectTicks > 0 && --creature.SpeedEffectTicks == 0)
        {
            creature.SpeedPercent = 100;
            context.Emit(SystemName, "speed_restored", $"creature={creature.Id}");
        }

        if (creature.PoisonTicks > 0 && !frozen)
        {
            creature.PoisonTicks--;
            if (!CreatureDeathRules.IsDown(creature))
            {
                int landed = StatusEffectRules.Hurt(world, database, definition, creature, creature.PoisonAmount, creature.PoisonOwner); // 0x0048E35F: +0x461
                context.Emit(SystemName, "poison_tick", $"creature={creature.Id} landed={landed} health={creature.Health} left={creature.PoisonTicks}");
            }
        }

        PossessionAbilityRules.UpdateFear(context, creature);   // 0x0048E364

        // After the poison's damage and the fear (0x0048E35F, 0x0048E38C, 0x0048E43F).
        if (creature.ChickenTicks > 0 && --creature.ChickenTicks == 0)
        {
            ChickenRules.TimerEnded(context, creature);
        }

        StatusEffectRules.UpdateBurning(context, creature, definition);
        // The low-health branch's stamp half, before the handler reads the recharges (0x004896C8).
        LowHealthSpeedRules.DelayRecharge(database, definition, creature, context.Tick.Value);
    }
}
