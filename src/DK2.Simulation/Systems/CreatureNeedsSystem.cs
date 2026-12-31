// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>The keeper's part of DK2's state dispatcher (<c>0x00476FC0</c>), between the category hook and the
/// state handler: the need anger (<c>0x00478D00</c>), the needs routine (<c>0x00477C20</c>) and the angry and
/// unhappy choosers, once a turn for every non-worker of a keeper, whatever its state.</summary>
/// <remarks>A need that is served, and a pay try whatever it finds, passes the choosers by and goes on to the
/// handler. A chooser that takes ends the turn: no handler runs (<c>0x0047725D</c>). The attempts and the jobs are
/// the owning systems'; a host that runs one of those alone gets only that one's arm of this step.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-needs-routine.md")]
public sealed class CreatureNeedsSystem : ICreatureUpdateStep
{
    private readonly CreatureEatSystem? _eat;
    private readonly CreatureSleepSystem? _sleep;
    private readonly PaydaySystem? _pay;
    private readonly CreatureAngerSystem? _anger;
    private readonly CreatureJobSystem? _jobs;

    public CreatureNeedsSystem(CreatureEatSystem? eat = null, CreatureSleepSystem? sleep = null, PaydaySystem? pay = null,
        CreatureAngerSystem? anger = null, CreatureJobSystem? jobs = null)
    {
        _eat = eat;
        _sleep = sleep;
        _pay = pay;
        _anger = anger;
        _jobs = jobs;
    }

    public string Name
    {
        get
        {
            return "CreatureNeeds";
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        // The creature update skips the dispatcher for a possessed creature (0x0048A028).
        if (creature.Possessed || !CreatureStateMachine.HasState(creature))
        {
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        if (!NeedRules.IsAsked(definition, creature))
        {
            return;
        }

        _anger?.ChargeNeeds(context, creature, definition);
        if (Served(context, creature, definition))
        {
            return;
        }

        // A dying creature skips both choosers and still runs its handler (0x00477153).
        if (_jobs is not null && !creature.CollapseDue && !CreatureDeathRules.IsDying(creature)
            && _jobs.TryChooseByMood(context, creature, definition))
        {
            context.DispatchEndedThisTick.Add(creature);
        }
    }

    /// <summary>The needs routine <c>0x00477C20</c>: hunger, tired sleep, pay, then a wounded creature's sleep, each
    /// clock right before its own attempt. True when a need was served or a pay try fell due.</summary>
    private bool Served(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        long now = context.Tick.Value;
        bool busy = NeedRules.IsBusy(context.World, creature, now);
        if (NeedRules.InNeedGroup(creature))
        {
            return false;
        }

        if (_eat is not null && CreatureHealthRules.CanGetHungry(definition))
        {
            CreatureEatSystem.Clock(context, definition, creature);
            if (EatingRules.IsHungry(context.Database, definition, creature)
                && Admits(creature, CreatureStateCategory.Eating)
                && now >= creature.LastFoodAttemptTick + EatingRules.RetryTicks)
            {
                // The stamp comes before the busy test, so a busy creature spends the try.
                creature.LastFoodAttemptTick = now;
                if (!busy && CreatureEatSystem.TryNeed(context, creature, definition))
                {
                    return true;
                }
            }
        }

        if (_sleep is not null && LairRules.NeedsBed(definition))
        {
            NeedRules.UpdateSleepClock(definition, creature, context.Tick);
            if (NeedRules.IsTired(definition, creature)
                && Admits(creature, CreatureStateCategory.Sleeping)
                && now >= creature.NextSleepTryTick.Value)
            {
                creature.NextSleepTryTick = new GameTick(now + NeedRules.RetryTurns);
                if (!busy && _sleep.TryNeed(context, creature, definition))
                {
                    return true;
                }
            }
        }

        if (_pay is not null && Admits(creature, CreatureStateCategory.Payday) && now >= creature.NextPayTryTick)
        {
            creature.NextPayTryTick = now + NeedRules.RetryTurns;
            if (!busy && _pay.Decide(context, creature))
            {
                context.DispatchEndedThisTick.Add(creature); // the walk is 187's handler, already run
            }

            return true;
        }

        return _sleep is not null && !busy && LairRules.NeedsBed(definition)
            && CreatureHealthRules.ShouldSleepFromWounds(context.Database, definition, creature)
            && Admits(creature, CreatureStateCategory.Sleeping)
            && _sleep.TryNeed(context, creature, definition);
    }

    /// <summary>The state's mask. DK2's damage call puts the creature in its dying state at once (<c>0x0048B801</c>),
    /// whose mask refuses every need; ours collapses it a step later, so a collapse still due refuses them here.</summary>
    private static bool Admits(CreatureState creature, CreatureStateCategory need)
    {
        return !creature.CollapseDue && NeedRules.Admits(creature, need);
    }
}
