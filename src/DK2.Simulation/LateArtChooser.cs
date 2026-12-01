// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The ordinary arm of the late chooser (0x0048BE50): with no action running, standing or movement art
/// replaces whatever clip an ended action left, every turn. Ours runs it only on art an ended stun, get-up, whip or
/// torture handed over (<see cref="CreatureState.LateChooserOwnsArt"/>). Other actions' left art (claiming, digging,
/// swings, carrying) is not yet driven: their same-turn restarts reuse it, and their order against this chooser is
/// unverified. A creature whose art was cleared keeps the view's own movement clips.</summary>
internal static class LateArtChooser
{
    private const byte StandingArtSlot = 39;
    private const byte WalkingArtSlot = 1;
    private const byte RunningArtSlot = 2;
    private const byte ShufflingArtSlot = 38;
    private const byte DrunkenArtSlot = 34;
    private const byte EnemyFloorArtSlot = 40;

    /// <summary>Returns whether the creature's art advances this turn. Native returns before the advance when the
    /// chosen slot's resolved record is absent (+0xB bit 0, 0x0048C41A and 0x0048C4E4), keeping the old clip. The
    /// stationary test reads the body velocity; native reads distance instead while +0x3E6 bit 0x80 is set, and its
    /// earlier arms (+0x3E6 bits, +0x3C5, state 76, art 32 in state 214) are not mirrored. Movement rate uses the
    /// clock's normal scalar rather than the speed getter (vtable +0x90).</summary>
    internal static bool Choose(SimulationContext context, CreatureState creature)
    {
        if (!creature.LateChooserOwnsArt || CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            return false;
        }
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        bool stationary = creature.Body.Vel.X == 0 && creature.Body.Vel.Y == 0;
        bool drunken = creature.DrunkTicks > 0;
        byte slot;
        if (stationary && creature.SpeedMode != CreatureSpeedMode.Shuffle)
        {
            slot = StandingArtSlot;
        }
        else if (creature.SpeedMode == CreatureSpeedMode.Run)
        {
            slot = drunken ? DrunkenArtSlot : RunningArtSlot;
        }
        else if (creature.SpeedMode == CreatureSpeedMode.Shuffle)
        {
            slot = drunken ? DrunkenArtSlot : ShufflingArtSlot;
        }
        else
        {
            slot = drunken ? DrunkenArtSlot : WalkingArtSlot;
            if (AnimationTimingRules.HasArt(definition, EnemyFloorArtSlot)
                && context.World.Tile(creature.Tile).OwnerPlayerId != creature.OwnerPlayerId)
            {
                slot = EnemyFloorArtSlot;
            }
        }
        if (!AnimationTimingRules.ResolvesPresent(definition, slot))
        {
            return false;
        }
        ActionAnimationClock.ChooseImmediateArt(creature, definition, slot, context.Rng);
        return true;
    }
}
