// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.


using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

public static class CreatureBurningVisual
{
    /// <summary>The creature's burning overlay (0x0048BE50), including while collapsed.
    /// A corpse is a new thing with its own overlay (0x004B0F20); our retained creature
    /// record's burning counter does not belong to that body's presentation.</summary>
    public static bool ShowsRed(CreatureState creature, CreatureFlags flags)
    {
        return !CreatureDeathRules.IsCorpse(creature)
        && !((flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny) && creature.BurningTicks != 0
        && creature.FrozenTicks == 0 && creature.PoisonTicks == 0 && creature.InvisibleTicks == 0;
    }
}
