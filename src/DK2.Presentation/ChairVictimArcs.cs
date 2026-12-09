// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The seated Electric Chair victim's own arcs: the lightning crackle (<c>0x005A3AA0</c>'s bit-1 arm) drawn because
/// the chooser <c>0x0048BE50</c>'s chair arm, not a strike, set thing <c>+0x92</c> bit 1: an art-25 install under the arm
/// stores 1 into the flag's spill (0x0048C209). The pulse's electrocute installs skip the flag stores, so the bit is read to
/// stay set; that it lasts exactly while the creature sits on the chair (until the next ordinary install) is HYPOTHESIS.
/// A strike on a seated victim, which clears the bit each turn (0x0048BEBE), is not built. Which clips carry points below
/// 2000: record 0048BE50.</summary>
[Dk2Behavior(Confidence.Hypothesis, "docs/research/functions/0048BE50.md")]
public static class ChairVictimArcs
{
    /// <summary>Whether <paramref name="creature"/> is a seated Electric Chair victim whose draw crackles.</summary>
    public static bool Shows(CreatureState creature)
    {
        return creature is not null && creature.IdleAction == IdleActionId.TortureChair && !CreatureDeathRules.IsCorpse(creature);
    }
}
