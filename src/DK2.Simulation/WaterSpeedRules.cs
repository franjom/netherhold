// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The water speed modifier in creature update 0x0048970B–0x00489749.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/steering-behaviours.md")]
public static class WaterSpeedRules
{
    /// <summary>Halves a non-flying creature's current speed on water, rounding in entity units
    /// before returning the 16.16 body cap. The five animations that answer no to flying are not modelled (Q1040).</summary>
    public static int SpeedCap(TerrainDef terrain, CreatureDef definition, CreatureState creature, int cap)
    {
        return terrain.IsWater && !IsFlying(definition, creature) ? ((cap >> 4) / 2) << 4 : cap;
    }

    /// <summary>The flying slot (<c>0x0048ED40</c>). A worker answers <c>+0x3E6</c> bit 8 alone: set when a possessed creature
    /// takes it up (<c>0x00517169</c>), cleared when it is let go (<c>0x0048ED0A</c>) or its bearer is gone (<c>0x0048336A</c>).</summary>
    public static bool IsFlying(CreatureDef definition, CreatureState creature)
    {
        return (definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker
            ? creature.Dk2StateId == PossessionCarryRules.CarriedState && !creature.PossessionThrown
            : (definition.PrimaryAbility == PossessionAbilityKind.ToggleFlag11
                ? creature.PossessionFlightForm
                : creature.Dk2StateId is not (217 or 218) && (definition.Flags & CreatureFlags.CanFly) == CreatureFlags.CanFly);
    }
}
