// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

internal enum CasinoActionPlays : byte { Single = 1, Triple = 3 }

/// <summary>Casino actions 65–68: null mode-0 handlers, counted by 0x004969D0.</summary>
internal static class CasinoActionRules
{
    private enum CasinoArtSlot : byte { Special = 14, Happy = 8, Unhappy = 9, Standing = 20 }
    internal static bool IsCasinoAction(IdleActionId action)
    {
        return action is IdleActionId.CasinoSpecial or IdleActionId.CasinoHappy
            or IdleActionId.CasinoUnhappy or IdleActionId.CasinoStand;
    }

    internal static void Begin(SimulationContext context, string system, CreatureState creature,
        IdleActionId action, CasinoActionPlays plays)
    {
        bool hadCurrentAction = CreatureCurrentAction.IsRunning(creature, context.Tick);
        byte countAtSound = hadCurrentAction ? (byte)0 : creature.ActionCount;
        if (hadCurrentAction)
        {
            CreatureStateMachine.EndActionKeepingArt(creature);
        }
        if (action != IdleActionId.None)
        {
            byte slot = action switch
            {
                IdleActionId.CasinoSpecial => (byte)CasinoArtSlot.Special,
                IdleActionId.CasinoHappy => (byte)CasinoArtSlot.Happy,
                IdleActionId.CasinoUnhappy => (byte)CasinoArtSlot.Unhappy,
                IdleActionId.CasinoStand => (byte)CasinoArtSlot.Standing,
                _ => throw new ArgumentOutOfRangeException(nameof(action)),
            };
            ActionAnimationClock.Begin(creature, context.Database.CreatureById(creature.CreatureTypeId), slot, context.Rng);
            // Begin's native count reset follows the sound; an already empty action has not been ended.
            creature.ActionCount = countAtSound;
            if (ActionAnimationClock.BeginSoundDue(creature))
            {
                CreatureActionSounds.Begin(context, system, creature, (int)action);
            }
        }
        creature.IdleAction = action;
        creature.ActionUntilTick = 0;
        creature.ActionHandlerDone = false;
        creature.ActionCount = (byte)((byte)plays + 1);
        if (plays == CasinoActionPlays.Single)
        {
            creature.ActionAnimationFlags &= ~ActionAnimationFlags.Loop;
        }
        creature.LateChooserOwnsArt = action == IdleActionId.None;
        context.IdleActionsPolledThisTick.Add(creature);
        context.Emit(system, "casino_action", $"creature={creature.Id} action={(byte)action}");
    }
}
