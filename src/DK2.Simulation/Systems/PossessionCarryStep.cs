// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
namespace DK2.Simulation.Systems;

/// <summary>The handlers of the states a possessed creature's captive goes through
/// (<see cref="PossessionCarryRules"/>), with the other state handlers and before the physical pass.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/possession-carry-and-throw.md")]
public sealed class PossessionCarryStep : ICreatureUpdateStep
{
    private readonly Combat.HeartSites _hearts = new Combat.HeartSites();

    public string Name
    {
        get
        {
            return "possession carry";
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        PossessionCarryRules.Update(context, _hearts, creature);
    }
}
