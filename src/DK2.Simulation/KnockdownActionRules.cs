// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

/// <summary>Action 64: one counted play of art 24, with a null mode-3 callback (0x00481520).</summary>
internal static class KnockdownActionRules
{
    private const byte KnockdownArtSlot = 24;

    internal static void Begin(SimulationContext context, CreatureState creature)
    {
        if (CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            CreatureStateMachine.EndActionKeepingArt(creature);
        }
        ActionAnimationClock.BeginCounted(creature, context.Database.CreatureById(creature.CreatureTypeId),
            KnockdownArtSlot, ActionAnimationClock.SinglePlay, context.Rng);
        creature.ActionUntilTick = 0;
        creature.IdleAction = IdleActionId.Knockdown;
        creature.ActionHandlerDone = false;
    }
}
