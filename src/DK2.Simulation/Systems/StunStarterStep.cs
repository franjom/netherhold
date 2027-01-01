// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Simulation.Combat;

namespace DK2.Simulation.Systems;

/// <summary>The dispatcher's turn for state 209 (<see cref="StatusEffectRules.StunFromStarter"/>), after the needs
/// routine and in place of every other state handler.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00481020.md")]
public sealed class StunStarterStep : ICreatureUpdateStep
{
    private const string SystemName = "StunStarter";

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
        // A possessed creature runs no handler (0x0048A026), and its release sets state 1 (0x0048DECD). One felled earlier
        // in this sweep is out of 209 in DK2, whose damage call collapses it at once; ours collapses after the sweep.
        if (creature.Dk2StateId != StatusEffectRules.StunStarterState || creature.Possessed || creature.CollapseDue)
        {
            return;
        }

        if (!StatusEffectRules.StunFromStarter(context, creature, context.Database.CreatureById(creature.CreatureTypeId)))
        {
            StateShadow.ToIdle(context, SystemName, creature);
        }

        context.DispatchEndedThisTick.Add(creature);
    }
}
