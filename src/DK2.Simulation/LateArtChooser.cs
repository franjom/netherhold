// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The ordinary arm of the late chooser (0x0048BE50): with no action running, standing or movement art
/// replaces whatever clip an ended action left, every turn. Ours runs it only on art an ended stun, knockdown, get-up, whip,
/// torture, Casino, spectator or slap action handed over (<see cref="CreatureState.LateChooserOwnsArt"/>). Other actions' left art (claiming, digging,
/// swings, carrying) is not yet driven: their same-turn restarts reuse it, and their order against this chooser is
/// unverified. A creature whose art was cleared keeps the view's own movement clips.</summary>
internal static class LateArtChooser
{
    /// <summary>The entity keeps velocity at 1/16 of the body's (0x004D5AF0).</summary>
    private const int EntityVelocityShift = 4;

    /// <summary>The standing art the stationary arm asks (0x0048C33A); the moving arms are <see cref="OrdinaryMovementArt"/>.</summary>
    private const byte StandingArtSlot = 39;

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
        byte slot = SelectOrdinaryArt(context, creature, definition);
        if (!AnimationTimingRules.ResolvesPresent(definition, slot))
        {
            return false;
        }
        ActionAnimationClock.ChooseImmediateArt(creature, definition, slot, context.Rng);
        return true;
    }

    /// <summary>The ordinary resource's presence gate precedes the active action override (0x0048BE50).
    /// Resolving it neither installs a clip nor consumes the installer's random draw.</summary>
    internal static bool HasOrdinaryArt(SimulationContext context, CreatureState creature)
    {
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        return AnimationTimingRules.ResolvesPresent(definition, SelectOrdinaryArt(context, creature, definition));
    }

    private static byte SelectOrdinaryArt(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        // Body_GetVelocity (0x004D5AF0) shifts each component arithmetically: still means both lie in 0..15.
        bool stationary = (creature.Body.Vel.X >> EntityVelocityShift) == 0 && (creature.Body.Vel.Y >> EntityVelocityShift) == 0;
        return stationary && creature.SpeedMode != CreatureSpeedMode.Shuffle
            ? StandingArtSlot
            : (byte)OrdinaryMovementArt.SlotFor(context.World, definition, creature);
    }
}
