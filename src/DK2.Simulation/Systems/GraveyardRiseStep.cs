// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>The dispatcher's turn for state 198 (<see cref="GraveyardRules.Rising"/>), after the needs routine and in
/// place of every other state handler.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/0045A200.md")]
public sealed class GraveyardRiseStep : ICreatureUpdateStep
{
    private const string SystemName = "GraveyardRise";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        // A possessed creature runs no handler (0x0048A026).
        if (creature.Dk2StateId != GraveyardRules.RisingState || creature.Possessed)
        {
            return;
        }

        if (!GraveyardRules.Rising(context, creature))
        {
            StateShadow.ToIdle(context, SystemName, creature);
        }

        context.DispatchEndedThisTick.Add(creature);
    }
}
