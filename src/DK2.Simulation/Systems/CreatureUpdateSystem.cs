// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>A system whose work is one creature at a time: its part of DK2's creature update
/// (<c>0x00488930</c>). Inside a <see cref="CreatureUpdateSystem"/> it runs for each creature
/// between the steps declared before and after it; run alone, it sweeps the creature list itself
/// in the same order (<see cref="CreatureUpdateSystem.RunAlone"/>).</summary>
public interface ICreatureUpdateStep : ISimulationSystem
{
    /// <summary>Once a tick, before the first creature's update.</summary>
    void BeginTurn(SimulationContext context) { }

    /// <summary>This step's part of one creature's update.</summary>
    void Update(SimulationContext context, CreatureState creature);

    /// <summary>Once a tick, after the last creature's update.</summary>
    void EndTurn(SimulationContext context) { }
}

/// <summary>DK2's creature list in the thing sweep (<c>0x004B7830</c>): newest first, and one
/// creature's whole update before the next one's begins (functions/004B7830.md). Inside that
/// update the fight scan precedes the state dispatcher, whose needs routine precedes the
/// choosers and the state handler, and the steering step comes last (<c>0x00488930</c>,
/// <c>0x00476FC0</c>); the steps run in the order they are declared, which is that order.</summary>
/// <remarks>The list is in id order and ids only climb, so the walk goes by id: a creature
/// removed during it shifts nothing onto a second update, and one added during it waits for the
/// next tick, as a thing linked at the head of DK2's list does. A creature removed by one of its
/// own steps takes none of the rest.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004B7830.md")]
public sealed class CreatureUpdateSystem : ISimulationSystem
{
    private readonly ICreatureUpdateStep[] _steps;

    /// <summary>The steps as given. Without a <see cref="CreatureNeedsSystem"/> among them, one that serves the needs,
    /// anger and jobs of those given goes before the first of them.</summary>
    public CreatureUpdateSystem(params ICreatureUpdateStep[] steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        int first = Array.FindIndex(steps, step => step is CreatureEatSystem or CreatureSleepSystem or PaydaySystem
            or CreatureAngerSystem or CreatureJobSystem);
        if (first < 0 || steps.Any(step => step is CreatureNeedsSystem))
        {
            _steps = steps;
            return;
        }

        var needs = new CreatureNeedsSystem(
            steps.OfType<CreatureEatSystem>().FirstOrDefault(), steps.OfType<CreatureSleepSystem>().FirstOrDefault(),
            steps.OfType<PaydaySystem>().FirstOrDefault(), steps.OfType<CreatureAngerSystem>().FirstOrDefault(),
            steps.OfType<CreatureJobSystem>().FirstOrDefault());
        _steps = [.. steps[..first], needs, .. steps[first..]];
    }

    public string Name
    {
        get
        {
            return "CreatureUpdate";
        }
    }

    /// <summary>The steps, in the order each creature takes them.</summary>
    public IReadOnlyList<ICreatureUpdateStep> Steps
    {
        get
        {
            return _steps;
        }
    }

    public void Execute(SimulationContext context)
    {
        foreach (ICreatureUpdateStep step in _steps)
        {
            step.BeginTurn(context);
        }

        Sweep(context, _steps, walkTriggers: true);
        foreach (ICreatureUpdateStep step in _steps)
        {
            step.EndTurn(context);
        }
    }

    /// <summary>Steps on their own, over the whole list in the sweep's order: what a step's
    /// <see cref="ISimulationSystem.Execute"/> does in a host that runs it without the others.</summary>
    public static void RunAlone(SimulationContext context, params ICreatureUpdateStep[] steps)
    {
        foreach (ICreatureUpdateStep step in steps)
        {
            step.BeginTurn(context);
        }

        Sweep(context, steps);
        foreach (ICreatureUpdateStep step in steps)
        {
            step.EndTurn(context);
        }
    }

    private static void Sweep(SimulationContext context, ReadOnlySpan<ICreatureUpdateStep> steps, bool walkTriggers = false)
    {
        bool hasCombatStep = false;
        bool hasStatusStep = false;
        foreach (ICreatureUpdateStep step in steps)
        {
            if (step is CombatSystem)
            {
                hasCombatStep = true;
            }

            if (step is CreatureStatusSystem)
            {
                hasStatusStep = true;
            }
        }
        // The walk over the tile's loose gold and chickens (0x0048902E-0x0048954B) comes before all else, a landing's
        // handler too.
        int head = 0;
        while (head < steps.Length && steps[head] is ImpTaskSystem.WorkerPrelude or WalkOverGoldSystem)
        {
            head++;
        }

        EntityList<CreatureState> creatures = context.World.Creatures;
        int below = int.MaxValue;
        for (int i = creatures.Count - 1; ; i--)
        {
            if (i >= creatures.Count)
            {
                i = creatures.Count - 1;
            }

            while (i >= 0 && creatures[i].Id >= below)
            {
                i--;
            }

            if (i < 0)
            {
                break;
            }

            CreatureState creature = creatures[i];
            below = creature.Id;
            SaturdayDanceRules.FallAgain(context, creature);   // 0x00488A5E
            foreach (ICreatureUpdateStep step in steps[..head])
            {
                step.Update(context, creature);
            }

            HandSystem.LandDue(context, creature);
            if (creature.LinkWorld is null)
            {
                continue;
            }

            context.UpdateStartStateId = creature.Dk2StateId;
            TilePos startTile = creature.Tile;
            context.UpdateStartTile = startTile;
            context.UpdateStartTerrainId = context.World.Contains(startTile) ? context.World.Tile(startTile).TerrainId : (byte)0;
            context.CreaturesUpdatedThisTick.Add(creature);
            bool actionPolled = false;
            bool heldStateUpdated = false;
            if (!hasStatusStep)
            {
                PossessionAbilityRules.BeginPrayer(context, creature);
            }

            foreach (ICreatureUpdateStep step in steps[head..])
            {
                // 00481351 returns from 257 after room entry; 004772AA dispatches no second handler.
                if (context.DropRecoveryCompletedThisTick.Contains(creature)
                    && (IsStateDispatcherStep(step) || step is CombatPitSystem))
                {
                    continue;
                }
                if (step is CreatureNeedsSystem && context.NeutralAdoptedThisTick.Contains(creature))
                {
                    continue;
                }
                if (IsStateDispatcherStep(step))
                {
                    if (context.DispatchBegunThisTick.Add(creature))
                    {
                        BeginDispatch(context, creature);
                    }
                    // A hero's room arm is the creature update's own, so HeroSystem asks for itself.
                    if (step is not HeroSystem && context.DispatchEndedThisTick.Contains(creature))
                    {
                        continue;
                    }
                }
                // The native runner follows timed effects, before combat.
                if (!actionPolled && (step is CombatSystem || (!hasCombatStep && step is not CreatureStatusSystem)))
                {
                    PossessedMeleeRules.Poll(context, creature);
                    PossessionAbilityRules.PollPrayer(context, creature);
                    PossessedExcavationRules.Poll(context, creature);
                    ClaimActionRules.Poll(context, creature);
                    IdleActionRules.Poll(context, creature);
                    CombatPitSystem.PollAction(context, creature);
                    TunnelRules.PollAction(context, creature);
                    TrainingStep.PollAction(context, creature);
                    ImpTaskSystem.PollTeleportAction(context, creature);
                    actionPolled = true;
                }
                if (!heldStateUpdated && IsStateDispatcherStep(step))
                {
                    TortureSystem.UpdateCategory(context, creature);
                    if (creature.LinkWorld is null)
                    {
                        break;
                    }
                    IdleActionRules.UpdateHeldState(context, creature);
                    heldStateUpdated = true;
                }
                step.Update(context, creature);
                if (creature.LinkWorld is null)
                {
                    break;
                }
                // 0x00489584 follows timed effects (0x0048E160), before action polling and fight.
                if (step is CreatureStatusSystem && !CreatureDeathRules.IsCorpse(creature))
                {
                    TrainingRules.ApplyNonTrainingExperienceLoss(context.Hooks, creature);
                    LavaEscapeRules.Ask(context, creature);   // 0x00489887
                }
            }
            creature.LastPosBeforeCopy = null; // PreviousPositionStep's stash ends with the update
            if (!actionPolled && creature.LinkWorld is not null)
            {
                PossessedMeleeRules.Poll(context, creature);
                PossessionAbilityRules.PollPrayer(context, creature);
                PossessedExcavationRules.Poll(context, creature);
                ClaimActionRules.Poll(context, creature);
                IdleActionRules.Poll(context, creature);
                CombatPitSystem.PollAction(context, creature);
                TunnelRules.PollAction(context, creature);
                TrainingStep.PollAction(context, creature);
                ImpTaskSystem.PollTeleportAction(context, creature);
            }
            if (!heldStateUpdated && creature.LinkWorld is not null)
            {
                IdleActionRules.UpdateHeldState(context, creature);
            }
            // 0x0048A037: after the state handler, before the dust, the reveal and the root walk;
            // no step ours runs after the handler reads the bit.
            if (creature.LinkWorld is not null)
            {
                Combat.CombatRules.RefreshAttackable(creature);
            }

            if (walkTriggers && creature.LinkWorld is not null)
            {
                context.Triggers?.RunCreature(creature);
            }

            if (walkTriggers && creature.LinkWorld is not null)
            {
                PossessionRules.RefreshInfluence(context, creature);
            }

            if (creature.LinkWorld is not null)
            {
                PossessedMeleeRules.Advance(context, creature);
            }

            if (creature.LinkWorld is not null)
            {
                PossessionAbilityRules.AdvancePrayer(context, creature);
            }

            if (creature.LinkWorld is not null)
            {
                PossessedExcavationRules.Advance(context, creature);
            }

            if (creature.LinkWorld is not null)
            {
                ClaimActionRules.Advance(context, creature);
            }

            if (creature.LinkWorld is not null)
            {
                IdleActionRules.Advance(context, creature);
            }

            if (creature.LinkWorld is not null)
            {
                CombatPitSystem.AdvanceAction(context, creature);
            }
        }
    }

    /// <summary>The head of the dispatcher <c>0x00476FC0</c>: a Wait job's hold (<c>+0x44</c>) counts down and ends the
    /// turn there, without the state's age (<c>0x0047700E</c>, <c>0x00477025</c>); else the update hooks of the three
    /// lair categories (<c>0x0047AC40</c>, <c>0x0047AC00</c>, <c>0x0047AC70</c>) run, before the needs and the state
    /// handler: so a sleeper made whole wakes in the same turn. Sulking's hook may end the state.</summary>
    private static void BeginDispatch(SimulationContext context, CreatureState creature)
    {
        if (creature.Possessed)
        {
            return;
        }

        if (creature.SuspendTicks != 0)
        {
            creature.SuspendTicks--;
            creature.StateEnteredTick++;
            context.DispatchEndedThisTick.Add(creature);
            return;
        }

        if (CreatureEligibility.IsExcluded(creature, CreatureGuards.Sidelined))
        {
            return;
        }

        switch (CreatureStateMachine.UpdatingCategory(creature))
        {
            case CreatureStateCategory.Lair or CreatureStateCategory.Sleeping:
                if (creature.Dk2StateId == LairRules.SleepingState)
                {
                    creature.SleepDebtTicks = Math.Max(0, creature.SleepDebtTicks - 1);   // 0x0047AC0B
                }

                if (LairRules.HookSecond(context.Tick))
                {
                    LairRules.Effect(context, "CreatureUpdate", creature);
                }

                break;

            case CreatureStateCategory.Sulking:
                if (!SulkRules.UpdateCategory(context, creature))
                {
                    CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle, context.Tick.Value);
                    context.DispatchEndedThisTick.Add(creature);
                }

                break;
        }
    }

    private static bool IsStateDispatcherStep(ICreatureUpdateStep step)
    {
        return step is CreatureExperienceSystem or TravelArrivalSystem or NeutralAdoptionSystem or CreatureNeedsSystem or LavaEscapeStep or GraveyardRiseStep or StunStarterStep or SaturdayDanceStep or SlapReactionStep or CreatureEatSystem
            or CreatureSleepSystem or PaydaySystem or CreatureAngerSystem or CreatureJobSystem
            or HeroSystem or ImpTaskSystem or PrisonerSystem or TortureSystem or PossessionCarryStep;
    }
}
