// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

public sealed partial class WorldState
{
    internal IEnumerable<NativeThingTag> DynamicNativeTags()
    {
        for (int i = 0; i < TileCount; i++) { yield return TileAtIndex(i).StoreGoldTag; }
        foreach (ObjectState thing in Objects) { yield return thing.NativeTag; }
        foreach (ShotState shot in Shots) { yield return shot.NativeTag; }
        foreach (DoorState door in Doors) { yield return door.NativeTag; }
        foreach (TrapState trap in Traps) { yield return trap.NativeTag; }
        foreach (ActionPointState point in ActionPoints) { yield return point.NativeTag; }
        foreach (EffectGeneratorState generator in EffectGenerators) { yield return generator.NativeTag; }
        foreach (CreatureState creature in Creatures) { yield return creature.BodyNativeTag; }
    }
}
