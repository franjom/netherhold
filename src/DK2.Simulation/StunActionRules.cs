// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

/// <summary>Action 52: counted art 24 with the state-only callback at 0x00499880.</summary>
internal static class StunActionRules
{
    internal const byte StunArtSlot = 24;

    internal static void Begin(SimulationContext context, CreatureState creature)
    {
        // Native action replacement clears the action block, retaining the independent art clock.
        (byte Slot, int Phase, int Previous, int Rate, ActionAnimationFlags Flags) art = (creature.ActionArtSlot, creature.ActionAnimationPhase, creature.ActionAnimationPreviousPhase,
            creature.ActionAnimationRate, creature.ActionAnimationFlags);
        CreatureStateMachine.EndAction(creature);
        (creature.ActionArtSlot, creature.ActionAnimationPhase, creature.ActionAnimationPreviousPhase,
            creature.ActionAnimationRate, creature.ActionAnimationFlags) = art;
        ActionAnimationClock.BeginCounted(creature, context.Database.CreatureById(creature.CreatureTypeId),
            StunArtSlot, 1, context.Rng);
        creature.IdleAction = IdleActionId.Stun;
        creature.ActionHandlerDone = false;
    }

    internal static void Poll(CreatureState creature)
    {
        creature.ActionAnimationFlags |= ActionAnimationFlags.Stop;
        if (creature.Dk2StateId != Combat.CombatStates.Stunned)
        {
            IdleActionRules.Cancel(creature);
        }
    }
}
