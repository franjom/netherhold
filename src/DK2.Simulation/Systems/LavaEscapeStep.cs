// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>The dispatcher's turn for states 243 and 244 (<see cref="LavaEscapeRules"/>), after the needs routine
/// and in place of every other state handler. The request for 243 is the sweep's own, after the timed effects.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004819E0.md")]
public sealed class LavaEscapeStep : ICreatureUpdateStep
{
    private const string SystemName = "LavaEscape";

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
        if (!creature.Possessed && !creature.InHand && LavaEscapeRules.Dispatch(context, SystemName, creature))
        {
            context.DispatchEndedThisTick.Add(creature);
        }
    }
}
