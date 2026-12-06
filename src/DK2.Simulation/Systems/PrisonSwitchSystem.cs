// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>The keeper's Prison switch (action <c>0x7C</c>, <c>0x00514280</c>), dispatched with the
/// frame's other actions (<c>0x005119C0</c>) before the creatures, as the Casino lever is.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00514280.md")]
public sealed class PrisonSwitchSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "Prison switch";
        }
    }

    public void Execute(SimulationContext context)
    {
        JailBreakRules.SwitchPrisons(context);
    }
}
