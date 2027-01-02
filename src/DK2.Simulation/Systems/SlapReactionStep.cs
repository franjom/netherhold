// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>The dispatcher's turn for the slap's states 67, 77 and 120 (<see cref="SlapRules.React"/>). It comes after the action
/// poll and the fight scan (<c>0x00489A68</c>, <c>0x00489AC7</c>, <c>0x0048A030</c>): a blow due on the slap's turn still lands before
/// the reaction ends its swing, and the state that follows the reaction has its first turn on the next one.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/slap-states.md")]
public sealed class SlapReactionStep : ICreatureUpdateStep
{
    private const string SystemName = "SlapReaction";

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
        // One felled earlier in this sweep has left the reaction in DK2, whose damage call collapses it at once.
        if (!SlapRules.IsReaction(creature.Dk2StateId) || creature.CollapseDue)
        {
            return;
        }

        SlapRules.React(context, SystemName, creature, context.Database.CreatureById(creature.CreatureTypeId));
        context.DispatchEndedThisTick.Add(creature);
    }
}
