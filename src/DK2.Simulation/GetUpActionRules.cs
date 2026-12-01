// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

/// <summary>Action 53: one counted play of get-up art 27, with no action callback.</summary>
internal static class GetUpActionRules
{
    internal const byte GetUpArtSlot = 27;

    internal static void Begin(SimulationContext context, CreatureState creature)
    {
        CreatureStateMachine.EndActionKeepingArt(creature);
        ActionAnimationClock.BeginCounted(creature, context.Database.CreatureById(creature.CreatureTypeId),
            GetUpArtSlot, ActionAnimationClock.SinglePlay, context.Rng);
        creature.IdleAction = IdleActionId.GetUp;
        creature.ActionHandlerDone = false;
    }

    /// <summary>The slap tail (0x004813C0) wakes only raw state 255 whose art completed or wrapped.</summary>
    internal static void AfterSlap(SimulationContext context, CreatureState creature)
    {
        if (creature.Dk2StateId != Combat.CombatStates.Stunned
            || (creature.ActionAnimationFlags & (ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped)) == 0)
        {
            return;
        }
        Begin(context, creature);
        CreatureStateMachine.TrySetState(context.Hooks, creature, Combat.CombatStates.GettingUp, context.Tick.Value);
    }
}
