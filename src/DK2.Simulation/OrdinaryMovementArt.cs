// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The art slot the late chooser (0x0048BE50) asks for a creature that moves with no action running.</summary>
public enum MovementArtSlot : byte
{
    Walking = 1,
    Running = 2,
    Drunken = 34,
    Shuffling = 38,
    EnemyFloor = 40,
}

/// <summary>The chooser's moving arms (0x0048C3AB-0x0048C4E2), by the movement mode +0x3BB. Reads state only:
/// the simulation's <see cref="LateArtChooser"/> and the view ask the same question.</summary>
public static class OrdinaryMovementArt
{
    /// <summary>Walk asks slot 1, run 2 and shuffle 38, each 34 while the drunk timer +0x4CE runs; a walk then takes 40
    /// instead when the definition has that art and the tile's owner (cell +8, low 12 bits) is not the creature's +0x28,
    /// drunk or not. The slot asked for, before 0x00494880 resolves a missing one.</summary>
    public static MovementArtSlot SlotFor(WorldState world, CreatureDef definition, CreatureState creature)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(creature);
        bool drunken = creature.DrunkTicks > 0;
        switch (creature.SpeedMode)
        {
            case CreatureSpeedMode.Run:
                return drunken ? MovementArtSlot.Drunken : MovementArtSlot.Running;
            case CreatureSpeedMode.Shuffle:
                return drunken ? MovementArtSlot.Drunken : MovementArtSlot.Shuffling;
            default:
                bool enemyFloor = AnimationTimingRules.HasArt(definition, (byte)MovementArtSlot.EnemyFloor)
                    && world.Tile(creature.Tile).OwnerPlayerId != creature.OwnerPlayerId;
                return enemyFloor ? MovementArtSlot.EnemyFloor : drunken ? MovementArtSlot.Drunken : MovementArtSlot.Walking;
        }
    }
}
