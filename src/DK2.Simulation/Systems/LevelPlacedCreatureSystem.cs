// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation.Systems;

/// <summary>Lands the creatures a level places "as dropped" on the first tick
/// (<see cref="LevelPlacedCreatureRules"/>).</summary>
public sealed class LevelPlacedCreatureSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "LevelPlacedCreature";
        }
    }

    public void Execute(SimulationContext context)
    {
        LevelPlacedCreatureRules.Land(context);
    }
}
