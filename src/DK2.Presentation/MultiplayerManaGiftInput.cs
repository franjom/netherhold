// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>Menu 42's selected-player gift button and percentage control (0x00426680).
/// The panel opens only in multiplayer (0x00425070); no alliance or human-recipient test.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/mana.md")]
public static class MultiplayerManaGiftInput
{
    public static GiveManaCommand? Press(GameMode mode, PlayerId issuer, PlayerId selectedPlayer, ManaAmount issuerMana, int percentage)
    {
        if (mode != GameMode.Multiplayer || selectedPlayer == PlayerIds.Unowned)
        {
            return null;
        }

        return new GiveManaCommand(issuer, selectedPlayer, Amount(issuerMana, percentage));
    }

    public static ManaAmount Amount(ManaAmount issuerMana, int percentage)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(percentage, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percentage, 100);
        // The native signed product can wrap for mana above the ordinary ceiling.
        return new ManaAmount(unchecked(percentage * issuerMana.Value) / 100);
    }
}
