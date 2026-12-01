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
        CreatureStateMachine.EndActionKeepingArt(creature);
        ActionAnimationClock.BeginCounted(creature, context.Database.CreatureById(creature.CreatureTypeId),
            CollapseArtSlot, ActionAnimationClock.SinglePlay, context.Rng);
        creature.IdleAction = IdleActionId.Collapse;
        creature.ActionHandlerDone = false;
    }

    /// <summary>0x0048BE50's dying arm: art 7 while any action runs, otherwise art 41. DK2 installs with the entity's
    /// speed getter (vtable <c>+0x90</c>) as the scalar; ours installs at the normal 4096, so the lying clip's rate is an
    /// approximation.</summary>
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
