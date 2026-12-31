// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Systems;

/// <summary>Applies this tick's <see cref="SellDoorCommand"/>s and <see cref="SellTrapCommand"/>s
/// (<see cref="ThingSaleRules"/>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/door-trap-sales.md")]
public sealed class ThingSaleSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "thing_sale";
        }
    }

    public void Execute(SimulationContext context)
    {
        IReadOnlyList<PlayerCommand> commands = context.Input.All;
        for (int i = 0; i < commands.Count; i++)
        {
            if (commands[i] is SellDoorCommand door)
            {
                ThingSaleRules.SellDoor(context, door.PlayerId, door.Tile);
            }
            else if (commands[i] is SellTrapCommand trap)
            {
                ThingSaleRules.SellTrap(context, trap.PlayerId, trap.Tile);
            }
        }
    }
}
