// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

/// <summary>Action 62: one counted play of art 7 with the mode-3 null handler (0x0048B828).</summary>
internal static class CollapseActionRules
{
    private const byte CollapseArtSlot = 7;
    private const byte LyingArtSlot = 41;

    internal static void Begin(SimulationContext context, CreatureState creature)
    {
        // The native action block and animation object have separate lifetimes.
        (byte Slot, int Phase, int Previous, int Rate, ActionAnimationFlags Flags) art =
            (creature.ActionArtSlot, creature.ActionAnimationPhase, creature.ActionAnimationPreviousPhase,
                creature.ActionAnimationRate, creature.ActionAnimationFlags);
        CreatureStateMachine.EndAction(creature);
        (creature.ActionArtSlot, creature.ActionAnimationPhase, creature.ActionAnimationPreviousPhase,
            creature.ActionAnimationRate, creature.ActionAnimationFlags) = art;
        ActionAnimationClock.BeginCounted(creature, context.Database.CreatureById(creature.CreatureTypeId),
            CollapseArtSlot, 1, context.Rng);
        creature.IdleAction = IdleActionId.Collapse;
        creature.ActionHandlerDone = false;
    }

    internal static bool ChooseArt(SimulationContext context, CreatureState creature)
    {
        if (!CreatureDeathRules.IsDying(creature))
        {
            return false;
        }
        byte slot = CreatureCurrentAction.IsRunning(creature, context.Tick) ? CollapseArtSlot : LyingArtSlot;
        ActionAnimationClock.ChooseCompletedArt(creature, context.Database.CreatureById(creature.CreatureTypeId), slot, context.Rng);
        return true;
    }
}
