// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>A creature's own gold, <see cref="CreatureState.GoldHeld"/> (<c>creature+0x3FB</c>):
/// an imp's load and a fighter's purse are one field. Half of every wage lands in it
/// (state 189) and the Casino pays into it or takes from it (<c>payday.md</c> §4.4, ADR-0187).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/payday.md")]
public static class PurseRules
{
    /// <summary>DK2's <c>0x0048AE70(amount)</c>: adds to the purse and caps it at the level-scaled
    /// <c>MaxGoldHeld</c>, so what does not fit is lost. Returns what landed.</summary>
    public static int Receive(
        GameDatabase database, CreatureDef creature, CreatureState state, int amount)
    {
        int before = state.GoldHeld;
        int cap = CreatureLevelRules.MaxGoldHeld(database, creature, state.Level);
        state.GoldHeld = (int)Math.Min((long)before + amount, cap);
        return state.GoldHeld - before;
    }

    /// <summary>What a level record or a hero party's roster puts in the purse: its number is a percentage of the most a creature
    /// of <paramref name="level"/> carries, computed as doubles and truncated (<c>0x005206BC</c>, <c>0x005202F2</c>,
    /// <c>0x00520A35</c>), then received like any other gold.</summary>
    public static void FillByPercent(GameDatabase database, CreatureDef creature, CreatureState state, int percent, int level)
    {
        Receive(database, creature, state, (int)(percent * 0.01 * CreatureLevelRules.MaxGoldHeld(database, creature, level)));
    }

    /// <summary>DK2's <c>0x0048AF50(amount)</c>: takes from the purse, flooring it at zero. The
    /// gold goes nowhere; a stingy Casino's settlement puts its own down beneath the lever.
    /// Returns what came off.</summary>
    public static int Spend(CreatureState state, int amount)
    {
        int taken = Math.Min(amount, state.GoldHeld);
        state.GoldHeld -= taken;
        return taken;
    }

    /// <summary>The share of a wage that goes into the purse: half, rounded down
    /// (<c>taken / 2</c> in state 189).</summary>
    public static int PocketedFromWage(int taken)
    {
        return taken / 2;
    }
}
