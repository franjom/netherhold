// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>The last of our steps in a creature's update (<c>0x0048AAAF</c>, after the state handler, the mover and the
/// carrying steps): the Make Unhappy special runs down (<see cref="CreatureAngerRules.StepMakeUnhappy"/>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/specials.md")]
public sealed class MakeUnhappySystem : ICreatureUpdateStep
{
    public string Name
    {
        get
        {
            return "MakeUnhappy";
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        // A body is no creature in DK2 and takes no creature update.
        if (creature.MakeUnhappyTicks == 0 || CreatureDeathRules.IsCorpse(creature))
        {
            return;
        }

        CreatureAngerRules.StepMakeUnhappy(context.World, context.Database.CreatureById(creature.CreatureTypeId), creature);
    }
}
