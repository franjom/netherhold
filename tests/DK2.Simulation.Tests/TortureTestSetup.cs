// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary>Creates an already-strapped victim for tests of maintenance, actions and rescue.
/// Entry timing tests use the hand or level-start systems instead.</summary>
internal static class TortureTestSetup
{
    public static bool Strap(in StateHookContext hooks, CreatureState victim, PlayerId keeper, TilePos deviceTile)
    {
        victim.PosX = CreatureState.CentreOf(deviceTile.X);
        victim.PosY = CreatureState.CentreOf(deviceTile.Y);
        if (!TortureRules.TryStrap(hooks, victim, keeper, hooks.World.TileIndex(deviceTile))
            || !TortureRules.TryStrapAtCurrentDevice(hooks, victim))
        {
            return false;
        }

        victim.StateEnteredTick = -1;
        return true;
    }
}
